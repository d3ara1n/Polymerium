using System;
using System.Collections.Generic;
using FluentIcons.Common;
using Polymerium.Avalonia.Models;
using Polymerium.Avalonia.Pages;

namespace Polymerium.Avalonia.Services.CommandPalette;

public class PageCommandPaletteSource(NavigationService navigationService) : ICommandPaletteSource
{
    public int Order => 20;

    public CommandPaletteCategory Category => CommandPaletteCategory.Pages;

    public IReadOnlyList<CommandPaletteItemModel> Collect()
    {
        var modKey = OperatingSystem.IsMacOS() ? "⌘" : "Ctrl+";
        return
        [
            new("page:home",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MainWindow_HomeButtonText.Current(),
                Symbol.Home,
                () => navigationService.Navigate<LandingPage>(),
                keywords: ["home", "landing", "dashboard", "主页", "首页"]),
            new("page:marketplace",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MainWindow_MarketplaceButtonText.Current(),
                Symbol.Gift,
                () => navigationService.Navigate<MarketplacePortalPage>(),
                LanguageManager.Instance.MainWindow_MarketplaceButtonSubText.Current(),
                keywords: ["marketplace", "discover", "store", "modrinth", "curseforge", "市场", "发现"]),
            new("page:modpacks",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MarketplacePortalPage_ModpacksEntryTitle.Current(),
                Symbol.BoxMultiple,
                () => navigationService.Navigate<MarketplaceModpacksPage>(),
                LanguageManager.Instance.MarketplacePortalPage_ModpacksEntryDescription.Current(),
                keywords: ["modpacks", "packs", "marketplace", "整合包"]),
            new("page:instances",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MainWindow_InstancesButtonText.Current(),
                Symbol.Apps,
                () => navigationService.Navigate<InstancesPage>(),
                keywords: ["instances", "profiles", "games", "实例", "游戏"]),
            new("page:new-instance",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MainWindow_NewInstanceButtonText.Current(),
                Symbol.AddStarburst,
                () => navigationService.Navigate<NewInstancePage>(),
                shortcutHint: $"{modKey}N",
                keywords: ["new", "create", "import", "install", "instance", "新建", "创建", "导入"]),
            new("page:recipes",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MainWindow_RecipesButtonText.Current(),
                Symbol.ListBar,
                () => navigationService.Navigate<RecipesPage>(),
                keywords: ["recipes", "lists", "collections", "清单", "合集"]),
            new("page:accounts",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MainWindow_AccountButtonText.Current(),
                Symbol.People,
                () => navigationService.Navigate<AccountsPage>(),
                keywords: ["accounts", "users", "login", "microsoft", "authlib", "offline", "账号", "账户", "登录"]),
            new("page:storage",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MaintenanceStoragePage_Title.Current(),
                Symbol.HardDrive,
                () => navigationService.Navigate<MaintenanceStoragePage>(),
                keywords: ["storage", "cache", "maintenance", "cleanup", "gc", "存储", "缓存", "维护", "清理"]),
            new("page:settings",
                CommandPaletteCategory.Pages,
                LanguageManager.Instance.MainWindow_SettingsButtonText.Current(),
                Symbol.Settings,
                () => navigationService.Navigate<SettingsPage>(),
                shortcutHint: $"{modKey},",
                keywords: ["settings", "preferences", "config", "options", "java", "theme", "proxy", "language", "设置", "偏好", "配置"])
        ];
    }
}
