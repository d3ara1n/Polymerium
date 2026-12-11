using System;
using Polymerium.Avalonia.Facilities;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.Models;

public class ImportBrowserEntryModel : ModelBase
{
    public required string Name { get; set; }

    public required string RelativePath { get; set; }

    public required string FullPath { get; set; }

    public required bool IsDirectory { get; set; }

    public required WorkspaceService.LayerKind Layer { get; set; }

    public required bool HasKeepMarker { get; set; }

    public required WorkspaceService.LayerSyncStatus SyncStatus { get; set; }

    public required string FileType { get; set; }

    public required long FileSizeRaw { get; set; }

    public required DateTime FileLastModifiedRaw { get; set; }
}
