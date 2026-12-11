using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Polymerium.Avalonia.Facilities;

namespace Polymerium.Avalonia.Models;

public partial class WorkspaceUntrackedModel : ModelBase
{
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public required string RelativePath { get; set; }
    public required string DirectoryPath { get; set; }
    public required string FileName { get; set; }
    public required string LivePath { get; set; }
    public required string FileType { get; set; }
    public required long FileSizeRaw { get; set; }
    public required DateTime FileLastModifiedRaw { get; set; }
    public required string TopDirectory { get; set; }
}
