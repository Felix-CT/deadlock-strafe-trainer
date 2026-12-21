using System.Globalization;
using System.Windows;
using System.Windows.Media;
using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Windows.Overlay;

/// <summary>Shared colors and drawing helpers. Zone colors match the Angle Lab.</summary>
internal static class OverlayPalette
{
    internal static readonly Brush Under = Frozen(Color.FromRgb(232, 99, 95));
    internal static readonly Brush Sweet = Frozen(Color.FromRgb(86, 219, 169));
    internal static readonly Brush Over = Frozen(Color.FromRgb(100, 160, 245));
    internal static readonly Brush Loss = Frozen(Color.FromRgb(70, 120, 190));
    internal static readonly Brush Facing = Frozen(Color.FromRgb(255, 205, 104));
    internal static readonly Brush Neutral = Frozen(Color.FromRgb(138, 150, 160));
    internal static readonly Brush Text = Frozen(Color.FromRgb(249, 244, 231));
    internal static readonly Brush Muted = Frozen(Color.FromRgb(200, 212, 222));
    internal static readonly Brush Track = Frozen(Color.FromArgb(150, 29, 48, 60));
    internal static readonly Brush KeyLeft = Frozen(Color.FromRgb(212, 223, 227));
    internal static readonly Brush KeyRight = Frozen(Color.FromRgb(133, 233, 255));
    internal static readonly Brush Impulse = Frozen(Color.FromRgb(230, 120, 220));

    /// <summary>Highlight color of a zone.</summary>
    internal static Brush For(StrafeZone zone) => zone switch
    {
        StrafeZone.Lockout => Under,
        StrafeZone.SweetSpot => Sweet,
        StrafeZone.OverStrafe => Over,
        _ => Loss,
    };

    /// <summary>Headline color of a tone; neutral text stays light so it reads as information, not a grade.</summary>
    internal static Brush For(OverlayTone tone) => tone switch
    {
        OverlayTone.Under => Under,
        OverlayTone.Sweet => Sweet,
        OverlayTone.Over => Over,
        OverlayTone.Loss => Over,
        _ => Muted,
    };

    /// <summary>Screen direction of an angle: 0° points up and positive angles point left, like the Angle Lab.</summary>
    internal static Vector Direction(double angle)
    {
        var radians = Angles.ToRadians(angle);
        return new Vector(-Math.Sin(radians), -Math.Cos(radians));
    }

    /// <summary>Formats a small label for <see cref="DrawingContext.DrawText"/>.</summary>
    internal static FormattedText Label(Visual visual, string text, double size, Brush brush, bool bold = false) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal,
                FontStretches.Normal), size, brush, VisualTreeHelper.GetDpi(visual).PixelsPerDip);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
