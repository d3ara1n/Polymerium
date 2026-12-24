using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DynamicData;
using DynamicData.Binding;
using Huskui.Avalonia.Models;
using Huskui.Avalonia.Mvvm.Activation;
using LibGit2Sharp;
using Polymerium.Avalonia.Controls;
using Polymerium.Avalonia.Modals;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Core.Services;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.PageModels;

public partial class StudioWorkspacePageModel : InstancePageModelBase
{
    public sealed record ReviewContext(InstanceContextParameter Context, WorkspaceViewMode Mode, string? RelativePath)
        : InstanceContextParameter(Context.Basic, Context.Widgets, Context.Session);

    public ReviewContext? Review { get; }

    public StudioWorkspacePageModel(
        IViewContext<InstanceContextParameter> context,
        InstanceStateAggregator aggregator,
        InstanceManager instanceManager,
        NotificationService notificationService,
        OverlayService overlayService,
        InstanceStateService stateService,
        WorkspaceService workspaceService,
        ProfileManager profileManager) : base(context, aggregator, instanceManager, profileManager)
    {
        _notificationService = notificationService;
        _overlayService = overlayService;
        _stateService = stateService;
        _workspaceService = workspaceService;
        Review = context.Parameter as ReviewContext;

        var changeFilter = this
                          .WhenValueChanged(x => x.FilterText)
                          .CombineLatest(this.WhenValueChanged(x => x.ActiveChangeFilter),
                                         (text, kind) => BuildChangeFilter(text, kind));

        _changesSource
           .Connect()
           .Filter(changeFilter)
           .Bind(out var changesView)
           .Subscribe(_ => RebuildChangeListItems())
           .DisposeWith(_subscriptions);
        ChangesView = changesView;

        _changesSource
           .Connect()
           .AutoRefresh(x => x.IsChecked)
           .Subscribe(_ => RecomputeChangeAggregates())
           .DisposeWith(_subscriptions);

        var untrackedFilter = this
                             .WhenValueChanged(x => x.UntrackedFilterText)
                             .CombineLatest(this.WhenValueChanged(x => x.SelectedUntrackedTopDirectory),
                                            (text, topDir) => BuildUntrackedFilter(text, topDir));

        _untrackedSource
           .Connect()
           .Filter(untrackedFilter)
           .Bind(out var untrackedView)
           .Subscribe()
           .DisposeWith(_subscriptions);
        UntrackedView = untrackedView;

        _untrackedSource
           .Connect()
           .AutoRefresh(x => x.IsChecked)
           .Subscribe(_ => RecomputeUntrackedAggregates())
           .DisposeWith(_subscriptions);
    }

    #region Direct

    public bool IsLocked => Basic.Source is not null;

    #endregion

    #region Injected

    private readonly NotificationService _notificationService;
    private readonly OverlayService _overlayService;
    private readonly InstanceStateService _stateService;
    private readonly WorkspaceService _workspaceService;

    #endregion

    #region Fields

    private readonly CompositeDisposable _subscriptions = new();
    private readonly SourceCache<WorkspaceChangeModel, string> _changesSource = new(x => x.RelativePath);
    private readonly SourceCache<WorkspaceUntrackedModel, string> _untrackedSource = new(x => x.RelativePath);
    private readonly HashSet<string> _collapsedFolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _modifiedImportStoredPaths = new(StringComparer.OrdinalIgnoreCase);

    private CancellationToken? _initToken;
    private CancellationTokenSource? _previewCts;
    private WorkspaceChangeModel? _lastCheckedChangeAnchor;
    private WorkspaceUntrackedModel? _lastCheckedUntrackedAnchor;
    private bool _untrackedLoaded;
    private string _importRelativePath = string.Empty;
    private string _persistRelativePath = string.Empty;

    #endregion

    #region Collections

    public ReadOnlyObservableCollection<WorkspaceChangeModel> ChangesView { get; }
    public ObservableCollection<WorkspaceChangeListItem> ChangeListItems { get; } = [];
    public ObservableCollection<WorkspaceChangeModel> IgnoredChanges { get; } = [];

    public ReadOnlyObservableCollection<WorkspaceUntrackedModel> UntrackedView { get; }
    public ObservableCollection<string> UntrackedTopDirectories { get; } = [];

    public ObservableCollection<ImportBrowserEntryModel> LayerEntries { get; } = [];
    public ObservableCollection<ImportPathSegmentModel> LayerBreadcrumbs { get; } = [];
    public ObservableCollection<ImportPathSegmentModel> CollapsedLayerBreadcrumbs { get; } = [];

    #endregion

    #region View Mode & Busy State

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentLayerKind))]
    [NotifyPropertyChangedFor(nameof(CurrentLayerDisplayPath))]
    [NotifyPropertyChangedFor(nameof(CanModifyCurrentLayer))]
    public partial WorkspaceViewMode ActiveViewMode { get; set; } = WorkspaceViewMode.Changes;

    [ObservableProperty]
    public partial bool IsScanningChanges { get; set; }

    [ObservableProperty]
    public partial bool IsScanningUntracked { get; set; }

    public WorkspaceService.LayerKind CurrentLayerKind =>
        ActiveViewMode == WorkspaceViewMode.Persist
            ? WorkspaceService.LayerKind.Persist
            : WorkspaceService.LayerKind.Import;

    public bool CanModifyCurrentLayer =>
        ActiveViewMode == WorkspaceViewMode.Persist || !IsLocked;

    #endregion

    #region Changes Review State

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenDifferCommand))]
    public partial WorkspaceChangeModel? SelectedChange { get; set; }

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial WorkspaceChangeFilter ActiveChangeFilter { get; set; } = WorkspaceChangeFilter.All;

    [ObservableProperty]
    public partial bool IsGroupedView { get; set; } = true;

    [ObservableProperty]
    public partial bool IsIgnoredExpanded { get; set; }

    [ObservableProperty]
    public partial int ChangesCount { get; set; }

    [ObservableProperty]
    public partial int UpdatedCount { get; set; }

    [ObservableProperty]
    public partial int OutdatedCount { get; set; }

    [ObservableProperty]
    public partial int DeletedCount { get; set; }

    [ObservableProperty]
    public partial int IgnoredCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheckedChanges))]
    [NotifyPropertyChangedFor(nameof(IsBatchSelectionActive))]
    [NotifyCanExecuteChangedFor(nameof(StageCheckedCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCheckedCommand))]
    [NotifyCanExecuteChangedFor(nameof(IgnoreCheckedCommand))]
    [NotifyCanExecuteChangedFor(nameof(PromoteCheckedToPersistCommand))]
    public partial int CheckedChangeCount { get; set; }

    [ObservableProperty]
    public partial int CheckedUpdatedCount { get; set; }

    [ObservableProperty]
    public partial int CheckedOutdatedCount { get; set; }

    [ObservableProperty]
    public partial int CheckedDeletedCount { get; set; }

    [ObservableProperty]
    public partial long CheckedTotalBytes { get; set; }

    public bool HasCheckedChanges => CheckedChangeCount > 0;
    public bool IsBatchSelectionActive => CheckedChangeCount > 1;

    [ObservableProperty]
    public partial WorkspacePreviewResult? SelectedChangePreview { get; private set; }

    [ObservableProperty]
    public partial bool IsChangePreviewLoading { get; private set; }

    #endregion

    #region Untracked State

    [ObservableProperty]
    public partial WorkspaceUntrackedModel? SelectedUntracked { get; set; }

    [ObservableProperty]
    public partial string UntrackedFilterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SelectedUntrackedTopDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int UntrackedCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCheckedUntracked))]
    [NotifyCanExecuteChangedFor(nameof(PromoteCheckedUntrackedToImportCommand))]
    [NotifyCanExecuteChangedFor(nameof(PromoteCheckedUntrackedToPersistCommand))]
    public partial int CheckedUntrackedCount { get; set; }

    public bool HasCheckedUntracked => CheckedUntrackedCount > 0;

    [ObservableProperty]
    public partial WorkspacePreviewResult? SelectedUntrackedPreview { get; private set; }

    [ObservableProperty]
    public partial bool IsUntrackedPreviewLoading { get; private set; }

    #endregion

    #region Layer Explorer State

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EnterLayerDirectoryCommand))]
    [NotifyCanExecuteChangedFor(nameof(RemoveLayerEntryCommand))]
    public partial ImportBrowserEntryModel? SelectedLayerEntry { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentLayerDirectoryPath))]
    [NotifyPropertyChangedFor(nameof(CurrentLayerDisplayPath))]
    [NotifyPropertyChangedFor(nameof(HasNestedLayerPath))]
    [NotifyCanExecuteChangedFor(nameof(HomeLayerCommand))]
    [NotifyCanExecuteChangedFor(nameof(UpLayerCommand))]
    public partial string CurrentLayerRelativePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasCollapsedLayerBreadcrumbs { get; set; }

    [ObservableProperty]
    public partial int LayerEntryCount { get; set; }

    [ObservableProperty]
    public partial WorkspacePreviewResult? SelectedLayerPreview { get; private set; }

    [ObservableProperty]
    public partial bool IsLayerPreviewLoading { get; private set; }

    public string CurrentLayerDirectoryPath => GetCurrentLayerDirectoryPath();

    public string CurrentLayerDisplayPath
    {
        get
        {
            var root = CurrentLayerKind == WorkspaceService.LayerKind.Persist ? "persist" : "import";
            var relative = NormalizeRelativePath(CurrentLayerRelativePath).Replace('\\', '/');
            return string.IsNullOrEmpty(relative) ? root : $"{root}/{relative}";
        }
    }

    public bool HasNestedLayerPath => !string.IsNullOrWhiteSpace(CurrentLayerRelativePath);

    #endregion

    #region Git State

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitGitCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreGitChangesCommand))]
    public partial bool IsGitRepository { get; set; }

    [ObservableProperty]
    public partial string GitBranchName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string GitHeadSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int GitStagedCount { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreGitChangesCommand))]
    public partial int GitUnstagedCount { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitGitCommand))]
    public partial int GitChangedCount { get; set; }

    [ObservableProperty]
    public partial int GitAheadCount { get; set; }

    [ObservableProperty]
    public partial int GitBehindCount { get; set; }

    [ObservableProperty]
    public partial string GitTrackingBranchName { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitGitCommand))]
    public partial bool GitIsDetachedHead { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CommitGitCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreGitChangesCommand))]
    public partial bool GitIsBusy { get; set; }

    #endregion

    #region Lifecycle

    protected override async Task OnInitializeAsync(CancellationToken token)
    {
        ActiveViewMode = Review?.Mode ?? WorkspaceViewMode.Changes;
        _initToken = token;
        await Task.WhenAll(LoadGitStatusAsync(), LoadChangeListAsync(token, Review?.RelativePath),
                           ActiveViewMode == WorkspaceViewMode.Untracked ? LoadUntrackedListAsync(token) : Task.CompletedTask);
    }

    protected override Task OnDeinitializeAsync()
    {
        _initToken = null;
        CancelAndDisposePreview();
        SelectedChangePreview?.Dispose();
        SelectedUntrackedPreview?.Dispose();
        SelectedLayerPreview?.Dispose();
        _subscriptions.Dispose();
        return Task.CompletedTask;
    }

    #endregion

    #region Property Change Callbacks

    partial void OnActiveViewModeChanged(WorkspaceViewMode value)
    {
        if (_initToken is not { } token)
        {
            return;
        }

        CancelAndDisposePreview();
        switch (value)
        {
            case WorkspaceViewMode.Changes:
                _ = LoadSelectedChangePreviewAsync(SelectedChange, false);
                break;
            case WorkspaceViewMode.Untracked:
                _ = _untrackedLoaded
                    ? LoadSelectedUntrackedPreviewAsync(SelectedUntracked, false)
                    : LoadUntrackedListAsync(token);
                break;
            case WorkspaceViewMode.Import:
            case WorkspaceViewMode.Persist:
                CurrentLayerRelativePath = value == WorkspaceViewMode.Import ? _importRelativePath : _persistRelativePath;
                _ = LoadLayerBrowserAsync();
                break;
        }
    }

    partial void OnIsGroupedViewChanged(bool value) => RebuildChangeListItems();

    partial void OnSelectedChangeChanged(WorkspaceChangeModel? value) =>
        _ = LoadSelectedChangePreviewAsync(value, false);

    partial void OnSelectedUntrackedChanged(WorkspaceUntrackedModel? value) =>
        _ = LoadSelectedUntrackedPreviewAsync(value, false);

    partial void OnSelectedLayerEntryChanged(ImportBrowserEntryModel? value) =>
        _ = LoadSelectedLayerPreviewAsync(value, false);

    #endregion

    #region Range Selection Support

    public void ToggleChangeCheck(WorkspaceChangeModel model, bool shiftPressed)
    {
        if (shiftPressed && _lastCheckedChangeAnchor is not null && !ReferenceEquals(_lastCheckedChangeAnchor, model))
        {
            var visible = ChangeListItems
                         .OfType<WorkspaceChangeListItem.FileItem>()
                         .Select(x => x.Change)
                         .ToList();
            var start = visible.IndexOf(_lastCheckedChangeAnchor);
            var end = visible.IndexOf(model);
            if (start >= 0 && end >= 0)
            {
                var targetState = model.IsChecked;
                var lo = Math.Min(start, end);
                var hi = Math.Max(start, end);
                for (var i = lo; i <= hi; i++)
                {
                    visible[i].IsChecked = targetState;
                }
            }
        }

        _lastCheckedChangeAnchor = model;
    }

    public void ToggleUntrackedCheck(WorkspaceUntrackedModel model, bool shiftPressed)
    {
        if (shiftPressed && _lastCheckedUntrackedAnchor is not null && !ReferenceEquals(_lastCheckedUntrackedAnchor, model))
        {
            var start = UntrackedView.IndexOf(_lastCheckedUntrackedAnchor);
            var end = UntrackedView.IndexOf(model);
            if (start >= 0 && end >= 0)
            {
                var targetState = model.IsChecked;
                var lo = Math.Min(start, end);
                var hi = Math.Max(start, end);
                for (var i = lo; i <= hi; i++)
                {
                    UntrackedView[i].IsChecked = targetState;
                }
            }
        }

        _lastCheckedUntrackedAnchor = model;
    }

    #endregion

    #region Data Loading

    private async Task LoadChangeListAsync(CancellationToken token, string? reviewPath = null)
    {
        IsScanningChanges = true;
        try
        {
            var previouslySelectedPath = SelectedChange?.RelativePath;
            var previouslyChecked = _changesSource.Items
                                                  .Where(x => x.IsChecked)
                                                  .Select(x => x.RelativePath)
                                                  .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var state = await _stateService.RetrieveChangesAsync(Basic.Key, token);

            var activeModels = state.Entries.Select(entry => ToChangeModel(entry, previouslyChecked.Contains(entry.RelativePath))).ToArray();
            var ignoredModels = state.IgnoredEntries.Select(entry => ToChangeModel(entry, false)).ToArray();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_initToken is null || token.IsCancellationRequested)
                {
                    return;
                }

                _modifiedImportStoredPaths.Clear();
                foreach (var entry in state.Entries.Concat(state.IgnoredEntries))
                {
                    _modifiedImportStoredPaths.Add(entry.RelativePath.Replace(Path.DirectorySeparatorChar, '/'));
                }

                _changesSource.Edit(cache =>
                {
                    cache.Clear();
                    cache.AddOrUpdate(activeModels);
                });

                IgnoredChanges.Clear();
                foreach (var ignored in ignoredModels)
                {
                    IgnoredChanges.Add(ignored);
                }

                ChangesCount = activeModels.Length;
                UpdatedCount = activeModels.Count(x => x.Kind == WorkspaceChangeKind.Updated);
                OutdatedCount = activeModels.Count(x => x.Kind == WorkspaceChangeKind.Outdated);
                DeletedCount = activeModels.Count(x => x.Kind == WorkspaceChangeKind.Deleted);
                IgnoredCount = ignoredModels.Length;

                RecomputeChangeAggregates();
                RebuildChangeListItems();

                var target = reviewPath ?? previouslySelectedPath;
                var match = target is null ? null : activeModels.Concat(ignoredModels)
                    .FirstOrDefault(x => FileHelper.PathComparer.Equals(x.RelativePath, target));
                if (reviewPath is not null)
                {
                    IsIgnoredExpanded = match?.IsIgnored == true;
                    FilterText = match is { IsIgnored: false } ? match.RelativePath : string.Empty;
                    SelectedChange = match;
                    if (match is null)
                    {
                        _notificationService.PopMessage(reviewPath,
                            LanguageManager.Instance.StudioBuildPage_ChangeNoLongerListed.Current());
                    }
                }
                else
                {
                    SelectedChange = match ?? ChangesView.FirstOrDefault();
                }
            });
        }
        finally
        {
            IsScanningChanges = false;
        }
    }

    private async Task LoadUntrackedListAsync(CancellationToken token)
    {
        IsScanningUntracked = true;
        try
        {
            var previouslySelected = SelectedUntracked?.RelativePath;
            var raw = await Task.Run(() => _workspaceService.ScanUntrackedFiles(Basic.Key, token), token);
            var models = raw.Select(entry => new WorkspaceUntrackedModel
            {
                RelativePath = entry.RelativePath,
                DirectoryPath = ExtractDirectoryPath(entry.RelativePath),
                FileName = entry.FileName,
                LivePath = entry.LivePath,
                FileType = entry.FileType,
                FileSizeRaw = entry.FileSize,
                FileLastModifiedRaw = entry.LastModified,
                TopDirectory = entry.TopDirectory
            }).ToArray();

            var topDirs = models
                         .Select(x => x.TopDirectory)
                         .Where(x => !string.IsNullOrEmpty(x))
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                         .ToList();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_initToken is null || token.IsCancellationRequested)
                {
                    return;
                }

                _untrackedLoaded = true;
                _untrackedSource.Edit(cache =>
                {
                    cache.Clear();
                    cache.AddOrUpdate(models);
                });

                UntrackedTopDirectories.Clear();
                UntrackedTopDirectories.Add(string.Empty);
                foreach (var dir in topDirs)
                {
                    UntrackedTopDirectories.Add(dir);
                }

                if (!string.IsNullOrEmpty(SelectedUntrackedTopDirectory)
                 && !topDirs.Contains(SelectedUntrackedTopDirectory, StringComparer.OrdinalIgnoreCase))
                {
                    SelectedUntrackedTopDirectory = string.Empty;
                }

                UntrackedCount = models.Length;
                RecomputeUntrackedAggregates();

                SelectedUntracked = previouslySelected is not null
                                        ? models.FirstOrDefault(x => string.Equals(x.RelativePath,
                                                                                   previouslySelected,
                                                                                   StringComparison.OrdinalIgnoreCase))
                                       ?? UntrackedView.FirstOrDefault()
                                        : UntrackedView.FirstOrDefault();
            });
        }
        finally
        {
            IsScanningUntracked = false;
        }
    }

    private async Task LoadLayerBrowserAsync()
    {
        if (ActiveViewMode is not (WorkspaceViewMode.Import or WorkspaceViewMode.Persist))
        {
            return;
        }

        var layer = CurrentLayerKind;
        var relative = NormalizeRelativePath(CurrentLayerRelativePath);

        var modified = _modifiedImportStoredPaths.ToHashSet(FileHelper.PathComparer);
        var raw = await Task.Run(() => _workspaceService.ListLayerEntries(Basic.Key, layer, relative, modified));
        var entries = raw.Select(entry => new ImportBrowserEntryModel
        {
            Name = entry.Name,
            RelativePath = entry.RelativePath,
            FullPath = entry.FullPath,
            IsDirectory = entry.IsDirectory,
            Layer = layer,
            HasKeepMarker = entry.HasKeepMarker,
            SyncStatus = entry.SyncStatus,
            FileType = entry.IsDirectory
                           ? LanguageManager.Instance.InstanceWorkspacePage_FolderFileTypeText.Current()
                           : string.IsNullOrWhiteSpace(entry.FileType)
                               ? LanguageManager.Instance.InstanceWorkspacePage_FileFileTypeText.Current()
                               : entry.FileType,
            FileSizeRaw = entry.FileSize,
            FileLastModifiedRaw = entry.LastModified
        }).ToList();

        var breadcrumbs = BuildLayerBreadcrumbs(relative);
        var selectedPath = SelectedLayerEntry?.RelativePath;

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_initToken is null || ActiveViewMode is not (WorkspaceViewMode.Import or WorkspaceViewMode.Persist)
                || layer != CurrentLayerKind || relative != NormalizeRelativePath(CurrentLayerRelativePath))
            {
                return;
            }

            if (layer == WorkspaceService.LayerKind.Import)
            {
                _importRelativePath = relative;
            }
            else
            {
                _persistRelativePath = relative;
            }

            CurrentLayerRelativePath = relative;

            LayerEntries.Clear();
            foreach (var entry in entries)
            {
                LayerEntries.Add(entry);
            }

            LayerBreadcrumbs.Clear();
            CollapsedLayerBreadcrumbs.Clear();
            const int maxVisibleSegments = 2;
            var collapseCount = Math.Max(0, breadcrumbs.Count - maxVisibleSegments);
            for (var i = 0; i < collapseCount; i++)
            {
                CollapsedLayerBreadcrumbs.Add(breadcrumbs[i]);
            }

            for (var i = collapseCount; i < breadcrumbs.Count; i++)
            {
                LayerBreadcrumbs.Add(breadcrumbs[i]);
            }

            HasCollapsedLayerBreadcrumbs = CollapsedLayerBreadcrumbs.Count > 0;

            LayerEntryCount = LayerEntries.Count;
            SelectedLayerEntry = string.IsNullOrWhiteSpace(selectedPath)
                                     ? LayerEntries.FirstOrDefault(x => !x.IsDirectory)
                                     : LayerEntries.FirstOrDefault(x => string.Equals(x.RelativePath,
                                                                                      selectedPath,
                                                                                      StringComparison.OrdinalIgnoreCase));
        });
    }

    private async Task LoadGitStatusAsync()
    {
        var state = await _stateService.RetrieveGitAsync(Basic.Key, _initToken ?? CancellationToken.None);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            IsGitRepository = state.IsRepository;
            GitBranchName = state.BranchName;
            GitHeadSummary = state.HeadSummary;
            GitStagedCount = state.StagedCount;
            GitUnstagedCount = state.UnstagedCount;
            GitChangedCount = state.ChangedCount;
            GitAheadCount = state.AheadCount;
            GitBehindCount = state.BehindCount;
            GitTrackingBranchName = state.TrackingBranchName;
            GitIsDetachedHead = state.IsHeadDetached;
        });
    }

    #endregion

    #region Preview Loading

    private CancellationToken ResetPreviewToken()
    {
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new();
        return _previewCts.Token;
    }

    private void CancelAndDisposePreview()
    {
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = null;
    }

    private async Task LoadSelectedChangePreviewAsync(WorkspaceChangeModel? model, bool forceLarge)
    {
        if (_initToken is null || ActiveViewMode != WorkspaceViewMode.Changes)
        {
            return;
        }

        var token = ResetPreviewToken();
        if (model is null)
        {
            SelectedChangePreview?.Dispose();
            SelectedChangePreview = null;
            IsChangePreviewLoading = false;
            return;
        }

        IsChangePreviewLoading = true;
        try
        {
            var result = await WorkspacePreviewHelper.LoadDiffAsync(model.LivePath, model.ImportPath, forceLarge, token);
            if (token.IsCancellationRequested)
            {
                result.Dispose();
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                SelectedChangePreview?.Dispose();
                SelectedChangePreview = result;
            });
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsChangePreviewLoading = false;
            }
        }
    }

    private async Task LoadSelectedUntrackedPreviewAsync(WorkspaceUntrackedModel? model, bool forceLarge)
    {
        if (_initToken is null || ActiveViewMode != WorkspaceViewMode.Untracked)
        {
            return;
        }

        var token = ResetPreviewToken();
        if (model is null)
        {
            SelectedUntrackedPreview?.Dispose();
            SelectedUntrackedPreview = null;
            IsUntrackedPreviewLoading = false;
            return;
        }

        IsUntrackedPreviewLoading = true;
        try
        {
            var result = await WorkspacePreviewHelper.LoadSingleFileAsync(model.LivePath, forceLarge, token);
            if (token.IsCancellationRequested)
            {
                result.Dispose();
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                SelectedUntrackedPreview?.Dispose();
                SelectedUntrackedPreview = result;
            });
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsUntrackedPreviewLoading = false;
            }
        }
    }

    private async Task LoadSelectedLayerPreviewAsync(ImportBrowserEntryModel? model, bool forceLarge)
    {
        if (_initToken is null || ActiveViewMode is not (WorkspaceViewMode.Import or WorkspaceViewMode.Persist))
        {
            return;
        }

        var token = ResetPreviewToken();
        if (model is null || model.IsDirectory)
        {
            SelectedLayerPreview?.Dispose();
            SelectedLayerPreview = null;
            IsLayerPreviewLoading = false;
            return;
        }

        IsLayerPreviewLoading = true;
        try
        {
            var result = await WorkspacePreviewHelper.LoadSingleFileAsync(model.FullPath, forceLarge, token);
            if (token.IsCancellationRequested)
            {
                result.Dispose();
                return;
            }

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                SelectedLayerPreview?.Dispose();
                SelectedLayerPreview = result;
            });
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsLayerPreviewLoading = false;
            }
        }
    }

    #endregion

    #region Grouping & Aggregates

    private void RebuildChangeListItems()
    {
        ChangeListItems.Clear();

        if (!IsGroupedView)
        {
            foreach (var change in ChangesView)
            {
                ChangeListItems.Add(new WorkspaceChangeListItem.FileItem { Change = change, IsIndented = false });
            }

            return;
        }

        var groups = ChangesView
                    .GroupBy(x => x.DirectoryPath, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var group in groups)
        {
            var children = group.ToList();
            if (string.IsNullOrEmpty(group.Key))
            {
                foreach (var child in children)
                {
                    ChangeListItems.Add(new WorkspaceChangeListItem.FileItem { Change = child, IsIndented = false });
                }

                continue;
            }

            var isExpanded = !_collapsedFolders.Contains(group.Key);
            var folderItem = new WorkspaceChangeListItem.FolderGroup
            {
                DirectoryPath = group.Key,
                FileCount = children.Count,
                Children = children,
                IsExpanded = isExpanded,
                IsAllChecked = ComputeFolderCheckState(children)
            };
            ChangeListItems.Add(folderItem);

            if (isExpanded)
            {
                foreach (var child in children)
                {
                    ChangeListItems.Add(new WorkspaceChangeListItem.FileItem { Change = child, IsIndented = true });
                }
            }
        }
    }

    private void RecomputeChangeAggregates()
    {
        var checkedItems = _changesSource.Items.Where(x => x.IsChecked).ToList();
        CheckedChangeCount = checkedItems.Count;
        CheckedUpdatedCount = checkedItems.Count(x => x.Kind == WorkspaceChangeKind.Updated);
        CheckedOutdatedCount = checkedItems.Count(x => x.Kind == WorkspaceChangeKind.Outdated);
        CheckedDeletedCount = checkedItems.Count(x => x.Kind == WorkspaceChangeKind.Deleted);
        CheckedTotalBytes = checkedItems.Sum(x => x.FileSizeRaw);

        foreach (var folder in ChangeListItems.OfType<WorkspaceChangeListItem.FolderGroup>())
        {
            folder.IsAllChecked = ComputeFolderCheckState(folder.Children);
        }
    }

    private void RecomputeUntrackedAggregates() =>
        CheckedUntrackedCount = _untrackedSource.Items.Count(x => x.IsChecked);

    private static bool? ComputeFolderCheckState(IReadOnlyList<WorkspaceChangeModel> children)
    {
        if (children.Count == 0)
        {
            return false;
        }

        var checkedCount = children.Count(x => x.IsChecked);
        return checkedCount == 0 ? false : checkedCount == children.Count ? true : null;
    }

    #endregion

    #region Commands — Global & Navigation

    [RelayCommand]
    private async Task RefreshAllAsync()
    {
        _stateService.Invalidate(Basic.Key);
        await Task.WhenAll(LoadGitStatusAsync(), LoadChangeListAsync(_initToken ?? CancellationToken.None));
        if (_untrackedLoaded || ActiveViewMode == WorkspaceViewMode.Untracked)
        {
            await LoadUntrackedListAsync(_initToken ?? CancellationToken.None);
        }

        await LoadLayerBrowserAsync();
    }

    [RelayCommand]
    private void SelectViewMode(WorkspaceViewMode mode) => ActiveViewMode = mode;

    [RelayCommand]
    private void SelectChangeFilter(WorkspaceChangeFilter filter) => ActiveChangeFilter = filter;

    [RelayCommand]
    private void ToggleGroupedView() => IsGroupedView = !IsGroupedView;

    [RelayCommand]
    private void ToggleIgnoredExpanded() => IsIgnoredExpanded = !IsIgnoredExpanded;

    [RelayCommand]
    private void ToggleFolderExpand(WorkspaceChangeListItem.FolderGroup? folder)
    {
        if (folder is null)
        {
            return;
        }

        if (!_collapsedFolders.Add(folder.DirectoryPath))
        {
            _collapsedFolders.Remove(folder.DirectoryPath);
        }

        RebuildChangeListItems();
    }

    [RelayCommand]
    private void ToggleFolderCheck(WorkspaceChangeListItem.FolderGroup? folder)
    {
        if (folder is null)
        {
            return;
        }

        var target = !folder.Children.All(x => x.IsChecked);
        foreach (var child in folder.Children)
        {
            child.IsChecked = target;
        }

        folder.IsAllChecked = ComputeFolderCheckState(folder.Children);
    }

    [RelayCommand]
    private void SelectAllVisibleChanges()
    {
        foreach (var item in ChangesView)
        {
            item.IsChecked = true;
        }
    }

    [RelayCommand]
    private void ClearCheckedChanges()
    {
        foreach (var item in _changesSource.Items)
        {
            item.IsChecked = false;
        }
    }

    [RelayCommand]
    private Task ForceLoadChangePreviewAsync() => LoadSelectedChangePreviewAsync(SelectedChange, true);

    [RelayCommand]
    private Task ForceLoadUntrackedPreviewAsync() => LoadSelectedUntrackedPreviewAsync(SelectedUntracked, true);

    [RelayCommand]
    private Task ForceLoadLayerPreviewAsync() => LoadSelectedLayerPreviewAsync(SelectedLayerEntry, true);

    private bool CanOpenDiffer(WorkspaceChangeModel? model) => (model ?? SelectedChange) is not null;

    [RelayCommand(CanExecute = nameof(CanOpenDiffer))]
    private void OpenDiffer(WorkspaceChangeModel? model)
    {
        var target = model ?? SelectedChange;
        if (target is not null)
        {
            _overlayService.PopModal<WorkspaceDiffModal>(target);
        }
    }

    #endregion

    #region Commands — Change Synchronization & Ignore

    [RelayCommand]
    private async Task StageSingleAsync(WorkspaceChangeModel? model)
    {
        model ??= SelectedChange;
        if (model is null || IsLocked || model.Kind == WorkspaceChangeKind.Deleted)
        {
            return;
        }

        if (model.Kind == WorkspaceChangeKind.Outdated)
        {
            var confirmed = await _overlayService.RequestConfirmationAsync(
                LanguageManager.Instance.InstanceWorkspacePage_OverwriteOutdatedConfirmationMessage.Current()
                               .Replace("{0}", model.FileName));
            if (!confirmed)
            {
                return;
            }
        }

        await ExecuteStageBatchAsync([model]);
    }

    [RelayCommand]
    private async Task RestoreSingleAsync(WorkspaceChangeModel? model)
    {
        model ??= SelectedChange;
        if (model is null)
        {
            return;
        }

        await ExecuteRestoreBatchAsync([model]);
    }

    [RelayCommand]
    private async Task PromoteChangeToPersistAsync(WorkspaceChangeModel? model)
    {
        model ??= SelectedChange;
        if (model is null)
        {
            return;
        }

        await ExecutePromoteToPersistBatchAsync([model.RelativePath]);
    }

    [RelayCommand]
    private async Task IgnoreChangeAsync(WorkspaceChangeModel? model)
    {
        model ??= SelectedChange;
        if (model is null)
        {
            return;
        }

        var stored = model.RelativePath.Replace(Path.DirectorySeparatorChar, '/');
        await Task.Run(() => _workspaceService.AddIgnorePattern(Basic.Key, stored));
        _stateService.Invalidate(Basic.Key);
        await LoadChangeListAsync(_initToken ?? CancellationToken.None);
    }

    [RelayCommand]
    private async Task IgnoreFolderAsync(string? directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return;
        }

        var pattern = directoryPath.Replace('\\', '/').TrimEnd('/') + "/";
        await Task.Run(() => _workspaceService.AddIgnorePattern(Basic.Key, pattern));
        _stateService.Invalidate(Basic.Key);
        await LoadChangeListAsync(_initToken ?? CancellationToken.None);
    }

    [RelayCommand]
    private async Task UnignoreChangeAsync(WorkspaceChangeModel? model)
    {
        if (model is null)
        {
            return;
        }

        var pattern = model.MatchedIgnorePattern ?? model.RelativePath.Replace(Path.DirectorySeparatorChar, '/');
        await Task.Run(() => _workspaceService.RemoveIgnorePattern(Basic.Key, pattern));
        _stateService.Invalidate(Basic.Key);
        await LoadChangeListAsync(_initToken ?? CancellationToken.None);
    }

    private bool CanStageChecked() =>
        !IsLocked && _changesSource.Items.Any(x => x.IsChecked && x.Kind != WorkspaceChangeKind.Deleted);

    [RelayCommand(CanExecute = nameof(CanStageChecked))]
    private async Task StageCheckedAsync()
    {
        var items = _changesSource.Items.Where(x => x.IsChecked && x.Kind != WorkspaceChangeKind.Deleted).ToList();
        if (items.Count == 0)
        {
            return;
        }

        if (items.Count > 1)
        {
            var confirmed = await _overlayService.RequestConfirmationAsync(
                LanguageManager.Instance.InstanceWorkspacePage_BatchStageConfirmationMessage.Current()
                               .Replace("{0}", items.Count.ToString()),
                LanguageManager.Instance.InstanceWorkspacePage_BatchStageConfirmationTitle.Current());
            if (!confirmed)
            {
                return;
            }
        }

        await ExecuteStageBatchAsync(items);
    }

    private bool CanRestoreChecked() => CheckedChangeCount > 0;

    [RelayCommand(CanExecute = nameof(CanRestoreChecked))]
    private async Task RestoreCheckedAsync()
    {
        var items = _changesSource.Items.Where(x => x.IsChecked).ToList();
        if (items.Count == 0)
        {
            return;
        }

        var confirmed = await _overlayService.RequestConfirmationAsync(
            LanguageManager.Instance.InstanceWorkspacePage_BatchRestoreConfirmationMessage.Current()
                           .Replace("{0}", items.Count.ToString()),
            LanguageManager.Instance.InstanceWorkspacePage_BatchRestoreConfirmationTitle.Current());
        if (!confirmed)
        {
            return;
        }

        await ExecuteRestoreBatchAsync(items);
    }

    private bool CanIgnoreChecked() => CheckedChangeCount > 0;

    [RelayCommand(CanExecute = nameof(CanIgnoreChecked))]
    private async Task IgnoreCheckedAsync()
    {
        var items = _changesSource.Items.Where(x => x.IsChecked).ToList();
        if (items.Count == 0)
        {
            return;
        }

        await Task.Run(() =>
        {
            foreach (var item in items)
            {
                _workspaceService.AddIgnorePattern(Basic.Key, item.RelativePath.Replace(Path.DirectorySeparatorChar, '/'));
            }
        });

        _stateService.Invalidate(Basic.Key);
        await LoadChangeListAsync(_initToken ?? CancellationToken.None);
    }

    private bool CanPromoteCheckedToPersist() => CheckedChangeCount > 0;

    [RelayCommand(CanExecute = nameof(CanPromoteCheckedToPersist))]
    private async Task PromoteCheckedToPersistAsync()
    {
        var paths = _changesSource.Items.Where(x => x.IsChecked).Select(x => x.RelativePath).ToList();
        if (paths.Count == 0)
        {
            return;
        }

        var confirmed = await _overlayService.RequestConfirmationAsync(
            LanguageManager.Instance.InstanceWorkspacePage_BatchPromotePersistConfirmationMessage.Current()
                           .Replace("{0}", paths.Count.ToString()),
            LanguageManager.Instance.InstanceWorkspacePage_BatchPromotePersistConfirmationTitle.Current());
        if (!confirmed)
        {
            return;
        }

        await ExecutePromoteToPersistBatchAsync(paths);
    }

    private async Task ExecuteStageBatchAsync(IReadOnlyList<WorkspaceChangeModel> items)
    {
        var succeeded = 0;
        Exception? lastError = null;
        await Task.Run(() =>
        {
            foreach (var item in items)
            {
                try
                {
                    _workspaceService.SyncToImport(Basic.Key, item.RelativePath);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }
        });

        if (lastError is not null)
        {
            _notificationService.PopMessage(lastError,
                                            LanguageManager.Instance.InstanceWorkspacePage_FileStagingDangerNotificationTitle.Current());
        }
        else if (succeeded > 0)
        {
            _notificationService.PopMessage(
                LanguageManager.Instance.InstanceWorkspacePage_BatchStageSuccessMessage.Current()
                               .Replace("{0}", succeeded.ToString()),
                LanguageManager.Instance.InstanceWorkspacePage_BatchStageSuccessTitle.Current(),
                GrowlLevel.Success);
        }

        _stateService.Invalidate(Basic.Key);
        await Task.WhenAll(LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadGitStatusAsync());
        if (ActiveViewMode is WorkspaceViewMode.Import or WorkspaceViewMode.Persist)
        {
            await LoadLayerBrowserAsync();
        }
    }

    private async Task ExecuteRestoreBatchAsync(IReadOnlyList<WorkspaceChangeModel> items)
    {
        var succeeded = 0;
        Exception? lastError = null;
        await Task.Run(() =>
        {
            foreach (var item in items)
            {
                try
                {
                    _workspaceService.RestoreWorkingCopy(Basic.Key, item.RelativePath);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }
        });

        if (lastError is not null)
        {
            _notificationService.PopMessage(lastError,
                                            LanguageManager.Instance.InstanceWorkspacePage_FileStagingDangerNotificationTitle.Current());
        }
        else if (succeeded > 0)
        {
            _notificationService.PopMessage(
                LanguageManager.Instance.InstanceWorkspacePage_BatchRestoreSuccessMessage.Current()
                               .Replace("{0}", succeeded.ToString()),
                LanguageManager.Instance.InstanceWorkspacePage_BatchRestoreSuccessTitle.Current(),
                GrowlLevel.Success);
        }

        _stateService.Invalidate(Basic.Key);
        await Task.WhenAll(LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadGitStatusAsync());
    }

    private async Task ExecutePromoteToPersistBatchAsync(IReadOnlyList<string> relativePaths)
    {
        var succeeded = 0;
        Exception? lastError = null;
        await Task.Run(() =>
        {
            foreach (var rel in relativePaths)
            {
                try
                {
                    _workspaceService.PromoteToPersist(Basic.Key, rel, overwrite: true);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }
        });

        if (lastError is not null)
        {
            _notificationService.PopMessage(lastError,
                                            LanguageManager.Instance.InstanceWorkspacePage_PromotePersistDangerTitle.Current());
        }
        else if (succeeded > 0)
        {
            _notificationService.PopMessage(
                LanguageManager.Instance.InstanceWorkspacePage_PromotePersistSuccessMessage.Current()
                               .Replace("{0}", succeeded.ToString()),
                LanguageManager.Instance.InstanceWorkspacePage_PromotePersistSuccessTitle.Current(),
                GrowlLevel.Success);
        }

        _stateService.Invalidate(Basic.Key);
        await Task.WhenAll(LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadGitStatusAsync());
        if (_untrackedLoaded)
        {
            await LoadUntrackedListAsync(_initToken ?? CancellationToken.None);
        }

        await LoadLayerBrowserAsync();
    }

    #endregion

    #region Commands — Untracked Promotion

    [RelayCommand]
    private void SelectUntrackedTopDirectoryFilter(string? topDirectory) =>
        SelectedUntrackedTopDirectory = topDirectory ?? string.Empty;

    [RelayCommand]
    private void SelectAllVisibleUntracked()
    {
        foreach (var item in UntrackedView)
        {
            item.IsChecked = true;
        }
    }

    [RelayCommand]
    private void ClearCheckedUntracked()
    {
        foreach (var item in _untrackedSource.Items)
        {
            item.IsChecked = false;
        }
    }

    [RelayCommand]
    private async Task PromoteUntrackedToImportAsync(WorkspaceUntrackedModel? model)
    {
        model ??= SelectedUntracked;
        if (model is null || IsLocked)
        {
            return;
        }

        await ExecutePromoteToImportBatchAsync([model.RelativePath]);
    }

    [RelayCommand]
    private async Task PromoteUntrackedToPersistAsync(WorkspaceUntrackedModel? model)
    {
        model ??= SelectedUntracked;
        if (model is null)
        {
            return;
        }

        await ExecutePromoteToPersistBatchAsync([model.RelativePath]);
    }

    private bool CanPromoteCheckedUntrackedToImport() => !IsLocked && CheckedUntrackedCount > 0;

    [RelayCommand(CanExecute = nameof(CanPromoteCheckedUntrackedToImport))]
    private async Task PromoteCheckedUntrackedToImportAsync()
    {
        var paths = _untrackedSource.Items.Where(x => x.IsChecked).Select(x => x.RelativePath).ToList();
        if (paths.Count == 0)
        {
            return;
        }

        await ExecutePromoteToImportBatchAsync(paths);
    }

    private bool CanPromoteCheckedUntrackedToPersist() => CheckedUntrackedCount > 0;

    [RelayCommand(CanExecute = nameof(CanPromoteCheckedUntrackedToPersist))]
    private async Task PromoteCheckedUntrackedToPersistAsync()
    {
        var paths = _untrackedSource.Items.Where(x => x.IsChecked).Select(x => x.RelativePath).ToList();
        if (paths.Count == 0)
        {
            return;
        }

        await ExecutePromoteToPersistBatchAsync(paths);
    }

    private async Task ExecutePromoteToImportBatchAsync(IReadOnlyList<string> relativePaths)
    {
        var succeeded = 0;
        Exception? lastError = null;
        await Task.Run(() =>
        {
            foreach (var rel in relativePaths)
            {
                try
                {
                    _workspaceService.PromoteToImport(Basic.Key, rel, overwrite: true);
                    succeeded++;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }
        });

        if (lastError is not null)
        {
            _notificationService.PopMessage(lastError,
                                            LanguageManager.Instance.InstanceWorkspacePage_PromoteImportDangerTitle.Current());
        }
        else if (succeeded > 0)
        {
            _notificationService.PopMessage(
                LanguageManager.Instance.InstanceWorkspacePage_PromoteImportSuccessMessage.Current()
                               .Replace("{0}", succeeded.ToString()),
                LanguageManager.Instance.InstanceWorkspacePage_PromoteImportSuccessTitle.Current(),
                GrowlLevel.Success);
        }

        _stateService.Invalidate(Basic.Key);
        await Task.WhenAll(LoadChangeListAsync(_initToken ?? CancellationToken.None),
                           LoadUntrackedListAsync(_initToken ?? CancellationToken.None),
                           LoadGitStatusAsync());
        await LoadLayerBrowserAsync();
    }

    #endregion

    #region Commands — Layer Explorer (Import / Persist)

    private bool CanGoLayerHome() => !string.IsNullOrWhiteSpace(CurrentLayerRelativePath);

    [RelayCommand(CanExecute = nameof(CanGoLayerHome))]
    private async Task HomeLayerAsync()
    {
        CurrentLayerRelativePath = string.Empty;
        await LoadLayerBrowserAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoLayerHome))]
    private async Task UpLayerAsync()
    {
        var parent = Path.GetDirectoryName(NormalizeRelativePath(CurrentLayerRelativePath)) ?? string.Empty;
        CurrentLayerRelativePath = parent;
        await LoadLayerBrowserAsync();
    }

    [RelayCommand]
    private async Task OpenLayerBreadcrumbAsync(ImportPathSegmentModel? model)
    {
        if (model is null || model.IsCurrent)
        {
            return;
        }

        CurrentLayerRelativePath = model.RelativePath;
        await LoadLayerBrowserAsync();
    }

    private bool CanEnterLayerDirectory(ImportBrowserEntryModel? model) =>
        (model ?? SelectedLayerEntry) is { IsDirectory: true };

    [RelayCommand(CanExecute = nameof(CanEnterLayerDirectory))]
    private async Task EnterLayerDirectoryAsync(ImportBrowserEntryModel? model)
    {
        model ??= SelectedLayerEntry;
        if (model is not { IsDirectory: true })
        {
            return;
        }

        CurrentLayerRelativePath = model.RelativePath;
        await LoadLayerBrowserAsync();
    }

    [RelayCommand]
    private async Task AddLayerFileAsync()
    {
        if (!CanModifyCurrentLayer)
        {
            return;
        }

        var filePath = await _overlayService.RequestFileAsync(
            LanguageManager.Instance.InstanceWorkspacePage_AddImportFilePrompt.Current(),
            LanguageManager.Instance.InstanceWorkspacePage_AddImportFileTitle.Current(),
            GetPreferredPickerDirectoryPath());

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return;
        }

        await ImportExternalPathsAsync([filePath]);
    }

    [RelayCommand]
    private async Task CreateLayerFolderAsync()
    {
        if (!CanModifyCurrentLayer)
        {
            return;
        }

        var name = await _overlayService.RequestInputAsync(
            LanguageManager.Instance.InstanceWorkspacePage_CreateFolderPrompt.Current(),
            LanguageManager.Instance.InstanceWorkspacePage_CreateFolderTitle.Current());

        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try
        {
            _workspaceService.CreateLayerFolder(Basic.Key, CurrentLayerKind, CurrentLayerRelativePath, name);
            await LoadLayerBrowserAsync();
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, LanguageManager.Instance.InstanceWorkspacePage_CreateFolderTitle.Current());
        }
    }

    private bool CanRemoveLayerEntry(ImportBrowserEntryModel? model) =>
        CanModifyCurrentLayer && (model ?? SelectedLayerEntry) is not null;

    [RelayCommand(CanExecute = nameof(CanRemoveLayerEntry))]
    private async Task RemoveLayerEntryAsync(ImportBrowserEntryModel? model)
    {
        model ??= SelectedLayerEntry;
        if (model is null || !CanModifyCurrentLayer)
        {
            return;
        }

        var confirmed = await _overlayService.RequestConfirmationAsync(
            LanguageManager.Instance.InstanceWorkspacePage_RemoveImportEntryConfirmationMessage.Current()
                           .Replace("{0}", model.Name),
            model.IsDirectory
                ? LanguageManager.Instance.InstanceWorkspacePage_RemoveImportDirectoryConfirmationTitle.Current()
                : LanguageManager.Instance.InstanceWorkspacePage_RemoveImportFileConfirmationTitle.Current());
        if (!confirmed)
        {
            return;
        }

        try
        {
            await Task.Run(() => _workspaceService.DeleteLayerEntry(Basic.Key, model.Layer, model.RelativePath));
            SelectedLayerEntry = null;
            _stateService.Invalidate(Basic.Key);
            await Task.WhenAll(LoadLayerBrowserAsync(), LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadGitStatusAsync());
            _notificationService.PopMessage(
                LanguageManager.Instance.InstanceWorkspacePage_RemoveImportEntrySuccessNotificationMessage.Current()
                               .Replace("{0}", model.Name),
                LanguageManager.Instance.InstanceWorkspacePage_RemoveImportEntrySuccessNotificationTitle.Current(),
                GrowlLevel.Success);
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, LanguageManager.Instance.InstanceWorkspacePage_RemoveImportFileConfirmationTitle.Current());
        }
    }

    [RelayCommand]
    private async Task TogglePersistKeepAsync(ImportBrowserEntryModel? model)
    {
        model ??= SelectedLayerEntry;
        if (model is not { IsDirectory: true, Layer: WorkspaceService.LayerKind.Persist })
        {
            return;
        }

        try
        {
            var enabled = await Task.Run(() => _workspaceService.TogglePersistKeepMarker(Basic.Key, model.RelativePath));
            await LoadLayerBrowserAsync();
            _notificationService.PopMessage(
                (enabled
                     ? LanguageManager.Instance.InstanceWorkspacePage_KeepEnabledMessage.Current()
                     : LanguageManager.Instance.InstanceWorkspacePage_KeepDisabledMessage.Current())
                .Replace("{0}", model.Name),
                LanguageManager.Instance.InstanceWorkspacePage_KeepToggleTitle.Current(),
                GrowlLevel.Success);
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, LanguageManager.Instance.InstanceWorkspacePage_KeepToggleTitle.Current());
        }
    }

    [RelayCommand]
    private async Task TransferLayerEntryAsync(ImportBrowserEntryModel? model)
    {
        model ??= SelectedLayerEntry;
        if (model is null)
        {
            return;
        }

        var targetLayer = model.Layer == WorkspaceService.LayerKind.Import
                              ? WorkspaceService.LayerKind.Persist
                              : WorkspaceService.LayerKind.Import;
        if (targetLayer == WorkspaceService.LayerKind.Import && IsLocked)
        {
            return;
        }

        try
        {
            await Task.Run(() => _workspaceService.TransferBetweenLayers(Basic.Key,
                                                                         model.Layer,
                                                                         targetLayer,
                                                                         model.RelativePath,
                                                                         move: false,
                                                                         overwrite: true));
            _stateService.Invalidate(Basic.Key);
            await Task.WhenAll(LoadLayerBrowserAsync(), LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadGitStatusAsync());
            _notificationService.PopMessage(
                LanguageManager.Instance.InstanceWorkspacePage_TransferLayerSuccessMessage.Current()
                               .Replace("{0}", model.Name),
                LanguageManager.Instance.InstanceWorkspacePage_TransferLayerSuccessTitle.Current(),
                GrowlLevel.Success);
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, LanguageManager.Instance.InstanceWorkspacePage_TransferLayerSuccessTitle.Current());
        }
    }

    public async Task ImportExternalPathsAsync(IReadOnlyList<string> paths)
    {
        if (!CanModifyCurrentLayer || paths.Count == 0)
        {
            return;
        }

        try
        {
            var layer = CurrentLayerKind;
            var dir = CurrentLayerRelativePath;
            var count = await Task.Run(() => _workspaceService.AddExternalEntries(Basic.Key, layer, dir, paths, overwrite: true));
            if (count > 0)
            {
                _stateService.Invalidate(Basic.Key);
                await Task.WhenAll(LoadLayerBrowserAsync(), LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadGitStatusAsync());
                _notificationService.PopMessage(
                    LanguageManager.Instance.InstanceWorkspacePage_ExternalImportSuccessMessage.Current()
                                   .Replace("{0}", count.ToString()),
                    LanguageManager.Instance.InstanceWorkspacePage_AddImportFileSuccessNotificationTitle.Current(),
                    GrowlLevel.Success);
            }
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, LanguageManager.Instance.InstanceWorkspacePage_AddImportFileTitle.Current());
        }
    }

    #endregion

    #region Commands — Drag Surface Dispatcher

    [RelayCommand]
    private async Task HandleDropActionAsync(WorkspaceDragSurface.DropRequest? request)
    {
        if (request is null)
        {
            return;
        }

        switch (request.Payload)
        {
            case WorkspaceChangeModel change:
                var changeBatch = change.IsChecked && CheckedChangeCount > 1
                                      ? _changesSource.Items.Where(x => x.IsChecked).ToList()
                                      : [change];
                switch (request.Action)
                {
                    case WorkspaceDragSurface.DropActionKind.SyncToImport:
                        var syncable = changeBatch.Where(x => x.Kind != WorkspaceChangeKind.Deleted).ToList();
                        if (syncable.Count > 0 && !IsLocked)
                        {
                            await ExecuteStageBatchAsync(syncable);
                        }

                        break;
                    case WorkspaceDragSurface.DropActionKind.RestoreWorkingCopy:
                        await ExecuteRestoreBatchAsync(changeBatch);
                        break;
                    case WorkspaceDragSurface.DropActionKind.PromoteToPersist:
                        await ExecutePromoteToPersistBatchAsync([.. changeBatch.Select(x => x.RelativePath)]);
                        break;
                    case WorkspaceDragSurface.DropActionKind.IgnoreInWorkspace:
                        await Task.Run(() =>
                        {
                            foreach (var item in changeBatch)
                            {
                                _workspaceService.AddIgnorePattern(Basic.Key,
                                                                   item.RelativePath.Replace(Path.DirectorySeparatorChar, '/'));
                            }
                        });
                        _stateService.Invalidate(Basic.Key);
                        await LoadChangeListAsync(_initToken ?? CancellationToken.None);
                        break;
                }

                break;

            case WorkspaceUntrackedModel untracked:
                var untrackedPaths = untracked.IsChecked && CheckedUntrackedCount > 1
                                         ? _untrackedSource.Items.Where(x => x.IsChecked).Select(x => x.RelativePath).ToList()
                                         : [untracked.RelativePath];
                switch (request.Action)
                {
                    case WorkspaceDragSurface.DropActionKind.PromoteToImport when !IsLocked:
                        await ExecutePromoteToImportBatchAsync(untrackedPaths);
                        break;
                    case WorkspaceDragSurface.DropActionKind.PromoteToPersist:
                        await ExecutePromoteToPersistBatchAsync(untrackedPaths);
                        break;
                }

                break;

            case ImportBrowserEntryModel entry:
                switch (request.Action)
                {
                    case WorkspaceDragSurface.DropActionKind.MoveToParentFolder:
                    {
                        var parent = Path.GetDirectoryName(NormalizeRelativePath(CurrentLayerRelativePath)) ?? string.Empty;
                        await MoveLayerEntrySafeAsync(entry, parent);
                        break;
                    }
                    case WorkspaceDragSurface.DropActionKind.MoveToFolder when request.TargetRelativePath is not null:
                        await MoveLayerEntrySafeAsync(entry, request.TargetRelativePath);
                        break;
                    case WorkspaceDragSurface.DropActionKind.TransferToImport when !IsLocked:
                    case WorkspaceDragSurface.DropActionKind.TransferToPersist:
                        await TransferLayerEntryAsync(entry);
                        break;
                }

                break;
        }
    }

    private async Task MoveLayerEntrySafeAsync(ImportBrowserEntryModel entry, string targetRelativeDir)
    {
        try
        {
            await Task.Run(() => _workspaceService.MoveLayerEntry(Basic.Key,
                                                                  entry.Layer,
                                                                  entry.RelativePath,
                                                                  targetRelativeDir,
                                                                  overwrite: false));
            _stateService.Invalidate(Basic.Key);
            await Task.WhenAll(LoadLayerBrowserAsync(), LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadGitStatusAsync());
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, LanguageManager.Instance.InstanceWorkspacePage_MoveEntryDangerTitle.Current());
        }
    }

    #endregion

    #region Commands — Git

    private bool CanCommitGit() => IsGitRepository && !GitIsBusy && !GitIsDetachedHead && GitChangedCount > 0;

    [RelayCommand(CanExecute = nameof(CanCommitGit))]
    private async Task CommitGitAsync() =>
        await RunGitOperationAsync(LanguageManager.Instance.InstanceWorkspacePage_GitCommitDangerNotificationTitle.Current(),
                                   async repository =>
                                   {
                                       var signature = repository.Config.BuildSignature(DateTimeOffset.Now);
                                       if (signature is null)
                                       {
                                           _notificationService.PopMessage(
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitNoIdentityWarningNotificationMessage.Current(),
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitDangerNotificationTitle.Current(),
                                               GrowlLevel.Warning);
                                           return;
                                       }

                                       var message = await Dispatcher.UIThread.InvokeAsync(async () =>
                                           await _overlayService.RequestInputAsync(
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitPrompt.Current(),
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitPromptTitle.Current(),
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitDefaultMessage.Current()
                                                              .Replace("{0}", Basic.Name),
                                               true));
                                       if (message is null)
                                       {
                                           return;
                                       }

                                       var trimmedMessage = message.Trim();
                                       if (string.IsNullOrEmpty(trimmedMessage))
                                       {
                                           _notificationService.PopMessage(
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitEmptyWarningNotificationMessage.Current(),
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitDangerNotificationTitle.Current(),
                                               GrowlLevel.Warning);
                                           return;
                                       }

                                       var paths = repository
                                                  .RetrieveStatus(new StatusOptions
                                                  {
                                                      IncludeIgnored = false,
                                                      RecurseUntrackedDirs = true
                                                  })
                                                  .Select(entry => entry.FilePath)
                                                  .Distinct(StringComparer.OrdinalIgnoreCase)
                                                  .ToArray();
                                       if (paths.Length == 0)
                                       {
                                           _notificationService.PopMessage(
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitNoChangesInformationNotificationMessage.Current(),
                                               LanguageManager.Instance.InstanceWorkspacePage_GitCommitPromptTitle.Current());
                                           return;
                                       }

                                       Commands.Stage(repository, paths);
                                       var commit = repository.Commit(trimmedMessage, signature, signature);
                                       _notificationService.PopMessage(
                                           LanguageManager.Instance.InstanceWorkspacePage_GitCommitSuccessNotificationMessage.Current()
                                                          .Replace("{0}", commit.Sha[..7]),
                                           LanguageManager.Instance.InstanceWorkspacePage_GitCommitSuccessNotificationTitle.Current(),
                                           GrowlLevel.Success);
                                   });

    private bool CanRestoreGitChanges() => IsGitRepository && !GitIsBusy && GitUnstagedCount > 0;

    [RelayCommand(CanExecute = nameof(CanRestoreGitChanges))]
    private async Task RestoreGitChangesAsync()
    {
        var confirmed = await _overlayService.RequestConfirmationAsync(
            LanguageManager.Instance.InstanceWorkspacePage_GitRestoreConfirmationMessage.Current()
                           .Replace("{0}", GitUnstagedCount.ToString()),
            LanguageManager.Instance.InstanceWorkspacePage_GitRestoreConfirmationTitle.Current());
        if (!confirmed)
        {
            return;
        }

        await RunGitOperationAsync(
            LanguageManager.Instance.InstanceWorkspacePage_GitRestoreDangerNotificationTitle.Current(),
            repository =>
            {
                var status = repository.RetrieveStatus(new StatusOptions
                {
                    IncludeIgnored = false,
                    RecurseUntrackedDirs = true
                });

                var untrackedPaths = status
                                    .Where(entry => entry.State.HasFlag(FileStatus.NewInWorkdir))
                                    .Select(entry => entry.FilePath)
                                    .Distinct(StringComparer.OrdinalIgnoreCase)
                                    .ToArray();

                var trackedPaths = status
                                  .Where(entry => GitStatusHelper.IsUnstaged(entry.State)
                                               && !entry.State.HasFlag(FileStatus.NewInWorkdir))
                                  .Select(entry => entry.FilePath)
                                  .Distinct(StringComparer.OrdinalIgnoreCase)
                                  .ToArray();

                foreach (var path in untrackedPaths)
                {
                    DeleteWorkingTreeEntry(repository.Info.WorkingDirectory, path);
                }

                if (trackedPaths.Length > 0)
                {
                    repository.CheckoutPaths(repository.Head.Tip?.Sha ?? "HEAD",
                                             trackedPaths,
                                             new CheckoutOptions { CheckoutModifiers = CheckoutModifiers.Force });
                }

                _notificationService.PopMessage(
                    LanguageManager.Instance.InstanceWorkspacePage_GitRestoreSuccessNotificationMessage.Current(),
                    LanguageManager.Instance.InstanceWorkspacePage_GitRestoreSuccessNotificationTitle.Current(),
                    GrowlLevel.Success);

                return Task.CompletedTask;
            });

        _stateService.Invalidate(Basic.Key);
        await Task.WhenAll(LoadChangeListAsync(_initToken ?? CancellationToken.None), LoadLayerBrowserAsync());
    }

    private async Task RunGitOperationAsync(string errorTitle, Func<Repository, Task> operation)
    {
        if (!TryOpenGitRepository(out var repository))
        {
            await LoadGitStatusAsync();
            _notificationService.PopMessage(
                LanguageManager.Instance.InstanceWorkspacePage_GitNotRepositoryWarningNotificationMessage.Current(),
                LanguageManager.Instance.InstanceWorkspacePage_GitErrorWarningNotificationTitle.Current(),
                GrowlLevel.Warning);
            return;
        }

        GitIsBusy = true;
        try
        {
            using var opened = repository ?? throw new InvalidOperationException("Git repository was not opened.");
            await Task.Run(async () => await operation(opened));
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, errorTitle);
        }
        finally
        {
            GitIsBusy = false;
            await LoadGitStatusAsync();
        }
    }

    private bool TryOpenGitRepository(out Repository? repository)
    {
        repository = null;
        var dir = PathDef.Default.DirectoryOfHome(Basic.Key);
        var discovered = Repository.Discover(dir);
        if (string.IsNullOrEmpty(discovered))
        {
            return false;
        }

        var candidate = new Repository(discovered);
        if (!FileHelper.IsPathEquivalent(candidate.Info.WorkingDirectory, dir))
        {
            candidate.Dispose();
            return false;
        }

        repository = candidate;
        return true;
    }

    #endregion

    #region Helpers

    private static WorkspaceChangeModel ToChangeModel(InstanceStateService.ChangeState.Change entry, bool isChecked) =>
        new()
        {
            RelativePath = entry.RelativePath,
            DirectoryPath = ExtractDirectoryPath(entry.RelativePath),
            FileName = entry.FileName,
            Kind = entry.Kind,
            IsChecked = isChecked,
            IsIgnored = entry.IsIgnored,
            MatchedIgnorePattern = entry.MatchedIgnorePattern,
            LivePath = entry.LivePath,
            ImportPath = entry.ImportPath,
            FileType = entry.FileType,
            FileSizeRaw = entry.FileSize,
            ImportFileSizeRaw = entry.ImportFileSize,
            FileLastModifiedRaw = entry.FileLastModified,
            ImportLastModifiedRaw = entry.ImportLastModified
        };

    private static Func<WorkspaceChangeModel, bool> BuildChangeFilter(string? text, WorkspaceChangeFilter filter) =>
        x => (filter == WorkspaceChangeFilter.All
           || (filter == WorkspaceChangeFilter.Updated && x.Kind == WorkspaceChangeKind.Updated)
           || (filter == WorkspaceChangeFilter.Outdated && x.Kind == WorkspaceChangeKind.Outdated)
           || (filter == WorkspaceChangeFilter.Deleted && x.Kind == WorkspaceChangeKind.Deleted))
          && (string.IsNullOrWhiteSpace(text)
           || x.RelativePath.Contains(text, StringComparison.CurrentCultureIgnoreCase));

    private static Func<WorkspaceUntrackedModel, bool> BuildUntrackedFilter(string? text, string? topDirectory) =>
        x => (string.IsNullOrEmpty(topDirectory)
           || string.Equals(x.TopDirectory, topDirectory, StringComparison.OrdinalIgnoreCase))
          && (string.IsNullOrWhiteSpace(text)
           || x.RelativePath.Contains(text, StringComparison.CurrentCultureIgnoreCase));

    private static string ExtractDirectoryPath(string relativePath)
    {
        var dir = Path.GetDirectoryName(relativePath);
        return string.IsNullOrEmpty(dir) ? string.Empty : dir.Replace('\\', '/');
    }

    private static string NormalizeRelativePath(string? relativePath) =>
        string.IsNullOrWhiteSpace(relativePath)
            ? string.Empty
            : relativePath.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar).Trim();

    private string GetCurrentLayerDirectoryPath()
    {
        var root = CurrentLayerKind == WorkspaceService.LayerKind.Import
                       ? PathDef.Default.DirectoryOfImport(Basic.Key)
                       : PathDef.Default.DirectoryOfPersist(Basic.Key);
        Directory.CreateDirectory(root);
        return Path.Combine(root, NormalizeRelativePath(CurrentLayerRelativePath));
    }

    private string? GetPreferredPickerDirectoryPath()
    {
        var buildRoot = PathDef.Default.DirectoryOfBuild(Basic.Key);
        var currentRelative = NormalizeRelativePath(CurrentLayerRelativePath);
        var preferredBuildPath = Path.Combine(buildRoot, currentRelative);
        if (Directory.Exists(preferredBuildPath))
        {
            return preferredBuildPath;
        }

        if (Directory.Exists(buildRoot))
        {
            return buildRoot;
        }

        var current = GetCurrentLayerDirectoryPath();
        return Directory.Exists(current) ? current : null;
    }

    private static IReadOnlyList<ImportPathSegmentModel> BuildLayerBreadcrumbs(string relativePath)
    {
        var segments = relativePath.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                                          StringSplitOptions.RemoveEmptyEntries);
        var result = new List<ImportPathSegmentModel>(segments.Length);
        var current = string.Empty;
        for (var i = 0; i < segments.Length; i++)
        {
            current = string.IsNullOrEmpty(current) ? segments[i] : Path.Combine(current, segments[i]);
            result.Add(new() { Label = segments[i], RelativePath = current, IsCurrent = i == segments.Length - 1 });
        }

        return result;
    }

    private static void DeleteWorkingTreeEntry(string repositoryRoot, string relativePath)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(repositoryRoot));
        var fullPath = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Refused to delete path outside repository root.");
        }

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
            DeploymentFileHelper.TrimEmptyParents(root, Path.GetDirectoryName(fullPath));
            return;
        }

        if (Directory.Exists(fullPath))
        {
            Directory.Delete(fullPath, true);
        }
    }

    #endregion
}
