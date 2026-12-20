using StrafeTrainer.Core.Input;

namespace StrafeTrainer.Core.Tests.Input;

public class WishDirectionTests
{
    [Theory]
    [InlineData(MovementKeys.Forward, 0)]
    [InlineData(MovementKeys.Left, 90)]
    [InlineData(MovementKeys.Right, -90)]
    [InlineData(MovementKeys.Back, 180)]
    [InlineData(MovementKeys.Forward | MovementKeys.Left, 45)]
    [InlineData(MovementKeys.Forward | MovementKeys.Right, -45)]
    [InlineData(MovementKeys.Back | MovementKeys.Left, 135)]
    [InlineData(MovementKeys.Back | MovementKeys.Right, -135)]
    [InlineData(MovementKeys.Left | MovementKeys.Right | MovementKeys.Forward, 0)]
    [InlineData(MovementKeys.Forward | MovementKeys.Back | MovementKeys.Left, 90)]
    public void KeyCombinationsMapToSourceOffsets(MovementKeys keys, double expected)
    {
        Assert.True(WishDirection.TryGetOffset(keys, out var offset));
        Assert.Equal(expected, offset, 1e-9);
    }

    [Theory]
    [InlineData(MovementKeys.None)]
    [InlineData(MovementKeys.Left | MovementKeys.Right)]
    [InlineData(MovementKeys.Forward | MovementKeys.Back)]
    [InlineData(MovementKeys.Forward | MovementKeys.Back | MovementKeys.Left | MovementKeys.Right)]
    public void CancellingKeysGiveNoInput(MovementKeys keys) =>
        Assert.False(WishDirection.TryGetOffset(keys, out _));

    [Fact]
    public void WishYawAddsOffsetToViewYawAndWraps()
    {
        Assert.True(WishDirection.TryGetWishYaw(170, MovementKeys.Left, out var wishYaw));
        Assert.Equal(-100, wishYaw, 1e-9);
    }
}
