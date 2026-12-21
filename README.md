# Deadlock Strafe Trainer

A Windows practice tool for learning **air strafing** in Valve's *Deadlock*. Explore the angle
boundaries in a simulator or review recorded turns for **under-strafing (lockout)**, the
**sweet spot** and **over-strafing**.

> **Status: provisional feedback.** Replays, a simulated demo and an **experimental** live overlay
> grade turns with the provisional Default profile. Command timing and turning accuracy still need
> independent verification.

## How it works

Deadlock's HUD mods (Panorama) cannot read your view angle, velocity direction or key presses, so the
trainer runs as a separate Windows program:

1. You enable the game's developer position readout (`cl_showpos 2`) in a **practice session**
   (sandbox, hero testing or a private lobby with `sv_cheats 1`).
2. Windows captures the Deadlock window. Only the position, angle and velocity rows are copied for recognition.
3. The trainer checks these readings and samples movement keys. It compares your input direction
   with an estimate of horizontal velocity **before** the movement step, on replay and, experimentally,
   live in a click-through overlay below the crosshair.

The trainer is **passive**: it never reads or writes game memory, injects code, or sends input to the game.
Because `cl_showpos` requires cheats, it only works in practice sessions, not in matchmaking.

## Repository layout

| Path | Contents |
|------|----------|
| `src/StrafeTrainer.Core` | Platform-independent logic: strafe physics, telemetry parsing, estimation |
| `src/StrafeTrainer.Windows` | Windows front end: window capture, keyboard input, coaching overlay, replay and simulator |
| `tests/StrafeTrainer.Core.Tests` | xUnit tests for the core library |
| `docs/` | Mechanics derivation, architecture and calibration guides |

## Building

Requires the .NET 10 SDK (pinned in `global.json`) on Windows 10 2004 or later.

```powershell
.\build.ps1          # Release build (warnings are errors) + unit tests
dotnet run --project .\src\StrafeTrainer.Windows -c Release --no-build
```

**Without Deadlock:** choose **Explore strafe angles**. Change speed, angle, side and hero to see how
one simulated tick affects speed. The circle shows velocity (white), facing (gold) and input (cyan).
The detail bar magnifies the sweet spot: white marks your input, gold the proposed optimum, and darker
blue the speed-loss region. Default and Violet now predict 12.5 u/s of acceleration per tick based on
[two Violet practice recordings](docs/calibration.md#controlled-follow-up-violet). Other heroes and
speeds outside the 200-430 u/s analysis range are provisional. Celeste uses untested multipliers.
The preview shows acceleration before drag, not net speed gain in the game.

**With Deadlock:**
Use borderless 2560x1440 at native resolution. In Hero Testing, enable `cl_showpos 2` and close
the console. Check the four movement letters (forward, left, back, right; default `WASD`).
Click **Start practice capture**, switch to Deadlock, then return to see the last run's
accepted/rejected counts. Switching away ends the run. **Stop practice capture** before chat or matchmaking. Mode 1 has the same
layout but reports camera position; the trainer cannot distinguish it automatically.

Check **Save numeric readings and movement keys to this PC** before starting to save a local session.
The file path appears when you return.

**Show the experimental coaching overlay over Deadlock** is on by default. While Deadlock is focused,
the [coaching overlay](#coaching-overlay) appears below the crosshair. It never takes focus or clicks.

## Coaching overlay

The same panel appears in replays, in the simulated demo and, experimentally, over the game:

- **Dial:** velocity points up. Gold arrow: where you are looking. Colored arrow: your input
  direction, with its uncertainty band. Gold ticks mark the predicted optimum. Only a confirmed zone
  on the side you are turning toward lights up: red **under**, green **sweet spot**, blue **over**,
  darker blue **predicted speed loss**.
- **Cue:** **Turn faster**, **Maintain this turn** or **Turn slower**, colored by zone. A grey headline
  is a neutral reason (no grade). Numbers show pre-step speed, angle ± allowance, the predicted
  optimum and lockout edge, and model efficiency when graded.
- **Gauge:** magnifies the angle toward the held key from 15° below to 20° above the optimum. The
  needle and its band turn grey when the frame is not graded.
- **Last jump:** the most recent completed jump over time. Height is the angle relative to that
  moment's optimum (over-strafing at the top). Colored dots were graded; grey dots were not. The bar
  underneath shows the held key (white left, cyan right). Gold dashed lines are view turn-backs,
  white triangles key switches and magenta triangles movement impulses. The summary gives graded
  time per zone, observed start and end speed, and the median offset between switching keys and
  turning the view back (each switch is matched to the nearest turn-back toward its new key). All of these are **observed HUD and key timing**, which includes capture
  delay, not the engine's command timing.

A cue is shown only for the current frame's verdict and is never held or faded afterwards. The live
overlay withdraws the cue 50 ms after the last accepted HUD reading and hides after 250 ms, when
capture fails or when Deadlock is not focused. It uses the Default profile at a fixed position and
size (28% of the game height). It has no settings yet, and its latency has not been measured.

**Watch a simulated demo** plays four scripted jumps (under, sweet spot, over and mixed) labelled
**SIMULATED / NOT GAME DATA**. It shows what each cue looks like and is not a measurement.

## Review a recording

Open a `.session.jsonl` file with **Review a recording**. Use **Next cue** and **Previous cue** to
jump between the starts of graded turns, or **Play** to watch it in real time. Drag the slider or use
the arrow keys to inspect nearby readings; scrubbing pauses playback. Seeking backwards gives the
same feedback as moving forwards, and every frame shows what the live overlay would have shown.
Playback also withdraws and clears the cue across gaps between readings, as the live overlay does.

- **Turn faster:** your input points too far forward to add speed. Turn farther toward the key you hold.
- **Maintain this turn:** you are in the useful window, not necessarily at the exact optimum.
- **Turn slower:** ease back toward the useful window. Farther past perpendicular, the model predicts speed loss.
- **Neutral** means no grade, not a mistake. The display gives the reason. Only steady left-only or
  right-only airborne turns clearly within 200-430 horizontal u/s qualify.

Recordings do not identify the hero. Review uses the **provisional Default profile**, based on Violet.
The pre-step angle is signed (positive left, negative right). The `±` value is a timing and rounding
allowance, not a guarantee. **Model efficiency** compares predicted speed gain with the best possible
gain for that tick, before drag. The separate **Raw estimate** uses recent displacement without the
timing correction; it is not graded.

For an offline comparison of steady turns and acceleration across a run, see
[Analyze a recording](docs/calibration.md#analyze-a-recording).

## Documentation

- [Air-strafe mechanics](docs/mechanics.md): the per-tick math, zone edges, sampling phase, reference values
  and the constants with their sources and confidence.
- [Telemetry architecture and measurements](docs/architecture.md): HUD layout, accuracy limits and live checks.
- [Practice recording and calibration](docs/calibration.md): how to record, inspect and share numeric runs.

## Roadmap

1. Strafe physics model and simulator
2. Telemetry check of `cl_showpos` (go/no-go for the live angle needle)
3. Session recorder and in-game calibration of the movement constants
4. Keyboard input, movement estimation and provisional replay feedback
5. Coaching overlay: replay, simulated demo and experimental live overlay
6. Live hardening: settings, hero selection, overlay position and scale, latency checks (planned)

## License

[MIT](LICENSE). Deadlock is a trademark of Valve Corporation. This project is not affiliated with or
endorsed by Valve Corporation.
