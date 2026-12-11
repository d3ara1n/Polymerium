using System.Collections.Generic;

namespace Polymerium.Avalonia.Models;

public class CommandPaletteGroupModel(
    CommandPaletteCategory category,
    IReadOnlyList<CommandPaletteItemModel> items)
{
    public CommandPaletteCategory Category { get; } = category;

    public IReadOnlyList<CommandPaletteItemModel> Items { get; } = items;
}
