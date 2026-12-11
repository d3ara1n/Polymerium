using System;
using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FluentIcons.Common;
using Polymerium.Avalonia.Models;
using TridentCore.Core.Services;

namespace Polymerium.Avalonia.Controls;

[TemplatePart(PART_TargetItems, typeof(ItemsControl))]
[TemplatePart(PART_TargetScrollViewer, typeof(ScrollViewer))]
[TemplatePart(PART_DragPreview, typeof(Border))]
public class WorkspaceDragSurface : ContentControl
{
    public const string PART_TargetItems = nameof(PART_TargetItems);
    public const string PART_TargetScrollViewer = nameof(PART_TargetScrollViewer);
    public const string PART_DragPreview = nameof(PART_DragPreview);

    public static readonly StyledProperty<bool> IsLockedProperty =
        AvaloniaProperty.Register<WorkspaceDragSurface, bool>(nameof(IsLocked));

    public static readonly StyledProperty<IEnumerable?> LayerEntriesProperty =
        AvaloniaProperty.Register<WorkspaceDragSurface, IEnumerable?>(nameof(LayerEntries));

    public static readonly StyledProperty<bool> HasNestedLayerPathProperty =
        AvaloniaProperty.Register<WorkspaceDragSurface, bool>(nameof(HasNestedLayerPath));

    public static readonly StyledProperty<int> CheckedChangeCountProperty =
        AvaloniaProperty.Register<WorkspaceDragSurface, int>(nameof(CheckedChangeCount));

    public static readonly StyledProperty<int> CheckedUntrackedCountProperty =
        AvaloniaProperty.Register<WorkspaceDragSurface, int>(nameof(CheckedUntrackedCount));

    public static readonly StyledProperty<ICommand?> DropActionCommandProperty =
        AvaloniaProperty.Register<WorkspaceDragSurface, ICommand?>(nameof(DropActionCommand));

    public static readonly AttachedProperty<object?> DragItemProperty =
        AvaloniaProperty.RegisterAttached<WorkspaceDragSurface, Control, object?>("DragItem");

    public static readonly DirectProperty<WorkspaceDragSurface, bool> IsDraggingProperty =
        AvaloniaProperty.RegisterDirect<WorkspaceDragSurface, bool>(nameof(IsDragging), o => o.IsDragging);

    public static readonly DirectProperty<WorkspaceDragSurface, string?> DragLabelProperty =
        AvaloniaProperty.RegisterDirect<WorkspaceDragSurface, string?>(nameof(DragLabel), o => o.DragLabel);

    public static readonly DirectProperty<WorkspaceDragSurface, string?> DragSubLabelProperty =
        AvaloniaProperty.RegisterDirect<WorkspaceDragSurface, string?>(nameof(DragSubLabel), o => o.DragSubLabel);

    public static readonly DirectProperty<WorkspaceDragSurface, Symbol> DragIconProperty =
        AvaloniaProperty.RegisterDirect<WorkspaceDragSurface, Symbol>(nameof(DragIcon), o => o.DragIcon);

    private const double DRAG_THRESHOLD = 7;
    private const double AUTO_SCROLL_EDGE = 36;
    private const double AUTO_SCROLL_STEP = 8;

    private readonly DispatcherTimer _autoScrollTimer;
    private object? _armedItem;
    private object? _draggedItem;
    private Border? _dragPreview;
    private TargetItem? _hoveredTarget;
    private Point _lastPoint;
    private Point _pressPoint;
    private IPointer? _pointer;
    private double _scrollDirection;
    private ItemsControl? _targetItems;
    private ScrollViewer? _targetScrollViewer;

    public WorkspaceDragSurface()
    {
        _autoScrollTimer = new() { Interval = TimeSpan.FromMilliseconds(52) };
        _autoScrollTimer.Tick += OnAutoScrollTick;

        AddHandler(PointerPressedEvent, OnDragPointerPressed, RoutingStrategies.Tunnel, true);
        AddHandler(PointerMovedEvent, OnDragPointerMoved, RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, OnDragPointerReleased, RoutingStrategies.Tunnel, true);
        AddHandler(KeyDownEvent, OnDragKeyDown, RoutingStrategies.Tunnel, true);
    }

    public enum DropActionKind
    {
        SyncToImport,
        RestoreWorkingCopy,
        PromoteToImport,
        PromoteToPersist,
        IgnoreInWorkspace,
        MoveToParentFolder,
        MoveToFolder,
        TransferToImport,
        TransferToPersist
    }

    public enum TargetTone
    {
        Neutral,
        Accent,
        Success,
        Warning
    }

    public sealed record DropRequest(DropActionKind Action, object Payload, string? TargetRelativePath = null);

    public bool IsLocked
    {
        get => GetValue(IsLockedProperty);
        set => SetValue(IsLockedProperty, value);
    }

    public IEnumerable? LayerEntries
    {
        get => GetValue(LayerEntriesProperty);
        set => SetValue(LayerEntriesProperty, value);
    }

    public bool HasNestedLayerPath
    {
        get => GetValue(HasNestedLayerPathProperty);
        set => SetValue(HasNestedLayerPathProperty, value);
    }

    public int CheckedChangeCount
    {
        get => GetValue(CheckedChangeCountProperty);
        set => SetValue(CheckedChangeCountProperty, value);
    }

    public int CheckedUntrackedCount
    {
        get => GetValue(CheckedUntrackedCountProperty);
        set => SetValue(CheckedUntrackedCountProperty, value);
    }

    public ICommand? DropActionCommand
    {
        get => GetValue(DropActionCommandProperty);
        set => SetValue(DropActionCommandProperty, value);
    }

    public bool IsDragging
    {
        get;
        private set => SetAndRaise(IsDraggingProperty, ref field, value);
    }

    public string? DragLabel
    {
        get;
        private set => SetAndRaise(DragLabelProperty, ref field, value);
    }

    public string? DragSubLabel
    {
        get;
        private set => SetAndRaise(DragSubLabelProperty, ref field, value);
    }

    public Symbol DragIcon
    {
        get;
        private set => SetAndRaise(DragIconProperty, ref field, value);
    } = Symbol.Document;

    public ObservableCollection<TargetItem> Targets { get; } = [];

    public static object? GetDragItem(Control control) => control.GetValue(DragItemProperty);

    public static void SetDragItem(Control control, object? value) => control.SetValue(DragItemProperty, value);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _targetItems = e.NameScope.Find<ItemsControl>(PART_TargetItems);
        _targetScrollViewer = e.NameScope.Find<ScrollViewer>(PART_TargetScrollViewer);
        _dragPreview = e.NameScope.Find<Border>(PART_DragPreview);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        CancelDrag(false);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CancelDrag();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDragPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsDragging
         || !e.Pointer.IsPrimary
         || e.Pointer.Type != PointerType.Mouse
         || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
         || FindDragSource(e.Source as Visual) is not { } item)
        {
            return;
        }

        _pointer = e.Pointer;
        _armedItem = item;
        _pressPoint = e.GetPosition(this);
        _lastPoint = _pressPoint;
    }

    private void OnDragPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _pointer))
        {
            return;
        }

        var point = e.GetPosition(this);
        if (!IsDragging)
        {
            if (_armedItem is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                ResetArmed();
                return;
            }

            var delta = point - _pressPoint;
            if (Math.Abs(delta.X) < DRAG_THRESHOLD && Math.Abs(delta.Y) < DRAG_THRESHOLD)
            {
                return;
            }

            if (!BeginDrag(_armedItem, e.Pointer))
            {
                ResetArmed();
                return;
            }

            e.PreventGestureRecognition();
        }

        _lastPoint = point;
        UpdateDrag(point);
        e.Handled = true;
    }

    private void OnDragPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer, _pointer))
        {
            return;
        }

        if (!IsDragging)
        {
            ResetArmed();
            return;
        }

        _lastPoint = e.GetPosition(this);
        UpdateDrag(_lastPoint);

        var request = _draggedItem is not null && _hoveredTarget is not null
                          ? new DropRequest(_hoveredTarget.Action, _draggedItem, _hoveredTarget.TargetRelativePath)
                          : null;

        var command = DropActionCommand;
        CancelDrag();
        if (request is not null && command?.CanExecute(request) == true)
        {
            command.Execute(request);
        }

        e.Handled = true;
    }

    private void OnDragKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || !IsDragging)
        {
            return;
        }

        CancelDrag();
        e.Handled = true;
    }

    private object? FindDragSource(Visual? origin)
    {
        var nestedInteractive = false;
        for (var current = origin; current is not null && !ReferenceEquals(current, this); current = current.GetVisualParent())
        {
            if (current is not Control control)
            {
                continue;
            }

            if (GetDragItem(control) is { } item)
            {
                return nestedInteractive ? null : item;
            }

            nestedInteractive |= control is Button or CheckBox or ToggleButton or TextBox or ScrollBar;
        }

        return null;
    }

    private bool BeginDrag(object item, IPointer pointer)
    {
        Targets.Clear();

        switch (item)
        {
            case WorkspaceChangeModel change:
                var changeBatch = change.IsChecked && CheckedChangeCount > 1;
                DragLabel = change.FileName;
                DragSubLabel = changeBatch
                                   ? LanguageManager.Instance.InstanceWorkspacePage_DragBatchFormat.Current()
                                                    .Replace("{0}", CheckedChangeCount.ToString())
                                   : change.RelativePath;
                DragIcon = Symbol.Document;

                if (!IsLocked && change.Kind != WorkspaceChangeKind.Deleted)
                {
                    Targets.Add(new(DropActionKind.SyncToImport,
                                    LanguageManager.Instance.InstanceWorkspacePage_DragSyncToImportTitle.Current(),
                                    LanguageManager.Instance.InstanceWorkspacePage_DragSyncToImportSubtitle.Current(),
                                    Symbol.ArrowExport,
                                    TargetTone.Success));
                }

                Targets.Add(new(DropActionKind.RestoreWorkingCopy,
                                LanguageManager.Instance.InstanceWorkspacePage_DragRestoreTitle.Current(),
                                LanguageManager.Instance.InstanceWorkspacePage_DragRestoreSubtitle.Current(),
                                Symbol.ArrowImport,
                                TargetTone.Warning));

                Targets.Add(new(DropActionKind.PromoteToPersist,
                                LanguageManager.Instance.InstanceWorkspacePage_DragPromotePersistTitle.Current(),
                                LanguageManager.Instance.InstanceWorkspacePage_DragPromotePersistSubtitle.Current(),
                                Symbol.ShieldCheckmark,
                                TargetTone.Accent));

                if (!change.IsIgnored)
                {
                    Targets.Add(new(DropActionKind.IgnoreInWorkspace,
                                    LanguageManager.Instance.InstanceWorkspacePage_DragIgnoreTitle.Current(),
                                    LanguageManager.Instance.InstanceWorkspacePage_DragIgnoreSubtitle.Current(),
                                    Symbol.EyeOff,
                                    TargetTone.Neutral));
                }

                break;

            case WorkspaceUntrackedModel untracked:
                var untrackedBatch = untracked.IsChecked && CheckedUntrackedCount > 1;
                DragLabel = untracked.FileName;
                DragSubLabel = untrackedBatch
                                   ? LanguageManager.Instance.InstanceWorkspacePage_DragBatchFormat.Current()
                                                    .Replace("{0}", CheckedUntrackedCount.ToString())
                                   : untracked.RelativePath;
                DragIcon = Symbol.DocumentAdd;

                if (!IsLocked)
                {
                    Targets.Add(new(DropActionKind.PromoteToImport,
                                    LanguageManager.Instance.InstanceWorkspacePage_DragPromoteImportTitle.Current(),
                                    LanguageManager.Instance.InstanceWorkspacePage_DragPromoteImportSubtitle.Current(),
                                    Symbol.ArrowExport,
                                    TargetTone.Success));
                }

                Targets.Add(new(DropActionKind.PromoteToPersist,
                                LanguageManager.Instance.InstanceWorkspacePage_DragPromotePersistTitle.Current(),
                                LanguageManager.Instance.InstanceWorkspacePage_DragPromotePersistSubtitle.Current(),
                                Symbol.ShieldCheckmark,
                                TargetTone.Accent));
                break;

            case ImportBrowserEntryModel entry:
                DragLabel = entry.Name;
                DragSubLabel = entry.RelativePath;
                DragIcon = entry.IsDirectory ? Symbol.Folder : Symbol.Document;

                var canModifyCurrent = entry.Layer == WorkspaceService.LayerKind.Persist || !IsLocked;
                if (canModifyCurrent)
                {
                    if (HasNestedLayerPath)
                    {
                        Targets.Add(new(DropActionKind.MoveToParentFolder,
                                        LanguageManager.Instance.InstanceWorkspacePage_DragMoveParentTitle.Current(),
                                        "..",
                                        Symbol.FolderArrowRight,
                                        TargetTone.Neutral));
                    }

                    var siblingFolders = LayerEntries?
                                        .OfType<ImportBrowserEntryModel>()
                                        .Where(x => x.IsDirectory
                                                 && !string.Equals(x.RelativePath,
                                                                   entry.RelativePath,
                                                                   StringComparison.OrdinalIgnoreCase))
                                        .Take(10)
                                        .ToList() ?? [];

                    foreach (var folder in siblingFolders)
                    {
                        Targets.Add(new(DropActionKind.MoveToFolder,
                                        folder.Name,
                                        LanguageManager.Instance.InstanceWorkspacePage_DragMoveToFolderSubtitle.Current(),
                                        Symbol.Folder,
                                        TargetTone.Neutral,
                                        folder.RelativePath));
                    }
                }

                if (entry.Layer == WorkspaceService.LayerKind.Import)
                {
                    Targets.Add(new(DropActionKind.TransferToPersist,
                                    LanguageManager.Instance.InstanceWorkspacePage_DragTransferPersistTitle.Current(),
                                    LanguageManager.Instance.InstanceWorkspacePage_DragTransferPersistSubtitle.Current(),
                                    Symbol.ShieldCheckmark,
                                    TargetTone.Accent));
                }
                else if (!IsLocked)
                {
                    Targets.Add(new(DropActionKind.TransferToImport,
                                    LanguageManager.Instance.InstanceWorkspacePage_DragTransferImportTitle.Current(),
                                    LanguageManager.Instance.InstanceWorkspacePage_DragTransferImportSubtitle.Current(),
                                    Symbol.ArrowExport,
                                    TargetTone.Success));
                }

                break;

            default:
                return false;
        }

        if (Targets.Count == 0)
        {
            return false;
        }

        _draggedItem = item;
        _armedItem = null;
        IsDragging = true;
        pointer.Capture(this);
        Focus();
        return true;
    }

    private void UpdateDrag(Point point)
    {
        UpdatePreviewPosition(point);
        UpdateAutoScroll(point);

        var target = HitTarget(point);
        if (!ReferenceEquals(target, _hoveredTarget))
        {
            if (_hoveredTarget is not null)
            {
                _hoveredTarget.IsHovered = false;
            }

            _hoveredTarget = target;
            if (_hoveredTarget is not null)
            {
                _hoveredTarget.IsHovered = true;
            }
        }
    }

    private void UpdatePreviewPosition(Point point)
    {
        if (_dragPreview is null)
        {
            return;
        }

        const double offset = 14;
        var width = _dragPreview.Bounds.Width > 0 ? _dragPreview.Bounds.Width : 240;
        var height = _dragPreview.Bounds.Height > 0 ? _dragPreview.Bounds.Height : 52;
        var left = point.X + offset;
        if (left + width > Bounds.Width - 16)
        {
            left = point.X - width - offset;
        }

        Canvas.SetLeft(_dragPreview, Math.Clamp(left, 0, Math.Max(0, Bounds.Width - width)));
        Canvas.SetTop(_dragPreview, Math.Clamp(point.Y + offset, 0, Math.Max(0, Bounds.Height - height)));
    }

    private void UpdateAutoScroll(Point point)
    {
        _scrollDirection = 0;
        if (_targetScrollViewer is null
         || this.TranslatePoint(point, _targetScrollViewer) is not { } relative
         || relative.X < 0
         || relative.X > _targetScrollViewer.Bounds.Width
         || relative.Y < 0
         || relative.Y > _targetScrollViewer.Bounds.Height)
        {
            _autoScrollTimer.Stop();
            return;
        }

        if (relative.Y < AUTO_SCROLL_EDGE)
        {
            _scrollDirection = -1;
        }
        else if (relative.Y > _targetScrollViewer.Bounds.Height - AUTO_SCROLL_EDGE)
        {
            _scrollDirection = 1;
        }

        if (_scrollDirection == 0)
        {
            _autoScrollTimer.Stop();
        }
        else
        {
            _autoScrollTimer.Start();
        }
    }

    private void OnAutoScrollTick(object? sender, EventArgs e)
    {
        if (_targetScrollViewer is null || !IsDragging || _scrollDirection == 0)
        {
            _autoScrollTimer.Stop();
            return;
        }

        var offset = _targetScrollViewer.Offset;
        _targetScrollViewer.Offset = new(offset.X, offset.Y + _scrollDirection * AUTO_SCROLL_STEP);
        if (_targetScrollViewer.Offset == offset)
        {
            _scrollDirection = 0;
            _autoScrollTimer.Stop();
            return;
        }

        UpdateDrag(_lastPoint);
    }

    private TargetItem? HitTarget(Point point)
    {
        if (_targetItems is null
         || _targetScrollViewer is null
         || this.TranslatePoint(point, _targetScrollViewer) is not { } viewportPoint
         || viewportPoint.X < 0
         || viewportPoint.X > _targetScrollViewer.Bounds.Width
         || viewportPoint.Y < 0
         || viewportPoint.Y > _targetScrollViewer.Bounds.Height)
        {
            return null;
        }

        foreach (var presenter in _targetItems.GetVisualDescendants().OfType<ContentPresenter>())
        {
            if (presenter.DataContext is not TargetItem target
             || presenter.TranslatePoint(default, this) is not { } origin)
            {
                continue;
            }

            if (new Rect(origin, presenter.Bounds.Size).Contains(point))
            {
                return target;
            }
        }

        return null;
    }

    private void ResetArmed()
    {
        _armedItem = null;
        _pointer = null;
    }

    private void CancelDrag(bool releasePointer = true)
    {
        var pointer = _pointer;
        _autoScrollTimer.Stop();
        _scrollDirection = 0;

        if (_hoveredTarget is not null)
        {
            _hoveredTarget.IsHovered = false;
        }

        _armedItem = null;
        _draggedItem = null;
        _hoveredTarget = null;
        _pointer = null;
        DragLabel = null;
        DragSubLabel = null;
        IsDragging = false;
        Targets.Clear();

        if (releasePointer && pointer?.Captured == this)
        {
            pointer.Capture(null);
        }
    }

    public sealed class TargetItem(
        DropActionKind action,
        string label,
        string subtitle,
        Symbol icon,
        TargetTone tone,
        string? targetRelativePath = null) : INotifyPropertyChanged
    {
        public DropActionKind Action => action;
        public string Label => label;
        public string Subtitle => subtitle;
        public Symbol Icon => icon;
        public TargetTone Tone => tone;
        public string? TargetRelativePath => targetRelativePath;

        public bool IsHovered
        {
            get;
            internal set
            {
                if (field == value)
                {
                    return;
                }

                field = value;
                PropertyChanged?.Invoke(this, new(nameof(IsHovered)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
