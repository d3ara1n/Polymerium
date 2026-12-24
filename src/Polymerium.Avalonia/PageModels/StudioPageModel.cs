using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using FluentIcons.Common;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Dialogs;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Pages;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Widgets;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.PageModels;

public partial class StudioPageModel(
    IViewContext<InstanceEnvironmentPageModel.Parameter> context,
    WidgetHostService widgetHost,
    InstanceService instanceService,
    InstanceSessionService sessions,
    InstanceManager instanceManager,
    OverlayService overlayService)
    : InstanceEnvironmentPageModel(context, widgetHost,
    [
        new(typeof(StudioOverviewPage), Symbol.Home, nameof(LanguageManager.Keys.StudioPage_Overview)),
        new(typeof(InstanceSetupPage), Symbol.Apps, nameof(LanguageManager.Keys.StudioPage_Packages)),
        new(typeof(StudioWorkspacePage), Symbol.ArrowSyncCircle, nameof(LanguageManager.Keys.StudioPage_Workspace)),
        new(typeof(StudioBuildPage), Symbol.FolderZip, nameof(LanguageManager.Keys.StudioPage_Build))
    ], typeof(DevelopmentOverviewWidget), typeof(DeveloperToolboxWidget))
{
    [RelayCommand]
    private void ToggleSidebar() => Session.IsStudioSidebarExpanded = !Session.IsStudioSidebarExpanded;

    [RelayCommand]
    private void Run() => StartRun(null);

    [RelayCommand]
    private async Task ConfigureRunAsync()
    {
        if (!sessions.TryGetProfile(Session, out _) || instanceManager.IsInUse(Session.Key))
        {
            return;
        }

        var dialog = overlayService.CreateDialog<StudioRunDialog>(Session.Key);
        if (await overlayService.PopDialogAsync(dialog) && dialog.Result is StudioRunOptions options)
        {
            StartRun(options);
        }
    }

    private void StartRun(StudioRunOptions? options)
    {
        if (sessions.TryGetProfile(Session, out _) && !instanceManager.IsInUse(Session.Key)
            && instanceService.TryLaunchManaged(Session.Key, options))
        {
            Session.IsStudioLogOpen = true;
        }
    }
}
