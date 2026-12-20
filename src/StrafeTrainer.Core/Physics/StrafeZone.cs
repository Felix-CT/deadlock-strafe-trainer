namespace StrafeTrainer.Core.Physics;

/// <summary>
/// Where the angle between velocity and wish direction falls, from the player's point of view.
/// </summary>
public enum StrafeZone
{
    /// <summary>
    /// Under-strafing: the wish direction is so close to the velocity that its projection already
    /// exceeds the cap, so the tick adds no speed and no turn.
    /// </summary>
    Lockout,

    /// <summary>
    /// The useful window from the lockout edge to 90°: every angle here gains speed, with the
    /// most gain at <see cref="StrafeZoneEdges.OptimalDegrees"/>.
    /// </summary>
    SweetSpot,

    /// <summary>
    /// Over-strafing past 90°: the tick still gains a little speed (or breaks even) but much
    /// less than in the sweet spot, while turning the velocity faster.
    /// </summary>
    OverStrafe,

    /// <summary>Far past 90°: the tick removes speed.</summary>
    SpeedLoss,
}
