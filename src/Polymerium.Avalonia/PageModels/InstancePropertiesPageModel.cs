using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Huskui.Avalonia.Models;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Assets;
using Polymerium.Avalonia.Modals;
using Polymerium.Avalonia.Pages;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Abstractions.FileModels;
using TridentCore.Core.Services;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.PageModels;

public partial class InstancePropertiesPageModel : InstancePageModelBase
{
    public InstancePropertiesPageModel(
        IViewContext<InstanceContextParameter> context,
        ProfileManager profileManager,
        InstanceStateAggregator aggregator,
        InstanceManager instanceManager,
        OverlayService overlayService,
        NotificationService notificationService,
        NavigationService navigationService,
        PersistenceService persistenceService,
        InstanceService instanceService) : base(context, aggregator, instanceManager, profileManager)
    {
        _overlayService = overlayService;
        _notificationService = notificationService;
        _navigationService = navigationService;
        _persistenceService = persistenceService;
        _instanceService = instanceService;
    }

    #region Other

    private async Task WriteIconAsync()
    {
        // WARNING: 如果监听 ThumbnailOverwrite 改变去写会导致死循环
        try
        {
            using var stream = new MemoryStream();
            using (var input = ThumbnailOverwrite.IsFile
                       ? File.OpenRead(ThumbnailOverwrite.LocalPath)
                       : AssetLoader.Open(ThumbnailOverwrite))
            using (var thumbnail = new Bitmap(input))
            {
                thumbnail.Save(stream, new PngBitmapEncoderOptions());
            }

            var path = InstanceHelper.PickIcon(Basic.Key);
            if (path != null && File.Exists(path))
            {
                File.Delete(path);
            }

            stream.Position = 0;
            var extension = FileHelper.GuessBitmapExtension(stream);
            stream.Position = 0;
            var iconPath = PathDef.Default.FileOfIcon(Basic.Key, extension);
            await using (var writer = new FileStream(iconPath, FileMode.Create, FileAccess.Write))
            {
                await stream.CopyToAsync(writer);
            }

            ProfileManager.NotifyAttachmentsChanged(Basic.Key);
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex,
                                            LanguageManager.Instance.InstancePropertiesPage_ThumbnailSavingDangerNotificationTitle.Current(),
                                            thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
        }
    }

    #endregion

    #region Overrides

    protected override void OnModelUpdated(string key, Profile profile)
    {
        base.OnModelUpdated(key, profile);

        NameOverwrite = profile.Name;
        ThumbnailOverwrite = Basic.Thumbnail;
    }

    #endregion

    #region Injected

    private readonly OverlayService _overlayService;
    private readonly NotificationService _notificationService;
    private readonly NavigationService _navigationService;
    private readonly PersistenceService _persistenceService;
    private readonly InstanceService _instanceService;

    #endregion

    #region Commands

    [RelayCommand]
    private void OpenRuntimeSettings() => _overlayService.PopModal<InstanceRuntimeSettingsModal>(Basic.Key);

    [RelayCommand]
    private void CheckIntegrity() => _instanceService.Deploy(Basic.Key, true);

    [RelayCommand]
    private Task ResetInstanceAsync() => _instanceService.ResetAsync(Basic.Key);

    [RelayCommand]
    private async Task DeleteInstanceAsync()
    {
        if (!await _overlayService.RequestStrongConfirmationAsync(LanguageManager.Instance.InstancePropertiesPage_DeleteConfirmationMessage.Current(),
                                                                  LanguageManager.Instance.InstancePropertiesPage_DeleteConfirmationTitle.Current()))
        {
            return;
        }

        var path = PathDef.Default.FileOfBomb(Basic.Key);
        var dir = Path.GetDirectoryName(path);
        if (dir != null && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(path, Program.MagicWords);
        ProfileManager.Remove(Basic.Key);
        // NOTE: 保留该 Key，避免同会话内重复安装同一整合包时 Key 被复用。
        ProfileManager.RequestKey(Basic.Key);

        if (_navigationService.CanGoBack)
        {
            _navigationService.GoBack();
        }
        else
        {
            _navigationService.Navigate<LandingPage>();
        }
    }

    [RelayCommand]
    private async Task UnlockInstanceAsync()
    {
        if (!await _overlayService.RequestStrongConfirmationAsync(LanguageManager.Instance.InstancePropertiesPage_UnlockConfirmationMessage.Current(),
                                                                  LanguageManager.Instance.InstancePropertiesPage_UnlockConfirmationTitle.Current()))
        {
            return;
        }

        if (!ProfileManager.TryGetMutable(Basic.Key, out var guard))
        {
            return;
        }

        var oldSource = guard.Value.Setup.Source;
        await using (guard)
        {
            guard.Value.Setup.Source = null;
        }

        _persistenceService.AppendAction(new()
        {
            Key = Basic.Key,
            Kind = PersistenceService.ActionKind.Unlock,
            Old = oldSource
        });
        _notificationService.PopMessage(LanguageManager.Instance.InstancePropertiesPage_UnlockingSuccessNotificationMessage.Current(),
                                        Basic.Key,
                                        GrowlLevel.Success,
                                        thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
    }

    [RelayCommand]
    private async Task RemoveThumbnailAsync()
    {
        ThumbnailOverwrite = AssetUriIndex.DirtImage;
        await WriteIconAsync();
    }

    [RelayCommand]
    private async Task SelectThumbnailAsync()
    {
        var path = await _overlayService.RequestFileAsync(LanguageManager.Instance.InstancePropertiesPage_RequestThumbnailPrompt.Current(),
                                                          LanguageManager.Instance.InstancePropertiesPage_RequestThumbnailTitle.Current());
        if (path != null)
        {
            if (FileHelper.IsBitmapFile(path))
            {
                ThumbnailOverwrite = ImageSourceHelper.FromFile(path);
                await WriteIconAsync();
            }
            else
            {
                _notificationService.PopMessage(LanguageManager.Instance.InstancePropertiesPage_ThumbnailSettingDangerNotificationMessage.Current(),
                                                LanguageManager.Instance.InstancePropertiesPage_ThumbnailSettingDangerNotificationTitle.Current(),
                                                GrowlLevel.Warning,
                                                thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
            }
        }
    }

    [RelayCommand]
    private async Task RenameInstance()
    {
        var name = await _overlayService.RequestInputAsync(LanguageManager.Instance.InstancePropertiesPage_RequestNamePrompt.Current(),
                                                           LanguageManager.Instance.InstancePropertiesPage_RequestNameTitle.Current(),
                                                           Basic.Name);
        if (name != null && !string.Equals(name, Basic.Name) && ProfileManager.TryGetMutable(Basic.Key, out var guard))
        {
            var oldName = guard.Value.Name;
            await using (guard)
            {
                guard.Value.Name = name;
            }

            _persistenceService.AppendAction(new()
            {
                Key = Basic.Key,
                Kind = PersistenceService.ActionKind.Rename,
                Old = oldName,
                New = name
            });
        }
    }

    [RelayCommand]
    private void GotoSettings() => _navigationService.Navigate<SettingsPage>();

    #endregion

    #region Reactive

    [ObservableProperty]
    public required partial Uri ThumbnailOverwrite { get; set; }

    [ObservableProperty]
    public required partial string NameOverwrite { get; set; }

    #endregion
}
