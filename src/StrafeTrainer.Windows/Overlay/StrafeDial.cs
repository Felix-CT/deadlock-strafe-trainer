using System.Windows;
using System.Windows.Media;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Windows.Overlay;

/// <summary>
/// Pie-style dial with the velocity pointing up. Mirrored zone wedges stay faint; only a confirmed
/// zone on the measured side is highlighted. Arrows show velocity (white), view (gold) and input.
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
        var frame = _frame;
        if (frame?.Speed is null)
        {
            return;
        }

        if (frame.Edges is { HasLockout: true } edges)
        {
            DrawZones(dc, center, radius, frame, edges);
        }

        Arrow(dc, center, 0, radius * 0.95, Brushes.White, 1);
        if (frame.FacingDegrees is { } facing)
        {
            Arrow(dc, center, facing, radius * 0.58, OverlayPalette.Facing, 1);
        }

        if (frame.ThetaDegrees is { } theta)
        {
            var brush = frame.IsGraded ? OverlayPalette.For(frame.Text.Tone) : OverlayPalette.Neutral;
            var opacity = frame.IsGraded ? 1 : 0.6;
            var error = Math.Max(frame.AngleErrorDegrees, 0.3);
            var band = new Pen(brush, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.PushOpacity(opacity * 0.8);
            dc.DrawGeometry(null, band, Arc(center, radius * 0.88, theta - error, theta + error));
            dc.Pop();
            Arrow(dc, center, theta, radius * 0.88, brush, opacity);
        }
    }

    private static void DrawZones(DrawingContext dc, Point center, double radius, OverlayFrame frame,
        StrafeZoneEdges edges)
    {
        var lockout = edges.LockoutDegrees;
        var loss = Math.Min(edges.SpeedLossDegrees ?? 180, 180);
        var side = Math.Sign(frame.ThetaDegrees ?? 0);
        var zone = frame.IsGraded ? frame.Assessment.Zone : null;
        double Lift(StrafeZone wedge, int wedgeSide) => zone == wedge && wedgeSide == side ? Lit : Faint;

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
