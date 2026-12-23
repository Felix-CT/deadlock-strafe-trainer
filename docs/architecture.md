# Practice telemetry: recording and provisional replay estimates

The 2560x1440 recordings support a numeric reader without `cl_pdump`. They do not provide independent
per-tick velocity, command yaw or key timestamps. Do not treat plausible angles as calibrated feedback.

## What the game displays

- `cl_showpos 1` moves the reported position as the camera rotates while standing still. In mode 2 the
  position stayed fixed at `-277.44 -3023.16 376.06` through the turn. Use **mode 2** for player motion.
  Both have the same layout; mode selection is manual. The second angle is a yaw candidate, not proof of
  the exact input yaw applied during a tick.
- `vel: 0.00 (1480.14)` persisted after a fall. During the drop the first number rose from 287.91 to
  1340.20 despite decreasing horizontal displacement per frame. This is consistent with current **3D**
  speed and a held high value, not horizontal and vertical components. Preserve both; do not use the
  parenthesized number for current motion or assume a particular hold interval.
- For observed displacement `d`, estimate heading as `atan2(d.y, d.x)` and horizontal speed as
  `currentSpeed * length(d.xy) / length(d)`. A repeated position supplies no new direction. This
  estimates motion over an interval, not necessarily at the start of a simulation tick.

## Read path

[WindowCapture](../src/StrafeTrainer.Windows/Capture/WindowCapture.cs) opens a free-threaded Windows
Graphics Capture session on the foreground Deadlock window after explicit activation. The window must
be borderless, 2560x1440 physical pixels. A resize stops the run. Cursor capture is off; Windows retains
control of the capture indicator. D3D11 stages just `(0,340)` through `(759,467)` inclusive, excluding
the player name and optional RenderTime row. The byte buffer is reused on the frame thread.

[GlyphReader](../src/StrafeTrainer.Core/Telemetry/GlyphReader.cs) matches a 23-pixel grid at x=2,
starting with row initials at y=353,396,439. Numbers begin at column 6. The embedded mask is one
23x24 row-major byte array per character in `0123456789.-()pav` order, 1 for screenshot luma >=160,
0 otherwise. It uses the first occurrence in the mode-2 still's three rows, then the mode-1 position
row for `5`. Only binary masks and two anonymous 760x128 grayscale test crops are in Git.
Centered correlation suppresses changes in background brightness. The lowest matched score is a
diagnostic, not a probability. Ambiguous cells, unexpected formats, non-increasing timestamps and
implausible short-interval displacements can reject a frame. There is no interpolation across bad reads;
the estimator below only keeps its history through short gaps.

[PracticeMonitor](../src/StrafeTrainer.Windows/Capture/PracticeMonitor.cs) enables just four configured
movement letters after recognition and a foreground check. A high-resolution timer targets one poll
per millisecond (200 waits in 200.4 ms on the test machine; scheduling varies). Polling stops once no
accepted reading has asked for input for 50 ms. Rejected frames do not stop it: pausing there made the
following readings input-uncertain, which caused 220 of 345 uncertain stretches in one live recording.
The 256-observation [timeline](../src/StrafeTrainer.Core/Input/InputTimeline.cs)
selects the newest observation at or before the frame, no more than 10 ms old. Startup, gaps and the
first 32 ms after a transition are marked `InputUncertain`. If history is missing, record a separate
current observation as uncertain instead of treating it as aligned. This does not correct game-side lag.
The diagnostic displays snapshots, not a queued video
stream. Focus loss ends the run. The app cannot reliably detect in-game text entry or matchmaking;
stop before chat or leaving practice. It never injects code, sends controls or inspects game memory.

An optional [SessionRecorder](../src/StrafeTrainer.Core/Telemetry/SessionRecorder.cs) writes one JSON
object per accepted capture. `Sequence` counts all attempted reads; gaps indicate rejection. `Time` is
the WGC timestamp and `InputTime` the movement observation clock in seconds. The position, wrapped yaw,
two original speed fields, weakest glyph match and movement flags are stored without images. Opening
a file validates each row and its order. Scrubbing uses the captured values rather than current inputs.
The raw diagnostic requires two units of horizontal displacement without a missing frame or gap above
50 ms. Its [short lookback](calibration.md#first-run-no-physics-changes) is distinct from the estimator below.

## Streaming estimator

[MotionEstimator](../src/StrafeTrainer.Core/Telemetry/MotionEstimator.cs) consumes one accepted
frame at a time. Use one instance per stream, pass the original capture indices, and call `Reset`
when ending the stream. There is no access to future samples or dependency on playback speed.
It retains at most 64 readings. Rejected reads (a jump in capture index), glyph scores below 0.65,
invalid values and repeated captures add no evidence but are bridged: the history stays continuous
while distinct readings are at most 50 ms apart. A repeated capture is a moving reading at an
unchanged position, which shows the same game frame even if the yaw or speed text already changed;
it keeps the previous estimate unless the keys changed or input timing is uncertain. A
non-increasing index or clock, a longer gap, a switch of readout type or a yaw jump over 20 degrees
breaks the history. Confidence is a filter, not a probability. Input must be at most 10 ms old, not
from the future, and stable through the pairing interval. Changes restart that interval, not the
physical jump.

[MovementStateClassifier](../src/StrafeTrainer.Core/Telemetry/MovementStateClassifier.cs) treats
45 ms of flat height as ground or sliding. To recognize flight it compares vertical velocities
over the last 30 ms and the 30 ms ending 60 ms earlier, so it needs 90 ms of history. Their
difference must match 60 ms of profile gravity within 20%, and horizontal speed may change by at
most twice the profile's maximum acceleration budget over 60 ms plus 20 u/s. For scalar speed the velocity estimate
uses the displacement direction and the midpoint's displayed speed, not distance divided by capture
time. Very short or implausible displacements give no evidence. A sudden velocity change (a jump,
double jump, dash or landing) is an impulse: it clears the history, so flight is reported again
only after a fresh 90 ms that fits a gravity arc, rising or falling. A falling start from a ledge
therefore qualifies, while a ramp, a lift or the push of a dash does not. The states are inferences,
not game flags.

### Dash-jump detection

[DashJumpDetector](../src/StrafeTrainer.Core/Telemetry/DashJumpDetector.cs) runs inside the estimator
after the classifier and decides whether the [dash-jump boost](mechanics.md#dash-jump-boost) applies.
Ground detection rarely succeeds during a 635 u/s dash, so it keys off impulses instead. Each impulse
reading remembers the reading before it; impulses within 50 ms form one cluster, kept for up to 1 s.
When flight is confirmed, the gravity arc at the confirmed reading (15 ms old) is extrapolated back
with [energy conservation](mechanics.md#dash-jump-boost). The oldest impulse whose reading interval,
widened by 15 ms, contains the extrapolated takeoff is the launch. Its takeoff interval spans that
reading interval and the extrapolated time, padded by 5 ms.

| Launch | Vertical launch speed `v₀` (±10 u/s allowance) | Horizontal speed |
| --- | --- | --- |
| **Dash-jump** | Whole allowance within 370-460 u/s | 600-800 u/s |
| **Ordinary** | Whole allowance below 315 or above 490 u/s | or outside 520-880 u/s |
| **Uncertain** | Anything else | |

The ordinary bound sits just above the fastest ordinary jump seen at dash speeds (303 u/s). A double
jump one or two ticks after a dash-jump replaces the arc before flight is confirmed; the energy from
the dash takeoff then gives about 305-335 u/s, which this band leaves uncertain.

A flight whose takeoff was not seen, after a capture gap or a start mid-air, keeps the previous
launch if that arc still predicts the reading (within 3 units and 30 u/s, at most 1 s later).
Otherwise it is uncertain if a dash-jump launching at 370-460 u/s could have produced the current
arc within the boost window, and ordinary if not. A non-dash launch while an earlier boost may still
apply, such as a double jump, gives an uncertain launch over the earlier takeoff interval, because
whether it ends the boost is unknown. A capture gap or yaw flick interrupts history without
forgetting the flight; `Reset` forgets it.

Double jumps are not always visible as impulses, so more checks feed the same rule:

- **Bent arc.** If the classifier loses a flight's arc (an impulse or unfit readings) without a
  capture gap, something changed the motion. A double jump 0.09-0.13 s after a dash-jump shifts the
  vertical speed by only 10-45 u/s, so the old arc may still predict the resumed readings. The flight
  then counts as followed by an ordinary launch: a possible boost becomes uncertain, and an ordinary
  flight stays ordinary.
- **Bent before flight.** If the readings still fail the arc test a full 90 ms window after the last
  impulse, an unseen launch bent the arc before flight was confirmed. A double jump about 0.09 s
  after a dash-jump does this without an impulse, and the energy from the dash takeoff can still say
  dash-jump (about 380 u/s). The bend counts as an ordinary launch after the cluster. A double jump
  52-72 ms after the dash that falls between readings can instead bend the arc so it extrapolates just
  outside the dash's reading interval, so the climb up to the first bent reading also gets the
  fast-climb test (below).
- **Fast climb within a cluster.** When a later impulse joins a cluster, the climb from each earlier
  impulse's pre-impulse reading to the reading just before the new impulse gives that takeoff's
  launch speed, `v₀ = Δz/Δt + gΔt/2`, over its reading interval. Climbs shorter than 10 ms after the
  impulse reading are skipped: capture timing made recorded ordinary jumps look as fast as 383 u/s
  over them, against at most 192 u/s over 10 ms or more. If the whole allowance lies in 315-490 u/s
  and the mean horizontal speed in 520-880 u/s, and the final arc launches slower than that climb,
  a later launch slowed it. When the final arc can't be traced to an impulse, its launch speed comes
  from energy relative to the climb's takeoff height. A double jump 20-35 ms after a dash-jump, for
  example, leaves an ordinary-looking 264-300 u/s arc. The earlier takeoff then counts as an
  uncertain launch. A vent only adds energy, so its final arc launches at least as fast as its climb
  and it stays ordinary, even when the push outlasts the 90 ms window.
- **Replaced cluster.** If a new impulse cluster replaces one that never reached confirmed flight,
  the same climb to the reading just before the new cluster is checked. If that speed and the mean
  horizontal speed are not clearly ordinary, the old cluster counts as an earlier uncertain launch.

[FlightLaunch.BoostAt](../src/StrafeTrainer.Core/Telemetry/FlightLaunch.cs) evaluates each graded
step at its estimated time, widened by the timing allowance. The boost is **Active** only for a
dash-jump when every possible elapsed time since takeoff lies within 0-0.25 s, **None** for an
ordinary launch or once at least 0.30 s have certainly passed, and **Uncertain** otherwise. Each
airborne estimate carries the launch and the status of its graded step.

Limitations: the thresholds come from Violet sessions only. Heroes with different gravity, such as
Celeste, may launch outside the bands. The exact duration and acceleration multiplier, slide jumps,
air dashes and whether a double jump ends the boost are unverified. The first airborne reading
arrives about 90 ms after takeoff, so only around 0.15 s per dash-jump is graded with the boost.
Some double jumps leave no trace. One about 0.14 s after a dash-jump sets the 299 u/s the arc
already has, so the boost stays active. One within about 15 ms of the takeoff (one reading plus a
10 ms climb) looks like an ordinary jump, so the flight is graded without the boost. So can one 17-37
ms after a dash-jump that launched slower than any recorded (380-395 u/s against 401-424 u/s). One a
reading or less before flight is confirmed shows only in later readings, so the first graded step
keeps the boost; that step precedes the double jump, so the boost still applied to it.

### Pairing yaw with pre-step movement

For interpolated simulator samples with a known yaw lead, pair yaw with vector velocity **one
tick earlier** on the movement clock. When yaw leads by more than one tick, use an older yaw
rather than extrapolating velocity. Scalar simulator positions integrate the end-of-tick XY
velocity, so use the preceding tick's displacement ending at that earlier time.

For recorded scalar HUD data, test a different hypothesis from the
[steady-turn fits](calibration.md#controlled-follow-up-violet). For a command displayed at `t`,
take the displacement centered at `t - phase - tick`, spanning two ticks. The extra tick selects
pre-step rather than post-step velocity. Compare phases of 20, 25 and 30 ms; use 25 ms for the
central estimate and include the endpoint deviations, rounding and a 2 u/s speed allowance in
the uncertainty check. This is an engineering margin, not a confidence interval. The apparent
phase is **not** subtracted from input timestamps and is not measured input or display latency.
The raw replay displacement remains a separate, uncorrected diagnostic.

### Provisional turn feedback

[StrafeAssessor](../src/StrafeTrainer.Core/Telemetry/StrafeAssessor.cs) consumes **every** estimate,
including frames without a direction. It only considers airborne, single-key left or right turns.
Both halves of the last 50 ms of yaw must agree, the latest view change must not reverse, and
the turn must average at least 15 degrees/s toward the held key. Every speed above the cap is eligible;
when the estimated XY speed interval is not entirely within the original 200-430 u/s control range, the
assessment is flagged `Estimated` and the cue says "estimated speed". Below the cap there is no
lockout; insufficient movement, an unusable speed allowance, unsettled input, an angular allowance
over two degrees or an ambiguous zone also give no grade.

The model evaluates the [cap and acceleration budget](mechanics.md#5-reference-values) at the
pre-step horizontal speed. It must agree across the angle interval at both ends of the speed
interval, including the predicted speed-loss edge. Entry requires 50 ms in the same zone on the
same side and normally an extra 0.5 degrees of clearance. On the lockout side of the sweet spot,
the extra clearance is at most half the gap from lockout to optimum: at 900 u/s the entire gap
is only about 0.50 degrees. Confirmation removes the extra clearance, never the measurement
allowance. A boundary overlap, discontinuity, reversal or other loss of evidence clears the grade.
Efficiency is `clamp(predicted gain / best modeled gain, 0, 1)` for that frame, **not** measured
net acceleration or a percentage of the jump. A sweet-spot cue need not mean maximum efficiency.

The [dash-jump boost](#dash-jump-detection) selects the model. **None** uses the profile, **Active**
uses the profile with cap and acceleration scaled by 1.3, and **Uncertain** uses both. With both,
the zones, the confirmation clearance and the cap check must agree under each model, and efficiency
is the lower of the two; otherwise the reason is `DashBoostUncertain` ("Dash boost timing uncertain").
`StrafeAssessor.ModelFor` gives the overlay the same model for its zone edges: boosted when Active,
unboosted otherwise. Graded cues during an active boost add "dash boost" to their detail.

On opening a recording, [the review window](../src/StrafeTrainer.Windows/MainWindow.xaml.cs) runs
one fresh [OverlayPipeline](../src/StrafeTrainer.Core/Overlay/OverlayPipeline.cs) in capture order
on a worker thread. Sessions contain no hero metadata, so review uses the provisional Default profile,
not the hero selected in Angle Lab. Each frame has one stored result. Cue navigation indexes the first
frame of each uninterrupted graded zone. Seeking and playback never advance the pipeline, and future
observations cannot change an earlier verdict. Starting a capture or loading another recording
discards the review.

### Coaching overlay

[OverlayPipeline](../src/StrafeTrainer.Core/Overlay/OverlayPipeline.cs) chains the estimator, the
assessor and the jump review. Replays, the simulated demo and live capture all use it, so a replayed
frame shows exactly what the live overlay would have shown. Each
[OverlayFrame](../src/StrafeTrainer.Core/Overlay/OverlayFrame.cs) carries only that frame's verdict
in its assessment. Presentation adds three causal layers on top, each labeled as such, giving the
frame's `Mode`:

- **Live:** the frame's own confirmed cue.
- **Held:** after a cue, up to 0.3 s of ungraded frames keep that cue (`HeldCue`). `CueOpacity`
  fades it linearly from 1 to 0.4 with its age, so a cue that returns after a brief gap barely
  dims instead of blinking. Landing, a published jump review or a new cue ends the hold.
- **Verdict:** from a published jump review until the next graded frame, the frame shows that
  review (`ShowVerdict`).
- **Neutral:** "No grade" with a reason from
  [NeutralReasonFilter](../src/StrafeTrainer.Core/Overlay/NeutralReasonFilter.cs). The first reason
  shows at once; a different one replaces it only after persisting for 0.15 s.

The dial and gauge draw `ShownFrame()`, the held cue in held mode and otherwise the frame itself.
[CoachingText](../src/StrafeTrainer.Core/Overlay/CoachingText.cs) holds the wording for both the
overlay and the replay details. `ForReview` names the zone with at least half of the graded time,
or says the jump was mixed or had less than 0.1 s graded.

**Live path.** With the overlay enabled, [PracticeMonitor](../src/StrafeTrainer.Windows/Capture/PracticeMonitor.cs)
runs a Default-profile pipeline on the capture thread for every accepted reading. It publishes the
frame and a QPC timestamp as one immutable volatile record. Jump reviews copy their samples before
publication. The [overlay window](../src/StrafeTrainer.Windows/Overlay/OverlayWindow.cs) polls once per
WPF frame and applies [OverlayFreshness](../src/StrafeTrainer.Core/Overlay/OverlayFreshness.cs):

| Age of last accepted reading | Shown |
| --- | --- |
| up to 50 ms | the frame as published |
| over 50 ms and under 250 ms | the measurement; a live cue becomes held and keeps fading with the reading's age, otherwise "Waiting for fresh HUD data" |
| 250 ms or more, unknown, capture failed, Deadlock not focused | nothing |

Rejected HUD reads never refresh the timestamp. The 50 ms limit matches the assessor's continuity
limit. It is applied by age rather than per read because single rejections are common: 17.2% of
decoded frames in the full movement test below. The capture sequence still counts rejected reads,
so the estimator sees the gap. Replay playback applies the same rule, measuring age as the playback
time since the reading shown; a paused or scrubbed reading is shown as recorded. In the two original Violet
sessions and one later live session no graded reading was followed by a gap longer than 33.3 ms, so
the hold after a stall has only been exercised by removing readings from a recording.

On that live session (124 s, 2.9% of reads rejected, recorded before the input fix), simulating the
overlay at 144 Hz gave 2.1 headline changes per second of flight, down from 26, with a median of
472 ms between changes. Graded time rose from 1.8% to 17% of 81.7 s in flight. The panel was neutral
for 38% of flight, live for 17%, held for 29% and showing a verdict for 16%. Most remaining neutral
time is input timing that the recording marked uncertain, ramps and turns still settling.

**Window.** A topmost layered WPF window with `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`
added before it is first shown, `ShowActivated = false` and `SWP_NOACTIVATE` on every move. It cannot
take focus or receive clicks. It is sized in device pixels from the game's client rectangle:

- height `0.28 × client height`, with width set by the panel's 440:414 aspect ratio;
- centered horizontally, with its top `0.09 × client height` below the client center.

At 2560x1440 that is 428x403 pixels at (1066, 850). A `Viewbox` scales the panel, so Windows display
scaling does not affect its size. The window is hidden by content opacity rather than
show/hide, and is placed again only when the client rectangle changes. Windows Graphics Capture records
only the game window, so the overlay cannot enter the OCR crop. A headless harness confirmed:

- the extended styles;
- placement over a moving window;
- hiding when minimized or without data;
- that showing and moving the overlay never changed the foreground window.

It does not test Deadlock itself: whether a topmost window changes the game's presentation mode or
latency has not been measured. Exclusive fullscreen is not supported.

**Jump review.** [JumpReviewBuilder](../src/StrafeTrainer.Core/Overlay/JumpReview.cs) opens a segment
on the first airborne frame. It closes the segment on:

- grounded or sliding;
- time going backwards;
- a gap of 0.1 s or more between accepted readings;
- inconclusive readings continuing more than 0.3 s past the last airborne or impulse evidence.

The segment ends at the last airborne or impulse frame, and impulse tails are kept. It is published
only if the airborne span is at least 0.15 s. Graded time is credited only between consecutive
accepted readings at most 50 ms apart with the same zone at both ends, even across a rejected read.
Over-strafing and predicted
speed loss both count as over. View turn-backs are reversals of unwrapped yaw beyond 1.5° of
hysteresis; the initial turn direction is not a reversal. A key switch (left alone to right alone, or back)
is timed at the midpoint between the last reading on one side and the first on the other, with half
that span as its uncertainty. Yaw rises while turning left, so a switch to the right key belongs to a
yaw peak and a switch to the left key to a trough. In the two original sessions the view turned toward the
held key in 98% and 99.96% of 100 ms windows. Each switch, in time order, takes the nearest unmatched
turn-back toward its new side within 0.3 s. Pairs never cross, and a turn-back nearer the next switch
toward the same side is left for that switch, so a small aim correction cannot shift later pairs.
Unmatched counts are kept. Unread frames count every missing capture sequence inside the segment. The median offset and the start and end speeds are **observed HUD and key timing**,
which includes capture and recognition delay, not the engine's command timing.

**Simulated demo.** [PracticeDemo](../src/StrafeTrainer.Core/Simulation/PracticeDemo.cs) scripts four
jumps (under, sweet spot, over and mixed), each after a short ground run, with 200 fps readings, 2-decimal
rounding and timing jitter. It is deterministic and used by the tests. The UI labels it
**SIMULATED / NOT GAME DATA**; it shows what the cues look like, not how accurate they are.

## Measurements and limits

Local Release checks using the supplied full movement test, 2560x1440 at 120 fps, about 203 seconds:

| Check | Observed | Interpretation |
| --- | --- | --- |
| FFmpeg decoded video, native grayscale crop per frame | 20,127 accepted / 24,309 decoded; 4,182 rejected (17.2%) | Acceptance is **not** OCR accuracy. The longest accepted-to-accepted gap was 450 ms. |
| Reader only, including validation | 0.121 ms mean, 0.226 ms p95 | Excludes decoding, capture, rendering and input. |
| Straight motion at 370.08 u/s | 216 differences, +0.028° mean error, 0.087° RMS | Compared XY heading with displayed yaw (plus 180° for back). Not a turning test. |
| Native WGC against a controlled borderless window displaying the movement fixture | 180/180 matched position X, yaw and speed | Exercises GPU copy and readback, not Deadlock or overlay latency. |

The straight windows (seconds by decoded frame index / 120) were 5.60–6.26, 8.40–8.96 (back),
10.40–10.86, 13.00–13.80 (back), 20.25–20.58. Both adjacent accepted readings had to show 370.08,
equal Z, displacement >=2 units and time difference <=25 ms. At about 21 s, A was lit and XY heading
was turning left, but the uncorrected angle was near 76° while estimated horizontal speed increased.
That conflicts with a simple 80 u/s lockout model at this speed. Do not infer cap or yaw lag from this alone.

In the [first numeric session](calibration.md#first-numeric-session-violet), a short multi-frame
baseline increased replay's available uncalibrated angles from 4,483 to 14,144 of 17,187 readings
with stable directional input. For A or D alone, availability rose from 2,454 to 7,271 of 8,684.
All 5,336 original adjacent motion estimates were unchanged. Availability is not accuracy: the
displacement averages past movement and is not paired to the engine's pre-step command.

[Synthetic tests](../tests/StrafeTrainer.Core.Tests/Telemetry/MotionEstimatorTests.cs) at constant
500 u/s with 2-decimal rounding, 35 ms common latency, 1.5 ms frame jitter and a yaw wrap gave
0.055° RMS for scalar 120 fps with a known 25 ms yaw lead, 0.040° for scalar 240 fps without a
lead, and 0.003° for vector 120 fps with a known 10 ms lead. Each absolute bias was below 0.03°.
These test the estimator with known timing, **not** the game or the provisional HUD phase.

Replaying the two original Violet sessions with the Default profile gave the following coverage. Feedback
columns count readings, not ticks; a cue can span several readings, and a jump can have several cues.
The earlier figures are from before the history was bridged across rejected and repeated reads and
before speeds outside 200-430 u/s and arcs after a second launch were graded.

| Session | Readings | Turn faster | Maintain | Turn slower | Distinct cue starts | Estimated speed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Mixed | 21,248 | 170 (was 41) | 823 (was 252) | 435 (was 65) | 66 (was 26) | 126 |
| Controlled | 26,642 | 75 (was 12) | 945 (was 294) | 369 (was 111) | 50 (was 28) | 14 |

All nine fixed-view controls in the controlled session remained neutral. These are checks on when
the trainer withholds feedback, not independent labels for the turns it grades. The four
[suspected second launches](calibration.md#controlled-follow-up-violet), at 55.43-56.75, 58.13-59.45,
92.72-94.06 and 110.43-111.75 seconds from the first reading, used to stay neutral; they are now graded
from about 0.1 s after the launch, once the arc fits gravity again. In the last one the angle stayed at
93-96°, past the 91° speed-loss edge, for 0.5 s while the measured speed fell from 424 to 352 u/s. The
model alone predicts about 50 u/s² of that 135 u/s² loss; the rest is close to the 82 u/s² coasting loss
measured with no keys held.

On the [vent and jump runs](calibration.md#vent-and-jump-runs-violet), feeding each saved reading
through the live pipeline reproduced the replay's grades, edges and text. Of 4,210 graded vent
readings, 920 were between 600 and 800 horizontal u/s and 1,946 were at or above 800. All of
these carried the estimated label. Replacing the step and fixed budget with the blend changed
no assessments in the mostly normal run or the earlier controlled run. This checks consistency,
not the accuracy of individual cues.

**Not established:** <=1° bias and RMS during turns at 500 u/s, <=50 ms p95 input-to-display latency,
and actual game CPU/GPU impact. On the controlled window, WGC `SystemRelativeTime` occasionally led
the callback's performance-counter time by about 7 ms. Keep the clocks separate; subtracting them
directly is not an end-to-end latency measurement. Verify against synchronized game data before
presenting these estimates as calibrated coaching.
