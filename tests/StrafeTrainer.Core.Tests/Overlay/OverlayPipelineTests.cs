using StrafeTrainer.Core.Input;
using StrafeTrainer.Core.Overlay;
using StrafeTrainer.Core.Physics;
using StrafeTrainer.Core.Simulation;
using StrafeTrainer.Core.Telemetry;
using StrafeTrainer.Core.Tests.Telemetry;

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
    public void EveryModeIsLabeledAndOnlyLiveFramesShowTheCurrentCue()
    {
        foreach (var frame in DemoView)
        {
            Assert.Equal(frame.Assessment.Zone.HasValue, frame.IsGraded);
            switch (frame.Mode)
            {
                case OverlayMode.Live:
                    Assert.Equal(CoachingText.Describe(frame.Assessment), frame.Text);
                    Assert.Equal(1, frame.CueOpacity);
                    break;
                case OverlayMode.Held:
                    Assert.True(frame.HeldCue!.IsGraded);
                    Assert.InRange(frame.Time - frame.HeldCue.Time, 0, OverlayPipeline.HoldSeconds);
                    Assert.NotEqual(MovementState.GroundedOrSliding, frame.Assessment.Motion.State);
                    Assert.EndsWith(" · held", frame.Text.Detail);
                    Assert.InRange(frame.CueOpacity, OverlayFrame.HeldMinimumOpacity, 1);
                    break;
                case OverlayMode.Verdict:
                    Assert.Equal(CoachingText.ForReview(frame.LastReview!), frame.Text);
                    break;
                default:
                    Assert.Equal(new("No grade", frame.Text.Detail, OverlayTone.Neutral), frame.Text);
                    break;
            }

            var expired = frame.Expire(0.1);
            Assert.False(expired.IsGraded);
            Assert.Equal(frame.IsGraded ? OverlayMode.Held : frame.Mode, expired.Mode);
            Assert.Equal(frame.ShownFrame().ThetaDegrees, expired.ShownFrame().ThetaDegrees);
        }

        // A key switch withdraws the live cue, which is then held rather than dropped.
        var switches = Enumerable.Range(1, DemoView.Length - 1)
            .Where(i => DemoView[i - 1].IsGraded && DemoView[i - 1].Side != 0 && DemoView[i].Side == -DemoView[i - 1].Side)
            .ToArray();
        Assert.NotEmpty(switches);
        Assert.All(switches, i => Assert.Same(DemoView[i - 1], DemoView[i].HeldCue));

        // Frames in every mode can be printed, e.g. in an assertion message or a debugger watch.
        Assert.All(DemoView.DistinctBy(f => f.Mode), f => Assert.StartsWith(nameof(OverlayFrame), f.ToString()));
    }

    [Fact]
    public void HoldsTheLastCueFadingForAtMostTheHoldTime()
    {
        var g = Enumerable.Range(0, DemoView.Length).First(i => DemoView[i].IsGraded
            && DemoView.Skip(i).TakeWhile(f => f.Assessment.Motion.State == MovementState.Airborne).Last().Time
                > DemoView[i].Time + 0.45);
        var frames = Demo.Select((f, i) => i > g ? f with { Keys = MovementKeys.None } : f).ToArray();
        var view = OverlayPipeline.Review(frames, HeroProfiles.Default);
        var cue = view[g];
        var opacity = 1.0;
        for (var i = g + 1; view[i].Time <= cue.Time + 0.45; i++)
        {
            if (view[i].Time - cue.Time <= OverlayPipeline.HoldSeconds)
            {
                Assert.Equal(OverlayMode.Held, view[i].Mode);
                Assert.Same(cue, view[i].ShownFrame());
                Assert.True(view[i].CueOpacity <= opacity);
                opacity = view[i].CueOpacity;
            }
            else
            {
                Assert.Equal(OverlayMode.Neutral, view[i].Mode);
            }
        }

        Assert.Equal(OverlayFrame.HeldMinimumOpacity, opacity, 1);
    }

    [Fact]
    public void VerdictStaysFromLandingUntilTheNextFlightsFirstCue()
    {
        var published = Enumerable.Range(1, DemoView.Length - 1)
            .Where(i => DemoView[i].LastReview != DemoView[i - 1].LastReview).ToArray();
        Assert.Equal(4, published.Length);
        Assert.All(DemoView[..published[0]], f => Assert.NotEqual(OverlayMode.Verdict, f.Mode));
        for (var k = 0; k < published.Length; k++)
        {
            var next = k + 1 < published.Length ? published[k + 1] : DemoView.Length;
            var cue = Array.FindIndex(DemoView, published[k], next - published[k], f => f.IsGraded);
            var end = cue < 0 ? next : cue;
            Assert.True(DemoView[end - 1].Time - DemoView[published[k]].Time > 0.1);
            Assert.All(DemoView[published[k]..end], f => Assert.Equal(OverlayMode.Verdict, f.Mode));
            Assert.All(DemoView[end..next], f => Assert.NotEqual(OverlayMode.Verdict, f.Mode));
        }
    }

    [Fact]
    public void NeutralReasonChangesOnlyAfterTheNewReasonPersists()
    {
        var filter = new NeutralReasonFilter();
        var a = new CoachingText("No grade", "A", OverlayTone.Neutral);
        var b = a with { Detail = "B" };
        Assert.Equal(a, filter.Show(a, 1.00));
        Assert.Equal(a, filter.Show(b, 1.01));
        Assert.Equal(a, filter.Show(a, 1.05));
        Assert.Equal(a, filter.Show(b, 1.06));
        Assert.Equal(a, filter.Show(b, 1.20));
        Assert.Equal(b, filter.Show(b, 1.22));
        Assert.Equal(b, filter.Show(a, 1.23));
        filter.Reset();
        Assert.Equal(a, filter.Show(a, 1.24));
        Assert.Equal(b, filter.Show(b, 0.5));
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
    public void LiveFreshnessHoldsTheCueThenHides()
    {
        var graded = DemoView.First(f => f.IsGraded);
        Assert.Same(graded, OverlayFreshness.Apply(graded, 0.049));
        var aging = OverlayFreshness.Apply(graded, 0.051);
        Assert.NotNull(aging);
        Assert.False(aging.IsGraded);
        Assert.Equal(OverlayMode.Held, aging.Mode);
        Assert.Same(graded, aging.ShownFrame());
        Assert.EndsWith(" · held", aging.Text.Detail);

        // The held cue keeps fading through a stall at the rate the pipeline uses once readings resume.
        var stalled = OverlayFreshness.Apply(graded, 0.15)!;
        Assert.Equal(1 - (1 - OverlayFrame.HeldMinimumOpacity) * 0.15 / OverlayPipeline.HoldSeconds, stalled.CueOpacity, 9);
        Assert.True(OverlayFreshness.LooksUnchanged(aging, OverlayFreshness.Apply(graded, 0.06)));
        Assert.False(OverlayFreshness.LooksUnchanged(stalled, aging));
        Assert.False(OverlayFreshness.LooksUnchanged(OverlayFreshness.Apply(DemoView[0], 0.06), aging));

        var neutral = DemoView.First(f => f.Mode == OverlayMode.Neutral);
        Assert.Equal("Waiting for fresh HUD data", OverlayFreshness.Apply(neutral, 0.1)!.Text.Detail);
        Assert.Null(OverlayFreshness.Apply(graded, 0.25));
        Assert.Null(OverlayFreshness.Apply(graded, double.NaN));
        Assert.Null(OverlayFreshness.Apply(graded, -0.001));
        Assert.Null(OverlayFreshness.Apply(null, 0));
    }

    [Fact]
    public void DashBoostFramesUseBoostedEdgesAndSayTheBoostApplies()
    {
        var frames = SyntheticLaunches.Frames(0.8, 635, new SyntheticLaunches.Launch(0.2025, 413, 690));
        var view = OverlayPipeline.Review(frames, HeroProfiles.Violet);
        var assessor = new StrafeAssessor(HeroProfiles.Violet);
        var boosted = view.Where(f => f.Assessment.Motion.DashBoost == DashBoost.Active).ToArray();
        var plain = view.Where(f => f.Assessment.Motion is { State: MovementState.Airborne, DashBoost: DashBoost.None }
            && f.Edges is not null).ToArray();
        Assert.NotEmpty(boosted);
        Assert.NotEmpty(plain);
        Assert.All(boosted, f => Assert.Equal(assessor.ModelFor(DashBoost.Active).EdgesAt(f.Speed!.Value), f.Edges));
        Assert.All(plain, f => Assert.Equal(new AirStrafeModel(HeroProfiles.Violet).EdgesAt(f.Speed!.Value), f.Edges));

        var graded = new StrafeAssessment(boosted[0].Assessment.Motion, StrafeFeedback.Maintain, StrafeZone.SweetSpot, 1, true);
        Assert.Equal("Sweet spot · dash boost · estimated speed", CoachingText.Describe(graded).Detail);
        Assert.Equal("Dash boost timing uncertain", CoachingText.Describe(
            new StrafeAssessment(boosted[0].Assessment.Motion, StrafeFeedback.DashBoostUncertain)).Detail);
    }

    private static object Key(OverlayFrame frame) => (frame.Sequence, frame.Assessment, frame.Edges, frame.Mode,
        frame.Text, frame.LastReview?.StartTime, frame.LastReview?.EndTime, frame.LastReview?.GradedSeconds);
}
