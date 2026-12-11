using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Polymerium.Avalonia.Facilities;

namespace Polymerium.Avalonia.Models;

public partial class WorkspaceChangeModel : ModelBase
{
    #region Reactive

    [ObservableProperty]
    public partial WorkspaceChangeKind Kind { get; set; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    [ObservableProperty]
    public partial bool IsIgnored { get; set; }

    #endregion

    #region Direct

    public required string RelativePath { get; set; }
    public required string DirectoryPath { get; set; }
    public required string FileName { get; set; }
    public required string LivePath { get; set; }
    public required string ImportPath { get; set; }
    public required string FileType { get; set; }
    public required long FileSizeRaw { get; set; }
    public required long ImportFileSizeRaw { get; set; }
    public required DateTime FileLastModifiedRaw { get; set; }
    public required DateTime ImportLastModifiedRaw { get; set; }
    public string? MatchedIgnorePattern { get; set; }

    #endregion
}
