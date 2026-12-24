using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Dialogs;
using Polymerium.Avalonia.Facilities;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Abstractions.FileModels;
using static TridentCore.Abstractions.Exporters.ExportManifest;
using TridentCore.Core.Services;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.DialogModels;

public partial class ModpackExporterDialogModel : ViewModelBase
{
    private readonly OverlayService _overlayService;
    private readonly ExporterAgent _exporterAgent;
    private readonly NotificationService _notificationService;
    private IReadOnlyList<PackExportSettings.Preset> _presets;

    public ModpackExporterDialogModel(IViewContext<Parameter> context, OverlayService overlayService,
        ExporterAgent exporterAgent, NotificationService notificationService)
    {
        _overlayService = overlayService;
        _exporterAgent = exporterAgent;
        _notificationService = notificationService;
        Source = context.Parameter!;
        _presets = Source.Settings.Presets;
        PackData = new(Source.Settings.Defaults.Clone());
        Formats =
        [
            new()
            {
                Label = CurseForgeHelper.LABEL,
                DisplayName = "CurseForge",
                SupportsOnline = true,
                SupportsOffline = true,
                SupportsAuthor = true,
                SupportsVersion = true,
                CapabilityKey = nameof(LanguageManager.Keys.ModpackExporterDialog_CapabilityCurseForgeText)
            },
            new()
            {
                Label = ModrinthHelper.LABEL,
                DisplayName = "Modrinth",
                SupportsOnline = true,
                SupportsOffline = true,
                SupportsAuthor = false,
                SupportsVersion = true,
                CapabilityKey = nameof(LanguageManager.Keys.ModpackExporterDialog_CapabilityModrinthText)
            },
            new()
            {
                Label = MultiMcHelper.LABEL,
                DisplayName = "MultiMC",
                SupportsOnline = false,
                SupportsOffline = true,
                SupportsAuthor = false,
                SupportsVersion = false,
                CapabilityKey = nameof(LanguageManager.Keys.ModpackExporterDialog_CapabilityMultiMcText)
            }
        ];
        var home = PathDef.Default.DirectoryOfHome(Source.Key);
        var icon = InstanceHelper.PickIcon(Source.Key);
        Options =
        [
            new NativeExportOptionModel
            {
                Icon = Symbol.Home,
                LabelKey = nameof(LanguageManager.Keys.ModpackExporterDialog_NativeLabelText),
                ReleaseFiles =
                [
                    new() { Name = "README.md", Exists = File.Exists(Path.Combine(home, "README.md")) },
                    new() { Name = "CHANGELOG.md", Exists = File.Exists(Path.Combine(home, "CHANGELOG.md")) },
                    new() { Name = "LICENSE", Exists = File.Exists(Path.Combine(home, "LICENSE.txt")) },
                    new() { Name = icon is null ? "icon.*" : Path.GetFileName(icon), Exists = File.Exists(icon) }
                ]
            },
            new ExternalExportOptionModel
            {
                Icon = Symbol.Cloud,
                LabelKey = nameof(LanguageManager.Keys.ModpackExporterDialog_ExternalLabelText)
            }
        ];
        SelectedFormat = Formats[0];
        SelectedOption = Options[0];
        RefreshPresetMenu();
    }

    public Parameter Source { get; }
    public IReadOnlyList<ExportOptionModel> Options { get; }
    public IReadOnlyList<ModpackExporterFormatModel> Formats { get; }
    public int PackageCount => Source.Packages.Count;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Result))]
    public partial PackDataModel PackData { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<PresetMenuItem> PresetMenu { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsManagingPresets { get; set; }

    partial void OnPackDataChanged(PackDataModel oldValue, PackDataModel newValue)
    {
        if (oldValue is not null)
        {
            oldValue.ExcludedTags.CollectionChanged -= OnExcludedTagsChanged;
            oldValue.PropertyChanged -= OnSettingsChanged;
        }

        newValue.ExcludedTags.CollectionChanged += OnExcludedTagsChanged;
        newValue.PropertyChanged += OnSettingsChanged;
        OnPropertyChanged(nameof(IncludedSettings));
        OnPropertyChanged(nameof(PackageGroups));
    }

    public IReadOnlyList<ModpackExportSettingModel> IncludedSettings =>
        [.. PackData.Options.IncludedOverrides
                    .Where(x => x.Enabled && !x.Key.StartsWith("modpack.", StringComparison.Ordinal))
                    .Select(x => x.Key)
                    .Distinct()
                    .Select(key => new ModpackExportSettingModel(key switch
                    {
                        Profile.OVERRIDE_JAVA_MAX_MEMORY => nameof(LanguageManager.Keys.ModpackExporterDialog_MemoryInMB),
                        Profile.OVERRIDE_JAVA_ADDITIONAL_ARGUMENTS => nameof(LanguageManager.Keys.InstanceRuntimeSettingsModal_JavaAdditionalArgumentsLabelText),
                        Profile.OVERRIDE_BEHAVIOR_CONNECT_SERVER => nameof(LanguageManager.Keys.InstanceRuntimeSettingsModal_QuickConnectLabelText),
                        _ => key
                    }, Source.InstanceOverrides.GetValueOrDefault(key)))];

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PackDataModel.OfflineMode))
        {
            OnPropertyChanged(nameof(PackageGroups));
        }
        else if (e.PropertyName is nameof(PackDataModel.JavaMaxMemory) or nameof(PackDataModel.JavaAdditionalArguments)
            or nameof(PackDataModel.ConnectServer))
        {
            OnPropertyChanged(nameof(IncludedSettings));
        }
    }

    private void OnExcludedTagsChanged(object? sender, NotifyCollectionChangedEventArgs args) =>
        OnPropertyChanged(nameof(PackageGroups));

    private string? SelectedExporterLabel => SelectedOption switch
    {
        NativeExportOptionModel => "trident",
        ExternalExportOptionModel => SelectedFormat?.Label,
        _ => null
    };

    public IReadOnlyList<ModpackExportGroupModel> PackageGroups
    {
        get
        {
            if (SelectedExporterLabel is not { } label) return [];

            var groups = Source.Packages.ToLookup(x => ExportPackageHelper.Classify(label, PackData.Options, x),
                                                  x => x.Pref);
            var result = new List<ModpackExportGroupModel>();
            var warnings = groups[ExportPackageKind.MissingIds].Concat(groups[ExportPackageKind.ForeignIds]).ToList();
            if (warnings.Count > 0)
            {
                result.Add(new(nameof(LanguageManager.Keys.ModpackExporterDialog_CheckOnlinePackages), warnings,
                    nameof(LanguageManager.Keys.ModpackExporterDialog_CheckOnlinePackagesHint)));
            }

            Add(ExportPackageKind.Bundled, nameof(LanguageManager.Keys.ModpackExporterDialog_BundledInputs));
            Add(ExportPackageKind.Reference, label == "trident"
                ? nameof(LanguageManager.Keys.ModpackExporterDialog_EnabledReferences)
                : nameof(LanguageManager.Keys.ModpackExporterDialog_OnlineInputs));
            Add(ExportPackageKind.Download, nameof(LanguageManager.Keys.ModpackExporterDialog_OnlineInputs));
            Add(ExportPackageKind.Disabled, nameof(LanguageManager.Keys.ModpackExporterDialog_RetainedDisabled));
            Add(ExportPackageKind.Omitted, nameof(LanguageManager.Keys.ModpackExporterDialog_OmittedDisabled));
            Add(ExportPackageKind.Excluded, nameof(LanguageManager.Keys.ModpackExporterDialog_ExcludedPackagesText));
            return result;

            void Add(ExportPackageKind kind, string title)
            {
                if (groups.Contains(kind)) result.Add(new(title, [.. groups[kind]]));
            }
        }
    }

    private void RefreshPresetMenu()
    {
        var items = new List<PresetMenuItem>();
        foreach (var preset in _presets)
        {
            items.Add(new(new PresetMenuLabel(preset.Name), Children:
            [
                new(new PresetMenuLabel(TextKey: nameof(LanguageManager.Keys.ModpackExporterDialog_LoadPresetText)),
                    LoadPresetCommand, preset, Icon: Symbol.FolderOpen),
                new(new PresetMenuLabel(TextKey: nameof(LanguageManager.Keys.ModpackExporterDialog_ReplacePresetText)),
                    ReplacePresetCommand, preset, Icon: Symbol.ArrowSwap),
                new(new PresetMenuLabel(TextKey: nameof(LanguageManager.Keys.ModpackExporterDialog_DeletePresetText)),
                    DeletePresetCommand, preset, Icon: Symbol.Delete, IsDestructive: true)
            ]));
        }
        if (items.Count > 0) items.Add(new("-"));
        items.Add(new(new PresetMenuLabel(TextKey: nameof(LanguageManager.Keys.ModpackExporterDialog_SavePresetText)),
            SavePresetAsCommand, Icon: Symbol.Save));
        PresetMenu = items;
    }

    [RelayCommand]
    private void LoadPreset(PackExportSettings.Preset? value)
    {
        if (value is null) return;
        if (value.Exporter == "trident")
        {
            SelectedOption = Options[0];
        }
        else if (Formats.FirstOrDefault(x => x.Label == value.Exporter) is { } format)
        {
            SelectedFormat = format;
            SelectedOption = Options[1];
        }
        else
        {
            _notificationService.PopMessage(value.Exporter,
                LanguageManager.Instance.ModpackExporterDialog_PresetUnavailableTitle.Current());
            return;
        }
        PackData = new(value.Options.Clone());
    }

    [RelayCommand]
    private Task SavePresetAsAsync() => EditPresetsAsync(async () =>
    {
        if (Result is not { } current) return;
        var options = current.Options.Clone();
        var language = LanguageManager.Instance;
        var name = (await _overlayService.RequestInputAsync(title: language.ModpackExporterDialog_SavePresetText.Current()))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        if (_presets.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            _notificationService.PopMessage(name, language.ModpackExporterDialog_PresetNameTakenTitle.Current());
            return;
        }

        await SavePresetsAsync([.. _presets, new(name, current.SelectedExporterLabel, options)]);
    });

    [RelayCommand]
    private Task ReplacePresetAsync(PackExportSettings.Preset? preset) => EditPresetsAsync(async () =>
    {
        if (preset is null || Result is not { } current) return;
        var options = current.Options.Clone();
        var language = LanguageManager.Instance;
        if (await _overlayService.RequestConfirmationAsync(
                string.Format(language.ModpackExporterDialog_ReplacePresetMessage.Current(), preset.Name),
                language.ModpackExporterDialog_ReplacePresetText.Current()))
        {
            var replacement = preset with { Exporter = current.SelectedExporterLabel, Options = options };
            await SavePresetsAsync([.. _presets.Select(x => x == preset ? replacement : x)]);
        }
    });

    [RelayCommand]
    private Task DeletePresetAsync(PackExportSettings.Preset? preset) => EditPresetsAsync(async () =>
    {
        if (preset is null) return;
        var language = LanguageManager.Instance;
        if (await _overlayService.RequestConfirmationAsync(
                string.Format(language.ModpackExporterDialog_DeletePresetMessage.Current(), preset.Name),
                language.ModpackExporterDialog_DeletePresetText.Current()))
        {
            await SavePresetsAsync([.. _presets.Where(x => x != preset)]);
        }
    });

    private async Task EditPresetsAsync(Func<Task> edit)
    {
        if (IsManagingPresets) return;
        IsManagingPresets = true;
        try
        {
            await edit();
        }
        catch (Exception ex)
        {
            _notificationService.PopMessage(ex, LanguageManager.Instance.ModpackExporterDialog_PresetWriteFailedTitle.Current());
        }
        finally
        {
            IsManagingPresets = false;
        }
    }

    private async Task SavePresetsAsync(IReadOnlyList<PackExportSettings.Preset> presets)
    {
        await _exporterAgent.SaveSettingsAsync(Source.Key, Source.Settings with { Presets = presets });
        _presets = presets;
        RefreshPresetMenu();
    }

    public sealed record PresetMenuItem(
        object Header,
        ICommand? Command = null,
        PackExportSettings.Preset? Preset = null,
        IReadOnlyList<PresetMenuItem>? Children = null,
        Symbol? Icon = null,
        bool IsDestructive = false);

    public sealed record PresetMenuLabel(string? Name = null, string? TextKey = null);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAuthorVisible), nameof(IsVersionVisible), nameof(IsOfflineModeVisible),
        nameof(IsPatchesWarningVisible), nameof(PackageGroups), nameof(Result))]
    public partial ExportOptionModel? SelectedOption { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAuthorVisible), nameof(IsVersionVisible), nameof(IsOfflineModeVisible),
        nameof(PackageGroups), nameof(Result))]
    public partial ModpackExporterFormatModel? SelectedFormat { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Result))]
    public partial string? NameOverride { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Result))]
    public partial string? AuthorOverride { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Result))]
    public partial string? VersionOverride { get; set; }

    public bool IsAuthorVisible => SelectedOption is NativeExportOptionModel || SelectedFormat?.SupportsAuthor == true;
    public bool IsVersionVisible => SelectedOption is NativeExportOptionModel || SelectedFormat?.SupportsVersion == true;
    public bool IsOfflineModeVisible => SelectedOption is NativeExportOptionModel
                                       || SelectedFormat is { SupportsOnline: true, SupportsOffline: true };
    public bool IsPatchesWarningVisible => Source.HasPatches && SelectedOption is ExternalExportOptionModel;

    public ModpackExporterModel? Result
    {
        get
        {
            var label = SelectedExporterLabel;
            return label is null
                       ? null
                       : new(Source.Key,
                             label,
                             string.IsNullOrWhiteSpace(NameOverride) ? Source.Name : NameOverride,
                             string.IsNullOrWhiteSpace(AuthorOverride) ? Source.Author : AuthorOverride,
                             string.IsNullOrWhiteSpace(VersionOverride) ? Source.Version : VersionOverride,
                             PackData.Options);
        }
    }

    [RelayCommand]
    private Task OpenImportFolder() =>
        TopLevelHelper.LaunchDirectoryInfoAsync(TopLevelHelper.GetTopLevel(),
            new(PathDef.Default.DirectoryOfImport(Source.Key)),
            LanguageManager.Instance.ModpackExporterDialog_OpenImportFolderDangerNotificationTitle.Current());

    [RelayCommand]
    private async Task AddTag()
    {
        var dialog = new TagPickerDialog { ExistingTags = [.. Source.AvailableTags.Except(PackData.ExcludedTags)] };
        if (await _overlayService.PopDialogAsync(dialog) && dialog.Result is string tag
            && !string.IsNullOrEmpty(tag) && !PackData.ExcludedTags.Contains(tag))
        {
            PackData.ExcludedTags.Add(tag);
        }
    }

    [RelayCommand]
    private void RemoveTag(string? tag)
    {
        if (tag is not null)
        {
            PackData.ExcludedTags.Remove(tag);
        }
    }

    public sealed record Parameter(
        string Key,
        string InstanceName,
        PackExportSettings Settings,
        IReadOnlyList<string> AvailableTags,
        IReadOnlyList<Profile.Rice.Entry> Packages,
        string LoaderLabel,
        bool HasPatches,
        string Name,
        string Author,
        string Version,
        IReadOnlyDictionary<string, object> InstanceOverrides);
}
