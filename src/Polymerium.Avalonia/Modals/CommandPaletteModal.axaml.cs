using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Huskui.Avalonia.Controls;
using Polymerium.Avalonia.ModalModels;
using Polymerium.Avalonia.Models;

namespace Polymerium.Avalonia.Modals;

public partial class CommandPaletteModal : Modal
{
    public CommandPaletteModal()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        Dispatcher.UIThread.Post(() => SearchBox.Focus());
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == DataContextProperty)
        {
            if (change.OldValue is CommandPaletteModalModel oldVm)
            {
                oldVm.SelectionChanged -= OnSelectionChanged;
            }

            if (change.NewValue is CommandPaletteModalModel newVm)
            {
                newVm.DismissHandler = Dismiss;
                newVm.SelectionChanged += OnSelectionChanged;
            }
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not CommandPaletteModalModel vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down:
                vm.MoveSelection(1);
                e.Handled = true;
                break;
            case Key.Up:
                vm.MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                vm.ExecuteSelectedCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                Dismiss();
                e.Handled = true;
                break;
        }
    }

    private void OnSelectionChanged(CommandPaletteItemModel item) =>
        Dispatcher.UIThread.Post(() =>
        {
            var visual = ResultsScrollViewer
                        .GetVisualDescendants()
                        .OfType<Button>()
                        .FirstOrDefault(b => ReferenceEquals(b.DataContext, item));
            visual?.BringIntoView();
        });
}
