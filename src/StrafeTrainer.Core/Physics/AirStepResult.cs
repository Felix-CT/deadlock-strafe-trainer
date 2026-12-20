namespace StrafeTrainer.Core.Physics;

/// <summary>Outcome of one air-acceleration tick at a given speed and angle.</summary>
/// <param name="AddedSpeed">
/// Speed <c>s</c> added along the wish direction, <c>max(0, min(A, C − v·cosθ))</c>.
/// </param>
/// <param name="NewSpeed">Horizontal speed after the tick.</param>
/// <param name="SpeedGain">Change in horizontal speed over the tick (negative when speed is lost).</param>
/// <param name="HeadingDeflectionDegrees">
/// How far the velocity heading turned, <c>atan2(s·sinθ, v + s·cosθ)</c>, signed like the input
/// angle (counter-clockwise positive).
/// </param>
/// <param name="Zone">Zone of the input angle.</param>
public readonly record struct AirStepResult(
    double AddedSpeed,
    double NewSpeed,
    double SpeedGain,
    double HeadingDeflectionDegrees,
    StrafeZone Zone);
