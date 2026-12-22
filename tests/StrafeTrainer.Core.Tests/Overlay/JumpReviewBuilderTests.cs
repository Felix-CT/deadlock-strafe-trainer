using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Overlay;

public sealed class JumpReviewBuilderTests
{
    [Fact]
    public void PublishesOnlyAfterLandingAndKeepsTheImpulseTail()
    {
        var builder = new JumpReviewBuilder();
        for (var i = 0; i < 50; i++)
        {
            var state = i < 40 ? MovementState.Airborne : i < 45 ? MovementState.Impulse : MovementState.NoData;
            Assert.Null(builder.Add(Sample(i + 1, i * 0.005, state)));
        }

        var review = builder.Add(Sample(51, 0.25, MovementState.GroundedOrSliding));
        Assert.NotNull(review);
        Assert.Equal(45, review.Samples.Count);
        Assert.Equal(0.22, review.EndTime, 9);
        var impulse = Assert.Single(review.Events);
        Assert.Equal(ReviewEventKind.Impulse, impulse.Kind);
        Assert.Equal(0.2, impulse.Time, 9);
        Assert.False(builder.IsCollecting);

        var shortHop = new JumpReviewBuilder();
        for (var i = 0; i < 20; i++)
        {
            shortHop.Add(Sample(i + 1, i * 0.005));
        }

        Assert.Null(shortHop.Add(Sample(21, 0.1, MovementState.GroundedOrSliding)));
    }

    [Fact]
    public void CreditsShortIntervalsWithTheSameConfirmedCueEvenAcrossRejectedReads()
    {
        var builder = new JumpReviewBuilder();
        var sweet = StrafeZone.SweetSpot;
        for (var i = 0; i <= 20; i++)
        {
            builder.Add(Sample(i + 1, i * 0.005, zone: sweet));
        }

        // Rejected reads inside the 50 ms continuity limit are bridged, as the estimator does;
        // a 60 ms stall and a change of cue are not credited.
        builder.Add(Sample(23, 0.105, zone: sweet));
        builder.Add(Sample(24, 0.110, zone: sweet));
        builder.Add(Sample(25, 0.170, zone: sweet));
        builder.Add(Sample(26, 0.175, zone: StrafeZone.Lockout));
        for (var i = 0; i < 20; i++)
        {
            builder.Add(Sample(27 + i, 0.180 + i * 0.005, zone: sweet));
        }

        builder.Add(Sample(50, 0.280, zone: sweet));
        var review = builder.Add(Sample(51, 0.285, MovementState.GroundedOrSliding))!;
        Assert.Equal(4, review.RejectedReads);
        Assert.Equal(0.100 + 0.010 + 0.095 + 0.005, review.SweetSeconds, 9);
        Assert.Equal(0, review.UnderSeconds);
        Assert.Equal(review.SweetSeconds, review.GradedSeconds);
    }

    [Fact]
    public void VerdictNamesTheDominantZoneOrSaysTooLittleWasGraded()
    {
        var sweet = CoachingText.ForReview(Review((StrafeZone.SweetSpot, 31), (StrafeZone.Lockout, 11)));
        Assert.Equal(new("Mostly sweet spot",
            "Last jump: sweet 75% · under 25% · over 0% — keep that turn rate", OverlayTone.Sweet), sweet);

        var mixed = CoachingText.ForReview(
            Review((StrafeZone.SweetSpot, 21), (StrafeZone.Lockout, 21), (StrafeZone.SpeedLoss, 21)));
        Assert.Equal(new("Mixed strafing",
            "Last jump: sweet 33% · under 33% · over 33% — aim for a steadier turn", OverlayTone.Neutral), mixed);

        var over = CoachingText.ForReview(Review((StrafeZone.OverStrafe, 21), (StrafeZone.SpeedLoss, 21)));
        Assert.Equal(("Mostly over-strafing", OverlayTone.Over), (over.Headline, over.Tone));

        var little = CoachingText.ForReview(Review((StrafeZone.SweetSpot, 11)));
        Assert.Equal(new("Too little graded strafing", "Last jump: 0.05 s graded of 0.05 s observed",
            OverlayTone.Neutral), little);
    }

    private static JumpReview Review(params (StrafeZone Zone, int Count)[] runs)
    {
        var samples = runs.SelectMany(run => Enumerable.Repeat(run.Zone, run.Count))
            .Select((zone, i) => Sample(i + 1, i * 0.005, zone: zone)).ToArray();
        return new JumpReview(samples, truncated: false);
    }

    [Fact]
    public void LongStallsAndTimeReversalsEndTheSegment()
    {
        var builder = new JumpReviewBuilder();
        for (var i = 0; i <= 40; i++)
        {
            builder.Add(Sample(i + 1, i * 0.005));
        }

        var first = builder.Add(Sample(42, 0.31));
        Assert.Equal(0.2, first!.DurationSeconds, 9);
        Assert.True(builder.IsCollecting);

        // Inconclusive readings cannot stretch a segment past the evidence timeout.
        for (var i = 0; i < 70; i++)
        {
            Assert.Null(builder.Add(Sample(43 + i, 0.315 + i * 0.005, MovementState.NoData)));
        }

        Assert.False(builder.IsCollecting);

        for (var i = 0; i <= 40; i++)
        {
            builder.Add(Sample(200 + i, 1 + i * 0.005));
        }

        Assert.NotNull(builder.Add(Sample(241, 0.5)));
    }

    [Fact]
    public void PairsKeySwitchesAndReversalsOneToOneInOrder()
    {
        var builder = new JumpReviewBuilder();
        for (var i = 0; i <= 120; i++)
        {
            var t = i * 0.005;
            // Up to a peak at 0.2 s, down to a trough at 0.4 s, then up; the 1° blip is below hysteresis.
            var yaw = t <= 0.2 ? 100 * t : t <= 0.4 ? 40 - 100 * t : 100 * t - 40;
            yaw += t is >= 0.3 and <= 0.32 ? 1 : 0;
            var keys = t <= 0.2851 ? MovementKeys.Left : t < 0.3099 ? MovementKeys.None : MovementKeys.Right;
            Assert.Null(builder.Add(Sample(i + 1, t, keys: keys, yaw: yaw)));
        }

        var review = builder.Add(Sample(200, 0.61, MovementState.GroundedOrSliding));
        Assert.NotNull(review);
        Assert.Equal(1, review.KeySwitches);
        Assert.Equal(2, review.ReversalCount);
        var pair = Assert.Single(review.Pairs);
        Assert.Equal(0.2975, pair.Switch.Time, 9);
        Assert.Equal(0.0125, pair.Switch.UncertaintySeconds, 9);
        Assert.Equal(0.2, pair.Reversal.Time, 9);
        Assert.Equal(0.0975, review.MedianSwitchOffsetSeconds!.Value, 9);
        Assert.Equal(0, review.UnmatchedSwitches);
        Assert.Equal(1, review.UnmatchedReversals);
    }

    [Fact]
    public void PairsEachSwitchWithTheNearestReversalTowardItsNewSide()
    {
        // A 3° correction while holding left adds a peak at 0.40 s and a trough at 0.45 s before the
        // real turn-backs at 0.56, 0.84 and 1.12 s, where the keys switch.
        (int Index, double Yaw)[] knots = [(0, 0), (80, 40), (90, 37), (112, 48), (168, 20), (224, 48), (280, 20)];
        var builder = new JumpReviewBuilder();
        for (var i = 0; i <= 280; i++)
        {
            var k = Array.FindLastIndex(knots, knot => knot.Index <= i);
            var (start, end) = (knots[k], knots[Math.Min(k + 1, knots.Length - 1)]);
            var yaw = end.Index == start.Index
                ? start.Yaw : start.Yaw + (end.Yaw - start.Yaw) * (i - start.Index) / (end.Index - start.Index);
            var keys = i < 112 || i is >= 168 and < 224 ? MovementKeys.Left : MovementKeys.Right;
            builder.Add(Sample(i + 1, i * 0.005, keys: keys, yaw: yaw));
        }

        var review = builder.Add(Sample(300, 1.45, MovementState.GroundedOrSliding))!;
        Assert.Equal(3, review.KeySwitches);
        Assert.Equal(5, review.ReversalCount);
        Assert.Equal(new[] { 0.56, 0.84, 1.12 }, review.Pairs.Select(p => Math.Round(p.Reversal.Time, 9)));
        Assert.All(review.Pairs, p => Assert.Equal(p.Switch.Side, p.Reversal.Side));
        Assert.Equal(-0.0025, review.MedianSwitchOffsetSeconds!.Value, 9);
        Assert.Equal(2, review.UnmatchedReversals);
    }

    [Fact]
    public void MarksReviewsThatExceedTheSampleCapacity()
    {
        var builder = new JumpReviewBuilder();
        var count = JumpReviewBuilder.Capacity + 10;
        for (var i = 0; i < count; i++)
        {
            builder.Add(Sample(i + 1, i * 0.005));
        }

        var review = builder.Add(Sample(count + 1, count * 0.005, MovementState.GroundedOrSliding))!;
        Assert.True(review.Truncated);
        Assert.Equal(JumpReviewBuilder.Capacity, review.Samples.Count);
    }

    private static ReviewSample Sample(int sequence, double time, MovementState state = MovementState.Airborne,
        StrafeZone? zone = null, MovementKeys keys = MovementKeys.Left, double yaw = 0) =>
        new(sequence, time, state, keys, false, yaw, 330, zone is null ? null : 80, 0.5,
            zone is null ? StrafeFeedback.Settling : StrafeFeedback.Maintain, zone, null);
}
