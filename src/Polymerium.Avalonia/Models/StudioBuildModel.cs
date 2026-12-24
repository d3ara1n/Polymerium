using CommunityToolkit.Mvvm.ComponentModel;
using Polymerium.Avalonia.Facilities;
using TridentCore.Abstractions.Exporters;

namespace Polymerium.Avalonia.Models;

public partial class StudioBuildModel(ExportReceipt receipt, string? archivePath) : ModelBase
{
    public string? ArchivePath { get; } = archivePath;

    [ObservableProperty]
    public partial ExportReceipt Receipt { get; set; } = receipt;

    [ObservableProperty]
    public partial ExportValidation.ValidationStage? Stage { get; set; }

    [ObservableProperty]
    public partial string? Failure { get; set; }

    [ObservableProperty]
    public partial string? RetainedDirectory { get; set; }
}
