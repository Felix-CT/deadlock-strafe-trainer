namespace StrafeTrainer.Core.Overlay;

/// <summary>
/// Decides what a live overlay may draw from the latest accepted reading, given its age. Rejected
/// HUD reads never refresh a reading, so a stalled or unreadable HUD turns a live cue into a held
/// one (see <see cref="OverlayFrame.Expire"/>), then hides the overlay.
/// </summary>
public static class OverlayFreshness
{
    /// <summary>
    /// Age after which a live cue is shown as held while the last measurement stays visible. Matches
    /// the 50 ms continuity limit the assessor applies between readings.
    /// </summary>
    public const double ExpireAfterSeconds = 0.050;

    /// <summary>Age after which the overlay is hidden entirely.</summary>
    public const double HideAfterSeconds = 0.250;

    /// <summary>Smallest fade of a held cue worth a redraw while its reading ages.</summary>
    public const double OpacityStep = 0.05;

    /// <summary>
    /// Returns <paramref name="latest"/> while fresh, its expired form while aging, and null when it
    /// is missing, too old or of unknown age.
    /// </summary>
    public static OverlayFrame? Apply(OverlayFrame? latest, double ageSeconds)
    {
        if (latest is null || !(ageSeconds >= 0 && ageSeconds < HideAfterSeconds))
        {
            return null;
        }

        return ageSeconds > ExpireAfterSeconds ? latest.Expire(ageSeconds) : latest;
    }

    /// <summary>
    /// Whether drawing <paramref name="next"/> would look the same as the <paramref name="drawn"/>
    /// frame: it is the same frame, or both are expired forms of one reading whose held cue has faded
    /// by less than <see cref="OpacityStep"/>. Lets a poll loop skip redundant redraws.
    /// </summary>
    public static bool LooksUnchanged(OverlayFrame? next, OverlayFrame? drawn) =>
        ReferenceEquals(next, drawn)
        || (next is { Expired: true } && drawn is { Expired: true } && next.Sequence == drawn.Sequence
            && Math.Abs(next.CueOpacity - drawn.CueOpacity) < OpacityStep);
}
