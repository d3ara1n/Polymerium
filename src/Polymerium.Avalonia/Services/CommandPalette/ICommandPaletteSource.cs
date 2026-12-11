using System.Collections.Generic;
using Polymerium.Avalonia.Models;

namespace Polymerium.Avalonia.Services.CommandPalette;

public interface ICommandPaletteSource
{
    int Order { get; }

    CommandPaletteCategory Category { get; }

    IReadOnlyList<CommandPaletteItemModel> Collect();
}
