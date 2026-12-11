using System;
using System.Threading;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Polymerium.Avalonia.Controls;

public class PerimeterProgressBar : Control
{
    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<PerimeterProgressBar, CornerRadius>(nameof(CornerRadius));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<PerimeterProgressBar, double>(nameof(StrokeThickness), 3.5d);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<PerimeterProgressBar, IBrush?>(nameof(Foreground));

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<PerimeterProgressBar, IBrush?>(nameof(TrackBrush));

    public static readonly StyledProperty<double> ProgressProperty =
        AvaloniaProperty.Register<PerimeterProgressBar, double>(nameof(Progress));

    public static readonly StyledProperty<bool> IsIndeterminateProperty =
        AvaloniaProperty.Register<PerimeterProgressBar, bool>(nameof(IsIndeterminate));

    private static readonly StyledProperty<double> IndeterminatePhaseProperty =
        AvaloniaProperty.Register<PerimeterProgressBar, double>("IndeterminatePhase");

    private static readonly Animation IndeterminateAnimation = new()
    {
        Duration = TimeSpan.FromSeconds(1.5),
        IterationCount = IterationCount.Infinite,
        Children =
        {
            new KeyFrame
            {
                Cue = new(0d),
                Setters = { new Setter(IndeterminatePhaseProperty, 0d) }
            },
            new KeyFrame
            {
                Cue = new(1d),
                Setters = { new Setter(IndeterminatePhaseProperty, 1d) }
            }
        }
    };

    private StreamGeometry? _cachedGeometry;
    private double _cachedPerimeter;
    private Size _cachedSize;
    private CornerRadius _cachedCornerRadius;
    private double _cachedStrokeThickness;
    private CancellationTokenSource? _indeterminateCts;
    private bool _isAttached;

    static PerimeterProgressBar() =>
        AffectsRender<PerimeterProgressBar>(CornerRadiusProperty,
                                            StrokeThicknessProperty,
                                            ForegroundProperty,
                                            TrackBrushProperty,
                                            ProgressProperty,
                                            IsIndeterminateProperty,
                                            IndeterminatePhaseProperty);

    public CornerRadius CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public double Progress
    {
        get => GetValue(ProgressProperty);
        set => SetValue(ProgressProperty, value);
    }

    public bool IsIndeterminate
    {
        get => GetValue(IsIndeterminateProperty);
        set => SetValue(IsIndeterminateProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        UpdateIndeterminateAnimation();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _isAttached = false;
        StopIndeterminateAnimation();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsIndeterminateProperty || change.Property == IsVisibleProperty)
        {
            UpdateIndeterminateAnimation();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var thickness = StrokeThickness;
        if (thickness <= 0d || Bounds.Width <= thickness || Bounds.Height <= thickness)
        {
            return;
        }

        EnsureGeometry(Bounds.Size, CornerRadius, thickness);
        if (_cachedGeometry is null || _cachedPerimeter <= 0d)
        {
            return;
        }

        if (TrackBrush is { } track)
        {
            context.DrawGeometry(null, new Pen(track, thickness), _cachedGeometry);
        }

        if (Foreground is not { } foreground)
        {
            return;
        }

        if (IsIndeterminate)
        {
            var arcLength = _cachedPerimeter * 0.28d;
            var gapLength = _cachedPerimeter - arcLength;
            var phase = GetValue(IndeterminatePhaseProperty);
            var dashStyle = new DashStyle([arcLength / thickness, gapLength / thickness],
                                          -(phase * _cachedPerimeter) / thickness);
            var pen = new Pen(foreground, thickness, dashStyle, PenLineCap.Round);
            context.DrawGeometry(null, pen, _cachedGeometry);
            return;
        }

        var progress = Math.Clamp(Progress, 0d, 1d);
        if (progress <= 0.001d)
        {
            return;
        }

        if (progress >= 0.999d)
        {
            context.DrawGeometry(null, new Pen(foreground, thickness), _cachedGeometry);
            return;
        }

        var filledLength = progress * _cachedPerimeter;
        var remainingLength = _cachedPerimeter - filledLength + thickness;
        var determinateDash = new DashStyle([filledLength / thickness, remainingLength / thickness], 0d);
        var determinatePen = new Pen(foreground, thickness, determinateDash, PenLineCap.Round);
        context.DrawGeometry(null, determinatePen, _cachedGeometry);
    }

    private void UpdateIndeterminateAnimation()
    {
        var shouldRun = _isAttached && IsVisible && IsIndeterminate;
        if (shouldRun)
        {
            if (_indeterminateCts is not null)
            {
                return;
            }

            _indeterminateCts = new();
            _ = IndeterminateAnimation.RunAsync(this, _indeterminateCts.Token);
        }
        else
        {
            StopIndeterminateAnimation();
        }
    }

    private void StopIndeterminateAnimation()
    {
        if (_indeterminateCts is null)
        {
            return;
        }

        _indeterminateCts.Cancel();
        _indeterminateCts.Dispose();
        _indeterminateCts = null;
    }

    private void EnsureGeometry(Size size, CornerRadius cornerRadius, double thickness)
    {
        if (_cachedGeometry is not null
            && _cachedSize == size
            && _cachedCornerRadius == cornerRadius
            && Math.Abs(_cachedStrokeThickness - thickness) < 1e-6)
        {
            return;
        }

        _cachedSize = size;
        _cachedCornerRadius = cornerRadius;
        _cachedStrokeThickness = thickness;

        var half = thickness * 0.5d;
        var left = half;
        var top = half;
        var right = size.Width - half;
        var bottom = size.Height - half;
        var rw = right - left;
        var rh = bottom - top;
        if (rw <= 0d || rh <= 0d)
        {
            _cachedGeometry = null;
            _cachedPerimeter = 0d;
            return;
        }

        var maxRadius = Math.Min(rw, rh) * 0.5d;
        var rTL = Math.Clamp(cornerRadius.TopLeft - half, 0d, maxRadius);
        var rTR = Math.Clamp(cornerRadius.TopRight - half, 0d, maxRadius);
        var rBR = Math.Clamp(cornerRadius.BottomRight - half, 0d, maxRadius);
        var rBL = Math.Clamp(cornerRadius.BottomLeft - half, 0d, maxRadius);

        var midX = (left + right) * 0.5d;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new(midX, top), false);

            var topRightStartX = right - rTR;
            if (topRightStartX > midX)
            {
                ctx.LineTo(new(topRightStartX, top));
            }

            if (rTR > 0d)
            {
                ctx.ArcTo(new(right, top + rTR), new(rTR, rTR), 0d, false, SweepDirection.Clockwise);
            }

            ctx.LineTo(new(right, bottom - rBR));
            if (rBR > 0d)
            {
                ctx.ArcTo(new(right - rBR, bottom), new(rBR, rBR), 0d, false, SweepDirection.Clockwise);
            }

            ctx.LineTo(new(left + rBL, bottom));
            if (rBL > 0d)
            {
                ctx.ArcTo(new(left, bottom - rBL), new(rBL, rBL), 0d, false, SweepDirection.Clockwise);
            }

            ctx.LineTo(new(left, top + rTL));
            if (rTL > 0d)
            {
                ctx.ArcTo(new(left + rTL, top), new(rTL, rTL), 0d, false, SweepDirection.Clockwise);
            }

            if (left + rTL < midX)
            {
                ctx.LineTo(new(midX, top));
            }

            ctx.EndFigure(false);
        }

        _cachedGeometry = geometry;
        _cachedPerimeter = 2d * (rw + rh) - (2d - Math.PI * 0.5d) * (rTL + rTR + rBR + rBL);
    }
}
