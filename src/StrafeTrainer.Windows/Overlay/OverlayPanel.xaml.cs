using System.Text;
using System.Windows.Controls;
using StrafeTrainer.Core.Overlay;

namespace StrafeTrainer.Windows.Overlay;

/// <summary>
/// The coaching overlay: dial, magnified gauge, cue text and the last jump's review. Used inline
/// for replays and the simulated demo, and inside the live overlay window during practice.
/// </summary>
public partial class OverlayPanel : UserControl
{
    private OverlayFrame? _frame;
    private bool _shown;

    /// <summary>Creates an empty panel waiting for data.</summary>
    public OverlayPanel()
    {
        InitializeComponent();
        Show(null);
    }

    /// <summary>Short label naming the data source, such as SIMULATED or REPLAY.</summary>
    public string SourceLabel
    {
        get => Source.Text;
        set => Source.Text = value;
    }

    /// <summary>The frame currently drawn.</summary>
    public OverlayFrame? Frame => _frame;

    /// <summary>Draws a frame. Repeating the same frame does no work.</summary>
    public void Show(OverlayFrame? frame)
    {
        if (_shown && ReferenceEquals(frame, _frame))
        {
            return;
        }

        _shown = true;
        _frame = frame;
        Dial.Frame = frame;
        Gauge.Frame = frame;
        Strip.Review = frame?.LastReview;
        var text = frame?.Text ?? new CoachingText("No grade", "Waiting for HUD data", OverlayTone.Neutral);
        Headline.Text = text.Headline;
        Headline.Foreground = OverlayPalette.For(text.Tone);
        Headline.Opacity = frame?.CueOpacity ?? 1;

        // Live and held cues share one size so a key switch does not reflow the text.
        Headline.FontSize = frame?.Mode is OverlayMode.Live or OverlayMode.Held ? 22 : 18;
        Detail.Text = text.Detail;
        Numbers.Text = Describe(frame);
        Summary.Text = Summarize(frame?.LastReview);
    }

    /// <summary>
    /// Formats the numbers beside the dial: the flight's graded time and speed change in verdict mode,
    /// otherwise the measured values of <see cref="OverlayFrame.ShownFrame"/>, matching what the dial draws.
    /// </summary>
    internal static string Describe(OverlayFrame? frame)
    {
        var text = new StringBuilder();
        if (frame is { Mode: OverlayMode.Verdict, LastReview: { } review })
        {
            text.Append($"Graded  {review.GradedSeconds:F2} of {review.DurationSeconds:F2} s");
            if (review.StartSpeed is { } start && review.EndSpeed is { } end)
            {
                text.Append($"\nSpeed   {start:F0} → {end:F0} u/s ({end - start:+0;-0;0})");
            }

            return text.ToString();
        }

        frame = frame?.ShownFrame();
        if (frame?.Speed is { } speed)
        {
            text.Append($"Speed   {speed:F0} u/s");
        }

        if (frame?.ThetaDegrees is { } theta)
        {
            text.Append($"\nAngle   {theta:+0.0;-0.0;0.0}° ± {frame.AngleErrorDegrees:F1}°");
        }

        if (frame?.Edges is { HasLockout: true } edges)
        {
            text.Append($"\nTarget  {edges.OptimalDegrees:F1}°  edge {edges.LockoutDegrees:F1}°");
        }

        if (frame is { IsGraded: true, Assessment.Efficiency: { } efficiency })
        {
            text.Append($"\nModel   {efficiency:P0} of best gain");
        }

        return text.Length > 0 ? text.ToString() : "No heading";
    }

    /// <summary>Formats the review summary. Every value is observed from the HUD, not engine timing.</summary>
    internal static string Summarize(JumpReview? review)
    {
        if (review is null)
        {
            return "Land a strafe jump to see its review.";
        }

        var text = new StringBuilder($"{review.DurationSeconds:F2} s observed   /   under {review.UnderSeconds:F2} s   "
            + $"sweet {review.SweetSeconds:F2} s   over {review.OverSeconds:F2} s");
        if (review.StartSpeed is { } start && review.EndSpeed is { } end)
        {
            text.Append($"\nSpeed {start:F0} → {end:F0} u/s");
        }

        text.Append($"   /   {review.KeySwitches} switches, {review.Pairs.Count} matched to a turn-back");
        if (review.MedianSwitchOffsetSeconds is { } offset)
        {
            var when = offset < 0 ? "before" : "after";
            text.Append($"\nKeys switched {Math.Abs(offset) * 1000:F0} ms {when} the view turned back (median)");
        }

        if (review.RejectedReads > 0)
        {
            text.Append($"   /   {review.RejectedReads} unread frame{(review.RejectedReads == 1 ? string.Empty : "s")}");
        }

        if (review.Truncated)
        {
            text.Append("   /   truncated");
        }

        return text.ToString();
    }
}
