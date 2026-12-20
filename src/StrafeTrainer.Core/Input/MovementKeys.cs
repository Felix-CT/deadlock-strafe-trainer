namespace StrafeTrainer.Core.Input;

/// <summary>
/// The movement keys that are currently held, independent of the physical key binds.
/// </summary>
[Flags]
public enum MovementKeys
{
    /// <summary>No movement key is held.</summary>
    None = 0,

    /// <summary>Move forward (default bind W).</summary>
    Forward = 1 << 0,

    /// <summary>Move backward (default bind S).</summary>
    Back = 1 << 1,

    /// <summary>Strafe left (default bind A).</summary>
    Left = 1 << 2,

    /// <summary>Strafe right (default bind D).</summary>
    Right = 1 << 3,
}
