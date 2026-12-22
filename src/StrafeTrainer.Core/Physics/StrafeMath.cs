using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Physics;

/// <summary>
/// Closed-form air-strafe math for Source-style air acceleration with Deadlock's air-control cap.
/// </summary>
/// <remarks>
/// <para>
/// Notation (see <c>docs/mechanics.md</c> for the derivation): <c>v</c> horizontal speed before the
/// tick, <c>θ</c> angle between the velocity heading at the start of the tick and the wish direction,
/// <c>C</c> air-control cap, <c>A</c> per-tick acceleration budget, <c>x = v·cosθ</c> the velocity
/// already along the wish direction.
/// </para>
/// <para>
/// Each tick adds <c>s = max(0, min(A, C − x))</c> along the wish direction, so
/// <c>Δ(v²) = s·(2x + s)</c>. The angle must be measured against the velocity from the start of
/// the tick. With <c>0 &lt; A &lt; C &lt; v</c>, an optimal input reaches this tick's cap. Measured
/// after the tick it appears on the lockout edge, or inside lockout if the next cap is lower.
/// </para>
/// </remarks>
public static class StrafeMath
{
    /// <summary>
    /// Applies one tick of air acceleration to a velocity, like Source's <c>AirAccelerate</c> with
    /// the wish speed clamped to the air-control cap.
    /// </summary>
    /// <param name="velocity">Horizontal velocity at the start of the tick.</param>
    /// <param name="wishDirection">Wish direction; normalized internally. Zero means no input.</param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <param name="accelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
    /// <returns>The horizontal velocity after the tick.</returns>
    public static Vector2D Accelerate(Vector2D velocity, Vector2D wishDirection, double cap, double accelPerTick)
    {
        ValidateCapAndAccel(cap, accelPerTick);
        var wish = wishDirection.Normalized();
        if (wish == Vector2D.Zero)
        {
            return velocity;
        }

        var addSpeed = cap - velocity.Dot(wish);
        if (addSpeed <= 0.0)
        {
            return velocity;
        }

        return velocity + (wish * Math.Min(accelPerTick, addSpeed));
    }

    /// <summary>Evaluates one tick of air acceleration from a speed and an angle.</summary>
    /// <param name="speed">Horizontal speed <c>v</c> at the start of the tick, in u/s.</param>
    /// <param name="thetaDegrees">
    /// Signed angle from the velocity heading to the wish direction; any value, wrapped internally.
    /// </param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <param name="accelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
    /// <returns>The added speed, new speed, heading deflection and zone.</returns>
    public static AirStepResult Step(double speed, double thetaDegrees, double cap, double accelPerTick)
    {
        ValidateSpeed(speed);
        ValidateCapAndAccel(cap, accelPerTick);
        var signed = WrapTheta(thetaDegrees);
        var radians = Angles.ToRadians(Math.Abs(signed));
        var cos = Math.Cos(radians);
        var x = speed * cos;
        var s = AddedSpeedFromProjection(x, cap, accelPerTick);

        var along = speed + (s * cos);
        var across = s * Math.Sin(radians);
        var newSpeed = Math.Sqrt((along * along) + (across * across));
        var deflection = Angles.ToDegrees(Math.Atan2(across, along));
        if (signed < 0.0)
        {
            deflection = -deflection;
        }

        return new AirStepResult(s, newSpeed, newSpeed - speed, deflection, ClassifyProjection(x, s, cap, Math.Abs(signed)));
    }

    /// <summary>Classifies an angle into a <see cref="StrafeZone"/>.</summary>
    /// <param name="speed">Horizontal speed <c>v</c> at the start of the tick, in u/s.</param>
    /// <param name="thetaDegrees">Signed or unsigned angle from velocity to wish direction.</param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <param name="accelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
    /// <returns>The zone the angle falls in.</returns>
    public static StrafeZone Classify(double speed, double thetaDegrees, double cap, double accelPerTick)
    {
        ValidateSpeed(speed);
        ValidateCapAndAccel(cap, accelPerTick);
        var abs = Math.Abs(WrapTheta(thetaDegrees));
        var x = speed * Math.Cos(Angles.ToRadians(abs));
        return ClassifyProjection(x, AddedSpeedFromProjection(x, cap, accelPerTick), cap, abs);
    }

    /// <summary>
    /// Lockout edge <c>acos(C / v)</c>: below this angle a tick adds nothing. 0 when <c>v ≤ C</c>.
    /// </summary>
    /// <param name="speed">Horizontal speed <c>v</c> in u/s.</param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <returns>The edge in degrees, in [0, 90).</returns>
    public static double LockoutEdgeDegrees(double speed, double cap)
    {
        ValidateSpeed(speed);
        ValidateCapAndAccel(cap, 0.0);
        return speed <= cap ? 0.0 : Angles.ToDegrees(Math.Acos(cap / speed));
    }

    /// <summary>
    /// Angle with the most speed gain per tick, <c>acos(clamp((C − A) / v, 0, 1))</c>: 90° when
    /// <c>A ≥ C</c> and 0° when <c>v ≤ C − A</c>. Returns 0 at zero speed, where the heading is
    /// undefined and every direction gives the same result.
    /// </summary>
    /// <param name="speed">Horizontal speed <c>v</c> in u/s.</param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <param name="accelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
    /// <returns>The optimal angle in degrees, in [0, 90].</returns>
    public static double OptimalAngleDegrees(double speed, double cap, double accelPerTick)
    {
        ValidateSpeed(speed);
        ValidateCapAndAccel(cap, accelPerTick);
        if (speed <= 0.0)
        {
            return 0.0;
        }

        return Angles.ToDegrees(Math.Acos(Math.Clamp((cap - accelPerTick) / speed, 0.0, 1.0)));
    }

    /// <summary>
    /// Angle past which a tick removes speed, <c>90° + asin(min(A/2, C) / v)</c>.
    /// </summary>
    /// <param name="speed">Horizontal speed <c>v</c> in u/s.</param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <param name="accelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
    /// <returns>
    /// The edge in degrees, in [90, 180]; <see langword="null"/> when no angle loses speed
    /// (<c>v ≤ min(A/2, C)</c> or <c>A = 0</c>).
    /// </returns>
    public static double? SpeedLossEdgeDegrees(double speed, double cap, double accelPerTick)
    {
        ValidateSpeed(speed);
        ValidateCapAndAccel(cap, accelPerTick);
        var margin = Math.Min(accelPerTick / 2.0, cap);
        if (margin <= 0.0 || speed <= margin)
        {
            return null;
        }

        return 90.0 + Angles.ToDegrees(Math.Asin(margin / speed));
    }

    /// <summary>Computes every zone edge for one speed.</summary>
    /// <param name="speed">Horizontal speed <c>v</c> in u/s.</param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <param name="accelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
    /// <returns>The lockout, optimal and speed-loss edges.</returns>
    public static StrafeZoneEdges ComputeEdges(double speed, double cap, double accelPerTick) =>
        new(
            speed,
            cap,
            accelPerTick,
            LockoutEdgeDegrees(speed, cap),
            OptimalAngleDegrees(speed, cap, accelPerTick),
            SpeedLossEdgeDegrees(speed, cap, accelPerTick));

    /// <summary>Largest possible speed gain in one tick (at the optimal angle).</summary>
    /// <param name="speed">Horizontal speed <c>v</c> in u/s.</param>
    /// <param name="cap">Air-control cap <c>C</c> in u/s.</param>
    /// <param name="accelPerTick">Per-tick acceleration budget <c>A</c> in u/s.</param>
    /// <returns>The gain in u/s; never negative.</returns>
    public static double MaxSpeedGain(double speed, double cap, double accelPerTick) =>
        Step(speed, OptimalAngleDegrees(speed, cap, accelPerTick), cap, accelPerTick).SpeedGain;

    private static double AddedSpeedFromProjection(double x, double cap, double accelPerTick) =>
        Math.Max(0.0, Math.Min(accelPerTick, cap - x));

    private static StrafeZone ClassifyProjection(double x, double s, double cap, double absThetaDegrees)
    {
        if (x >= cap)
        {
            return StrafeZone.Lockout;
        }

        if (absThetaDegrees <= StrafeZoneEdges.PerpendicularDegrees)
        {
            return StrafeZone.SweetSpot;
        }

        return s * ((2.0 * x) + s) < 0.0 ? StrafeZone.SpeedLoss : StrafeZone.OverStrafe;
    }

    private static double WrapTheta(double thetaDegrees)
    {
        if (!double.IsFinite(thetaDegrees))
        {
            throw new ArgumentOutOfRangeException(nameof(thetaDegrees), thetaDegrees, "Angle must be finite.");
        }

        return Angles.Wrap180(thetaDegrees);
    }

    private static void ValidateSpeed(double speed)
    {
        if (!double.IsFinite(speed) || speed < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "Speed must be finite and not negative.");
        }
    }

    private static void ValidateCapAndAccel(double cap, double accelPerTick)
    {
        if (!double.IsFinite(cap) || cap <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(cap), cap, "Cap must be finite and greater than 0.");
        }

        if (!double.IsFinite(accelPerTick) || accelPerTick < 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(accelPerTick), accelPerTick, "Acceleration must be finite and not negative.");
        }
    }
}
