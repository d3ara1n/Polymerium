using CommunityToolkit.Mvvm.ComponentModel;
using Polymerium.Avalonia.Facilities;

namespace Polymerium.Avalonia.Models;

public partial class ModpackReleaseDraft : ModelBase
{
    public required object? OriginalName { get; init; }
    public required object? OriginalAuthor { get; init; }
    public required object? OriginalVersion { get; init; }

    [ObservableProperty]
    public partial string? Name { get; set; }

    [ObservableProperty]
    public partial string? Author { get; set; }

    [ObservableProperty]
    public partial string? Version { get; set; }
}
