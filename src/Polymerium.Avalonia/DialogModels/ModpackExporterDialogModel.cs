using System;
using System.Collections.Generic;
using System.Collections.Specialized;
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
                Label = "curseforge",
                DisplayName = "CurseForge",
                SupportsOnline = true,
                SupportsOffline = true,
                SupportsAuthor = true,
                SupportsVersion = true,
                CapabilityKey = nameof(LanguageManager.Keys.ModpackExporterDialog_CapabilityCurseForgeText)
            },
            new()
            {
                Label = "modrinth",
                DisplayName = "Modrinth",
                SupportsOnline = true,
                SupportsOffline = true,
                SupportsAuthor = false,
                SupportsVersion = true,
                CapabilityKey = nameof(LanguageManager.Keys.ModpackExporterDialog_CapabilityModrinthText)
            },
            new()
            {
                Label = "multimc",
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
    public partial IReadOnlyList<string> ExcludedPackages { get; set; } = [];

    [ObservableProperty]
    public partial bool IsManagingPresets { get; set; }

    partial void OnPackDataChanged(PackDataModel oldValue, PackDataModel newValue)
    {
        if (oldValue is not null) oldValue.ExcludedTags.CollectionChanged -= OnExcludedTagsChanged;
        newValue.ExcludedTags.CollectionChanged += OnExcludedTagsChanged;
        RefreshExcludedPackages();
    }

    private void OnExcludedTagsChanged(object? sender, NotifyCollectionChangedEventArgs args) => RefreshExcludedPackages();

    private void RefreshExcludedPackages() =>
        ExcludedPackages = [.. Source.Packages.Where(PackData.Options.Excludes).Select(x => x.Pref).Distinct()];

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
        nameof(IsPatchesWarningVisible), nameof(Result))]
    public partial ExportOptionModel? SelectedOption { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAuthorVisible), nameof(IsVersionVisible), nameof(IsOfflineModeVisible), nameof(Result))]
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
            var label = SelectedOption switch
            {
                NativeExportOptionModel => "trident",
                ExternalExportOptionModel => SelectedFormat?.Label,
                _ => null
            };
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
        string Version);
}
