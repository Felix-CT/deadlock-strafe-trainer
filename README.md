# Deadlock Strafe Trainer

A practice tool that teaches **air strafing** in Valve's *Deadlock*. A small overlay shows in real time
whether you are **under-strafing (lockout)**, in the **sweet spot**, or **over-strafing**, using zone
boundaries that change with your current speed.

> **Status: work in progress.** The physics model is being built first. The live overlay depends on a
> telemetry check of the game's `cl_showpos` readout (see [Roadmap](#roadmap)).

## How it works

Deadlock's HUD mods (Panorama) cannot read your view angle, velocity direction or key presses, so the
trainer runs as a separate Windows program:

1. You enable the game's developer position readout (`cl_showpos`) in a **practice session**
   (sandbox, hero testing or a private lobby with `sv_cheats 1`).
2. The trainer captures only that small text area of the Deadlock window and reads the numbers.
3. It combines them with your movement keys to compute the angle between your velocity and your input.
4. A transparent overlay shows the lockout / sweet-spot / over-strafe zones for your current speed.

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
```

## Documentation

- [Air-strafe mechanics](docs/mechanics.md): the per-tick math, zone edges, sampling phase, reference values
  and the constants with their sources and confidence.

## Roadmap

1. Strafe physics model and simulator
2. Telemetry check of `cl_showpos` (go/no-go for the live angle needle)
3. Session recorder and in-game calibration of the movement constants
4. Keyboard input, live estimator and movement-state detection
5. Overlay and application wiring

## License

[MIT](LICENSE). Deadlock is a trademark of Valve Corporation. This project is not affiliated with or
endorsed by Valve Corporation.
