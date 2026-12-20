using StrafeTrainer.Core.Geometry;

namespace StrafeTrainer.Core.Tests.Geometry;

public class AnglesTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(180, 180)]
    [InlineData(-180, 180)]
    [InlineData(540, 180)]
    [InlineData(-190, 170)]
    [InlineData(359.5, -0.5)]
    [InlineData(-720.25, -0.25)]
    public void Wrap180MapsIntoHalfOpenRange(double input, double expected) =>
        Assert.Equal(expected, Angles.Wrap180(input), 1e-9);

    [Fact]
    public void DifferenceAndLerpTakeTheShortArcAcrossTheSeam()
    {
        Assert.Equal(20, Angles.Difference(170, -170), 1e-9);
        Assert.Equal(-20, Angles.Difference(-170, 170), 1e-9);
        Assert.Equal(180, Angles.Lerp(170, -170, 0.5), 1e-9);
    }

    [Fact]
    public void HeadingIsCounterClockwiseFromPositiveX()
    {
        Assert.Equal(90, new Vector2D(0, 1).HeadingDegrees, 1e-9);
        Assert.Equal(-90, new Vector2D(0, -1).HeadingDegrees, 1e-9);
        Assert.True(new Vector2D(1, 0).Cross(new Vector2D(0, 1)) > 0);
        Assert.Equal(0, new Vector2D(1, 0).Rotate(90).X, 1e-12);
        Assert.Equal(1, new Vector2D(1, 0).Rotate(90).Y, 1e-12);
    }
}
