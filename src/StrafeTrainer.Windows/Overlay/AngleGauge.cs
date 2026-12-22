using System.Windows;
using System.Windows.Media;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Windows.Overlay;

/// <summary>
/// Magnified horizontal gauge around the optimum: the angle toward the held side runs left to
/// right from 15° below the optimum to 20° above it, so a few degrees are clearly visible.
/// </summary>
public sealed class AngleGauge : FrameworkElement
{
    /// <summary>Degrees shown below the optimum.</summary>
    public const double Below = 15;

    /// <summary>Degrees shown above the optimum.</summary>
    public const double Above = 20;

    private const double BarTop = 12;
    private const double BarHeight = 12;
    private OverlayFrame? _frame;

    /// <summary>The frame to draw; null draws an empty track.</summary>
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
        var width = ActualWidth;
        dc.DrawRoundedRectangle(OverlayPalette.Track, null, new Rect(0, BarTop, width, BarHeight), 3, 3);

        // A held cue keeps its own needle and zone, fading with its age, instead of dropping to neutral.
        var frame = _frame?.ShownFrame();
        var cue = _frame?.CueOpacity ?? 1;
        if (frame?.Edges is not { HasLockout: true } edges || width < 40)
        {
            return;
        }

        var low = edges.OptimalDegrees - Below;
        var high = edges.OptimalDegrees + Above;
        double X(double angle) => (Math.Clamp(angle, low, high) - low) / (high - low) * width;
        var zone = frame.IsGraded ? frame.Assessment.Zone : null;
        var loss = edges.SpeedLossDegrees ?? double.PositiveInfinity;
        Band(StrafeZone.Lockout, low, edges.LockoutDegrees, "UNDER");
        Band(StrafeZone.SweetSpot, edges.LockoutDegrees, 90, "SWEET");
        Band(StrafeZone.OverStrafe, 90, loss, "OVER");
        Band(StrafeZone.SpeedLoss, loss, high, "LOSS");

        var target = X(edges.OptimalDegrees);
        dc.DrawRectangle(OverlayPalette.Facing, null, new Rect(target - 1.5, BarTop - 6, 3, BarHeight + 12));

        if (frame.ThetaDegrees is not { } theta)
        {
            return;
        }

        // Grade toward the held side; without a single side key, show the unsigned angle.
        var angle = frame.Side != 0 ? frame.Side * theta : Math.Abs(theta);
        var error = Math.Max(frame.AngleErrorDegrees, 0.3);
        var brush = frame.IsGraded ? Brushes.White : OverlayPalette.Neutral;
        dc.PushOpacity(cue);
        dc.PushOpacity(0.35);
        dc.DrawRectangle(brush, null, new Rect(X(angle - error), BarTop - 3, Math.Max(X(angle + error) - X(angle - error), 1),
            BarHeight + 6));
        dc.Pop();
        var needle = X(angle);
        dc.DrawRectangle(brush, null, new Rect(needle - 1.5, BarTop - 8, 3, BarHeight + 16));
        if (angle < low || angle > high)
        {
            // Mark a clamped reading with an outward chevron.
            var outward = angle < low ? -1 : 1;
            var tip = new Point(needle + (outward * 9), BarTop + (BarHeight / 2));
            var geometry = new StreamGeometry();
            using (var context = geometry.Open())
            {
                context.BeginFigure(tip, true, true);
                context.LineTo(new Point(needle, BarTop - 2), false, false);
                context.LineTo(new Point(needle, BarTop + BarHeight + 2), false, false);
            }

            geometry.Freeze();
            dc.DrawGeometry(brush, null, geometry);
        }

        dc.Pop();

        void Band(StrafeZone band, double from, double to, string label)
        {
            if (to <= low || from >= high || to - from <= 0)
            {
                return;
            }

            var left = X(from);
            var right = X(to);
            dc.PushOpacity(zone == band ? 0.35 + (0.6 * cue) : 0.35);
            dc.DrawRectangle(OverlayPalette.For(band), null, new Rect(left, BarTop, right - left, BarHeight));
            dc.Pop();
            var text = OverlayPalette.Label(this, label, 10, zone == band ? OverlayPalette.Text : OverlayPalette.Muted, zone == band);
            if (text.Width + 4 < right - left)
            {
                dc.DrawText(text, new Point(((left + right) / 2) - (text.Width / 2), BarTop + BarHeight + 4));
            }
        }
    }
}
