using Polymerium.Avalonia.Controls;

namespace Polymerium.Avalonia.Pages;

public partial class PlayPage : InstanceEnvironmentPage
{
    public PlayPage()
    {
        InitializeComponent();
        InitializeNavigation(Sections, ContentFrame);
    }
}
