using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Physics;

/// <summary>
/// <see cref="StrafeMath"/> bound to a <see cref="HeroProfile"/>, so the cap and acceleration
/// budget follow the hero and the current speed.
/// </summary>
public sealed class AirStrafeModel
{
    /// <summary>Creates a model for a validated profile.</summary>
    /// <param name="profile">The hero's movement constants.</param>
    /// <exception cref="InvalidDataException">The profile contains out-of-range values.</exception>
    public AirStrafeModel(HeroProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        profile.Validate();
        Profile = profile;
    }

    /// <summary>The hero's movement constants.</summary>
    public HeroProfile Profile { get; }

    /// <summary>Gets the zone edges for a horizontal speed.</summary>
    /// <param name="speed">Horizontal speed in u/s.</param>
    /// <returns>The zone edges using the cap for that speed.</returns>
    public StrafeZoneEdges EdgesAt(double speed) =>
        StrafeMath.ComputeEdges(speed, Profile.CapAt(speed), Profile.AccelPerTickAt(speed));

    /// <summary>Classifies an angle at a horizontal speed.</summary>
    /// <param name="speed">Horizontal speed at the start of the tick, in u/s.</param>
    /// <param name="thetaDegrees">Angle from the velocity heading to the wish direction.</param>
    /// <returns>The zone.</returns>
    public StrafeZone Classify(double speed, double thetaDegrees) =>
        StrafeMath.Classify(speed, thetaDegrees, Profile.CapAt(speed), Profile.AccelPerTickAt(speed));

    /// <summary>
    /// Evaluates one tick of air acceleration from a speed and an angle. Drag is not included.
    /// </summary>
    /// <param name="speed">Horizontal speed at the start of the tick, in u/s.</param>
    /// <param name="thetaDegrees">Signed angle from the velocity heading to the wish direction.</param>
    /// <returns>The tick outcome.</returns>
    public AirStepResult Evaluate(double speed, double thetaDegrees) =>
        StrafeMath.Step(speed, thetaDegrees, Profile.CapAt(speed), Profile.AccelPerTickAt(speed));

    /// <summary>
    /// Advances a horizontal velocity by one airborne tick: air acceleration with the cap for the
    /// starting speed, then the profile's placeholder drag.
    /// </summary>
    /// <param name="velocity">Horizontal velocity at the start of the tick.</param>
    /// <param name="wishDirection">Wish direction; zero means no movement input.</param>
    /// <returns>The horizontal velocity at the end of the tick.</returns>
    public Vector2D Step(Vector2D velocity, Vector2D wishDirection)
    {
        var speed = velocity.Length;
        var accelerated = StrafeMath.Accelerate(
            velocity, wishDirection, Profile.CapAt(speed), Profile.AccelPerTickAt(speed));
        if (Profile.AirDragPerSecond <= 0.0)
        {
            return accelerated;
        }

        return accelerated * Math.Max(0.0, 1.0 - (Profile.AirDragPerSecond * Profile.TickInterval));
    }
}
