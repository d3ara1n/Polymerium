using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace Polymerium.Avalonia.Controls;

public class PlainLogEditor : TextEditor
{
    public static readonly StyledProperty<IBrush> SelectionBrushProperty =
        AvaloniaEdit.Editing.TextArea.SelectionBrushProperty.AddOwner<PlainLogEditor>();

    public static readonly StyledProperty<string?> QueryProperty =
        AvaloniaProperty.Register<PlainLogEditor, string?>(nameof(Query));

    public static readonly DirectProperty<PlainLogEditor, int> MatchCountProperty =
        AvaloniaProperty.RegisterDirect<PlainLogEditor, int>(nameof(MatchCount), o => o.MatchCount);

    public static readonly DirectProperty<PlainLogEditor, int> MatchNumberProperty =
        AvaloniaProperty.RegisterDirect<PlainLogEditor, int>(nameof(MatchNumber), o => o.MatchNumber);

    public static readonly DirectProperty<PlainLogEditor, bool> HasMatchesProperty =
        AvaloniaProperty.RegisterDirect<PlainLogEditor, bool>(nameof(HasMatches), o => o.HasMatches);

    public static readonly DirectProperty<PlainLogEditor, bool> HasSelectionProperty =
        AvaloniaProperty.RegisterDirect<PlainLogEditor, bool>(nameof(HasSelection), o => o.HasSelection);

    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly List<TextSegment> _matches = [];
    private TextSegmentCollection<TextSegment> _segments = new();
    private TextSegment? _current;
    private bool _jumpToMatch;

    public PlainLogEditor()
    {
        Options.AllowScrollBelowDocument = false;
        TextArea[!AvaloniaEdit.Editing.TextArea.SelectionBrushProperty] = this[!SelectionBrushProperty];
        TextArea.TextView.BackgroundRenderers.Add(new MatchRenderer(this));
        TextArea.SelectionChanged += (_, _) => HasSelection = !TextArea.Selection.IsEmpty;
        DocumentChanged += (_, _) =>
        {
            ClearMatches();
            _segments = Document is { } document ? new(document) : new();
        };
        TextChanged += (_, _) => ScheduleRefresh();
        _refreshTimer.Tick += (_, _) => RefreshMatches();
    }

    public IBrush SelectionBrush
    {
        get => GetValue(SelectionBrushProperty);
        set => SetValue(SelectionBrushProperty, value);
    }

    public string? Query
    {
        get => GetValue(QueryProperty);
        set => SetValue(QueryProperty, value);
    }

    public int MatchCount
    {
        get;
        private set => SetAndRaise(MatchCountProperty, ref field, value);
    }

    public int MatchNumber
    {
        get;
        private set => SetAndRaise(MatchNumberProperty, ref field, value);
    }

    public bool HasMatches
    {
        get;
        private set => SetAndRaise(HasMatchesProperty, ref field, value);
    }

    public bool HasSelection
    {
        get;
        private set => SetAndRaise(HasSelectionProperty, ref field, value);
    }

    public event EventHandler? MatchNavigating;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == QueryProperty)
        {
            ClearMatches();
            _jumpToMatch = true;
            ScheduleRefresh();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ScheduleRefresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _refreshTimer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    public void PreviousMatch() => Move(-1);
    public void NextMatch() => Move(1);

    private void ScheduleRefresh()
    {
        if (!string.IsNullOrEmpty(Query) && !_refreshTimer.IsEnabled && this.IsAttachedToVisualTree())
        {
            _refreshTimer.Start();
        }
    }

    private void ClearMatches()
    {
        _matches.Clear();
        _segments.Clear();
        _current = null;
        MatchCount = 0;
        MatchNumber = 0;
        HasMatches = false;
        TextArea.TextView.InvalidateLayer(KnownLayer.Background);
    }

    private void RefreshMatches(bool allowJump = true)
    {
        _refreshTimer.Stop();
        var jump = _jumpToMatch && allowJump;
        _jumpToMatch = false;
        if (string.IsNullOrEmpty(Query) || Document is not { } document)
        {
            ClearMatches();
            return;
        }

        var offset = _current?.StartOffset ?? CaretOffset;
        _matches.Clear();
        _segments.Clear();
        var text = document.Text;
        var query = Query;
        var index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        var currentIndex = -1;
        while (index >= 0)
        {
            if (currentIndex < 0 && index >= offset)
            {
                currentIndex = _matches.Count;
            }

            var segment = new TextSegment { StartOffset = index, Length = query.Length };
            _matches.Add(segment);
            _segments.Add(segment);
            index = text.IndexOf(query, index + query.Length, StringComparison.OrdinalIgnoreCase);
        }

        MatchCount = _matches.Count;
        HasMatches = MatchCount > 0;
        SetCurrent(HasMatches ? Math.Max(0, currentIndex) : -1, jump);
    }

    private void Move(int direction)
    {
        if (_refreshTimer.IsEnabled)
        {
            var hadCurrent = _current is not null;
            RefreshMatches(false);
            if (!hadCurrent)
            {
                SetCurrent(MatchNumber - 1, true);
                return;
            }
        }

        if (HasMatches)
        {
            SetCurrent((MatchNumber - 1 + direction + MatchCount) % MatchCount, true);
        }
    }

    private void SetCurrent(int index, bool scroll)
    {
        _current = index >= 0 ? _matches[index] : null;
        MatchNumber = index + 1;
        TextArea.TextView.InvalidateLayer(KnownLayer.Background);
        if (scroll && _current is { } match && Document is { } document)
        {
            MatchNavigating?.Invoke(this, EventArgs.Empty);
            var location = document.GetLocation(match.StartOffset);
            ScrollTo(location.Line, location.Column);
        }
    }

    private sealed class MatchRenderer(PlainLogEditor editor) : IBackgroundRenderer
    {
        public KnownLayer Layer => KnownLayer.Background;

        private static readonly IBrush MatchBrush = new SolidColorBrush(Color.FromArgb(96, 220, 183, 50));
        private static readonly IBrush CurrentBrush = new SolidColorBrush(Color.FromArgb(168, 248, 179, 22));

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (!textView.VisualLinesValid || textView.VisualLines.Count == 0)
            {
                return;
            }

            var lines = textView.VisualLines;
            var start = lines[0].FirstDocumentLine.Offset;
            var end = lines[^1].LastDocumentLine.EndOffset;
            foreach (var match in editor._segments.FindOverlappingSegments(start, end - start))
            {
                var builder = new BackgroundGeometryBuilder { AlignToWholePixels = true };
                builder.AddSegment(textView, match);
                if (builder.CreateGeometry() is { } geometry)
                {
                    drawingContext.DrawGeometry(match == editor._current ? CurrentBrush : MatchBrush, null, geometry);
                }
            }
        }
    }
}
