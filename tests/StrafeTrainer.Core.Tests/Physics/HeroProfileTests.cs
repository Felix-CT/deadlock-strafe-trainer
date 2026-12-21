using StrafeTrainer.Core.Physics;

namespace StrafeTrainer.Core.Tests.Physics;

public class HeroProfileTests
{
    [Theory]
    [InlineData(0, 699.99, 80)]
    [InlineData(0, 700, 50)]
    [InlineData(100, 650, 80)]
    [InlineData(100, 700, 65)]
    [InlineData(100, 750, 50)]
    public void CapCurveSupportsStepAndBlend(double blendWidth, double speed, double expected)
    {
        var curve = new AirControlCurve { BlendWidth = blendWidth };
        Assert.Equal(expected, curve.CapAt(speed), 1e-9);
    }

    [Fact]
    public void CelesteMultipliersApplyToCapAccelerationAndGravity()
    {
        var celeste = HeroProfiles.ForHero(" celeste ");
        Assert.Equal(80 * 1.44, celeste.CapAt(450), 1e-9);
        Assert.Equal(50 * 1.44, celeste.CapAt(900), 1e-9);
        Assert.Equal(HeroProfiles.Default.AccelPerTick * 1.10, celeste.AccelPerTick, 1e-9);
        Assert.Equal(600, celeste.EffectiveGravity, 1e-9);
        Assert.Same(HeroProfiles.Default, HeroProfiles.ForHero("Haze"));
    }

    [Fact]
    public void VioletAndDefaultPredictSameOrdinaryTurnWithoutClaimingFullCalibration()
    {
        var violet = HeroProfiles.ForHero(" violet ");
        Assert.Same(HeroProfiles.Violet, violet);
        foreach (var profile in new[] { violet, HeroProfiles.Default })
        {
            var model = new AirStrafeModel(profile);
            Assert.Equal(79.49, model.EdgesAt(370).OptimalDegrees, 0.01);
            Assert.Equal(12.5, model.Evaluate(370, 90).AddedSpeed, 1e-9);
            Assert.False(profile.IsAccelerationCalibrated);
        }
    }

    [Fact]
    public void ExistingJsonDoesNotAcquireTheNewBuiltInEstimate()
    {
        var legacy = HeroProfileJson.Deserialize("""{"hero":"Legacy","schemaVersion":1}""");
        var custom = HeroProfileJson.Deserialize("""{"hero":"Custom","airAcceleration":960}""");
        Assert.Equal(46.875, legacy.AccelPerTick);
        Assert.Equal(15, custom.AccelPerTick);
    }

    [Fact]
    public void AirControlBoostStacksOnHeroMultiplier()
    {
        var boosted = HeroProfiles.Celeste.WithAirControlBoost(HeroProfiles.DashJumpAirControlBoost);
        Assert.Equal(80 * 1.44 * 1.3, boosted.CapAt(450), 1e-9);
    }

    [Fact]
    public void JsonRoundTripPreservesProfile()
    {
        var profile = HeroProfiles.Celeste with
        {
            GameBuild = "test-build",
            CheckedOn = new DateOnly(2026, 1, 2),
            Confidence = ProfileConfidence.Calibrated,
            AirControl = new AirControlCurve { ThresholdSpeed = 650, BlendWidth = 40 },
        };

        var json = HeroProfileJson.Serialize(profile);

        Assert.Contains("\"confidence\": \"calibrated\"", json);
        Assert.Equal(profile, HeroProfileJson.Deserialize(json));
    }

    [Fact]
    public void NewerSchemaVersionIsRejected()
    {
        var json = HeroProfileJson.Serialize(HeroProfiles.Default with { SchemaVersion = HeroProfile.CurrentSchemaVersion + 1 });
        Assert.Throws<InvalidDataException>(() => HeroProfileJson.Deserialize(json));
    }

    [Theory]
    [InlineData("{\"hero\":\"X\",\"airControl\":{\"slowCap\":-1}}")]
    [InlineData("{\"hero\":\"X\",\"tickRate\":0}")]
    [InlineData("{\"tickRate\":64}")]
    [InlineData("not json")]
    public void InvalidJsonIsRejected(string json) =>
        Assert.Throws<InvalidDataException>(() => HeroProfileJson.Deserialize(json));
}
