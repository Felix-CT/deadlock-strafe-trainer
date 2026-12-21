using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Simulation;
using StrafeTrainer.Core.Telemetry;

namespace StrafeTrainer.Core.Tests.Overlay;

public sealed class OverlayPipelineTests
{
    private static readonly SessionFrame[] Demo = PracticeDemo.Generate();
    private static readonly OverlayFrame[] DemoView = OverlayPipeline.Review(Demo, HeroProfiles.Default);

    [Fact]
    public void SimulatedDemoShowsEveryCueAndReviewsEachJump()
    {
        var cues = DemoView.Select(f => f.Assessment.Feedback).ToHashSet();
        Assert.Contains(StrafeFeedback.TurnFaster, cues);
        Assert.Contains(StrafeFeedback.Maintain, cues);
        Assert.Contains(StrafeFeedback.TurnSlower, cues);

        var reviews = DemoView.Select(f => f.LastReview).OfType<JumpReview>().Distinct().ToArray();
        Assert.Equal(4, reviews.Length);
        Assert.True(reviews[0].UnderSeconds > 0.3 && reviews[0].SweetSeconds + reviews[0].OverSeconds == 0);
        Assert.True(reviews[1].SweetSeconds > 0.3 && reviews[1].UnderSeconds + reviews[1].OverSeconds == 0);
        Assert.True(reviews[2].OverSeconds > 0.3 && reviews[2].UnderSeconds + reviews[2].SweetSeconds == 0);
        Assert.All(new[] { reviews[3].UnderSeconds, reviews[3].SweetSeconds, reviews[3].OverSeconds },
            seconds => Assert.True(seconds > 0.1));
        Assert.All(reviews, r => Assert.Equal(2, r.Pairs.Count));
        Assert.True(reviews[1].EndSpeed > reviews[1].StartSpeed + 100);
    }

    [Fact]
    public void ToneAndHighlightNeverOutliveTheCurrentVerdict()
    {
        foreach (var frame in DemoView)
        {
            Assert.Equal(frame.Assessment.Zone.HasValue, frame.IsGraded);
            Assert.Equal(frame.IsGraded, frame.Text.Tone != OverlayTone.Neutral);
            var expired = frame.Expire();
            Assert.False(expired.IsGraded);
            Assert.Equal(OverlayTone.Neutral, expired.Text.Tone);
            Assert.Equal(frame.ThetaDegrees, expired.ThetaDegrees);
        }

        // A graded frame is followed directly by a neutral one when the side key changes.
        var switches = Enumerable.Range(1, DemoView.Length - 1)
            .Where(i => DemoView[i - 1].IsGraded && DemoView[i - 1].Side != 0 && DemoView[i].Side == -DemoView[i - 1].Side);
        Assert.All(switches, i => Assert.Equal(OverlayTone.Neutral, DemoView[i].Text.Tone));
    }

    [Fact]
    public void FacingAgreesWithTheMeasuredInputAngle()
    {
        var left = DemoView.First(f => f.IsGraded && f.Side == 1);
        var right = DemoView.First(f => f.IsGraded && f.Side == -1);
        Assert.Equal(left.ThetaDegrees!.Value - 90, left.FacingDegrees!.Value, 9);
        Assert.Equal(right.ThetaDegrees!.Value + 90, right.FacingDegrees!.Value, 9);
        Assert.Equal(left.Speed!.Value, left.Edges!.Value.Speed, 9);
    }

    [Fact]
    public void ReviewIsCausalAndMatchesLiveUpdatesAfterReset()
    {
        var half = Demo.Length / 2;
        Assert.Equal(DemoView[..half].Select(Key), OverlayPipeline.Review(Demo[..half], HeroProfiles.Default).Select(Key));

        var pipeline = new OverlayPipeline(HeroProfiles.Default);
        foreach (var frame in Demo[..half])
        {
            pipeline.Update(frame);
        }

        pipeline.Reset();
        var live = Demo.Select(f => pipeline.Update(f.Sequence, f.ToSample(),
            new InputSample(f.InputTime, f.Keys, f.InputUncertain), f.Confidence));
        Assert.Equal(DemoView.Select(Key), live.Select(Key));
    }

    [Fact]
    public void LiveFreshnessWithdrawsTheCueThenHides()
    {
        var graded = DemoView.First(f => f.IsGraded);
        Assert.Same(graded, OverlayFreshness.Apply(graded, 0.049));
        var aging = OverlayFreshness.Apply(graded, 0.051);
        Assert.NotNull(aging);
        Assert.False(aging.IsGraded);
        Assert.Equal(graded.ThetaDegrees, aging.ThetaDegrees);
        Assert.Null(OverlayFreshness.Apply(graded, 0.25));
        Assert.Null(OverlayFreshness.Apply(graded, double.NaN));
        Assert.Null(OverlayFreshness.Apply(graded, -0.001));
        Assert.Null(OverlayFreshness.Apply(null, 0));
    }

    private static object Key(OverlayFrame frame) => (frame.Sequence, frame.Assessment, frame.Edges,
        frame.LastReview?.StartTime, frame.LastReview?.EndTime, frame.LastReview?.GradedSeconds);
}
