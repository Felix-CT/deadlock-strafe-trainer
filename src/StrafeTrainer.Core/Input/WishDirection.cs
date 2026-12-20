using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Input;

/// <summary>
/// Converts held movement keys and the view yaw into the world-space wish direction that
/// the engine accelerates along.
/// </summary>
/// <remarks>
/// Offsets are relative to the view yaw and follow the Source convention (counter-clockwise
/// positive): forward 0°, left +90°, right −90°, back 180°, diagonals ±45° / ±135°. Opposite
/// keys cancel, so holding left and right together gives no sideways input.
/// </remarks>
public static class WishDirection
{
    /// <summary>
    /// Gets the wish-direction offset from the view yaw for a key combination.
    /// </summary>
    /// <param name="keys">The held movement keys.</param>
    /// <param name="offsetDegrees">
    /// The offset in degrees, in (-180, 180]; 0 when the method returns <see langword="false"/>.
    /// </param>
    /// <returns><see langword="false"/> when the keys produce no net movement input.</returns>
    public static bool TryGetOffset(MovementKeys keys, out double offsetDegrees)
    {
        var forward = Axis(keys, MovementKeys.Forward, MovementKeys.Back);
        var left = Axis(keys, MovementKeys.Left, MovementKeys.Right);
        if (forward == 0 && left == 0)
        {
            offsetDegrees = 0.0;
            return false;
        }

        offsetDegrees = Angles.Wrap180(Angles.ToDegrees(Math.Atan2(left, forward)));
        return true;
    }

    /// <summary>
    /// Gets the world yaw of the wish direction for a view yaw and key combination.
    /// </summary>
    /// <param name="viewYawDegrees">The camera / movement yaw in degrees.</param>
    /// <param name="keys">The held movement keys.</param>
    /// <param name="wishYawDegrees">
    /// The wish yaw in degrees, in (-180, 180]; 0 when the method returns <see langword="false"/>.
    /// </param>
    /// <returns><see langword="false"/> when the keys produce no net movement input.</returns>
    public static bool TryGetWishYaw(double viewYawDegrees, MovementKeys keys, out double wishYawDegrees)
    {
        if (!TryGetOffset(keys, out var offset))
        {
            wishYawDegrees = 0.0;
            return false;
        }

        wishYawDegrees = Angles.Wrap180(viewYawDegrees + offset);
        return true;
    }

    private static int Axis(MovementKeys keys, MovementKeys positive, MovementKeys negative) =>
        (keys.HasFlag(positive) ? 1 : 0) - (keys.HasFlag(negative) ? 1 : 0);
}
