# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

"Macaroni Macarena": a Windows screensaver (`.scr`) showing dancing macaroni figures doing the Macarena in sync with a user-supplied music file, plus a command-line auto-calibration tool. UI texts, comments and docs are in English – keep it that way.

`assets/` contains the user's own copyrighted Macarena MP3s and their generated `.cfg` files. Never embed, redistribute or publish the music.

## Build & run

- Build: `powershell -ExecutionPolicy Bypass -File .\build.ps1` → `bin\MacaroniMacarena.scr` and `bin\MacaroniCalibrate.exe`.
  - The build uses the `csc.exe` that ships with Windows (.NET Framework 4.x). It compiles **C# 5 only**: no `$"..."`, `?.`, `nameof`, expression-bodied members or auto-property initializers. Sources are compiled with `/codepage:65001` (UTF-8).
  - A running instance locks the `.scr`. Stop it before rebuilding: `Get-Process MacaroniMacarena* | Stop-Process`.
- Run: `.\run.ps1 test|settings|fullscreen` (maps to `/w`, `/c`, `/s`).
  - Windows launches `.scr` files via ShellExecute as `"%1" /S` and **drops any other arguments**. That applies to double-click, `Start-Process` and `cmd`. To pass arguments, use `ProcessStartInfo` with `UseShellExecute = false`, as `run.ps1` does.
- Command-line modes of the `.scr`:
  - `/s` full screen on all monitors
  - `/p <hwnd>` preview in the Windows dialog
  - `/c` settings dialog
  - `/w` windowed test/calibration mode with keyboard controls
  - `/x <out.png> [phase] [count]` dev helper (see "Verifying graphics")
- Calibration tool: `bin\MacaroniCalibrate.exe <file|folder>... [--force]`. It reuses an existing `.cfg` unless `--force` is given.

There are no automated tests or linters.

## Verifying graphics

Use `/x` (`Program.RenderSheet`). It writes a 4×4 contact sheet of all 16 dance steps at beat `16 + i + phase`, then read the PNG. Launch it through `ProcessStartInfo` (see above).

The figures make a quarter turn per 16-beat cycle, so the phase selects the view:

| Phase | View |
|---|---|
| `-15.4` | cycle 0, front |
| `0.6` | cycle 1, side |
| `16.6` | cycle 2, back |

Fractional parts near `.25` show mid-transition poses. Use `count` 1 for a single dancer.

## Architecture

### `src/MacaroniMacarena.cs` (screensaver)

- **`Program`**: parses the screensaver arguments and dispatches.
- **`Settings`**: stored in the registry at `HKCU\Software\MacaroniMacarenaSaver`.
  - `Load()` then overrides `Bpm`/`OffsetMs` from `<musicfile>.cfg` if it exists, and sets `CalibrationKnown`.
  - `Save()` writes back to the `.cfg` only when `CalibrationKnown`, via `CalibrationFile.UpdateManual`, which marks it `Method=manual`. Saving defaults never overwrites or creates a `.cfg`.
- **`Music`**: plays audio through MCI (`winmm` `mciSendString`, type `mpegvideo`, `repeat`).
- **`BeatClock`**: follows the MCI playback position and smooths it, so playback never drifts.
  - `Beat = (t - OffsetMs) * Bpm / 60000`. Negative values are the idle intro.
  - If no `.cfg` exists, it calibrates on a background thread and applies the result in `Update()` on the UI thread.
- **`Choreo.Compute(beat)`**: the 16-beat Macarena cycle.
  - Arm keyframes (`ArmKey`) are defined in body coordinates for the **right** arm. Figure-right is `-x`, `y` is up with the hip at 0, `z` points towards the viewer.
  - The left arm is the same table, mirrored after blending.
  - `ArmKey.Blend` adds an arc and `KeepOutsideBody` keeps hands at radius ≥ 16 from the body axis.
  - Beats 12–13: hip circle. Beats 14–15: jump with a cumulative quarter turn (`Turn`).
- **`DancerRenderer`**: pseudo-3D with GDI+.
  - `body()` bends the tube (17·sin bulge), applies hip sway and bob. Anything attached to the body must go through it.
  - `proj`/`depth` rotate around the y axis by `yaw`.
  - Occlusion: arms are split into small pieces. Each piece and each hand is drawn before the body if it lies inside the tube (radius 13) or has `relDepth < 0`, otherwise after it. `relDepth` is depth relative to the *curved* axis at the same height.
  - Pitfall: never measure depth relative to `x = 0`. The bulge shifts the axis, and doing so caused the earlier missing-arm bugs.
- **`Scene`**: background, dancers in up to 2 rows, and the callout text.
  - Palettes are drawn from a shuffled deck; the seed is random at each start.
  - `/x` uses the fixed seed 7.
- **`SaverForm`**: one form per screen.
  - Exits on mouse move or key in full screen.
  - Preview mode reparents into the given hwnd.
  - `/w` handles keys in `ProcessCmdKey`: arrows, Space (sets the current moment as step 1), R, S, Esc.
- **`ConfigForm`**: after a file is chosen it loads the `.cfg` or runs the calibration on a background thread.

### `src/AudioAnalysis.cs` (shared by both executables)

- **`AudioDecoder`**: Media Foundation via hand-written COM interop.
  - The interfaces declare placeholder methods (`_GetItem` …) so that the used methods land on the correct **vtable slot**. Never remove or reorder these placeholders.
  - Decodes to mono float, downsampled to about 11 kHz.
- **`BeatAnalyzer`**: the analysis pipeline.
  1. Spectral-flux onset curve (FFT 512, hop 64).
  2. Coarse comb-filter tempo search over 70–180 BPM with a weak prior around 110, then a fine search in 0.001 BPM steps.
  3. Drift check per 32-beat segment, giving `Confidence` and `MaxDriftMs`.
  4. Phrase start (which beat is step 1) by timbre novelty at 4/8/16-beat boundaries, plus a bonus for the moment the music starts.
  - Tempo is reliable. The phrase start is a heuristic.
- **`CalibrationFile`**: `<audio>.cfg` next to the audio file.
  - INF/INI format, written as UTF-16 LE with BOM.
  - Sections `[Version]` and `[Calibration]`, with keys `Bpm`, `OffsetMs`, `Method` (`auto`/`manual`), `Confidence`, …
- **`Calibrator.LoadOrRun`**: a single entry point used by the settings dialog, the background calibration and the CLI.

### `src/CalibrateTool.cs`

Console `Main` for `MacaroniCalibrate.exe`. It is compiled with `AudioAnalysis.cs` only.
