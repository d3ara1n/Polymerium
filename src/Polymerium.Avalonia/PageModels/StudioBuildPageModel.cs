using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Huskui.Avalonia.Models;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Abstractions.Exporters;
using TridentCore.Abstractions.FileModels;
using TridentCore.Abstractions.Utilities;
using TridentCore.Core.Exceptions;
using TridentCore.Core.Services;
using TridentCore.Core.Services.Instances;

namespace Polymerium.Avalonia.PageModels;

public partial class StudioBuildPageModel(
    IViewContext<InstancePageModelBase.InstanceContextParameter> context,
    InstanceStateAggregator aggregator,
    InstanceManager instanceManager,
    ProfileManager profileManager,
    InstanceStateService stateService,
    ModpackReleaseService releases,
    ModpackExportService exportService,
    ModpackValidationService validationService,
    NotificationService notificationService)
    : InstancePageModelBase(context, aggregator, instanceManager, profileManager)
{
    private IDisposable? _stateSubscription;
    private CancellationToken _viewToken;

    public sealed record ExportPreparation(IReadOnlyList<string> SourcePaths,
                                           InstanceStateService.ChangeState Changes,
                                           int ImportPatchCount,
                                           int UserPatchCount,
                                           string[] AttachmentNames);

    [ObservableProperty]
    public partial LazyObject? LazyPreparation { get; set; }

    [ObservableProperty]
    public partial string? SourceReference { get; set; }

    [ObservableProperty]
    public partial string? ModpackName { get; set; }

    [ObservableProperty]
    public partial string? ModpackAuthor { get; set; }

    [ObservableProperty]
    public partial string? ModpackVersion { get; set; }

    public bool IsExportBlocked => ModpackExportService.BlocksExport(State);

    protected override Task OnInitializeAsync(CancellationToken token)
    {
        _viewToken = token;
        State = InstanceManager.ActivityOf(Basic.Key) is { IsCompleted: false } activity
                    ? activity.Kind
                    : InstanceState.Idle;
        _stateSubscription = stateService.Changed.Where(key => key == Basic.Key)
                                         .Subscribe(_ => LazyPreparation = CreatePreparation());
        LazyPreparation = CreatePreparation();
        return base.OnInitializeAsync(token);
    }

    protected override Task OnDeinitializeAsync()
    {
        _stateSubscription?.Dispose();
        _stateSubscription = null;
        LazyPreparation = null;
        return base.OnDeinitializeAsync();
    }

    protected override void OnModelUpdated(string key, Profile profile)
    {
        var source = profile.Setup.Source;
        SourceReference = ModpackSourceHelper.TryGetPref(source, out var pref)
                              ? pref.ToString()
                              : ModpackSourceHelper.TryGetLocalName(source, out var name)
                                  ? name
                                  : string.IsNullOrWhiteSpace(source) ? null : source;
        (ModpackName, ModpackAuthor, ModpackVersion) = releases.GetDefaults(profile);
    }

    [RelayCommand]
    private void EditRelease() => releases.BeginEdit(Session);

    [RelayCommand]
    private void DiscardRelease() => Session.ReleaseDraft = null;

    [RelayCommand]
    private void SaveRelease()
    {
        var language = LanguageManager.Instance;
        var title = language.StudioBuildPage_ReleaseTitle.Current();
        try
        {
            var warning = releases.Save(Session) switch
            {
                ModpackReleaseService.SaveResult.Incomplete => language.StudioBuildPage_ReleaseRequired.Current(),
                ModpackReleaseService.SaveResult.Conflict => language.StudioBuildPage_ReleaseConflict.Current(),
                _ => null
            };
            if (warning is not null) notificationService.PopMessage(warning, title, GrowlLevel.Warning);
        }
        catch (Exception ex)
        {
            notificationService.PopMessage(ex, title);
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(State))
        {
            OnPropertyChanged(nameof(IsExportBlocked));
            ExportInstanceCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnLazyPreparationChanged(LazyObject? oldValue, LazyObject? newValue) => oldValue?.Cancel();

    [RelayCommand]
    private void RefreshPreparation() => LazyPreparation = CreatePreparation();

    private LazyObject CreatePreparation() =>
        new(async token =>
        {
            var source = stateService.RetrievePackSourceAsync(Basic.Key, token);
            var changes = stateService.RetrieveChangesAsync(Basic.Key, token);
            var patches = stateService.RetrievePatchesAsync(Basic.Key, token);
            var attachments = stateService.RetrieveAttachmentsAsync(Basic.Key, token);
            await Task.WhenAll(source, changes, patches, attachments);

            var patchState = await patches;
            var attachmentState = await attachments;
            string?[] paths =
                [attachmentState.IconPath, attachmentState.ReadmePath, attachmentState.ChangelogPath, attachmentState.LicensePath];
            return new ExportPreparation((await source).Paths,
                                         await changes,
                                         patchState.ImportCount,
                                         patchState.UserCount,
                                         [.. paths.OfType<string>().Select(path => Path.GetFileName(path))]);
        });

    [RelayCommand]
    private async Task ValidateArchiveAsync(ExportValidation.ValidationLevel level)
    {
        try
        {
            await validationService.ValidateAsync(Session, level, _viewToken);
        }
        catch (Exception ex)
        {
            notificationService.PopMessage(ex, LanguageManager.Instance.StudioValidation_OpenFailed.Current());
        }
    }

    [RelayCommand]
    private void CancelValidation()
    {
        if (Session.LastBuild is { } build) validationService.Cancel(build);
    }

    [RelayCommand]
    private async Task SaveReceiptAsync()
    {
        if (Session.LastBuild is not { Stage: null, Receipt: var receipt }) return;
        try
        {
            await ModpackExportService.SaveReceiptAsync(receipt);
        }
        catch (Exception ex)
        {
            notificationService.PopMessage(ex, LanguageManager.Instance.StudioBuildPage_SaveReceiptFailed.Current());
        }
    }

    private bool CanExport() => !IsExportBlocked;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportInstanceAsync()
    {
        try
        {
            await exportService.ExportAsync(Session, _viewToken);
        }
        catch (ExportChangedException ex)
        {
            notificationService.PopMessage(ex.Input, LanguageManager.Instance.ExportReviewDialog_Changed.Current(),
                GrowlLevel.Warning, thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
            if (!_viewToken.IsCancellationRequested) RefreshPreparation();
        }
        catch (Exception ex)
        {
            notificationService.PopMessage(ex,
                                           LanguageManager.Instance.MainWindow_ExportModpackDangerNotificationTitle.Current(),
                                           thumbnail: ThumbnailHelper.ForInstance(Basic.Key));
        }
    }
}
