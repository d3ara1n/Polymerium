using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Huskui.Avalonia.Models;
using Polymerium.Avalonia.DialogModels;
using Polymerium.Avalonia.Dialogs;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;
using TridentCore.Abstractions.Exporters;
using TridentCore.Abstractions.Extensions;
using TridentCore.Abstractions.FileModels;
using TridentCore.Abstractions.Utilities;
using TridentCore.Core.Exceptions;
using TridentCore.Core.Exporters;
using TridentCore.Core.Services;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.Services;

public sealed class ModpackExportService(
    ExporterAgent exporter,
    InstanceManager instances,
    InstanceSessionService sessions,
    ModpackReleaseService releases,
    PersistenceService persistence,
    OverlayService overlays,
    NotificationService notifications)
{
    public static bool BlocksExport(InstanceState state) => state is InstanceState.Deploying or InstanceState.Updating;

    public async Task ExportAsync(InstanceSession session, CancellationToken token)
    {
        if (token.IsCancellationRequested || session.IsExporting || session.LastBuild?.Stage is not null
            || !CanExport(session)) return;

        session.IsExporting = true;
        try
        {
            await ExportCoreAsync(session, token);
        }
        finally
        {
            session.IsExporting = false;
        }
    }

    private async Task ExportCoreAsync(InstanceSession session, CancellationToken token)
    {
        var key = session.Key;
        var language = LanguageManager.Instance;
        PackExportSettings settings;
        try
        {
            settings = await exporter.ReadSettingsAsync(key);
        }
        catch (Exception ex)
        {
            notifications.PopMessage(ex, language.MainWindow_ReadPackConfigDangerNotificationTitle.Current(),
                GrowlLevel.Warning, ThumbnailHelper.ForInstance(key));
            return;
        }

        var patchIndex = await PatchStorageHelper.ReadIndexAsync(key);
        if (token.IsCancellationRequested || !CanExport(session)) return;

        var source = exporter.CaptureSource(key);
        var profile = source.CopyProfile();
        var release = releases.GetDefaults(profile);
        var loaderLabel = LoaderHelper.ToDisplayLabel(profile.Setup.Loader);
        var dialog = overlays.CreateDialog<ModpackExporterDialog>(
            new ModpackExporterDialogModel.Parameter(key, profile.Name, settings,
                [.. profile.Setup.Packages.SelectMany(x => x.Tags).Distinct().OrderBy(x => x)],
                [.. profile.Setup.Packages], loaderLabel, patchIndex.Import.Count > 0,
                release.Name, release.Author, release.Version, new Dictionary<string, object>(profile.Overrides)));
        if (!await overlays.PopDialogAsync(dialog) || dialog.ConfirmedResult is not { } model
            || token.IsCancellationRequested || !CanExport(session))
        {
            return;
        }

        ExportPlan plan;
        using (notifications.PopProgress(model.Name, language.ExportReviewDialog_Preparing.Current(),
                   thumbnail: ThumbnailHelper.ForInstance(key)))
        {
            plan = await Task.Run(() => exporter.PrepareAsync(source, model.Options, model.SelectedExporterLabel,
                model.Name, model.Author, model.Version, copy =>
                {
                    copy.SetOverride(Profile.OVERRIDE_MODPACK_NAME, model.Name);
                    copy.SetOverride(Profile.OVERRIDE_MODPACK_AUTHOR, model.Author);
                    copy.SetOverride(Profile.OVERRIDE_MODPACK_VERSION, model.Version);
                    PurifyRecipeGroups(copy);
                }));
        }

        if (token.IsCancellationRequested || !CanExport(session)) return;
        var review = overlays.CreateDialog<ExportReviewDialog>(plan.Manifest);
        if (!await overlays.PopDialogAsync(review) || token.IsCancellationRequested) return;

        using var destination = await PickOutputAsync(plan.Manifest, false);
        if (destination is null || token.IsCancellationRequested || !CanExport(session)) return;
        using var progress = notifications.PopProgress(model.Name,
            language.MainWindow_ExportModpackProgressingNotificationMessage.Current(), thumbnail: ThumbnailHelper.ForInstance(key));
        var path = destination.TryGetLocalPath();
        var receipt = path is not null
            ? await Task.Run(() => plan.SaveAsync(path))
            : await SaveToProviderAsync(plan, destination);
        session.LastBuild = new(receipt, path);
        notifications.PopMessage(path ?? destination.Name, language.MainWindow_ExportModpackSuccessNotificationTitle.Current(),
            thumbnail: ThumbnailHelper.ForInstance(key));
    }

    private bool CanExport(InstanceSession session)
    {
        if (!sessions.TryGetProfile(session, out _))
        {
            throw new ExportChangedException("profile.json");
        }

        if (instances.ActivityOf(session.Key) is not { IsCompleted: false } activity || !BlocksExport(activity.Kind))
        {
            return true;
        }

        notifications.PopMessage(LanguageManager.Instance.StudioBuildPage_ExportBlockedText.Current(),
            LanguageManager.Instance.StudioBuildPage_Title.Current(), GrowlLevel.Warning);
        return false;
    }

    private static async Task<IStorageFile?> PickOutputAsync(ExportManifest manifest, bool receipt)
    {
        var storage = TopLevelHelper.GetTopLevel().StorageProvider;
        if (!storage.CanSave) return null;
        var stem = FileHelper.Sanitize($"{manifest.Name}.{manifest.Version}");
        return await storage.SaveFilePickerAsync(new()
        {
            SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads),
            SuggestedFileName = receipt ? $"{stem}.build.json" : $"{stem}.zip",
            DefaultExtension = receipt ? "json" : "zip",
            FileTypeChoices = receipt
                ? [new("JSON") { Patterns = ["*.json"] }]
                : [new(LanguageManager.Instance.Shared_ZipArchiveFileTypeText.Current()) { Patterns = ["*.zip"] }]
        });
    }

    // Providers without a filesystem path must not open the destination until verification succeeds.
    private static async Task<ExportReceipt> SaveToProviderAsync(ExportPlan plan, IStorageFile destination)
    {
        var staging = Path.Combine(PathDef.Default.PrivateCacheDirectory(), $"{Guid.NewGuid():N}.zip");
        try
        {
            var receipt = await Task.Run(() => plan.SaveAsync(staging));
            await using var reader = File.OpenRead(staging);
            await using var writer = await destination.OpenWriteAsync();
            if (writer.CanSeek) writer.SetLength(0);
            await reader.CopyToAsync(writer);
            return receipt;
        }
        finally
        {
            File.Delete(staging);
        }
    }

    public static async Task SaveReceiptAsync(ExportReceipt receipt)
    {
        using var destination = await PickOutputAsync(receipt.Manifest, true);
        if (destination is null) return;
        if (!destination.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(LanguageManager.Instance.StudioBuildPage_ReceiptExtension.Current());
        }

        await using var stream = await destination.OpenWriteAsync();
        if (stream.CanSeek) stream.SetLength(0);
        await JsonSerializer.SerializeAsync(stream, receipt, FileHelper.SerializerOptions);
    }

    // WARNING: recipe 是宿主本地概念（配方数据不随包分发），导出前统一净化为 collection 分组，
    //  消费者侧以同名集合呈现而非悬空的 recipe 引用。
    private void PurifyRecipeGroups(Profile profile)
    {
        string Map(string? source)
        {
            if (source is null || !RecipeHelper.TryGetId(source, out var id))
            {
                return source!;
            }

            return CollectionHelper.ToUri(persistence.GetRecipe(id)?.Name ?? id);
        }

        foreach (var entry in profile.Setup.Packages)
        {
            entry.Source = Map(entry.Source);
        }

        var orders = profile.Setup.SourceOrders;
        for (var i = 0; i < orders.Count; i++)
        {
            orders[i] = Map(orders[i]);
        }
    }
}
