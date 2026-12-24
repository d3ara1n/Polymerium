using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Huskui.Avalonia.Models;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Utilities;
using TridentCore.Core.Services;
using static TridentCore.Abstractions.Exporters.ExportValidation;

namespace Polymerium.Avalonia.Services;

public sealed class ModpackValidationService(
    InstanceManager instances,
    InstanceSessionService sessions,
    OverlayService overlays,
    NotificationService notifications)
{
    // A validation belongs to the build, not the page that started it.
    private readonly Dictionary<StudioBuildModel, CancellationTokenSource> _active = [];

    public void Cancel(StudioBuildModel build)
    {
        if (_active.TryGetValue(build, out var source)) source.Cancel();
    }

    public async Task ValidateAsync(InstanceSession session, ValidationLevel level, CancellationToken viewToken)
    {
        if (session.LastBuild is not { Stage: null } build || session.IsExporting
            || viewToken.IsCancellationRequested || !sessions.TryGetProfile(session, out _)) return;

        var language = LanguageManager.Instance;
        var prompt = level switch
        {
            ValidationLevel.Import => language.StudioValidation_ImportPrompt.Current(),
            ValidationLevel.Deploy => language.StudioValidation_DeployPrompt.Current(),
            ValidationLevel.Launch => language.StudioValidation_LaunchPrompt.Current(),
            _ => throw new ArgumentOutOfRangeException(nameof(level))
        };
        if (!await overlays.RequestConfirmationAsync(prompt, language.StudioValidation_Title.Current())
            || viewToken.IsCancellationRequested || build != session.LastBuild) return;

        var local = build.ArchivePath;
        var needsPicker = !File.Exists(local);
        using var picked = needsPicker ? await PickArchiveAsync() : null;
        if (needsPicker && picked is null) return;
        if (viewToken.IsCancellationRequested || build != session.LastBuild || session.IsExporting
            || build.Stage is not null || !sessions.TryGetProfile(session, out _))
        {
            return;
        }

        using var source = new CancellationTokenSource();
        _active.Add(build, source);
        build.Stage = ValidationStage.Checking;
        try
        {
            var progress = new Progress<ValidationStage>(step =>
            {
                if (_active.GetValueOrDefault(build) == source) build.Stage = step;
            });
            await using var stream = picked is null ? File.OpenRead(local!) : await picked.OpenReadAsync();
            var run = await Task.Run(() => instances.ValidateExportAsync(stream, build.Receipt, level, progress, source.Token));
            build.Receipt = build.Receipt with { Validation = run.Result };
            build.Failure = run.Error?.GetBaseException().Message;
            build.RetainedDirectory = run.RetainedDirectory;

            var severity = run.Result.Outcome switch
            {
                ValidationOutcome.Failed or ValidationOutcome.Mismatch => GrowlLevel.Danger,
                ValidationOutcome.Cancelled or ValidationOutcome.Detached => GrowlLevel.Warning,
                _ => GrowlLevel.Success
            };
            notifications.PopMessage(build.Receipt.Manifest.Name,
                language.GetObservable($"ValidationOutcome_{run.Result.Outcome}")!.Current(), severity);
        }
        finally
        {
            _active.Remove(build);
            build.Stage = null;
        }
    }

    private static async Task<IStorageFile?> PickArchiveAsync()
    {
        var files = await TopLevelHelper.GetTopLevel().StorageProvider.OpenFilePickerAsync(new()
        {
            Title = LanguageManager.Instance.StudioValidation_PickArchive.Current(),
            AllowMultiple = false,
            FileTypeFilter = [new(LanguageManager.Instance.Shared_ZipArchiveFileTypeText.Current())
            {
                Patterns = ["*.zip", "*.mrpack"]
            }]
        });
        return files.FirstOrDefault();
    }
}
