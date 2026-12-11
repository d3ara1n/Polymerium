using System;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Huskui.Avalonia.Controls;
using Huskui.Avalonia.Mvvm.Activation;
using Huskui.Avalonia.Mvvm.Mixins;
using Polymerium.Avalonia.Pages;
using Polymerium.Avalonia.Services;

namespace Polymerium.Avalonia;

public partial class MainWindow : AppWindow
{
    private const double CollapsedSidebarWidth = 68;

    public static readonly StyledProperty<bool> IsLeftPanelModeProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsLeftPanelMode));

    public static readonly StyledProperty<bool> IsSidebarCollapsedProperty =
        AvaloniaProperty.Register<MainWindow, bool>(nameof(IsSidebarCollapsed));

    public static readonly DirectProperty<MainWindow, bool> IsTitleBarVisibleProperty =
        AvaloniaProperty.RegisterDirect<MainWindow, bool>(nameof(IsTitleBarVisible),
                                                          o => o.IsTitleBarVisible,
                                                          (o, v) => o.IsTitleBarVisible = v);

    private ThemeService? _themeService;

    public MainWindow()
    {
        InitializeComponent();
        ApplySidebarLayout();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    public bool IsLeftPanelMode
    {
        get => GetValue(IsLeftPanelModeProperty);
        set => SetValue(IsLeftPanelModeProperty, value);
    }

    public bool IsSidebarCollapsed
    {
        get => GetValue(IsSidebarCollapsedProperty);
        set => SetValue(IsSidebarCollapsedProperty, value);
    }

    public bool IsTitleBarVisible
    {
        get;
        set => SetAndRaise(IsTitleBarVisibleProperty, ref field, value);
    }

    internal void SetFrameActivator(IViewActivator activator) => FrameActivationMixin.Install(Root, activator);

    internal void AttachTheme(ThemeService theme)
    {
        ApplyTheme(theme);
        _themeService = theme;
        theme.ThemeChanged += OnThemeChanged;
    }

    internal void DetachTheme()
    {
        if (_themeService is not null)
        {
            _themeService.ThemeChanged -= OnThemeChanged;
            _themeService = null;
        }
    }

    private void OnThemeChanged(object? sender, EventArgs _) => ApplyTheme(_themeService!);

    private void ApplyTheme(ThemeService theme)
    {
        if (Application.Current is App { Theme: { } appTheme })
        {
            appTheme.Accent = theme.Accent;
            appTheme.Gray = theme.Gray;
            appTheme.Corner = theme.Corner;
        }

        Application.Current!.RequestedThemeVariant = theme.ThemeVariantIndex switch
        {
            0 => ThemeVariant.Default,
            1 => ThemeVariant.Light,
            2 => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };

        TransparencyLevelHint = theme.TransparencyIndex switch
        {
            0 =>
            [
                WindowTransparencyLevel.Mica,
                WindowTransparencyLevel.AcrylicBlur,
                WindowTransparencyLevel.Blur,
                WindowTransparencyLevel.None
            ],
            1 => [WindowTransparencyLevel.Mica, WindowTransparencyLevel.None],
            2 => [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None],
            3 => [WindowTransparencyLevel.Blur, WindowTransparencyLevel.None],
            _ => [WindowTransparencyLevel.None]
        };

        IsTitleBarVisible = theme.TitleBarVisible;
        IsLeftPanelMode = theme.LeftPanelMode;
        ApplySidebarLayout();
    }

    private void DropContainer_OnDragOver(object? sender, DropContainer.DragOverEventArgs e)
    {
        if (e.Data.Contains(DataFormat.File))
        {
            e.IsValid = true;
        }
    }

    private void DropContainer_OnDrop(object? sender, DropContainer.DropEventArgs e)
    {
        if (e.Data.Contains(DataFormat.File))
        {
            var file = e.Data.TryGetFile();
            if (file != null)
            {
                var path = file.TryGetLocalPath();
                if (path != null && DataContext is MainWindowContext context)
                {
                    context.Navigate(typeof(NewInstancePage), path);
                }
            }
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        // macOS Cmd+K is handled by NativeMenu; Ctrl+K works across all platforms without double-firing.
        if (e.Key == Key.K
            && e.KeyModifiers == KeyModifiers.Control
            && DataContext is MainWindowContext context)
        {
            context.ToggleCommandPaletteCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void Control_OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowContext context)
        {
            context.OnInitialize();
        }
    }

    private void Control_OnUnloaded(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowContext context)
        {
            context.OnDeinitialize();
        }

        DetachTheme();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsLeftPanelModeProperty || change.Property == IsSidebarCollapsedProperty)
        {
            ApplySidebarLayout();
        }

        if (change.Property == IsTitleBarVisibleProperty)
        {
            var visible = change.GetNewValue<bool>();
            ExtendClientAreaToDecorationsHint = visible;
            ApplySidebarLayout();
        }
    }

    #region Navigation Service

    internal void Navigate(Type page, object? parameter, IPageTransition transition) =>
        Root.Navigate(page, parameter, transition);

    internal bool CanGoBack() => Root.CanGoBack;

    internal void GoBack() => Root.GoBack();

    internal void ClearHistory() => Root.ClearHistory();

    #endregion

    #region Window State Management

    private void ToggleMaximize()
    {
        switch (WindowState)
        {
            case WindowState.Normal:
                WindowState = WindowState.Maximized;
                break;
            case WindowState.Maximized:
            case WindowState.FullScreen:
                WindowState = WindowState.Normal;
                break;
        }
    }

    private void MinimizeButton_OnClick(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
        e.Handled = true;
    }

    private void ToggleMaximizeButton_OnClick(object? sender, RoutedEventArgs e)
    {
        ToggleMaximize();
        e.Handled = true;
    }

    private void CloseButton_OnClick(object? sender, RoutedEventArgs e)
    {
        Close();
        e.Handled = true;
    }

    private void ApplySidebarLayout()
    {
        var leftMode = IsLeftPanelMode;
        var collapsed = IsSidebarCollapsed;
        var titleBarVisible = IsTitleBarVisible;

        var mainColumn = new ColumnDefinition(collapsed ? 1 : 83, GridUnitType.Star);
        var sidebarColumn = collapsed
                                ? new ColumnDefinition(CollapsedSidebarWidth, GridUnitType.Pixel)
                                : new ColumnDefinition(27, GridUnitType.Star)
                                {
                                    MinWidth = 200,
                                    MaxWidth = 400
                                };

        Container.ColumnDefinitions = leftMode ? [sidebarColumn, mainColumn] : [mainColumn, sidebarColumn];
        Main.SetValue(Grid.ColumnProperty, leftMode ? 1 : 0);
        Sidebar.SetValue(Grid.ColumnProperty, leftMode ? 0 : 1);
        SidebarContent.Margin = titleBarVisible ? new(9, 0, 9, 9) : new(9);

        Main.Classes.Set("titlebar-visible", titleBarVisible);
        Main.Classes.Set("sidebar-left", leftMode);
        Main.Classes.Set("sidebar-right", !leftMode);
    }

    #endregion
}
