using System.Collections.Generic;
using System.Linq;
using FluentIcons.Common;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Pages;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions.Utilities;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.Services.CommandPalette;

public class InstanceCommandPaletteSource(
    ProfileManager profileManager,
    PersistenceService persistenceService,
    NavigationService navigationService) : ICommandPaletteSource
{
    public int Order => 10;

    public CommandPaletteCategory Category => CommandPaletteCategory.Instances;

    public IReadOnlyList<CommandPaletteItemModel> Collect()
    {
        var pinned = persistenceService.GetPinnedInstanceKeys().ToHashSet();
        var items = new List<(bool IsPinned, CommandPaletteItemModel Item)>();

        foreach (var (key, profile) in profileManager.Profiles)
        {
            string? loaderLabel = null;
            if (profile.Setup.Loader is not null && LoaderHelper.TryParse(profile.Setup.Loader, out var loader))
            {
                loaderLabel = LoaderHelper.ToDisplayLabel(loader.Identity, loader.Version);
            }

            var subtitle = loaderLabel is not null
                               ? $"{profile.Setup.Version} · {loaderLabel}"
                               : profile.Setup.Version;

            var keywords = new List<string> { key, profile.Setup.Version };
            if (loaderLabel is not null)
            {
                keywords.Add(loaderLabel);
            }

            keywords.AddRange(persistenceService.GetInstanceTags(key));

            var capturedKey = key;
            var thumbnail = ThumbnailHelper.ForInstance(key);
            items.Add((pinned.Contains(key),
                       new($"instance:{key}",
                           CommandPaletteCategory.Instances,
                           profile.Name,
                           Symbol.Cube,
                           () => navigationService.OpenPlay(capturedKey),
                           subtitle,
                           thumbnail,
                           keywords: keywords)));

            items.Add((pinned.Contains(key),
                       new($"studio:{key}", Category,
                           $"{profile.Name} · {LanguageManager.Instance.StudioPage_OpenMenu.Current()}",
                           Symbol.Wrench,
                           () => navigationService.OpenStudio(capturedKey),
                           subtitle, thumbnail, keywords: keywords, searchOnly: true)));
            items.Add((pinned.Contains(key),
                       new($"build:{key}", Category,
                           $"{profile.Name} · {LanguageManager.Instance.StudioPage_Build.Current()}",
                           Symbol.FolderZip,
                           () => navigationService.OpenStudio(capturedKey, typeof(StudioBuildPage)),
                           subtitle, thumbnail, keywords: [.. keywords, "Studio", "build", "export", "构建", "导出"], searchOnly: true)));
        }

        return items
              .OrderByDescending(x => x.IsPinned)
              .ThenBy(x => x.Item.Title, System.StringComparer.CurrentCultureIgnoreCase)
              .Select(x => x.Item)
              .ToList();
    }
}
