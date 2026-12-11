using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using TridentCore.Abstractions;

namespace Polymerium.Avalonia.Controls;

[PseudoClasses(":compact")]
public class InstanceEntryButton : Button
{
    public static readonly StyledProperty<InstanceState> StateProperty =
        AvaloniaProperty.Register<InstanceEntryButton, InstanceState>(nameof(State));

    public static readonly StyledProperty<bool> IsCompactProperty =
        AvaloniaProperty.Register<InstanceEntryButton, bool>(nameof(IsCompact));

    public InstanceState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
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
