using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AvaloniaEdit.Document;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Huskui.Avalonia.Mvvm.Activation;
using ObservableCollections;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Core.Engines.Launching;
using TridentCore.Core.Services;
using TridentCore.Core.Services.Instances;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.PageModels;

public partial class InstanceDashboardPageModel(
    IViewContext<InstancePageModelBase.InstanceContextParameter> context,
    InstanceStateAggregator aggregator,
    InstanceManager instanceManager,
    ProfileManager profileManager,
    ScrapService scrapService,
    NotificationService notificationService,
    PersistenceService persistenceService,
    ConfigurationService configurationService) : InstancePageModelBase(context, aggregator, instanceManager, profileManager)
{
    public sealed record LogPanelContext(InstanceContextParameter Context)
        : InstanceContextParameter(Context.Basic, Context.Widgets, Context.Session);

    public bool LogsOnly { get; } = context.Parameter is LogPanelContext;

    #region Instance State

    protected override void OnActivityStarted(InstanceActivity activity)
    {
        base.OnActivityStarted(activity);

        if (_isDisposed || activity is not InstanceActivity.Running running)
        {
            return;
        }

        StopMonitoring();
        IsOnAir = false;
        if (LogsOnly)
        {
            ClearLogView();
        }

        AttachProcess(running);
    }

    protected override void OnActivityProgressed(InstanceActivity activity)
    {
        base.OnActivityProgressed(activity);

        if (activity is InstanceActivity.Running running)
        {
            AttachProcess(running);
        }
    }

    protected override void OnActivityCompleted(InstanceActivity activity)
    {
        base.OnActivityCompleted(activity);

        if (_isDisposed || activity is not InstanceActivity.Running)
        {
            return;
        }

        IsOnAir = false;
        StopMonitoring();
        if (LogsOnly)
        {
            // Keep the last live output in the open panel and offer log files created during this run.
            AddLogFiles();
            if (SelectedSource is LiveLogSourceModel)
            {
                return;
            }
        }

        UpdateLogSource(SelectedSource);
        if (!LogsOnly)
        {
            SessionCount = persistenceService.GetSessionCount(Basic.Key);
            CrashCount = persistenceService.GetCrashCount(Basic.Key);
        }
    }

    private void AttachProcess(InstanceActivity.Running running)
    {
        if (_isDisposed || IsOnAir || running.IsCompleted || running.Outcome is not null
            || running is not { ProcessId: { } processId, RunStartedAt: { } startedAt }
            || _monitoringTokenSource is not null)
        {
            return;
        }

        IsOnAir = true;
        if (!LogsOnly)
        {
            MemoryAssigned = running.MaxMemory;
            StartMonitoring(processId, startedAt);
        }
        else if (SelectedSource is not LiveLogSourceModel)
        {
            SelectedSource = Sources[0];
            return;
        }

        UpdateLogSource(SelectedSource);
    }

    #endregion

    #region Reactive

    public ObservableCollection<LogSourceModelBase> Sources { get; } = [];

    public LogViewMode LogViewMode => configurationService.Value.ApplicationLogViewMode == LogViewMode.PlainText
        ? LogViewMode.PlainText
        : LogViewMode.Structured;

    [ObservableProperty]
    public partial TextDocument? PlainLogDocument { get; set; }

    [ObservableProperty]
    public partial LogSourceModelBase? SelectedSource { get; set; }

    partial void OnSelectedSourceChanged(LogSourceModelBase? value) => UpdateLogSource(value);

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    partial void OnFilterTextChanged(string value) => SetupView();

    [ObservableProperty]
    public partial bool IsFilterInformation { get; set; } = true;

    partial void OnIsFilterInformationChanged(bool value) => SetupView();

    [ObservableProperty]
    public partial bool IsFilterWarning { get; set; } = true;

    partial void OnIsFilterWarningChanged(bool value) => SetupView();

    [ObservableProperty]
    public partial bool IsFilterError { get; set; } = true;

    partial void OnIsFilterErrorChanged(bool value) => SetupView();

    [ObservableProperty]
    public partial IList<ScrapModel>? LogCollection { get; set; }

    [ObservableProperty]
    public partial NotifyCollectionChangedSynchronizedViewList<ScrapModel>? FilteredLogCollection { get; set; }

    [ObservableProperty]
    public partial bool IsOnAir { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SuccessRate))]
    public partial int SessionCount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SuccessRate))]
    public partial int CrashCount { get; set; }

    public double SuccessRate => SessionCount > 0 ? (double)(SessionCount - CrashCount) / SessionCount * 100 : 100.0;

    [ObservableProperty]
    public partial double CpuPercent { get; set; }

    [ObservableProperty]
    public partial uint MemoryUsage { get; set; }

    [ObservableProperty]
    public partial uint MemoryAssigned { get; set; }

    [ObservableProperty]
    public partial TimeSpan Uptime { get; set; }

    [ObservableProperty]
    public partial DateTimeOffset StartedAt { get; set; }

    #endregion

    #region Fields

    private ISynchronizedView<ScrapModel, ScrapModel>? _collectionView;
    private LiveLogDocument? _liveLogDocument;
    private bool _isDisposed;

    private CancellationTokenSource? _monitoringTokenSource;

    #endregion

    #region Overrides

    protected override Task OnInitializeAsync(CancellationToken token)
    {
        configurationService.Value.PropertyChanged += OnConfigurationChanged;
        InitializeLogSources();
        SelectedSource = Sources[0];

        if (!LogsOnly)
        {
            SessionCount = persistenceService.GetSessionCount(Basic.Key);
            CrashCount = persistenceService.GetCrashCount(Basic.Key);
        }

        return Task.CompletedTask;
    }

    protected override Task OnDeinitializeAsync()
    {
        _isDisposed = true;
        configurationService.Value.PropertyChanged -= OnConfigurationChanged;
        StopMonitoring();
        ClearLogView();
        return Task.CompletedTask;
    }

    #endregion

    #region Other: Logs

    private void OnConfigurationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Configuration.ApplicationLogViewMode))
        {
            UpdateLogSource(SelectedSource);
            OnPropertyChanged(nameof(LogViewMode));
        }
    }

    private void InitializeLogSources()
    {
        // Live 源内容不变，只需添加一次；不关心具体目录，日志最终都会落在 build/logs。
        Sources.Clear();
        Sources.Add(new LiveLogSourceModel());
        AddLogFiles();
    }

    private void AddLogFiles()
    {
        var dir = Path.Combine(PathDef.Default.DirectoryOfBuild(Basic.Key), "logs");
        if (Directory.Exists(dir))
        {
            var files = Directory.GetFiles(dir, "*.log", SearchOption.TopDirectoryOnly);

            var existing = Sources.OfType<FileLogSourceModel>().Select(x => x.Path).ToHashSet();
            foreach (var file in files.Where(path => !existing.Contains(path)))
            {
                Sources.Add(new FileLogSourceModel { Path = file });
            }
        }
    }

    private void UpdateLogSource(LogSourceModelBase? source)
    {
        if (_isDisposed)
        {
            return;
        }
        ClearLogView();

        if (LogViewMode == LogViewMode.PlainText)
        {
            OpenPlainLog(source);
            return;
        }

        switch (source)
        {
            case LiveLogSourceModel:
                if (IsOnAir)
                {
                    if (scrapService.TryGetBuffer(Basic.Key, out var buffer))
                    {
                        _collectionView = buffer.CreateView(x => x);
                        SetupView(_collectionView);
                        LogCollection = buffer;
                        FilteredLogCollection = _collectionView.ToNotifyCollectionChanged();
                    }
                }

                break;
            case FileLogSourceModel file:
                if (!IsOnAir)
                {
                    if (File.Exists(file.Path))
                    {
                        try
                        {
                            var scraps = File.ReadLines(file.Path).Select(ScrapHelper.Parse);
                            var blocks = ScrapBlockHelper.Assemble(scraps, ScrapService.CAPACITY).Select(x => x.Block);
                            var container = new ObservableList<ScrapModel>(blocks);
                            _collectionView = container.CreateView(x => x);
                            SetupView(_collectionView);
                            LogCollection = container;
                            FilteredLogCollection = _collectionView.ToNotifyCollectionChanged();
                        }
                        catch (Exception ex)
                        {
                            notificationService.PopMessage(ex,
                                                           LanguageManager.Instance.InstanceDashboardPage_ReadLogDangerNotificationTitle.Current());
                        }
                    }
                }

                break;
        }
    }

    private void OpenPlainLog(LogSourceModelBase? source)
    {
        try
        {
            if (source is LiveLogSourceModel && IsOnAir && scrapService.TryGetBuffer(Basic.Key, out var buffer))
            {
                _liveLogDocument = new LiveLogDocument(buffer);
                PlainLogDocument = _liveLogDocument.Document;
                return;
            }

            PlainLogDocument = source is FileLogSourceModel file && !IsOnAir && File.Exists(file.Path)
                ? new TextDocument(File.ReadAllText(file.Path))
                : new TextDocument();
        }
        catch (Exception ex)
        {
            PlainLogDocument = new TextDocument();
            notificationService.PopMessage(ex,
                                           LanguageManager.Instance.InstanceDashboardPage_ReadLogDangerNotificationTitle.Current());
        }
    }

    private void ClearLogView()
    {
        _liveLogDocument?.Dispose();
        _liveLogDocument = null;
        PlainLogDocument = null;
        FilteredLogCollection?.Dispose();
        FilteredLogCollection = null;
        _collectionView?.Dispose();
        _collectionView = null;
        LogCollection = null;
    }

    private void SetupView()
    {
        if (_collectionView != null)
        {
            SetupView(_collectionView);
        }
    }

    private void SetupView(ISynchronizedView<ScrapModel, ScrapModel> view)
    {
        var predicate = BuildFilter();
        if (predicate != null)
        {
            view.AttachFilter(predicate);
        }
        else
        {
            view.ResetFilter();
        }
    }

    private Func<ScrapModel, bool>? BuildFilter()
    {
        var allLevels = IsFilterError && IsFilterWarning && IsFilterInformation;
        var hasSearch = !string.IsNullOrWhiteSpace(FilterText);

        if (allLevels && !hasSearch)
        {
            return null;
        }

        return item =>
        {
            if (!IsFilterError && item.Level == ScrapLevel.Error)
            {
                return false;
            }

            if (!IsFilterWarning && item.Level == ScrapLevel.Warning)
            {
                return false;
            }

            if (!IsFilterInformation && item.Level == ScrapLevel.Information)
            {
                return false;
            }

            if (hasSearch)
            {
                var keyword = FilterText!;
                return (item.Message?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (item.Thread?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (item.Sender?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false);
            }

            return true;
        };
    }

    #endregion

    #region Other: Metrics

    private void StartMonitoring(int processId, DateTimeOffset startedAt)
    {
        StopMonitoring();
        _monitoringTokenSource = new();
        _ = MonitorAsync(processId, startedAt, _monitoringTokenSource);
    }

    private void StopMonitoring()
    {
        var source = _monitoringTokenSource;
        _monitoringTokenSource = null;
        source?.Cancel();
    }

    private async Task MonitorAsync(int processId, DateTimeOffset startedAt, CancellationTokenSource source)
    {
        var token = source.Token;
        try
        {
            using var process = Process.GetProcessById(processId);
            // NOTE: A queued snapshot may outlive its process; do not attach to a newer process reusing the PID.
            if (process.StartTime.ToUniversalTime() > startedAt.UtcDateTime)
            {
                return;
            }

            StartedAt = new DateTimeOffset(process.StartTime);
            TimeSpan? lastCpuTime = null;
            var lastSampleTime = DateTime.Now;
            var cpuCount = Environment.ProcessorCount;
            while (!token.IsCancellationRequested && !process.HasExited)
            {
                (lastSampleTime, lastCpuTime) = SampleProcess(process, lastSampleTime, lastCpuTime, cpuCount);
                await Task.Delay(TimeSpan.FromSeconds(1), token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
        }
        finally
        {
            if (ReferenceEquals(_monitoringTokenSource, source))
            {
                _monitoringTokenSource = null;
            }

            source.Dispose();
        }
    }

    private (DateTime, TimeSpan) SampleProcess(
        Process process,
        DateTime lastSampleTime,
        TimeSpan? lastCpuTime,
        int cpuCount)
    {
        process.Refresh();
        var cpuTime = process.TotalProcessorTime;
        var sampleTime = DateTime.Now;
        var cpuPercent = 0.0d;
        if (lastCpuTime.HasValue)
        {
            var cpuDelta = (cpuTime - lastCpuTime.Value).TotalMilliseconds;
            var elapsed = (sampleTime - lastSampleTime).TotalMilliseconds;
            cpuPercent = elapsed > 0 ? cpuDelta / (elapsed * cpuCount) * 100.0 : 0.0d;
        }

        CpuPercent = cpuPercent;
        MemoryUsage = (uint)(process.WorkingSet64 / 1024 / 1024);
        Uptime = DateTimeOffset.Now - StartedAt;
        return (sampleTime, cpuTime);
    }

    #endregion

    #region Commands

    [RelayCommand]
    private Task OpenLogsDirectory()
    {
        var dir = Path.Combine(PathDef.Default.DirectoryOfBuild(Basic.Key), "logs");
        if (Directory.Exists(dir))
        {
            return TopLevelHelper.LaunchDirectoryInfoAsync(TopLevelHelper.GetTopLevel(),
                                                           new(dir),
                                                           LanguageManager.Instance.InstanceDashboardPage_OpenLogsFolderDangerNotificationTitle.Current(),
                                                           notificationService);
        }

        return Task.CompletedTask;
    }

    [RelayCommand]
    private Task OpenCrashReportsDirectory()
    {
        var dir = Path.Combine(PathDef.Default.DirectoryOfBuild(Basic.Key), "crash-reports");
        if (Directory.Exists(dir))
        {
            return TopLevelHelper.LaunchDirectoryInfoAsync(TopLevelHelper.GetTopLevel(),
                                                           new(dir),
                                                           LanguageManager.Instance.InstanceDashboardPage_OpenCrashReportsFolderDangerNotificationTitle.Current(),
                                                           notificationService);
        }

        return Task.CompletedTask;
    }

    #endregion
}
