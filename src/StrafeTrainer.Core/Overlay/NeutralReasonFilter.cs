namespace StrafeTrainer.Core.Overlay;

/// <summary>
/// Debounces the neutral reason. A stretch of neutral frames shows its first reason at once; after
/// that a different reason replaces it only once it persists for
/// <see cref="OverlayPipeline.NeutralSettleSeconds"/>, so alternating reasons don't flicker.
/// </summary>
internal sealed class NeutralReasonFilter
{
    private CoachingText? _shown;
    private CoachingText _candidate;
    private double _candidateSince;

    /// <summary>Ends the neutral stretch, so the next reason is shown at once.</summary>
    internal void Reset() => _shown = null;

    /// <summary>Returns the reason to display for a neutral frame at <paramref name="time"/>.</summary>
    internal CoachingText Show(CoachingText reason, double time)
    {
        if (_shown is not { } shown || time < _candidateSince)
        {
            (_shown, _candidate, _candidateSince) = (reason, reason, time);
            return reason;
        }

        if (reason != _candidate)
        {
            (_candidate, _candidateSince) = (reason, time);
        }
        else if (reason != shown && time - _candidateSince >= OverlayPipeline.NeutralSettleSeconds)
        {
            _shown = reason;
        }

        return _shown.Value;
    }
}
