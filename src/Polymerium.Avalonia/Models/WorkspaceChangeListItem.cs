using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using Polymerium.Avalonia.Facilities;

namespace Polymerium.Avalonia.Models;

public abstract partial class WorkspaceChangeListItem : ModelBase
{
    public sealed partial class FolderGroup : WorkspaceChangeListItem
    {
        public required string DirectoryPath { get; init; }
        public required int FileCount { get; init; }
        public required IReadOnlyList<WorkspaceChangeModel> Children { get; init; }

        [ObservableProperty]
        public partial bool IsExpanded { get; set; } = true;

        [ObservableProperty]
        public partial bool? IsAllChecked { get; set; } = false;
    }

    public sealed partial class FileItem : WorkspaceChangeListItem
    {
        public required WorkspaceChangeModel Change { get; init; }
        public required bool IsIndented { get; init; }
    }
}
