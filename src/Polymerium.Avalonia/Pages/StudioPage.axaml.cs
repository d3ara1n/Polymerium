using System.Windows.Input;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Huskui.Avalonia.Mvvm.Activation;
using Microsoft.Extensions.DependencyInjection;
using Polymerium.Avalonia.Controls;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.PageModels;

namespace Polymerium.Avalonia.Pages;

public partial class StudioPage : InstanceEnvironmentPage
{
    public ICommand ReviewChangeCommand { get; }
    public ICommand ReviewUntrackedCommand { get; }

    public StudioPage()
    {
        ReviewChangeCommand = new RelayCommand<string>(path => Review(WorkspaceViewMode.Changes, path));
        ReviewUntrackedCommand = new RelayCommand(() => Review(WorkspaceViewMode.Untracked));
        InitializeComponent();
        InitializeNavigation(Sections, ContentFrame);
        LogToggle.IsCheckedChanged += (_, _) =>
        {
            if (DataContext is not StudioPageModel model || Design.IsDesignMode)
            {
                return;
            }

            var open = LogToggle.IsChecked == true;
            Layout.RowDefinitions[2].Height = open ? new GridLength(2, GridUnitType.Star) : new GridLength(0);
            LogHost.Content = open
                ? Program.Services!.GetRequiredService<IViewActivator>().Activate(
                    typeof(InstanceDashboardPage), new InstanceDashboardPageModel.LogPanelContext(model.Context))
                : null;
        };
    }

    private void Review(WorkspaceViewMode mode, string? relativePath = null)
    {
        if (DataContext is StudioPageModel model)
        {
            NavigateTo(typeof(StudioWorkspacePage), new StudioWorkspacePageModel.ReviewContext(model.Context, mode, relativePath));
        }
    }
}
