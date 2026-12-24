using FluentIcons.Common;
using Huskui.Avalonia.Mvvm.Activation;
using Polymerium.Avalonia.Pages;
using Polymerium.Avalonia.Services;
using Polymerium.Avalonia.Widgets;

namespace Polymerium.Avalonia.PageModels;

public class PlayPageModel(IViewContext<InstanceEnvironmentPageModel.Parameter> context, WidgetHostService widgetHost)
    : InstanceEnvironmentPageModel(context, widgetHost,
    [
        new(typeof(PlayHomePage), Symbol.Home, nameof(LanguageManager.Keys.InstancePage_HomePageText)),
        new(typeof(InstanceSetupPage), Symbol.Apps, nameof(LanguageManager.Keys.InstancePage_SetupPageText)),
        new(typeof(PlayFilesPage), Symbol.DocumentFolder, nameof(LanguageManager.Keys.InstancePage_FilesPageText)),
        new(typeof(InstanceDashboardPage), Symbol.PulseSquare, nameof(LanguageManager.Keys.InstancePage_DashboardPageText)),
        new(typeof(PlayActivitiesPage), Symbol.DataArea, nameof(LanguageManager.Keys.InstancePage_StatisticsPageText)),
        new(typeof(PlayWidgetsPage), Symbol.AppFolder, nameof(LanguageManager.Keys.InstancePage_WidgetsPageText)),
        new(typeof(InstanceStoragePage), Symbol.ChartMultiple, nameof(LanguageManager.Keys.InstancePage_StoragePageText)),
        new(typeof(InstancePropertiesPage), Symbol.Wrench, nameof(LanguageManager.Keys.InstancePage_PropertiesPageText))
    ], typeof(NoteWidget), typeof(NetworkCheckerWidget));
