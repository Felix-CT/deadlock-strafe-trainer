using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Simulation;

/// <summary>
/// Tick-based simulation of an airborne player, used as ground truth for tests and for developing
/// the overlay without the game.
/// </summary>
/// <remarks>
/// Each tick: compute the wish direction from the input, apply <see cref="AirStrafeModel.Step"/>
/// to the horizontal velocity, apply gravity, then move. Ground contact, jumps, dashes and walls
/// are not simulated.
/// </remarks>
public sealed class AirStrafeSimulator
{
    private readonly AirStrafeModel _model;

    /// <summary>Creates a simulator.</summary>
    /// <param name="profile">The hero's movement constants.</param>
    /// <param name="initialState">Starting state; its <see cref="SimulationState.Tick"/> and time are kept.</param>
    public AirStrafeSimulator(HeroProfile profile, SimulationState initialState)
    {
        _model = new AirStrafeModel(profile);
        State = initialState;
    }

    /// <summary>The model used for each tick.</summary>
    public AirStrafeModel Model => _model;

    /// <summary>The current state (end of the last simulated tick).</summary>
    public SimulationState State { get; private set; }

    /// <summary>Creates a starting state moving horizontally at a given speed and heading.</summary>
    /// <param name="speed">Horizontal speed in u/s.</param>
    /// <param name="headingDegrees">Velocity heading in degrees.</param>
    /// <param name="height">Starting height.</param>
    /// <returns>A state at tick 0 with the view yaw along the velocity.</returns>
    public static SimulationState InitialState(double speed, double headingDegrees = 0.0, double height = 0.0) =>
        new(0, 0.0, new Vector3D(0.0, 0.0, height), Vector2D.FromPolar(speed, headingDegrees), 0.0, headingDegrees);

    /// <summary>Simulates one tick.</summary>
    /// <param name="input">View yaw and keys for the tick.</param>
    /// <returns>Ground truth for the tick.</returns>
    public SimulatedTick Step(StrafeInput input)
    {
        var before = State;
        var profile = _model.Profile;
        var dt = profile.TickInterval;

        double? theta = null;
        StrafeZone? zone = null;
        var wish = Vector2D.Zero;
        if (WishDirection.TryGetWishYaw(input.ViewYawDegrees, input.Keys, out var wishYaw))
        {
            wish = Vector2D.FromYaw(wishYaw);
            theta = Angles.Difference(before.Velocity.HeadingDegrees, wishYaw);
            zone = _model.Classify(before.Speed, theta.Value);
        }

        var velocity = _model.Step(before.Velocity, wish);
        var verticalVelocity = before.VerticalVelocity - (profile.EffectiveGravity * dt);
        var averageVertical = (before.VerticalVelocity + verticalVelocity) / 2.0;
        var position = before.Position + (Vector3D.FromHorizontal(velocity, averageVertical) * dt);

        State = new SimulationState(
            before.Tick + 1,
            before.Time + dt,
            position,
            velocity,
            verticalVelocity,
            Angles.Wrap180(input.ViewYawDegrees));

        return new SimulatedTick(
            before,
            State,
            input,
            theta,
            zone,
            profile.CapAt(before.Speed),
            profile.AccelPerTickAt(before.Speed));
    }

    /// <summary>Simulates several ticks, asking a controller for the input of each one.</summary>
    /// <param name="ticks">Number of ticks to simulate.</param>
    /// <param name="controller">Chooses the input from the state at the start of each tick.</param>
    /// <returns>Ground truth for every simulated tick, in order.</returns>
    public IReadOnlyList<SimulatedTick> Run(int ticks, Func<SimulationState, StrafeInput> controller)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ticks);
        ArgumentNullException.ThrowIfNull(controller);
        var result = new List<SimulatedTick>(ticks);
        for (var i = 0; i < ticks; i++)
        {
            result.Add(Step(controller(State)));
        }

        return result;
    }
}
