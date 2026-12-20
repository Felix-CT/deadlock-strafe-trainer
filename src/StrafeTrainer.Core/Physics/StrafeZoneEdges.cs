namespace StrafeTrainer.Core.Physics;

/// <summary>
/// Zone boundaries, as unsigned angles between the velocity heading and the wish direction, for
/// one horizontal speed. The zones are mirrored on the left and right side of the velocity.
/// </summary>
/// <param name="Speed">Horizontal speed <c>v</c> in u/s the edges were computed for.</param>
/// <param name="Cap">Air-control cap <c>C</c> in u/s.</param>
/// <param name="AccelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
/// <param name="LockoutDegrees">
/// Lockout edge <c>acos(C / v)</c>; 0 when <c>v ≤ C</c> (no lockout cone). Angles below it are
/// <see cref="StrafeZone.Lockout"/>. Does not depend on <c>A</c>.
/// </param>
/// <param name="OptimalDegrees">
/// Angle with the most speed gain per tick, <c>acos(clamp((C − A) / v, 0, 1))</c>. Depends on <c>A</c>.
/// </param>
/// <param name="SpeedLossDegrees">
/// Angle past which a tick removes speed, <c>90° + asin(min(A/2, C) / v)</c>; <see langword="null"/>
/// when no angle loses speed (<c>v ≤ min(A/2, C)</c>). Depends on <c>A</c>.
/// </param>
public readonly record struct StrafeZoneEdges(
    double Speed,
    double Cap,
    double AccelPerTick,
    double LockoutDegrees,
    double OptimalDegrees,
    double? SpeedLossDegrees)
{
    /// <summary>The boundary between the sweet spot and over-strafing; always 90°.</summary>
    public const double PerpendicularDegrees = 90.0;

    /// <summary>Whether there is a lockout cone at this speed (<c>v &gt; C</c>).</summary>
    public bool HasLockout => LockoutDegrees > 0.0;

    /// <summary>Width of one side of the sweet spot in degrees (lockout edge to 90°).</summary>
    public double SweetSpotWidthDegrees => PerpendicularDegrees - LockoutDegrees;
}
