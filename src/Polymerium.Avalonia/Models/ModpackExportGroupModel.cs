using System.Collections.Generic;

namespace Polymerium.Avalonia.Models;

public sealed record ModpackExportGroupModel(string LabelKey, IReadOnlyList<string> References, string? WarningKey = null);
