using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Simulation;

/// <summary>
/// A deterministic, clearly simulated practice run for trying the overlay without the game: ground
/// runs, then jumps off short ledges that under-strafe, strafe in the sweet spot, over-strafe and mix
/// all three while alternating left and right.
/// </summary>
/// <remarks>
/// Ground movement is scripted (constant height, smooth speed changes), so it says nothing about
/// ground physics. Flight uses <see cref="AirStrafeSimulator"/> with the profile's provisional
/// constants. Readings mimic practice capture: about 200 fps with jitter, two decimals, a scalar
/// speed and the practice yaw phase; inputs are marked uncertain for 32 ms after each key change.
/// </remarks>
public static class PracticeDemo
{
    /// <summary>Vertical launch speed of every simulated jump.</summary>
    public const double JumpSpeed = 290;

    /// <summary>How far each ledge drops, which lengthens each flight to about 0.9 s.</summary>
    public const double LedgeDrop = 60;

    private const double GroundSeconds = 0.6;
    private const double SideSeconds = 0.3;
    private const double UncertainSeconds = 0.032;

    private enum Style
    {
        Under,
        Sweet,
        Over,
    }

    private sealed record Jump(double Speed, Style[] Segments);

    /// <summary>Generates the run as accepted capture frames, in capture order.</summary>
    /// <param name="profile">Movement constants; <see cref="HeroProfiles.Default"/> when omitted.</param>
    /// <param name="seed">Seed for frame jitter.</param>
    public static SessionFrame[] Generate(HeroProfile? profile = null, int seed = 7)
    {
        profile ??= HeroProfiles.Default;
        var model = new AirStrafeModel(profile);
        Jump[] jumps =
        [
            new(330, [Style.Under, Style.Under, Style.Under]),
            new(250, [Style.Sweet, Style.Sweet, Style.Sweet]),
            new(380, [Style.Over, Style.Over, Style.Over]),
            new(300, [Style.Under, Style.Sweet, Style.Over]),
        ];

        var ticks = new List<SimulatedTick>();
        var state = AirStrafeSimulator.InitialState(jumps[0].Speed, 0, 0);
        foreach (var jump in jumps)
        {
            state = Ground(profile, ticks, state, jump.Speed);
            state = Fly(profile, model, ticks, state, jump.Segments);
        }

        state = Ground(profile, ticks, state, 300);
        var readings = SyntheticTelemetry.Generate(ticks, new()
        {
            FrameRate = 200,
            FrameJitterSeconds = 0.0015,
            Velocity = VelocityReadout.Scalar,
            DecimalPlaces = 2,
            YawLeadSeconds = profile.TickInterval / 2 - 0.025,
            Seed = seed,
        });

        var frames = new SessionFrame[readings.Count];
        var changed = double.NegativeInfinity;
        var previousKeys = MovementKeys.Forward;
        for (var i = 0; i < readings.Count; i++)
        {
            var reading = readings[i].Reading;
            var keys = readings[i].TrueTick.Input.Keys;
            // Start the capture clock at 1 s so jitter never produces a negative timestamp.
            var time = reading.Timestamp + 1;
            if (keys != previousKeys)
            {
                changed = time;
                previousKeys = keys;
            }

            frames[i] = new SessionFrame(i + 1, time, reading.Position.X, reading.Position.Y,
                reading.Position.Z, reading.ViewYawDegrees, reading.Speed!.Value, reading.Speed.Value, 1, keys, time)
            {
                InputUncertain = time - changed < UncertainSeconds,
            };
        }

        return frames;
    }

    private static SimulationState Ground(HeroProfile profile, List<SimulatedTick> ticks, SimulationState state,
        double targetSpeed)
    {
        var dt = profile.TickInterval;
        var start = state with { VerticalVelocity = 0, ViewYawDegrees = state.Velocity.HeadingDegrees };
        state = start;
        for (var i = 0; i < GroundSeconds / dt; i++)
        {
            var speed = state.Speed + Math.Clamp(targetSpeed - state.Speed, -300 * dt, 300 * dt);
            var velocity = Vector2D.FromPolar(speed, state.Velocity.HeadingDegrees);
            var next = state with
            {
                Tick = state.Tick + 1,
                Time = state.Time + dt,
                Position = state.Position + (Vector3D.FromHorizontal(velocity, 0) * dt),
                Velocity = velocity,
            };
            ticks.Add(new SimulatedTick(state, next, new StrafeInput(next.ViewYawDegrees, MovementKeys.Forward),
                null, null, profile.CapAt(state.Speed), profile.AccelPerTickAt(state.Speed)));
            state = next;
        }

        return state;
    }

    private static SimulationState Fly(HeroProfile profile, AirStrafeModel model, List<SimulatedTick> ticks,
        SimulationState state, Style[] segments)
    {
        var floor = state.Position.Z - LedgeDrop;
        var launch = state.Time;
        var simulator = new AirStrafeSimulator(profile, state with { VerticalVelocity = JumpSpeed });
        while (true)
        {
            var tick = simulator.Step(Aim(model, simulator.State, launch, segments));
            if (tick.After.Position.Z <= floor)
            {
                // Land on the lower floor without simulating ground contact.
                var landed = tick.After with
                {
                    Position = tick.After.Position with { Z = floor },
                    VerticalVelocity = 0,
                };
                ticks.Add(tick with { After = landed });
                return landed;
            }

            ticks.Add(tick);
        }
    }

    private static StrafeInput Aim(AirStrafeModel model, SimulationState state, double launch, Style[] segments)
    {
        var elapsed = state.Time - launch;
        var index = Math.Min((int)(elapsed / SideSeconds), segments.Length - 1);
        var keys = index % 2 == 0 ? MovementKeys.Left : MovementKeys.Right;
        var side = keys == MovementKeys.Left ? 1 : -1;
        var edges = model.EdgesAt(state.Speed);
        var theta = segments[index] switch
        {
            // Lockout adds no speed and no turn, so creep the view toward the side to keep turning.
            Style.Under => edges.LockoutDegrees - 18 + (40 * (elapsed - (index * SideSeconds))),
            Style.Sweet => edges.OptimalDegrees + 1.5,
            _ => 96,
        };
        WishDirection.TryGetOffset(keys, out var offset);
        return new StrafeInput(Angles.Wrap180(state.Velocity.HeadingDegrees + (side * theta) - offset), keys);
    }
}
