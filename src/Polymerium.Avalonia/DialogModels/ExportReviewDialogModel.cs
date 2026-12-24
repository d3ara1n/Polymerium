using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Facilities;
using TridentCore.Abstractions.Exporters;

namespace Polymerium.Avalonia.DialogModels;

public partial class ExportReviewDialogModel : ViewModelBase
{
    public ExportReviewDialogModel(IViewContext<ExportManifest> context)
    {
        Manifest = context.GetRequiredParameter();
        TotalSize = Manifest.Entries.Sum(x => x.Size);
        HasPackageWarnings = Manifest.Packages.Any(x => x.Kind is ExportManifest.ExportPackageKind.ForeignIds
            or ExportManifest.ExportPackageKind.MissingIds or ExportManifest.ExportPackageKind.Shadowed);
    }

    public ExportManifest Manifest { get; }
    public long TotalSize { get; }
    public bool HasPackageWarnings { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Entries))]
    [NotifyPropertyChangedFor(nameof(Packages))]
    public partial string? Filter { get; set; }

    public IReadOnlyList<ExportManifest.Entry> Entries => string.IsNullOrWhiteSpace(Filter)
        ? Manifest.Entries
        : [.. Manifest.Entries.Where(x => x.Path.Contains(Filter, StringComparison.OrdinalIgnoreCase))];

    public IReadOnlyList<ExportManifest.Package> Packages => string.IsNullOrWhiteSpace(Filter)
        ? Manifest.Packages
        : [.. Manifest.Packages.Where(x => x.Pref.Contains(Filter, StringComparison.OrdinalIgnoreCase)
            || x.Target?.Contains(Filter, StringComparison.OrdinalIgnoreCase) == true)];
}
