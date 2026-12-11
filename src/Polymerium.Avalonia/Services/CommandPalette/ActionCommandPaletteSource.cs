using System;
using System.Collections.Generic;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using FluentIcons.Common;
using Huskui.Avalonia.Models;
using Polymerium.Avalonia.Modals;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Sidebars;
using Polymerium.Avalonia.Utilities;
using TridentCore.Abstractions;

namespace Polymerium.Avalonia.Services.CommandPalette;

public class ActionCommandPaletteSource(
    OverlayService overlayService,
    NotificationService notificationService,
    UpdateService updateService) : ICommandPaletteSource
{
    public int Order => 40;

    public CommandPaletteCategory Category => CommandPaletteCategory.Actions;

    public IReadOnlyList<CommandPaletteItemModel> Collect()
    {
        var items = new List<CommandPaletteItemModel>
        {
            new("action:notifications",
                CommandPaletteCategory.Actions,
                LanguageManager.Instance.NotificationSidebar_NotificationsLabelText.Current(),
                Symbol.Alert,
                () => overlayService.PopSidebar<NotificationSidebar>(),
                keywords: ["notifications", "alerts", "messages", "inbox", "通知", "消息"]),
            new("action:open-data-folder",
                CommandPaletteCategory.Actions,
                LanguageManager.Instance.CommandPalette_OpenDataFolderTitle.Current(),
                Symbol.FolderOpen,
                () => _ = TopLevelHelper.LaunchDirectoryInfoAsync(
                    TopLevelHelper.GetTopLevel(),
                    new DirectoryInfo(PathDef.Default.PrivateDataDirectory()),
                    LanguageManager.Instance.CommandPalette_OpenDataFolderDangerNotificationTitle.Current(),
                    notificationService),
                keywords: ["folder", "data", "directory", "files", "explorer", "目录", "数据", "文件夹"]),
            new("action:fullscreen",
                CommandPaletteCategory.Actions,
                LanguageManager.Instance.AppMenu_FullScreenText.Current(),
                Symbol.FullScreenMaximize,
                ToggleFullScreen,
                shortcutHint: "F11",
                keywords: ["fullscreen", "window", "maximize", "全屏"])
        };

        if (updateService.CanCheckUpdate)
        {
            items.Add(new("action:check-updates",
                          CommandPaletteCategory.Actions,
                          LanguageManager.Instance.AppMenu_CheckForUpdatesText.Current(),
                          Symbol.ArrowSync,
                          () => _ = CheckForUpdatesAsync(),
                          keywords: ["update", "upgrade", "version", "release", "检查更新", "升级"]));
        }

        items.Add(new("action:feedback",
                      CommandPaletteCategory.Actions,
                      LanguageManager.Instance.AppMenu_FeedbackText.Current(),
                      Symbol.ChatHelp,
                      () => overlayService.PopModal<FeedbackModal>("command-palette"),
                      keywords: ["feedback", "bug", "issue", "report", "反馈", "问题"]));

        items.Add(new("action:about",
                      CommandPaletteCategory.Actions,
                      LanguageManager.Instance.AppMenu_AboutText.Current(),
                      Symbol.Info,
                      () => overlayService.PopModal(new AboutModal()),
                      keywords: ["about", "version", "info", "license", "关于", "版本"]));

        return items;
    }

    private static void ToggleFullScreen()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
            {
                MainWindow: Window window
            })
        {
            window.WindowState = window.WindowState == WindowState.FullScreen
                                     ? WindowState.Normal
                                     : WindowState.FullScreen;
        }
    }

    private async System.Threading.Tasks.Task CheckForUpdatesAsync()
    {
        try
        {
            await updateService.CheckUpdateAsync();
            switch (updateService.UpdateState)
            {
                case AppUpdateState.Found when updateService.CurrentUpdate is { } update:
                    notificationService.PopMessage(
                        string.Format(LanguageManager.Instance.MainWindow_UpdateFoundNotificationMessage.Current(),
                                      update.Version),
                        LanguageManager.Instance.MainWindow_UpdateFoundNotificationTitle.Current(),
                        GrowlLevel.Success);
                    break;
                case AppUpdateState.Latest:
                    notificationService.PopMessage(
                        LanguageManager.Instance.MainWindow_UpdateLatestNotificationMessage.Current(),
                        LanguageManager.Instance.MainWindow_UpdateLatestNotificationTitle.Current());
                    break;
            }
        }
        catch (Exception ex)
        {
            notificationService.PopMessage(
                ex,
                LanguageManager.Instance.MainWindow_CheckForUpdatesDangerNotificationTitle.Current());
        }
    }
}
