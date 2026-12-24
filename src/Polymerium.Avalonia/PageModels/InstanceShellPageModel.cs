using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Huskui.Avalonia.Models;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Dialogs;
using Polymerium.Avalonia.Exceptions;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Modals;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Pages;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Abstractions.Utilities;
using TridentCore.Core.Services;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.PageModels;

public partial class InstanceShellPageModel : ViewModelBase
{
    public sealed record Destination(string Key, Type Environment, Type? Subpage);

    public InstanceShellPageModel(
        IViewContext<Destination> context,
        OverlayService overlayService,
        ProfileManager profileManager,
        InstanceStateAggregator aggregator,
        NotificationService notificationService,
        DataService dataService,
        PersistenceService persistenceService,
        InstanceService instanceService,
        InstanceSessionService sessions)
    {
        _profileManager = profileManager;
        _overlayService = overlayService;
        _notificationService = notificationService;
        _dataService = dataService;
        _persistenceService = persistenceService;
        _aggregator = aggregator;
        _instanceService = instanceService;
        Initial = context.GetRequiredParameter();
        var key = Initial.Key;
        if (!profileManager.TryGetImmutable(key, out var profile))
        {
            throw new PageNotReachedException(typeof(InstanceShellPage),
                LanguageManager.Instance.InstancePage_KeyNotFoundExceptionMessage.Current().Replace("{0}", key));
        }

        Basic = new(key, profile.Name, profile.Setup.Version, profile.Setup.Loader, profile.Setup.Source);
        Session = sessions.Open(key, profile);
    }

    public Destination Initial { get; }
    public InstanceBasicModel Basic { get; }
    public InstanceSession Session { get; }
    public InstanceSubpageEntryModel[] Environments { get; } =
    [
        new(typeof(PlayPage), Symbol.Games, "Play"),
        new(typeof(StudioPage), Symbol.Wrench, "Studio")
    ];

    [ObservableProperty]
    public partial InstanceState State { get; set; } = InstanceState.Idle;

    #region Commands

    [RelayCommand]
    private Task OpenFolder() => _instanceService.OpenFolder(Basic.Key);

    [RelayCommand]
    private void OpenRuntimeSettings() => _overlayService.PopModal<InstanceRuntimeSettingsModal>(Basic.Key);

    [RelayCommand]
    private void ManageSnapshots() => _overlayService.PopModal<SnapshotsModal>(Basic);

    [RelayCommand]
    public async Task ImportFromFileAsync(string? initialPath)
    {
        var dialog = new AssetImporterDialog
        {
            PathAccepted = initialPath,
            DataService = _dataService,
            NotificationService = _notificationService
        };
        if (await _overlayService.PopDialogAsync(dialog))
        {
            try
            {
                switch (dialog.Result)
                {
                    case AssetIdentificationPackageModel package:
                        if (_profileManager.TryGetMutable(Basic.Key, out var guard))
                        {
                            await using (guard)
                            {
                                if (!guard.Value.Setup.Packages.Any(x => PackageHelper.IsMatched(x.Pref,
                                                                        package.Package.Label,
                                                                        package.Package.Namespace,
                                                                        package.Package.ProjectId)))
                                {
                                    var pref = PackageHelper.ToPref(package.Package.Label,
                                                                    package.Package.Namespace,
                                                                    package.Package.ProjectId,
                                                                    package.Package.VersionId);
                                    guard.Value.Setup.Packages.Add(new() { Pref = pref, Enabled = true, Source = null });
                                    _persistenceService.AppendAction(new()
                                    {
                                        Key = Basic.Key,
                                        Kind = PersistenceService.ActionKind
                                                                 .EditPackage,
                                        New = pref
                                    });
                                    _notificationService.PopMessage(LanguageManager.Instance.InstancePage_ImportPackageSuccessNotificationMessage.Current()
                                                                   .Replace("{0}", package.Package.ProjectName)
                                                                   .Replace("{1}", package.Package.ProjectId),
                                                                    guard.Key,
                                                                    thumbnail: package.Thumbnail);
                                }
                                else
                                {
                                    _notificationService.PopMessage(LanguageManager.Instance.InstancePage_ImportPackageAlreadyExistsDangerNotificationMessage.Current()
                                                                   .Replace("{0}", package.Package.ProjectName)
                                                                   .Replace("{1}", package.Package.ProjectId),
                                                                    LanguageManager.Instance.InstancePage_ImportPackageAlreadyExistsDangerNotificationTitle.Current(),
                                                                    GrowlLevel.Danger,
                                                                    thumbnail: package.Thumbnail);
                                }
                            }
                        }

                        break;
                    case AssetIdentificationPersistModel persist:
                        var target =
                            Path.Combine(persist.IsInImportMode
                                             ? PathDef.Default.DirectoryOfImport(Basic.Key)
                                             : PathDef.Default.DirectoryOfPersist(Basic.Key),
                                         FileHelper.GetAssetFolderName(persist.Kind),
                                         Path.GetFileName(persist.Path));
                        if (!File.Exists(target))
                        {
                            var dir = Path.GetDirectoryName(target);
                            if (dir != null && !Directory.Exists(dir))
                            {
                                Directory.CreateDirectory(dir);
                            }

                            File.Copy(persist.Path, target, false);
                            _notificationService.PopMessage(LanguageManager.Instance.InstancePage_ImportFileSuccessNotificationMessage.Current()
                                                                     .Replace("{0}", target),
                                                            Basic.Key,
                                                            thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
                        }
                        else
                        {
                            var relative = Path.GetRelativePath(PathDef.Default.DirectoryOfHome(Basic.Key), target);
                            _notificationService.PopMessage(LanguageManager.Instance.InstancePage_ImportFileAlreadyExistsDangerNotificationMessage.Current()
                                                           .Replace("{0}", relative),
                                                            LanguageManager.Instance.InstancePage_ImportFileAlreadyExistsDangerNotificationTitle.Current(),
                                                            GrowlLevel.Danger,
                                                            thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
                        }

                        break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _notificationService.PopMessage(ex,
                    LanguageManager.Instance.InstancePage_ImportDangerNotificationTitle.Current(),
                    thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
            }
        }
    }

    #endregion

    #region Injected

    private readonly ProfileManager _profileManager;
    private readonly OverlayService _overlayService;
    private readonly DataService _dataService;
    private readonly NotificationService _notificationService;
    private readonly PersistenceService _persistenceService;
    private readonly InstanceStateAggregator _aggregator;
    private readonly InstanceService _instanceService;

    #endregion

    #region Tracking

    private IDisposable? _aggregatorSubscription;

    protected override Task OnInitializeAsync(CancellationToken token)
    {
        _aggregatorSubscription = _aggregator
                                 .Watch(Basic.Key)
                                 .Subscribe(activity =>
                                  {
                                      Dispatcher.UIThread.Post(() =>
                                      {
                                          State = activity is { IsCompleted: false }
                                                      ? activity.Kind
                                                      : InstanceState.Idle;
                                      });
                                  });

        _profileManager.ProfileUpdated += OnProfileUpdated;
        return Task.CompletedTask;
    }

    protected override Task OnDeinitializeAsync()
    {
        _aggregatorSubscription?.Dispose();
        _profileManager.ProfileUpdated -= OnProfileUpdated;
        return Task.CompletedTask;
    }

    private void OnProfileUpdated(object? sender, ProfileManager.ProfileChangedEventArgs e)
    {
        if (e.Key != Basic.Key)
        {
            return;
        }

        Basic.Name = e.Value.Name;
        Basic.Version = e.Value.Setup.Version;
        Basic.Loader = e.Value.Setup.Loader;
        Basic.Source = e.Value.Setup.Source;
        Basic.UpdateIcon();
    }

    #endregion
}
