using Huskui.Avalonia.Controls;
using Polymerium.Avalonia.Models;

namespace Polymerium.Avalonia.Dialogs;

public partial class StudioRunDialog : Dialog
{
    public StudioRunDialog() => InitializeComponent();

    protected override bool ValidateResult(object? result) => result is StudioRunOptions;
}
