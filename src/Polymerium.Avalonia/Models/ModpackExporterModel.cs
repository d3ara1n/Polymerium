using TridentCore.Abstractions.FileModels;

namespace Polymerium.Avalonia.Models;

public sealed record ModpackExporterModel(
    string Key,
    string SelectedExporterLabel,
    string Name,
    string Author,
    string Version,
    PackData Options);
