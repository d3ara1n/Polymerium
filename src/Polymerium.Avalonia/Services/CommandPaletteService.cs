using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Polymerium.Avalonia.Modals;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Services.CommandPalette;
using Polymerium.Avalonia.Utilities;

namespace Polymerium.Avalonia.Services;

public class CommandPaletteService(
    IEnumerable<ICommandPaletteSource> sources,
    OverlayService overlayService)
{
    private const int DefaultInstanceLimit = 6;
    private const int DefaultRecipeLimit = 4;

    private readonly IReadOnlyList<ICommandPaletteSource> _sources = [.. sources.OrderBy(s => s.Order)];
    private Action? _dismissActive;

    public void Open()
    {
        if (_dismissActive is not null)
        {
            return;
        }

        overlayService.PopModal<CommandPaletteModal>();
    }

    public void Toggle()
    {
        if (_dismissActive is { } dismiss)
        {
            dismiss();
            return;
        }

        overlayService.PopModal<CommandPaletteModal>();
    }

    internal void RegisterActive(Action dismiss) => _dismissActive = dismiss;

    internal void UnregisterActive(Action dismiss)
    {
        if (_dismissActive == dismiss)
        {
            _dismissActive = null;
        }
    }

    public Task<IReadOnlyList<CommandPaletteItemModel>> CollectAsync(CancellationToken token) =>
        Task.Run<IReadOnlyList<CommandPaletteItemModel>>(() =>
            {
                var all = new List<CommandPaletteItemModel>();
                foreach (var source in _sources)
                {
                    token.ThrowIfCancellationRequested();
                    all.AddRange(source.Collect());
                }

                return all;
            },
            token);

    public IReadOnlyList<CommandPaletteGroupModel> FilterAndGroup(
        IReadOnlyList<CommandPaletteItemModel> all,
        string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return BuildDefaultGroups(all);
        }

        var tokens = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return BuildDefaultGroups(all);
        }

        var scored = new List<(CommandPaletteItemModel Item, int Score)>();
        foreach (var item in all)
        {
            var score = ScoreItem(item, tokens);
            if (score > 0)
            {
                scored.Add((item, score));
            }
        }

        var categoryOrder = _sources
                           .Select((s, index) => (s.Category, index))
                           .GroupBy(x => x.Category)
                           .ToDictionary(g => g.Key, g => g.First().index);

        return scored
              .GroupBy(x => x.Item.Category)
              .OrderByDescending(g => g.Max(x => x.Score))
              .ThenBy(g => categoryOrder.GetValueOrDefault(g.Key, int.MaxValue))
              .Select(g => new CommandPaletteGroupModel(
                          g.Key,
                          g.OrderByDescending(x => x.Score).Select(x => x.Item).ToList()))
              .ToList();
    }

    private IReadOnlyList<CommandPaletteGroupModel> BuildDefaultGroups(IReadOnlyList<CommandPaletteItemModel> all)
    {
        var groups = new List<CommandPaletteGroupModel>();
        foreach (var category in _sources.Select(s => s.Category).Distinct())
        {
            var items = all.Where(x => x.Category == category && !x.SearchOnly);
            items = category switch
            {
                CommandPaletteCategory.Instances => items.Take(DefaultInstanceLimit),
                CommandPaletteCategory.Recipes => items.Take(DefaultRecipeLimit),
                _ => items
            };
            var list = items.ToList();
            if (list.Count > 0)
            {
                groups.Add(new(category, list));
            }
        }

        return groups;
    }

    private static int ScoreItem(CommandPaletteItemModel item, string[] tokens)
    {
        var total = 0;
        foreach (var token in tokens)
        {
            var best = PinyinSearchHelper.MatchScore(item.Title, token) * 3;

            if (!string.IsNullOrEmpty(item.Subtitle))
            {
                best = Math.Max(best, PinyinSearchHelper.MatchScore(item.Subtitle, token));
            }

            foreach (var keyword in item.Keywords)
            {
                best = Math.Max(best, PinyinSearchHelper.MatchScore(keyword, token) * 2);
            }

            if (best == 0)
            {
                return 0;
            }

            total += best;
        }

        return total;
    }
}
