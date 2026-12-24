using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using DynamicData;
using Huskui.Avalonia.Models;
using Polymerium.Avalonia.Exceptions;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Modals;
using Polymerium.Avalonia.Pages;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Abstractions.Accounts;
using TridentCore.Abstractions.Extensions;
using TridentCore.Abstractions.FileModels;
using TridentCore.Abstractions.Utilities;
using TridentCore.Core.Exceptions;
using TridentCore.Core.Igniters;
using TridentCore.Core.Services;
using TridentCore.Core.Services.Instances;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.Services;

public class InstanceService
{
    private readonly ConfigurationService _configurationService;
    private readonly InstanceManager _instanceManager;
    private readonly NavigationService _navigationService;
    private readonly NotificationService _notificationService;
    private readonly OverlayService _overlayService;
    private readonly PersistenceService _persistenceService;
    private readonly SourceCache<string, string> _pinnedKeys = new(k => k);
    private readonly ProfileManager _profileManager;

    public InstanceService(
        InstanceManager instanceManager,
        ProfileManager profileManager,
        ConfigurationService configurationService,
        PersistenceService persistenceService,
        OverlayService overlayService,
        NotificationService notificationService,
        NavigationService navigationService)
    {
        _instanceManager = instanceManager;
        _profileManager = profileManager;
        _configurationService = configurationService;
        _persistenceService = persistenceService;
        _overlayService = overlayService;
        _notificationService = notificationService;
        _navigationService = navigationService;
        instanceManager.AccountUpdated += OnAccountUpdated;

        foreach (var key in _persistenceService.GetPinnedInstanceKeys())
        {
            _pinnedKeys.AddOrUpdate(key);
        }
    }

    public IObservable<IChangeSet<string, string>> PinnedChangeStream => _pinnedKeys.Connect();

    private void OnAccountUpdated(object? sender, IAccount account) =>
        _persistenceService.UpdateAccount(account.Uuid, AccountHelper.ToRaw(account));

    public bool IsPinned(string key) => _pinnedKeys.Lookup(key).HasValue;

    public void Pin(string key)
    {
        _pinnedKeys.AddOrUpdate(key);
        _persistenceService.SetPinnedInstance(key, true);
    }

    public void Unpin(string key)
    {
        _pinnedKeys.RemoveKey(key);
        _persistenceService.SetPinnedInstance(key, false);
    }

    public void DeployAndLaunch(string key, LaunchMode mode, StudioRunOptions? trial = null)
    {
        var selector = _persistenceService.GetAccountSelector(key);
        var account = selector is null ? null : _persistenceService.GetAccount(selector.Uuid);
        if (account is null)
        {
            throw new AccountNotFoundException("Account is not provided or removed after set");
        }

        var cooked = AccountHelper.ToCooked(account);
        _persistenceService.UseAccount(account.Uuid);
        var profile = _profileManager.GetImmutable(key);
        var vault = CreateJavaVault(profile, _configurationService.Value);
        var deploy = new DeployOptions(false);
        var launch = CreateLaunchOptions(profile, _configurationService.Value, cooked, mode, trial);
        _instanceManager.DeployAndLaunch(key, deploy, launch, vault);
    }

    internal static LaunchOptions CreateLaunchOptions(
        Profile profile,
        Configuration defaults,
        IAccount? account,
        LaunchMode mode,
        StudioRunOptions? trial = null) =>
        new(additionalArguments: trial?.JavaArguments
                              ?? profile.GetOverride(Profile.OVERRIDE_JAVA_ADDITIONAL_ARGUMENTS,
                                                     defaults.GameJavaAdditionalArguments),
            maxMemory: trial?.MaxMemory ?? profile.GetOverride(Profile.OVERRIDE_JAVA_MAX_MEMORY, defaults.GameJavaMaxMemory),
            windowSize: (profile.GetOverride(Profile.OVERRIDE_WINDOW_WIDTH, defaults.GameWindowInitialWidth),
                         profile.GetOverride(Profile.OVERRIDE_WINDOW_HEIGHT, defaults.GameWindowInitialHeight)),
            quickConnectAddress: trial is null
                                     ? profile.GetOverride<string>(Profile.OVERRIDE_BEHAVIOR_CONNECT_SERVER)
                                     : trial.QuickConnect,
            commandWrapperTemplate: profile.GetOverride(Profile.OVERRIDE_BEHAVIOR_COMMAND_WRAPPER, defaults.GameCommandWrapper),
            launchMode: mode,
            account: account,
            brand: Program.Brand);

    public void Deploy(string key, bool? fullCheckMode = null)
    {
        _instanceManager.Deploy(key, new(fullCheckMode));
    }

    // vault 是“用户实际提供了哪些 major”：实例 override 是通配项（任何 major 都落它），否则按全局
    //  预设逐 major 列出。空值不构成提供项，仲裁时才不会被当成“有”。
    private static IReadOnlyList<(uint? Major, string Home)> CreateJavaVault(Profile profile, Configuration configuration)
    {
        if (profile.GetOverride<string>(Profile.OVERRIDE_JAVA_HOME) is { Length: > 0 } home)
        {
            return JavaHelper.WildcardVault(home);
        }

        List<(uint? Major, string Home)> vault = [];
        Add(8, configuration.RuntimeJavaHome8);
        Add(11, configuration.RuntimeJavaHome11);
        Add(16, configuration.RuntimeJavaHome17);
        Add(17, configuration.RuntimeJavaHome17);
        Add(21, configuration.RuntimeJavaHome21);
        Add(24, configuration.RuntimeJavaHome25);
        Add(25, configuration.RuntimeJavaHome25);
        return vault;

        void Add(uint major, string home)
        {
            if (!string.IsNullOrEmpty(home))
            {
                vault.Add((major, home));
            }
        }
    }

    // 两类失败都要用户回到 Java 设置里指定运行时：需求集为空（patch 自相矛盾）与两个提供方都覆盖不到
    //  需求。提示直接把用户带到设置页，而不是让他自己找。
    private void PopJavaUnavailable(Exception ex, string key) =>
        _notificationService.PopMessage(ex,
                                        LanguageManager.Instance.InstanceService_JavaUnavailableNotificationTitle.Current()
                                                 .Replace("{0}", key),
                                        GrowlLevel.Danger,
                                        ThumbnailHelper.ForInstance(key),
                                        new GrowlAction(LanguageManager.Instance.InstanceService_ConfigureJavaActionText.Current(),
                                                        new RelayCommand(() => _navigationService.Navigate<SettingsPage>())));

    public void Play(string key) => TryLaunchManaged(key);

    public bool TryLaunchManaged(string key, StudioRunOptions? trial = null)
    {
        try
        {
            DeployAndLaunch(key, LaunchMode.Managed, trial);
            return true;
        }
        catch (NoCompatibleJavaException ex)
        {
            PopJavaUnavailable(ex, key);
        }
        catch (JavaNotFoundException ex)
        {
            PopJavaUnavailable(ex, key);
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex,
                                            LanguageManager.Instance.MainWindow_InstanceLaunchingDangerNotificationTitle.Current()
                                                     .Replace("{0}", key),
                                            thumbnail: ThumbnailHelper.ForInstance(key));
        }

        return false;
    }

    // WARNING: explicit nulls bind to the configurable Deploy overload instead of recursing into this one-arg wrapper
    public void Deploy(string key)
    {
        try
        {
            Deploy(key, null);
        }
        catch (NoCompatibleJavaException ex)
        {
            PopJavaUnavailable(ex, key);
        }
        catch (JavaNotFoundException ex)
        {
            PopJavaUnavailable(ex, key);
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex,
                                            LanguageManager.Instance.MainWindow_InstanceDeployingDangerNotificationTitle.Current()
                                                     .Replace("{0}", key),
                                            thumbnail: ThumbnailHelper.ForInstance(key));
        }
    }

    public async Task ResetAsync(string key)
    {
        if (!await _overlayService.RequestStrongConfirmationAsync(LanguageManager.Instance.InstancePropertiesPage_ResetConfirmationMessage.Current(),
                                                                  LanguageManager.Instance.InstancePropertiesPage_ResetConfirmationTitle.Current()))
        {
            return;
        }

        if (_instanceManager.IsInUse(key))
        {
            _notificationService.PopMessage(LanguageManager.Instance.InstancePropertiesPage_ResetInUseWarningNotificationMessage.Current(),
                                            LanguageManager.Instance.InstancePropertiesPage_ResetInUseWarningNotificationTitle.Current()
                                                     .Replace("{0}", key),
                                            GrowlLevel.Warning,
                                            thumbnail: ThumbnailHelper.ForInstance(key));
            return;
        }

        var build = PathDef.Default.DirectoryOfBuild(key);
        var file = PathDef.Default.FileOfLockData(key);
        try
        {
            if (Directory.Exists(build))
            {
                Directory.Delete(build, true);
            }

            if (File.Exists(file))
            {
                File.Delete(file);
            }

            _persistenceService.AppendAction(new() { Key = key, Kind = PersistenceService.ActionKind.Reset });
            _notificationService.PopMessage(LanguageManager.Instance.InstancePropertiesPage_ResetSuccessNotificationMessage.Current(),
                                            key,
                                            GrowlLevel.Success,
                                            thumbnail: ThumbnailHelper.ForInstance(key));
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, thumbnail: ThumbnailHelper.ForInstance(key));
        }
    }

    public Task OpenFolder(string? key)
    {
        if (key != null)
        {
            var dir = PathDef.Default.DirectoryOfHome(key);
            return TopLevelHelper.LaunchDirectoryInfoAsync(TopLevelHelper.GetTopLevel(),
                                                           new(dir),
                                                           LanguageManager.Instance.Shared_FailedToOpenFolderDangerNotificationTitle.Current(),
                                                           _notificationService,
                                                           thumbnail: ThumbnailHelper.ForInstance(key));
        }

        return Task.CompletedTask;
    }

    public void GotoProperties(string? key)
    {
        if (key != null)
        {
            _navigationService.OpenPlay(key, typeof(InstancePropertiesPage));
        }
    }

    public void GotoSetup(string? key)
    {
        if (key != null)
        {
            _navigationService.OpenPlay(key, typeof(InstanceSetupPage));
        }
    }

    public async Task DuplicateInstanceAsync(string? key)
    {
        if (key is null || !_profileManager.TryGetImmutable(key, out var profile)) return;

        var language = LanguageManager.Instance;
        if (_instanceManager.IsInUse(key))
        {
            _notificationService.PopMessage(language.InstanceDuplicate_InUseMessage.Current(),
                                            language.InstanceDuplicate_FailureTitle.Current(), GrowlLevel.Warning);
            return;
        }

        var name = string.Format(language.InstanceDuplicate_NameFormat.Current(), profile.Name);
        var progress = new ProgressModal { Title = language.InstanceState_Duplicating.Current() };
        _overlayService.PopModal(progress);
        try
        {
            var activity = await _instanceManager.DuplicateAsync(key, name);
            if (activity.FailureReason is { } failure)
            {
                _notificationService.PopMessage(failure, language.InstanceDuplicate_FailureTitle.Current());
            }
            else if (activity.TargetKey is { } target)
            {
                _notificationService.PopMessage(name, language.InstanceDuplicate_SuccessTitle.Current(), GrowlLevel.Success,
                                                thumbnail: ThumbnailHelper.ForInstance(target));
            }
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, language.InstanceDuplicate_FailureTitle.Current());
        }
        finally
        {
            progress.Dismiss();
        }
    }

    public IReadOnlyList<RecipeReference> GetRecipeReferences(string recipeId)
    {
        return _profileManager
              .Profiles.Where(p => p.Item2.Setup.Packages.Any(e =>
                  RecipeHelper.TryGetId(e.Source, out var id) && id == recipeId))
              .Select(p => new RecipeReference(p.Item1, p.Item2.Name))
              .ToList();
    }
}
