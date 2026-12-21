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
    public void CreditsOnlyContinuousIntervalsWithTheSameConfirmedCue()
    {
        var builder = new JumpReviewBuilder();
        var sweet = StrafeZone.SweetSpot;
        for (var i = 0; i <= 20; i++)
        {
            builder.Add(Sample(i + 1, i * 0.005, zone: sweet));
        }

        builder.Add(Sample(23, 0.105, zone: sweet));
        builder.Add(Sample(24, 0.110, zone: sweet));
        builder.Add(Sample(25, 0.170, zone: sweet));
        builder.Add(Sample(26, 0.175, zone: StrafeZone.Lockout));
        for (var i = 0; i < 20; i++)
        {
            builder.Add(Sample(27 + i, 0.180 + i * 0.005, zone: sweet));
        }

        var review = builder.Add(Sample(47, 0.280, MovementState.GroundedOrSliding))!;
        Assert.Equal(1, review.Gaps);
        Assert.Equal(0.100 + 0.005 + 0.095, review.SweetSeconds, 9);
        Assert.Equal(0, review.UnderSeconds);
        Assert.Equal(review.SweetSeconds, review.GradedSeconds);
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
