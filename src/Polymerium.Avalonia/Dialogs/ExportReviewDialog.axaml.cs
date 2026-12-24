using Huskui.Avalonia.Controls;
using TridentCore.Abstractions.Exporters;

namespace Polymerium.Avalonia.Dialogs;

public partial class ExportReviewDialog : Dialog
{
    public ExportReviewDialog() => InitializeComponent();

    protected override bool ValidateResult(object? result) => result is ExportManifest;
}
