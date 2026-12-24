using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Huskui.Avalonia.Controls;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Dialogs;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;
using TridentCore.Abstractions.FileModels;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.ModalModels;

public partial class InstanceRuntimeSettingsModalModel : ViewModelBase
{
    private readonly string _key;
    private readonly ProfileManager _profileManager;
    private readonly OverlayService _overlayService;
    private readonly NotificationService _notificationService;
    private readonly Dictionary<string, object> _original;

    public InstanceRuntimeSettingsModalModel(
        IViewContext<string> context,
        ProfileManager profileManager,
        OverlayService overlayService,
        NotificationService notificationService,
        ConfigurationService configurationService)
    {
        _key = context.GetRequiredParameter();
        _profileManager = profileManager;
        _overlayService = overlayService;
        _notificationService = notificationService;

        var profile = profileManager.GetImmutable(_key);
        InstanceName = profile.Name;
        _original = new(profile.Overrides);
        JavaHome = Read(Profile.OVERRIDE_JAVA_HOME);
        MaxMemory = Read(Profile.OVERRIDE_JAVA_MAX_MEMORY);
        JavaArguments = Read(Profile.OVERRIDE_JAVA_ADDITIONAL_ARGUMENTS);
        CommandWrapper = Read(Profile.OVERRIDE_BEHAVIOR_COMMAND_WRAPPER);
        WindowWidth = Read(Profile.OVERRIDE_WINDOW_WIDTH);
        WindowHeight = Read(Profile.OVERRIDE_WINDOW_HEIGHT);
        QuickConnect = Read(Profile.OVERRIDE_BEHAVIOR_CONNECT_SERVER);

        var defaults = configurationService.Value;
        DefaultMemory = defaults.GameJavaMaxMemory.ToString();
        DefaultWidth = defaults.GameWindowInitialWidth.ToString();
        DefaultHeight = defaults.GameWindowInitialHeight.ToString();
        DefaultArguments = defaults.GameJavaAdditionalArguments;
        DefaultWrapper = defaults.GameCommandWrapper;
    }

    public string InstanceName { get; }
    public string DefaultMemory { get; }
    public string DefaultWidth { get; }
    public string DefaultHeight { get; }
    public string DefaultArguments { get; }
    public string DefaultWrapper { get; }

    [ObservableProperty]
    public partial string? JavaHome { get; set; }

    [ObservableProperty]
    public partial string? MaxMemory { get; set; }

    [ObservableProperty]
    public partial string? JavaArguments { get; set; }

    [ObservableProperty]
    public partial string? CommandWrapper { get; set; }

    [ObservableProperty]
    public partial string? WindowWidth { get; set; }

    [ObservableProperty]
    public partial string? WindowHeight { get; set; }

    [ObservableProperty]
    public partial string? QuickConnect { get; set; }

    private string? Read(string key) => _original.GetValueOrDefault(key)?.ToString();

    [RelayCommand]
    private async Task PickFileAsync()
    {
        var path = await _overlayService.RequestFileAsync(
            LanguageManager.Instance.InstanceRuntimeSettingsModal_RequestJavaPrompt.Current(),
            LanguageManager.Instance.InstanceRuntimeSettingsModal_RequestJavaTitle.Current());
        if (File.Exists(path) && Path.GetDirectoryName(Path.GetDirectoryName(path)) is { } home)
        {
            JavaHome = home;
        }
    }

    [RelayCommand]
    private async Task PickRuntimeAsync()
    {
        var dialog = _overlayService.CreateDialog<RuntimePickerDialog>();
        if (await _overlayService.PopDialogAsync(dialog) && dialog.Result is RuntimePickerDialogCandidateModel runtime)
        {
            JavaHome = runtime.Home;
        }
    }

    [RelayCommand]
    private void Save(Modal self)
    {
        var changes = new Dictionary<string, (object? Original, object? Value)>();
        var language = LanguageManager.Instance;
        if (!AddNumber(Profile.OVERRIDE_JAVA_MAX_MEMORY, MaxMemory)
         || !AddNumber(Profile.OVERRIDE_WINDOW_WIDTH, WindowWidth)
         || !AddNumber(Profile.OVERRIDE_WINDOW_HEIGHT, WindowHeight))
        {
            _overlayService.PopMessage(language.InstanceRuntimeSettingsModal_InvalidNumber.Current(),
                                       language.InstanceRuntimeSettingsModal_Title.Current());
            return;
        }

        Add(Profile.OVERRIDE_JAVA_HOME, JavaHome);
        Add(Profile.OVERRIDE_JAVA_ADDITIONAL_ARGUMENTS, JavaArguments);
        Add(Profile.OVERRIDE_BEHAVIOR_COMMAND_WRAPPER, CommandWrapper);
        Add(Profile.OVERRIDE_BEHAVIOR_CONNECT_SERVER, QuickConnect);

        try
        {
            if (!_profileManager.TryUpdateOverrides(_key, changes))
            {
                _overlayService.PopMessage(language.InstanceRuntimeSettingsModal_Conflict.Current(),
                                           language.InstanceRuntimeSettingsModal_Title.Current());
                return;
            }
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, language.InstanceRuntimeSettingsModal_SaveFailed.Current());
            return;
        }

        self.Dismiss();

        void Add(string key, object? value)
        {
            var original = _original.GetValueOrDefault(key);
            if ((original?.ToString() ?? string.Empty) != (value?.ToString() ?? string.Empty))
            {
                changes.Add(key, (original, value is "" ? null : value));
            }
        }

        bool AddNumber(string key, string? text)
        {
            if (text == Read(key))
            {
                return true;
            }

            if (string.IsNullOrEmpty(text))
            {
                Add(key, null);
                return true;
            }

            if (!uint.TryParse(text, out var number))
            {
                return false;
            }

            Add(key, number);
            return true;
        }
    }
}
