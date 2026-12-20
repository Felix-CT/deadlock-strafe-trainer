namespace StrafeTrainer.Core.Geometry;

/// <summary>
/// Angle helpers in degrees, using the Source engine convention: yaw grows counter-clockwise
/// when seen from above (+X is yaw 0, +Y is yaw 90).
/// </summary>
public static class Angles
{
    /// <summary>Converts degrees to radians.</summary>
    /// <param name="degrees">Angle in degrees.</param>
    /// <returns>The angle in radians.</returns>
    public static double ToRadians(double degrees) => degrees * (Math.PI / 180.0);

    /// <summary>Converts radians to degrees.</summary>
    /// <param name="radians">Angle in radians.</param>
    /// <returns>The angle in degrees.</returns>
    public static double ToDegrees(double radians) => radians * (180.0 / Math.PI);

    /// <summary>Wraps an angle into the half-open interval (-180, 180].</summary>
    /// <param name="degrees">Any finite angle in degrees.</param>
    /// <returns>The equivalent angle in (-180, 180].</returns>
    public static double Wrap180(double degrees)
    {
        var wrapped = degrees % 360.0;
        if (wrapped <= -180.0)
        {
            wrapped += 360.0;
        }
        else if (wrapped > 180.0)
        {
            wrapped -= 360.0;
        }

        return wrapped;
    }

    /// <summary>
    /// Signed shortest rotation from <paramref name="fromDegrees"/> to <paramref name="toDegrees"/>,
    /// positive when counter-clockwise.
    /// </summary>
    /// <param name="fromDegrees">Start angle in degrees.</param>
    /// <param name="toDegrees">End angle in degrees.</param>
    /// <returns>The difference wrapped into (-180, 180].</returns>
    public static double Difference(double fromDegrees, double toDegrees) => Wrap180(toDegrees - fromDegrees);

    /// <summary>
    /// Interpolates between two angles along the shortest arc.
    /// </summary>
    /// <param name="fromDegrees">Angle at <paramref name="t"/> = 0.</param>
    /// <param name="toDegrees">Angle at <paramref name="t"/> = 1.</param>
    /// <param name="t">Interpolation factor; values outside [0, 1] extrapolate.</param>
    /// <returns>The interpolated angle wrapped into (-180, 180].</returns>
    public static double Lerp(double fromDegrees, double toDegrees, double t) =>
        Wrap180(fromDegrees + (Difference(fromDegrees, toDegrees) * t));
}
