using System.Globalization;
using System.Windows;
using System.Windows.Media;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Windows.Overlay;

/// <summary>
/// Pie-style dial with the velocity pointing up. Mirrored zone wedges stay faint; only a confirmed
/// zone on the measured side is highlighted. Arrows show velocity (white), view (gold) and input.
/// A held cue fades with its age; after landing the dial shows the flight's zone shares instead.
/// </summary>
public sealed class StrafeDial : FrameworkElement
{
    private const double Faint = 0.16;
    private const double Lit = 0.72;
    private static readonly Pen RingPen = FrozenPen(OverlayPalette.Neutral, 1);
    private static readonly Pen TargetPen = FrozenPen(OverlayPalette.Facing, 2.5);
    private static readonly Brush Fill = new SolidColorBrush(Color.FromArgb(110, 10, 18, 24));
    private OverlayFrame? _frame;

    static StrafeDial() => Fill.Freeze();

    /// <summary>The frame to draw; null draws an empty dial.</summary>
    public OverlayFrame? Frame
    {
        get => _frame;
        set
        {
            if (!ReferenceEquals(_frame, value))
            {
                _frame = value;
                InvalidateVisual();
            }
        }
    }

    /// <inheritdoc/>
    protected override void OnRender(DrawingContext dc)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = (Math.Min(ActualWidth, ActualHeight) / 2) - 3;
        if (radius <= 10)
        {
            return;
        }

        dc.DrawEllipse(Fill, RingPen, center, radius, radius);
        if (_frame is not { } frame)
        {
            return;
        }

        if (frame.Mode == OverlayMode.Verdict)
        {
            DrawVerdict(dc, center, radius, frame.LastReview!);
            return;
        }

        // A held cue draws its own measurement, faded by its age, so the dial does not jump to a neutral reading.
        var shown = frame.ShownFrame();
        var cue = frame.CueOpacity;
        if (shown.Speed is null)
        {
            return;
        }

        if (shown.Edges is { HasLockout: true } edges)
        {
            DrawZones(dc, center, radius, shown, edges, cue);
        }

        Arrow(dc, center, 0, radius * 0.95, Brushes.White, 1);
        if (shown.FacingDegrees is { } facing)
        {
            Arrow(dc, center, facing, radius * 0.58, OverlayPalette.Facing, 1);
        }

        if (shown.ThetaDegrees is { } theta)
        {
            var brush = shown.IsGraded ? OverlayPalette.For(shown.Text.Tone) : OverlayPalette.Neutral;
            var opacity = shown.IsGraded ? cue : 0.6;
            var error = Math.Max(shown.AngleErrorDegrees, 0.3);
            var band = new Pen(brush, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.PushOpacity(opacity * 0.8);
            dc.DrawGeometry(null, band, Arc(center, radius * 0.88, theta - error, theta + error));
            dc.Pop();
            Arrow(dc, center, theta, radius * 0.88, brush, opacity);
        }
    }

    /// <summary>
    /// Draws the last flight's verdict: a ring split into under, sweet and over shares of graded time,
    /// starting at the top and running counterclockwise, with the sweet-spot share in the middle.
    /// </summary>
    private void DrawVerdict(DrawingContext dc, Point center, double radius, JumpReview review)
    {
        var graded = review.GradedSeconds;
        var outer = radius * 0.92;
        var inner = radius * 0.64;
        string value;
        string caption;
        Brush valueBrush;
        if (graded >= CoachingText.MinimumVerdictSeconds)
        {
            var start = 0.0;
            foreach (var (seconds, brush) in new[]
            {
                (review.UnderSeconds, OverlayPalette.Under), (review.SweetSeconds, OverlayPalette.Sweet),
                (review.OverSeconds, OverlayPalette.Over),
            })
            {
                var span = 360 * seconds / graded;
                Ring(dc, center, inner, outer, start, start + span, brush, Lit);
                start += span;
            }

            value = string.Create(CultureInfo.InvariantCulture, $"{review.SweetSeconds / graded * 100:F0}%");
            caption = "sweet spot";
            valueBrush = OverlayPalette.Sweet;
        }
        else
        {
            Ring(dc, center, inner, outer, 0, 360, OverlayPalette.Neutral, Faint);
            value = "—";
            caption = "too little graded";
            valueBrush = OverlayPalette.Muted;
        }

        var big = OverlayPalette.Label(this, value, 24, valueBrush, bold: true);
        var small = OverlayPalette.Label(this, caption, 10, OverlayPalette.Muted);
        dc.DrawText(big, new Point(center.X - (big.Width / 2), center.Y - big.Height + 4));
        dc.DrawText(small, new Point(center.X - (small.Width / 2), center.Y + 4));
    }

    private static void DrawZones(DrawingContext dc, Point center, double radius, OverlayFrame frame,
        StrafeZoneEdges edges, double cue)
    {
        var lockout = edges.LockoutDegrees;
        var loss = Math.Min(edges.SpeedLossDegrees ?? 180, 180);
        var side = Math.Sign(frame.ThetaDegrees ?? 0);
        var zone = frame.IsGraded ? frame.Assessment.Zone : null;
        var lit = Faint + ((Lit - Faint) * cue);
        double Lift(StrafeZone wedge, int wedgeSide) => zone == wedge && wedgeSide == side ? lit : Faint;

        Wedge(dc, center, radius, 0, lockout, OverlayPalette.Under, Lift(StrafeZone.Lockout, 1));
        Wedge(dc, center, radius, -lockout, 0, OverlayPalette.Under, Lift(StrafeZone.Lockout, -1));
        Wedge(dc, center, radius, lockout, 90, OverlayPalette.Sweet, Lift(StrafeZone.SweetSpot, 1));
        Wedge(dc, center, radius, -90, -lockout, OverlayPalette.Sweet, Lift(StrafeZone.SweetSpot, -1));
        Wedge(dc, center, radius, 90, loss, OverlayPalette.Over, Lift(StrafeZone.OverStrafe, 1));
        Wedge(dc, center, radius, -loss, -90, OverlayPalette.Over, Lift(StrafeZone.OverStrafe, -1));
        Wedge(dc, center, radius, loss, 180, OverlayPalette.Loss, Lift(StrafeZone.SpeedLoss, 1));
        Wedge(dc, center, radius, -180, -loss, OverlayPalette.Loss, Lift(StrafeZone.SpeedLoss, -1));

        foreach (var target in new[] { edges.OptimalDegrees, -edges.OptimalDegrees })
        {
            var direction = OverlayPalette.Direction(target);
            dc.DrawLine(TargetPen, center + (direction * radius * 0.74), center + (direction * radius));
        }
    }

    private static void Wedge(DrawingContext dc, Point center, double radius, double start, double end, Brush brush,
        double opacity)
    {
        if (end - start <= 0.01)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(center, true, true);
            context.LineTo(center + (OverlayPalette.Direction(start) * radius), false, false);
            context.ArcTo(center + (OverlayPalette.Direction(end) * radius), new Size(radius, radius), 0,
                end - start > 180, SweepDirection.Counterclockwise, false, false);
        }

        geometry.Freeze();
        dc.PushOpacity(opacity);
        dc.DrawGeometry(brush, null, geometry);
        dc.Pop();
    }

    /// <summary>Fills the ring between two radii from <paramref name="start"/> to <paramref name="end"/> degrees.</summary>
    private static void Ring(DrawingContext dc, Point center, double inner, double outer, double start, double end,
        Brush brush, double opacity)
    {
        // A single arc cannot close a full circle, so draw at most half a turn per piece.
        for (var from = start; end - from > 0.01; from += 180)
        {
            var to = Math.Min(from + 180, end);
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(center + (OverlayPalette.Direction(from) * outer), true, true);
                context.ArcTo(center + (OverlayPalette.Direction(to) * outer), new Size(outer, outer), 0, false,
                    SweepDirection.Counterclockwise, false, false);
                context.LineTo(center + (OverlayPalette.Direction(to) * inner), false, false);
                context.ArcTo(center + (OverlayPalette.Direction(from) * inner), new Size(inner, inner), 0, false,
                    SweepDirection.Clockwise, false, false);
            }

            geometry.Freeze();
            dc.PushOpacity(opacity);
            dc.DrawGeometry(brush, null, geometry);
            dc.Pop();
        }
    }

    private static StreamGeometry Arc(Point center, double radius, double start, double end)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(center + (OverlayPalette.Direction(start) * radius), false, false);
            context.ArcTo(center + (OverlayPalette.Direction(end) * radius), new Size(radius, radius), 0,
                end - start > 180, SweepDirection.Counterclockwise, true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static void Arrow(DrawingContext dc, Point center, double angle, double length, Brush brush, double opacity)
    {
        var direction = OverlayPalette.Direction(angle);
        var normal = new Vector(-direction.Y, direction.X);
        var tip = center + (length * direction);
        var neck = tip - (13 * direction);
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(center - (2.2 * normal), true, true);
            context.PolyLineTo(
            [
                neck - (2.2 * normal), neck - (7 * normal), tip, neck + (7 * normal), neck + (2.2 * normal),
                center + (2.2 * normal),
            ], false, false);
        }

        geometry.Freeze();
        dc.PushOpacity(opacity);
        dc.DrawGeometry(brush, null, geometry);
        dc.Pop();
    }

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
