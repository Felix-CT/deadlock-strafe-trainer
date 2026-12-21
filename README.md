# Deadlock Strafe Trainer

A practice tool that teaches **air strafing** in Valve's *Deadlock*. A small overlay shows in real time
whether you are **under-strafing (lockout)**, in the **sweet spot**, or **over-strafing**, using zone
boundaries that change with your current speed.

> **Status: practice diagnostic.** The simulator, physics model, Windows HUD reader and recording review work.
> The live angle verdict is not enabled: turning accuracy and movement constants still need calibration.

## How it works

Deadlock's HUD mods (Panorama) cannot read your view angle, velocity direction or key presses, so the
trainer runs as a separate Windows program:

1. You enable the game's developer position readout (`cl_showpos`) in a **practice session**
   (sandbox, hero testing or a private lobby with `sv_cheats 1`).
2. Windows captures the Deadlock window. Only the position, angle and velocity rows are copied for recognition.
3. The diagnostic checks these readings and samples movement keys. The planned overlay will compare the
   input direction to the velocity heading and show speed-dependent zones.

The trainer is **passive**: it never reads or writes game memory, injects code, or sends input to the game.
Because `cl_showpos` requires cheats, it only works in practice sessions, not in matchmaking.

## Repository layout

| Path | Contents |
|------|----------|
| `src/StrafeTrainer.Core` | Platform-independent logic: strafe physics, telemetry parsing, estimation |
| `src/StrafeTrainer.Windows` | Windows front end: window capture, keyboard input, WPF overlay |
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
The file path appears when you return. **Review a recording** opens a frame slider with observed
heading, horizontal speed and input angle. These are diagnostic estimates, not coaching verdicts.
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
4. Keyboard input, live estimator and movement-state detection
5. Overlay and application wiring

## License

[MIT](LICENSE). Deadlock is a trademark of Valve Corporation. This project is not affiliated with or
endorsed by Valve Corporation.
