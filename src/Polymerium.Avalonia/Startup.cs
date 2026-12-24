using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Huskui.Avalonia.Mvvm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.Debug;
using NeoSmart.Caching.Sqlite;
using Polly;
using Polymerium.Avalonia.Adapters;
using Polymerium.Avalonia.Controls;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Rendering;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Services.CommandPalette;
using Polymerium.Avalonia.Services.Sinks;
using Polymerium.Avalonia.Snapshots;
using Sentry;
using TridentCore.Abstractions;
using TridentCore.Abstractions.Adapters;
using TridentCore.Abstractions.Exporters;
using TridentCore.Abstractions.Importers;
using TridentCore.Core.Adapters;
using TridentCore.Core.Engines.Deploying;
using TridentCore.Core.Exporters;
using TridentCore.Core.Extensions;
using TridentCore.Core.Importers;
using TridentCore.Core.Services;
using VelopackExtension.MirrorChyan;
using ZiggyCreatures.Caching.Fusion;

namespace Polymerium.Avalonia;

public static class Startup
{
    private static SingleInstance? _singleInstance;
    private static bool _sentryInitialized;

    public static bool IsCrashReportingEnabled { get; private set; }

    public static void ConfigureServices(IServiceCollection services, bool debug)
    {
        services
           .AddHttpClient()
           .ConfigureHttpClientDefaults(builder => builder
                                                  .RemoveAllLoggers()
                                                  .ConfigurePrimaryHttpMessageHandler(serviceProvider =>
                                                      CreateConfiguredHandler(serviceProvider
                                                         .GetService<ConfigurationService>()
                                                         ?.Value))
                                                  .ConfigureHttpClient(client =>
                                                                           client.DefaultRequestHeaders.UserAgent
                                                                              .Add(new(Program.Brand, Program.Version)))
                                                  .AddTransientHttpErrorPolicy(configure =>
                                                                                   configure.WaitAndRetryAsync(3,
                                                                                       retryAttempt =>
                                                                                           TimeSpan.FromSeconds(Math
                                                                                              .Pow(2,
                                                                                                   retryAttempt)))))
           .AddLogging(logging => logging
                                  .AddConsole()
                                  .AddDebug()
                                  .AddFilter<ConsoleLoggerProvider>(null,
                                      debug ? LogLevel.Debug : LogLevel.Information)
                                  .AddFilter<DebugLoggerProvider>(null, LogLevel.Trace))
           .AddSqliteCache(setup =>
            {
                setup.MemoryOnly = false;
                var dir = PathDef.Default.PrivateCacheDirectory();
                var path = Path.Combine(dir, "cache.sqlite.db");
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                setup.CachePath = path;
            })
           .AddMemoryCache(options =>
            {
                // WARNING: SizeLimit 生效后每个 cache entry 必须设置 Size，否则写入时抛异常。
                options.SizeLimit = 256;
                options.CompactionPercentage = 0.10;
                options.ExpirationScanFrequency = TimeSpan.FromMinutes(1);
                options.TrackStatistics = true;
            })
           .AddFusionCache()
           .WithoutLogger()
           .WithDefaultEntryOptions(options =>
            {
                options.Duration = TimeSpan.FromDays(7);
                options.IsFailSafeEnabled = true;
                options.FailSafeMaxDuration = TimeSpan.FromDays(14);
                options.FailSafeThrottleDuration = TimeSpan.FromMinutes(5);
                options.FactorySoftTimeout = TimeSpan.FromSeconds(10);
                options.FactoryHardTimeout = TimeSpan.FromSeconds(30);
            })
           .WithNeueccMessagePackSerializer()
           .WithRegisteredDistributedCache();

        // WARNING: AddAccountConfigurers depends on AddMicrosoft, AddXboxLive, AddMinecraft,
        //  AddYggdrasil, and AddAuthlibInjector being registered first.
        //  Do not reorder this chain without consulting the dependency graph.
        services
           .AddLifetimeRuntime()
           .AddPrismLauncher()
           .AddMojangLauncher()
           .AddMicrosoft()
           .AddXboxLive()
           .AddMinecraft()
           .AddMclogs()
           .AddAuthlibInjector()
           .AddYggdrasil()
           .AddAccountConfigurers()
           .AddRepositoryInfrastructure()
           .AddSnapshots<SnapshotStoreFactory>()
           .AddTransient<IProfileImporter, TridentImporter>()
           .AddTransient<IProfileImporter, CurseForgeImporter>()
           .AddTransient<IProfileImporter, ModrinthImporter>()
           .AddTransient<IProfileImporter, MultiMcImporter>()
           .AddTransient<IProfileImporter, PackwizImporter>()
           .AddTransient<ILauncherAdapter, MultiMcLauncherAdapter>()
           .AddTransient<ILauncherAdapter, CurseForgeLauncherAdapter>()
           .AddTransient<ILauncherAdapter, AtLauncherAdapter>()
           .AddTransient<ILauncherAdapter, ModrinthLauncherAdapter>()
           .AddTransient<IProfileExporter, TridentExporter>()
           .AddTransient<IProfileExporter, CurseForgeExporter>()
           .AddTransient<IProfileExporter, ModrinthExporter>()
           .AddTransient<IProfileExporter, MultiMcExporter>()
           .AddTransient<PackageResolver>()
           .AddTransient<PackagePlanner>()
           .AddTransient<ProjectionArbitrator>()
           .AddTransient<SourceProjectionPlanner>()
           .AddTransient<DeploymentPlanner>()
           .AddTransient<DeploymentDiffer>()
           .AddTransient<DeploymentIndexService>()
           .AddTransient<WorkspaceService>()
           .AddTransient<PackageMaterializer>()
           .AddSingleton<ProfileManager>()
           .AddSingleton<RepositoryAgent>()
           .AddSingleton<ImporterAgent>()
           .AddSingleton<ExporterAgent>()
           .AddSingleton<MigratorAgent>()
           .AddSingleton<InstanceManager>()
           .AddSingleton<InstanceStateAggregator>()
           .AddSingleton<ActivitySink>()
           .AddSingleton<NotificationSink>()
           .AddSingleton<CrashDiagnosisSink>()
           .AddSingleton<ExitGuardService>();

        services
           .AddViewModelActivation<SimpleViewActivator>()
           .AddViewState(builder => builder.WithStatePersistence<SimpleViewStatePersistence>())
           .AddFreeSql()
           .AddMirrorChyan()
           .AddVelopackGithubSource()
           .AddVelopackMirrorChyanSource()
           .AddVelopack()
           .AddTransient<IRepositoryProviderAccessor, BuiltinRepositoryProviderAccessor>()
           .AddTransient<IRepositoryProviderAccessor, UserRepositoryProviderAccessor>()
           .AddSingleton<MigrationService>()
           .AddSingleton<ConfigurationService>()
           .AddSingleton<ThemeService>()
           .AddSingleton<FontService>()
           .AddSingleton<NotificationService>()
           .AddSingleton<NavigationService>()
           .AddSingleton<OverlayService>()
           .AddTransient<ICommandPaletteSource, InstanceCommandPaletteSource>()
           .AddTransient<ICommandPaletteSource, PageCommandPaletteSource>()
           .AddTransient<ICommandPaletteSource, RecipeCommandPaletteSource>()
           .AddTransient<ICommandPaletteSource, ActionCommandPaletteSource>()
           .AddSingleton<CommandPaletteService>()
           .AddSingleton<FeedbackService>()
           .AddSingleton<DataService>()
           .AddSingleton<PersistenceService>()
           .AddLifetimeService<ScrapService>()
           .AddLifetimeService<InstanceStateService>()
           .AddSingleton<InstanceService>()
           .AddSingleton<InstanceSessionService>()
           .AddSingleton<ModpackReleaseService>()
           .AddSingleton<ModpackExportService>()
           .AddSingleton<ModpackValidationService>()
           .AddLifetimeService<UpdateService>()
           .AddSingleton<WidgetHostService>()
           .AddSingleton<GarbageCollector>()
           .AddSingleton<SkinRenderer>()
           .AddSingleton<SkinRenderService>();
    }

    private static Uri BuildProxyUri(ProxyProtocol protocol, string address, uint port) =>
        protocol switch
        {
            ProxyProtocol.Socks4 => new($"socks4://{address}:{port}"),
            ProxyProtocol.Socks5 => new($"socks5://{address}:{port}"),
            _ => new($"http://{address}:{port}")
        };

    // 代理 URI 构造失败（如地址误填 scheme）时按平台默认（系统代理）回退，不中断网络。
    private static HttpClientHandler CreateConfiguredHandler(Configuration? config)
    {
        var handler = new HttpClientHandler();
        try
        {
            var mode = (ProxyMode?)config?.NetworkProxyMode ?? ProxyMode.Auto;
            switch (mode)
            {
                case ProxyMode.Manual:
                    var protocol = (ProxyProtocol)config!.NetworkProxyProtocol;
                    var proxy = new WebProxy(BuildProxyUri(protocol,
                        config.NetworkProxyAddress,
                        config.NetworkProxyPort))
                    {
                        Credentials = !string.IsNullOrEmpty(config.NetworkProxyUsername)
                            ? new NetworkCredential(config.NetworkProxyUsername, config.NetworkProxyPassword)
                            : null
                    };

                    handler.Proxy = proxy;
                    handler.UseProxy = true;
                    break;

                case ProxyMode.Disabled:
                    handler.UseProxy = false;
                    break;

                default:
                    handler.UseProxy = true;
                    handler.DefaultProxyCredentials = CredentialCache.DefaultCredentials;
                    break;
            }
        }
        catch
        {
        }

        return handler;
    }

    public static bool InitializeUnhostedServices()
    {
        _singleInstance = new();
        if (!_singleInstance.IsFirstInstance)
        {
            _singleInstance.Dispose();
            SingleInstance.Send(new());
            return false;
        }

        _singleInstance.Received += OnIpcReceived;
        _singleInstance.StartServer();

        #region SentrySdk Init

        IsCrashReportingEnabled = !File.Exists(PathDef.Default.FileOfTelemetrySwitch());
        SentrySdk.Init(options =>
        {
            options.Dsn = "https://70f1e791a5f2b8cb31f0947a1bac5e7a@o941379.ingest.us.sentry.io/4510328831410176";
            options.Environment = Program.Environment;
            options.Release = Program.Version;
            options.SendDefaultPii = false;
            options.SetBeforeSendFeedback(FeedbackService.PrepareEvent);

            if (IsCrashReportingEnabled)
            {
                options.AutoSessionTracking = true;
                options.CacheDirectoryPath = PathDef.Default.PrivateCacheDirectory();
                options.AddExceptionFilterForType<OperationCanceledException>();
                options.AddExceptionFilterForType<TaskCanceledException>();
                options.SetBeforeSend(@event =>
                {
                    if (@event.Tags.TryGetValue("polymerium.source", out var source))
                    {
                        @event.SetFingerprint("{{ default }}", source);
                    }

                    return @event;
                });
            }
            else
            {
                // WARNING: Reusing the telemetry cache would resend stored errors after opting out.
                options.CacheDirectoryPath = null;
                options.DisableFileWrite = true;
                options.AutoSessionTracking = false;
                options.SendClientReports = false;
                options.MaxBreadcrumbs = 0;
                options.TracesSampleRate = 0;
                options.DisableAppDomainUnhandledExceptionCapture();
                options.DisableUnobservedTaskExceptionCapture();
                options.DisableWinUiUnhandledExceptionIntegration();
                options.DisableDiagnosticSourceIntegration();
                options.DisableSystemDiagnosticsMetricsIntegration();
                options.SetBeforeSend(_ => null);
                options.SetBeforeSendTransaction((_, _) => null);
                options.SetBeforeSendLog(_ => null);
                options.SetBeforeSendMetric(_ => null);
            }
        });
        _sentryInitialized = true;

        #endregion

        return true;
    }

    public static void DeinitializeUnhostedServices()
    {
        if (_sentryInitialized)
        {
            SentrySdk.Close();
        }

        _singleInstance?.Dispose();
    }

    private static void OnIpcReceived(SingleInstance.Message message)
    {
        if (message.Action != "activate")
        {
            return;
        }

        // WARNING: ApplicationLifetime 在 StartWithClassicDesktopLifetime 内部才赋值。在那之前碰
        //  Dispatcher.UIThread 会在当前 IPC 监听线程上懒构造 Dispatcher 并绑死 owner，随后
        //  Win32Platform.Initialize 的 VerifyAccess 会因主线程≠监听线程而抛异常崩溃（POLYMERIUM-28）。
        //  框架尚未就绪时丢弃这次激活即可——此时主窗口还没创建，无事可激活。
        if (Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
                {
                    MainWindow: { } window
                })
            {
                if (window.WindowState == WindowState.Minimized)
                {
                    window.WindowState = WindowState.Normal;
                }

                window.Activate();
            }
        });
    }
}
