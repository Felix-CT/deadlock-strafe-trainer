using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Simulation;

/// <summary>Ready-made input controllers for <see cref="AirStrafeSimulator.Run"/>.</summary>
public static class StrafeControllers
{
    /// <summary>
    /// Holds the given keys and aims so that the wish direction stays at a fixed angle from the
    /// current velocity heading.
    /// </summary>
    /// <param name="thetaDegrees">
    /// Unsigned angle between velocity and wish direction. The side follows the keys: left of the
    /// velocity for <see cref="MovementKeys.Left"/>, right for <see cref="MovementKeys.Right"/>.
    /// </param>
    /// <param name="keys">Movement keys to hold.</param>
    /// <returns>The controller.</returns>
    public static Func<SimulationState, StrafeInput> HoldAngle(double thetaDegrees, MovementKeys keys) =>
        state => Aim(state, Math.Abs(thetaDegrees), keys);

    /// <summary>
    /// Holds the given keys and aims at the model's optimal angle for the current speed, plus an
    /// optional error.
    /// </summary>
    /// <param name="model">Model that defines the optimal angle.</param>
    /// <param name="keys">Movement keys to hold.</param>
    /// <param name="errorDegrees">
    /// Added to the optimal angle; positive over-strafes, negative under-strafes.
    /// </param>
    /// <returns>The controller.</returns>
    public static Func<SimulationState, StrafeInput> HoldOptimal(
        AirStrafeModel model, MovementKeys keys, double errorDegrees = 0.0)
    {
        ArgumentNullException.ThrowIfNull(model);
        return state => Aim(state, Math.Abs(model.EdgesAt(state.Speed).OptimalDegrees + errorDegrees), keys);
    }

    /// <summary>
    /// Alternates two controllers every <paramref name="ticksPerSide"/> ticks, like switching
    /// between left and right strafes.
    /// </summary>
    /// <param name="ticksPerSide">Ticks before switching.</param>
    /// <param name="first">Controller used first.</param>
    /// <param name="second">Controller used second.</param>
    /// <returns>The controller.</returns>
    public static Func<SimulationState, StrafeInput> Alternate(
        int ticksPerSide, Func<SimulationState, StrafeInput> first, Func<SimulationState, StrafeInput> second)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(ticksPerSide, 1);
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        return state => (state.Tick / ticksPerSide) % 2 == 0 ? first(state) : second(state);
    }

    private static StrafeInput Aim(SimulationState state, double unsignedTheta, MovementKeys keys)
    {
        if (!WishDirection.TryGetOffset(keys, out var offset))
        {
            return new StrafeInput(state.ViewYawDegrees, keys);
        }

        var side = offset < 0.0 ? -1.0 : 1.0;
        var wishYaw = state.Velocity.HeadingDegrees + (side * unsignedTheta);
        return new StrafeInput(Angles.Wrap180(wishYaw - offset), keys);
    }
}
