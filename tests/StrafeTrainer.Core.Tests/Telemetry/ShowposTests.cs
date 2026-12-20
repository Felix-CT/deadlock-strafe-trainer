using StrafeTrainer.Core.Geometry;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Telemetry;

public class ShowposTests
{
    [Theory]
    [InlineData("Movement", 1079.86, -381.19, 414.57, 37.51, 410.97, 1045.82)]
    [InlineData("Jump", 18.14, -2683.55, 375.96, 54.14, 336.94, 465.01)]
    public void ReadsVideoCrops(string name, double x, double y, double z, double yaw, double speed, double held)
    {
        using var stream = GetType().Assembly.GetManifestResourceStream($"StrafeTrainer.Core.Tests.Telemetry.{name}.gray")!;
        var pixels = new byte[GlyphReader.Width * GlyphReader.Height];
        stream.ReadExactly(pixels);
        Assert.True(GlyphReader.TryRead(pixels, 42, null, out var sample, out var confidence));
        Assert.Equal(new Vector3D(x, y, z), sample.Position);
        Assert.Equal(yaw, sample.ViewYawDegrees);
        Assert.Equal(speed, sample.Speed);
        Assert.Equal(held, sample.ParenthesizedSpeed);
        Assert.Null(sample.Velocity);
        Assert.InRange(confidence, 0.5, 1);

        pixels.AsSpan(56 * GlyphReader.Width, 24 * GlyphReader.Width).Clear();
        Assert.False(GlyphReader.TryRead(pixels, 43, sample, out _, out _));
    }

    [Fact]
    public void RejectsClockReversalAndTeleportThenReacquires()
    {
        const string rows = "pos:  3341.75 -46.75 -8.00\nang:  0.00 265.09 0.00\nvel:  0.00 (1480.14)";
        Assert.True(ShowposParser.TryParse(rows, 1, null, out var first));
        Assert.Equal(-94.91, first.ViewYawDegrees, 6);
        Assert.Equal(0, first.Speed);
        Assert.False(ShowposParser.TryParse(rows, 1, first, out _));
        var reset = rows.Replace("3341", "0");
        Assert.False(ShowposParser.TryParse(reset, 1.01, first, out _));
        Assert.True(ShowposParser.TryParse(reset, 1.2, first, out _));
    }

    [Theory]
    [InlineData("361.00", "0.00 (0.00)")]
    [InlineData("90.00", "-2.00 (5.00)")]
    [InlineData("90.00", "20.00")]
    [InlineData("90.0", "0.00 (0.00)")]
    public void RejectsInvalidOrIncompleteRows(string yaw, string velocity) =>
        Assert.False(ShowposParser.TryParse($"pos: 1.00 2.00 3.00\nang: 0.00 {yaw} 0.00\nvel: {velocity}",
            0, null, out _));
}
