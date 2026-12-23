using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Telemetry;

/// <summary>One causal estimate. Missing directions or input never imply a zero-degree angle.</summary>
/// <param name="Time">Capture timestamp in seconds.</param>
/// <param name="State">Movement state supported by recent readings.</param>
/// <param name="Keys">Movement keys at this frame.</param>
/// <param name="InputUncertain">Whether key timing or a transition prevents pairing.</param>
/// <param name="PreStepVelocity">Estimated XY velocity before the displayed command, in u/s.</param>
/// <param name="ThetaDegrees">Signed angle from that velocity to the wish direction, when known.</param>
/// <param name="AngleErrorDegrees">Angular allowance for rounding and alternative timing hypotheses.</param>
/// <param name="SpeedError">Horizontal speed allowance in u/s for the same hypotheses.</param>
/// <param name="YawRateDegrees">Signed sustained view turn in degrees/s, zero for a stop or reversal.</param>
public readonly record struct MotionEstimate(double Time, MovementState State, MovementKeys Keys,
    bool InputUncertain, Vector2D? PreStepVelocity, double? ThetaDegrees, double AngleErrorDegrees,
    double SpeedError, double YawRateDegrees)
{
    /// <summary>
    /// Whether the temporary dash-jump boost applies to the step that <see cref="ThetaDegrees"/> grades.
    /// Always <see cref="Telemetry.DashBoost.None"/> outside confirmed flight.
    /// </summary>
    public DashBoost DashBoost { get; init; }

    /// <summary>How the current flight began; set on airborne estimates that carry a velocity.</summary>
    public FlightLaunch? Launch { get; init; }
}
