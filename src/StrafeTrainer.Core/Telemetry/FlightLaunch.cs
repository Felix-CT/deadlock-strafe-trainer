using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>How the current flight began, as far as the readings show.</summary>
public enum LaunchKind
{
    /// <summary>
    /// The launch rules out a dash-jump boost: an ordinary or double jump, a vent, a drop from a
    /// ledge, or a flight whose unseen start is too far from the dash-jump signature.
    /// </summary>
    Ordinary,

    /// <summary>
    /// A dash-jump boost can't be ruled out: the takeoff was missed or ambiguous, or a second impulse
    /// arrived while an earlier dash-jump's boost could still apply.
    /// </summary>
    Uncertain,

    /// <summary>The takeoff matched the observed dash-jump launch speed and horizontal speed.</summary>
    DashJump,
}

/// <summary>Whether the temporary dash-jump boost applies to one movement step.</summary>
public enum DashBoost
{
    /// <summary>No boost: an ordinary flight, or the boost window has certainly ended.</summary>
    None,

    /// <summary>A detected dash-jump's boost certainly covers this step.</summary>
    Active,

    /// <summary>The boost may or may not apply, so a grade must hold with and without it.</summary>
    Uncertain,
}

/// <summary>The evaluated start of the current flight, in capture time.</summary>
/// <param name="Kind">What the takeoff shows about a dash-jump boost.</param>
/// <param name="EarliestTakeoff">
/// Earliest capture time, in seconds, of the takeoff whose boost may apply. That is this flight's own
/// takeoff, or an earlier dash-jump's when a second impulse arrived inside its boost window. For an unseen
/// takeoff it is the range a dash-jump would need to produce the observed arc. NaN when no takeoff time
/// is known and none can have granted a boost.
/// </param>
/// <param name="LatestTakeoff">Latest capture time of the same takeoff, in seconds.</param>
/// <param name="LaunchSpeed">Vertical speed at this flight's own takeoff in u/s, when the takeoff was seen.</param>
/// <param name="HorizontalSpeed">XY speed when the flight was confirmed, in u/s.</param>
public readonly record struct FlightLaunch(LaunchKind Kind, double EarliestTakeoff, double LatestTakeoff,
    double? LaunchSpeed, double HorizontalSpeed)
{
    /// <summary>
    /// Boost status for a step at <paramref name="time"/>. Active needs a detected dash-jump whose whole
    /// takeoff interval lies between 0 and <see cref="HeroProfiles.DashJumpBoostSeconds"/> before the
    /// step; None needs a step at least <see cref="HeroProfiles.DashJumpBoostMaxSeconds"/> after every
    /// possible takeoff.
    /// </summary>
    /// <param name="time">Capture time of the movement step in seconds.</param>
    /// <param name="timingError">Uncertainty of that time, in seconds, applied in both directions.</param>
    public DashBoost BoostAt(double time, double timingError)
    {
        var shortest = time - timingError - LatestTakeoff;
        if (Kind == LaunchKind.Ordinary || !(shortest < HeroProfiles.DashJumpBoostMaxSeconds))
        {
            return DashBoost.None;
        }

        var longest = time + timingError - EarliestTakeoff;
        return Kind == LaunchKind.DashJump && shortest >= 0 && longest <= HeroProfiles.DashJumpBoostSeconds
            ? DashBoost.Active : DashBoost.Uncertain;
    }
}
