using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Polymerium.Avalonia.Models;

namespace Polymerium.Avalonia.Components;

public partial class WorkspacePreviewHost : UserControl
{
    public static readonly StyledProperty<WorkspacePreviewResult?> PreviewProperty =
        AvaloniaProperty.Register<WorkspacePreviewHost, WorkspacePreviewResult?>(nameof(Preview));

    public static readonly StyledProperty<bool> IsLoadingProperty =
        AvaloniaProperty.Register<WorkspacePreviewHost, bool>(nameof(IsLoading));

    public static readonly StyledProperty<ICommand?> ForceLoadCommandProperty =
        AvaloniaProperty.Register<WorkspacePreviewHost, ICommand?>(nameof(ForceLoadCommand));

    public WorkspacePreviewHost() => InitializeComponent();

    public WorkspacePreviewResult? Preview
    {
        get => GetValue(PreviewProperty);
        set => SetValue(PreviewProperty, value);
    }

    public bool IsLoading
    {
        get => GetValue(IsLoadingProperty);
        set => SetValue(IsLoadingProperty, value);
    }

    public ICommand? ForceLoadCommand
    {
        get => GetValue(ForceLoadCommandProperty);
        set => SetValue(ForceLoadCommandProperty, value);
    }
}
