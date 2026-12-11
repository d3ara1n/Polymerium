using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using FluentIcons.Common;

namespace Polymerium.Avalonia.Controls;

[PseudoClasses(":compact")]
public class EmptyContainer : ContentControl
{
    public static readonly StyledProperty<Symbol> IconProperty =
        AvaloniaProperty.Register<EmptyContainer, Symbol>(nameof(Icon), Symbol.List);

    public static readonly StyledProperty<bool> IsEmptyProperty =
        AvaloniaProperty.Register<EmptyContainer, bool>(nameof(IsEmpty));

    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<EmptyContainer, string?>(nameof(Text));

    public static readonly StyledProperty<bool> IsCompactProperty =
        AvaloniaProperty.Register<EmptyContainer, bool>(nameof(IsCompact));

    public Symbol Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public bool IsEmpty
    {
        get => GetValue(IsEmptyProperty);
        set => SetValue(IsEmptyProperty, value);
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public bool IsCompact
    {
        get => GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCompactProperty)
        {
            PseudoClasses.Set(":compact", change.GetNewValue<bool>());
        }
    }
}
