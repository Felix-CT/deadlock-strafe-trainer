using StrafeTrainer.Core.Geometry;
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

    [Theory]
    [InlineData(650, 70, 2.5, StrafeZone.SweetSpot)]
    [InlineData(700, 60, 5, StrafeZone.SweetSpot)]
    [InlineData(750, 55, 2.5, StrafeZone.SweetSpot)]
    [InlineData(900, -5, 7.8125, StrafeZone.SpeedLoss)]
    public void FastTurnsUseBothTheBlendedCapAndTheReducedAcceleration(
        double speed, double projection, double added, StrafeZone zone)
    {
        var angle = Angles.ToDegrees(Math.Acos(projection / speed));
        foreach (var profile in new[] { HeroProfiles.Default, HeroProfiles.Violet })
        {
            var model = new AirStrafeModel(profile);
            var tick = model.Evaluate(speed, angle);
            Assert.Equal(added, tick.AddedSpeed, 1e-9);
            Assert.Equal(zone, tick.Zone);
            Assert.Equal(zone, model.Classify(speed, -angle));
            Assert.Equal(tick.NewSpeed, model.Step(new Vector2D(speed, 0), Vector2D.FromYaw(angle)).Length, 1e-9);
        }
    }

    [Fact]
    public void ExistingJsonDoesNotAcquireTheNewBuiltInEstimate()
    {
        var legacy = HeroProfileJson.Deserialize("""{"hero":"Legacy","schemaVersion":1}""");
        var custom = HeroProfileJson.Deserialize(
            """{"hero":"Custom","airAcceleration":960,"airControl":{"blendWidth":200}}""");
        Assert.Equal(46.875, legacy.AccelPerTick);
        Assert.Equal(15, custom.AccelPerTick);
        Assert.Equal(StrafeZone.Lockout, new AirStrafeModel(legacy).Classify(700, 85));
        Assert.Equal(15, new AirStrafeModel(custom).Evaluate(900, 90).AddedSpeed, 1e-9);
    }

    [Fact]
    public void AirControlBoostStacksOnHeroMultiplier()
    {
        var boosted = HeroProfiles.Celeste.WithAirControlBoost(HeroProfiles.DashJumpAirControlBoost);
        Assert.Equal(80 * 1.44 * 1.3, boosted.CapAt(450), 1e-9);
        Assert.Equal(7.8125 * 1.10, new AirStrafeModel(boosted).Evaluate(900, 90).AddedSpeed, 1e-9);

        // The dash-jump boost also raises the speed-scaled budget, not just the cap.
        var dash = HeroProfiles.Celeste.WithAirMovementBoost(HeroProfiles.DashJumpAirControlBoost);
        Assert.Equal(boosted.CapAt(450), dash.CapAt(450), 1e-9);
        Assert.Equal(7.8125 * 1.10 * 1.3, new AirStrafeModel(dash).Evaluate(900, 90).AddedSpeed, 1e-9);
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
