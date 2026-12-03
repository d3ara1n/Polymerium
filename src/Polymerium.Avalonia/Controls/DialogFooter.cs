using Avalonia;
using Avalonia.Controls;
using Huskui.Avalonia.Controls;

namespace Polymerium.Avalonia.Controls;

public sealed class DialogFooter : AvaloniaObject
{
    private DialogFooter() { }

    public static readonly AttachedProperty<Control?> ContentProperty =
        AvaloniaProperty.RegisterAttached<DialogFooter, Dialog, Control?>("Content");

    public static Control? GetContent(Dialog dialog) => dialog.GetValue(ContentProperty);

    public static void SetContent(Dialog dialog, Control? value) => dialog.SetValue(ContentProperty, value);
}
