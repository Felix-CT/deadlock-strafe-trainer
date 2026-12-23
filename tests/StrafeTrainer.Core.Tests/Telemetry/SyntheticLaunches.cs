using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Telemetry;

/// <summary>Scalar HUD readings for a ground run followed by one or more ballistic launches.</summary>
internal static class SyntheticLaunches
{
    internal const double Gravity = 800;
    internal const double Step = 0.005;

    /// <summary>A takeoff that sets both velocity components from wherever the player is.</summary>
    internal readonly record struct Launch(double Time, double VerticalSpeed, double HorizontalSpeed);

    /// <summary>
    /// Readings every <see cref="Step"/> seconds: a level run at <paramref name="runSpeed"/> along +X, then each
    /// launch in time order. Yaw is fixed and the left key is held, so only the movement state matters.
    /// </summary>
    internal static SessionFrame[] Frames(double seconds, double runSpeed, params Launch[] launches)
    {
        var frames = new List<SessionFrame>();
        for (var i = 0; i * Step <= seconds + 1e-9; i++)
        {
            var t = i * Step;
            double x = 0, z = 0, vx = runSpeed, vz = 0, from = 0;
            var airborne = false;
            void Advance(double dt)
            {
                x += vx * dt;
                if (airborne)
                {
                    z += vz * dt - Gravity / 2 * dt * dt;
                    vz -= Gravity * dt;
                }
            }

            foreach (var launch in launches.Where(l => l.Time <= t))
            {
                Advance(launch.Time - from);
                from = launch.Time;
                (vx, vz, airborne) = (launch.HorizontalSpeed, launch.VerticalSpeed, true);
            }

            Advance(t - from);
            frames.Add(new SessionFrame(i + 1, t, x, 0, z, -10, Math.Sqrt(vx * vx + vz * vz), 1500, 0.95,
                MovementKeys.Left, t));
        }

        return [.. frames];
    }
}
