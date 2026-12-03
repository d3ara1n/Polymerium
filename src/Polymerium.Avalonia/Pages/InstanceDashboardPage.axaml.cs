using System;
using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Polymerium.Avalonia.Controls;

namespace Polymerium.Avalonia.Pages;

public partial class InstanceDashboardPage : Subpage
{
    public static readonly DirectProperty<InstanceDashboardPage, bool> IsAutoScrollProperty =
        AvaloniaProperty.RegisterDirect<InstanceDashboardPage, bool>(nameof(IsAutoScroll),
                                                                     o => o.IsAutoScroll,
                                                                     (o, v) => o.IsAutoScroll = v,
                                                                     true);

    public static readonly DirectProperty<InstanceDashboardPage, PlainLogEditor?> PlainEditorProperty =
        AvaloniaProperty.RegisterDirect<InstanceDashboardPage, PlainLogEditor?>(nameof(PlainEditor), o => o.PlainEditor);

    private int _disableDebounce; // 关闭跟随的滞回计数

    private bool _scrollPending; // 钉底请求合并标志，配合 RequestScrollToEnd 做节流

    public InstanceDashboardPage()
    {
        InitializeComponent();
        AddHandler(ScrollViewer.ScrollChangedEvent, OnLogScrollChanged);
        AddHandler(KeyDownEvent, OnLogKeyDown, RoutingStrategies.Tunnel);
    }

    public PlainLogEditor? PlainEditor
    {
        get;
        private set => SetAndRaise(PlainEditorProperty, ref field, value);
    }

    public bool IsAutoScroll
    {
        get;
        set => SetAndRaise(IsAutoScrollProperty, ref field, value);
    } = true;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsAutoScrollProperty && change.NewValue is true)
        {
            RequestScrollToEnd();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ((INotifyCollectionChanged)LogList.Items).CollectionChanged += OnItemsChanged;
        if (IsAutoScroll)
        {
            RequestScrollToEnd();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ((INotifyCollectionChanged)LogList.Items).CollectionChanged -= OnItemsChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPlainEditorAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is PlainLogEditor editor)
        {
            PlainEditor = editor;
            editor.TextChanged += OnPlainTextChanged;
            editor.MatchNavigating += OnMatchNavigating;
            OnPlainTextChanged(editor, EventArgs.Empty);
        }
    }

    private void OnPlainEditorDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is PlainLogEditor editor)
        {
            editor.TextChanged -= OnPlainTextChanged;
            editor.MatchNavigating -= OnMatchNavigating;
            if (PlainEditor == editor)
            {
                PlainEditor = null;
            }
        }
    }

    private void OnPlainTextChanged(object? sender, EventArgs e)
    {
        if (IsAutoScroll && PlainEditor is { HasSelection: false })
        {
            RequestScrollToEnd();
        }
    }

    private void OnMatchNavigating(object? sender, EventArgs e) => IsAutoScroll = false;

    private void OnLogKeyDown(object? sender, KeyEventArgs e)
    {
        if (PlainEditor is not { } editor)
        {
            return;
        }

        var commandModifiers = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers;
        if (e.Key == Key.F && e.KeyModifiers == commandModifiers)
        {
            PlainLogSearchBox.Focus();
            PlainLogSearchBox.SelectAll();
        }
        else if ((e.Key == Key.F3 || (e.Key == Key.Enter && PlainLogSearchBox.IsFocused))
            && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            if (e.KeyModifiers == KeyModifiers.Shift)
            {
                editor.PreviousMatch();
            }
            else
            {
                editor.NextMatch();
            }
        }
        else
        {
            return;
        }

        e.Handled = true;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Replace 覆盖末尾日志块因续行增高，Reset 覆盖筛选变化。
        if (e.Action is not (NotifyCollectionChangedAction.Add
            or NotifyCollectionChangedAction.Replace
            or NotifyCollectionChangedAction.Reset))
        {
            return;
        }

        if (IsAutoScroll)
        {
            RequestScrollToEnd();
        }
    }

    // 合并同一调度周期内多次钉底请求——burst 新增只触发一次 ScrollToEnd，避免逐条重排布局。
    private void RequestScrollToEnd()
    {
        if (_scrollPending)
        {
            return;
        }

        _scrollPending = true;
        // WARNING: 集合已变但 VirtualizingStackPanel 尚未重算 extent，同步 ScrollToEnd 会停在旧底部，故延后。
        Dispatcher.UIThread.Post(() =>
        {
            _scrollPending = false;
            if (!IsAutoScroll || !this.IsAttachedToVisualTree())
            {
                return;
            }

            if (PlainEditor is { } editor)
            {
                editor.ScrollToEnd();
            }
            else
            {
                LogScroller.ScrollToEnd();
            }
        }, DispatcherPriority.Loaded);
    }

    // WARNING: 用 OffsetDelta 的符号而非仅位置判断，是关键不直观点。
    //  跟随开启时新日志使 extent 增长，ScrollChanged 会因 extent 变化再次触发，但 OffsetDelta.Y 为 0；
    //  若只看「是否在底部」会把这次事件误判为「离开底部」而错误关闭跟随，故仅在用户主动滚动（Delta 非零）时切换。
    private void OnLogScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.Source is not ScrollViewer scroller
            || (PlainEditor is { } editor ? !editor.IsVisualAncestorOf(scroller) : scroller != LogScroller))
        {
            return;
        }

        var atBottom = scroller.Viewport.Height > 0 && scroller.Offset.Y >= scroller.ScrollBarMaximum.Y - 0.5d;
        if (e.OffsetDelta.Y < 0 && !atBottom)
        {
            _disableDebounce++;
            // 连续多次向上滚才判定为有意回看，避免惯性/触控板抖动误关跟随。
            if (_disableDebounce > 1)
            {
                IsAutoScroll = false;
                _disableDebounce = 0;
            }
        }
        else
        {
            _disableDebounce = 0;
            if (e.OffsetDelta.Y > 0 && atBottom)
            {
                IsAutoScroll = true;
            }
        }
    }
}
