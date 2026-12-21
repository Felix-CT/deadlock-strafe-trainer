using System.Windows;
using System.Windows.Media;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Windows.Overlay;

/// <summary>
/// Timeline of the last completed jump. The vertical axis matches <see cref="AngleGauge"/>: the
/// angle toward the held side minus that moment's optimum, with over-strafing at the top. Dots
/// are colored only where a cue was confirmed. The bottom bar shows the held side; gold ticks
/// mark view reversals, white marks key switches and magenta marks impulses.
/// </summary>
public sealed class ReviewStrip : FrameworkElement
{
    private const double KeyBar = 6;
    private static readonly Pen ReversalPen = FrozenPen(OverlayPalette.Facing, 1, true);
    private static readonly Pen TargetPen = FrozenPen(OverlayPalette.Facing, 1, false);
    private JumpReview? _review;

    /// <summary>The review to draw; null draws an empty track.</summary>
    public JumpReview? Review
    {
        get => _review;
        set
        {
            if (!ReferenceEquals(_review, value))
            {
                _review = value;
                InvalidateVisual();
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext dc)
    {
        var width = ActualWidth;
        var plot = ActualHeight - KeyBar - 3;
        dc.DrawRectangle(OverlayPalette.Track, null, new Rect(0, 0, width, ActualHeight));
        var review = _review;
        if (review is null || plot < 20 || width < 40)
        {
            if (plot >= 20)
            {
                var empty = OverlayPalette.Label(this, "Completed jumps appear here", 11, OverlayPalette.Neutral);
                dc.DrawText(empty, new Point((width - empty.Width) / 2, (plot - empty.Height) / 2));
            }

            return;
        }

        var duration = Math.Max(review.DurationSeconds, 1e-3);
        double X(double time) => (time - review.StartTime) / duration * width;
        double Y(double relative) => (AngleGauge.Above - Math.Clamp(relative, -AngleGauge.Below, AngleGauge.Above))
            / (AngleGauge.Above + AngleGauge.Below) * plot;

        DrawBands(dc, review, X, Y, plot);
        dc.DrawLine(TargetPen, new Point(0, Y(0)), new Point(width, Y(0)));

        foreach (var sample in review.Samples)
        {
            if (sample.SideAngleDegrees is not { } angle || sample.Edges is not { } edges)
            {
                continue;
            }

            var brush = sample.Zone is { } zone ? OverlayPalette.For(zone) : OverlayPalette.Neutral;
            var radius = sample.Zone.HasValue ? 2 : 1.3;
            dc.DrawEllipse(brush, null, new Point(X(sample.Time), Y(angle - edges.OptimalDegrees)), radius, radius);
        }

        var barTop = plot + 3;
        var runStart = 0;
        for (var i = 1; i <= review.Samples.Count; i++)
        {
            var side = OverlayFrame.SideOf(review.Samples[runStart].Keys);
            if (i < review.Samples.Count && OverlayFrame.SideOf(review.Samples[i].Keys) == side)
            {
                continue;
            }

            // One rectangle per run of the same side avoids anti-aliasing seams between samples.
            var end = review.Samples[Math.Min(i, review.Samples.Count - 1)].Time;
            if (side != 0 && end > review.Samples[runStart].Time)
            {
                var left = X(review.Samples[runStart].Time);
                var brush = side > 0 ? OverlayPalette.KeyLeft : OverlayPalette.KeyRight;
                dc.DrawRectangle(brush, null, new Rect(left, barTop, X(end) - left, KeyBar));
            }

            runStart = i;
        }

        foreach (var marker in review.Events)
        {
            var x = X(marker.Time);
            switch (marker.Kind)
            {
                case ReviewEventKind.Reversal:
                    dc.DrawLine(ReversalPen, new Point(x, 0), new Point(x, plot));
                    break;
                case ReviewEventKind.KeySwitch:
                    Triangle(dc, Brushes.White, new Point(x, barTop - 1), -1);
                    break;
                default:
                    Triangle(dc, OverlayPalette.Impulse, new Point(x, 1), 1);
                    break;
            }
        }
    }

    private static void DrawBands(DrawingContext dc, JumpReview review, Func<double, double> x, Func<double, double> y,
        double plot)
    {
        var points = review.Samples.Where(s => s.Edges is { HasLockout: true }).ToArray();
        if (points.Length < 2)
        {
            return;
        }

        // Each band is the area between two edge curves, relative to the optimum at that moment.
        double Lockout(ReviewSample s) => s.Edges!.Value.LockoutDegrees - s.Edges.Value.OptimalDegrees;
        double Perpendicular(ReviewSample s) => 90 - s.Edges!.Value.OptimalDegrees;
        double Loss(ReviewSample s) => (s.Edges!.Value.SpeedLossDegrees ?? 1e3) - s.Edges.Value.OptimalDegrees;
        Band(_ => -1e3, Lockout, OverlayPalette.Under);
        Band(Lockout, Perpendicular, OverlayPalette.Sweet);
        Band(Perpendicular, Loss, OverlayPalette.Over);
        Band(Loss, _ => 1e3, OverlayPalette.Loss);

        void Band(Func<ReviewSample, double> lower, Func<ReviewSample, double> upper, Brush brush)
        {
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(new Point(x(points[0].Time), y(lower(points[0]))), true, true);
                context.PolyLineTo(points.Skip(1).Select(p => new Point(x(p.Time), y(lower(p))))
                    .Concat(points.Reverse().Select(p => new Point(x(p.Time), y(upper(p))))).ToList(), false, false);
            }

            geometry.Freeze();
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, x(review.EndTime), plot)));
            dc.PushOpacity(0.22);
            dc.DrawGeometry(brush, null, geometry);
            dc.Pop();
            dc.Pop();
        }
    }

    private static void Triangle(DrawingContext dc, Brush brush, Point tip, int direction)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(tip, true, true);
            context.LineTo(new Point(tip.X - 4, tip.Y + (direction * 6)), false, false);
            context.LineTo(new Point(tip.X + 4, tip.Y + (direction * 6)), false, false);
        }

        geometry.Freeze();
        dc.DrawGeometry(brush, null, geometry);
    }

    private static Pen FrozenPen(Brush brush, double thickness, bool dashed)
    {
        var pen = new Pen(brush, thickness);
        if (dashed)
        {
            pen.DashStyle = DashStyles.Dash;
        }

        pen.Freeze();
        return pen;
    }
}
