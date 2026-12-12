# Macaroni Macarena – Screensaver

Dancing macaroni (with arms, legs, a face and white gloves) dance the Macarena on a disco dance floor, in time with your own music file.

## Building

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Output: `bin\MacaroniMacarena.scr`. All you need is the C# compiler that ships with Windows (.NET Framework 4.x).

## Installing

* Right-click `MacaroniMacarena.scr` → **Install**, or
* copy the file to `C:\Windows\System32` (requires administrator rights). It then shows up under *Settings → Personalization → Lock screen → Screen saver*.

## Settings

`.\run.ps1 settings`, right-click the `.scr` → "Configure", or "Settings" in the Windows dialog (a double-click, by contrast, starts full-screen mode directly):

| Setting | Meaning |
|---|---|
| Music file | Your Macarena file (MP3/WAV/WMA). The music is **not** included. |
| Tempo (BPM) | Default 103 (Bayside Boys Mix). |
| Offset | Milliseconds from the start of the song to the first dance step. |
| Volume, number of dancers, text | self-explanatory |

### Automatic calibration

As soon as a music file is chosen, the screensaver detects the tempo, the beat grid and the start
of a 16-beat phrase, and stores the result next to the music file as `<name>.cfg` (INF format,
e.g. `03 Macarena (Bayside Boys Remix).cfg`). If the `.cfg` already exists, it is only read.
"Recalibrate" in the settings dialog forces a new analysis; values saved in the calibration window
(key **S**) also end up in the `.cfg` (`Method=manual`).

If the `.cfg` is missing when the screensaver starts, it calibrates in the background and applies
the values as soon as the analysis is done (a few seconds).

The same is available as a command-line tool, also for whole folders:

```powershell
bin\MacaroniCalibrate.exe assets              # all audio files in the folder
bin\MacaroniCalibrate.exe "song.mp3" --force  # ignore an existing .cfg and analyze again
```

Example `.cfg`:

```ini
[Version]
Signature="$Windows NT$"
Format=1

[Calibration]
File="03 Macarena (Bayside Boys Remix).mp3"
Bpm=103.165
OffsetMs=7382
Method=auto
Confidence=1.00
MaxDriftMs=17
MusicStartMs=401
DurationMs=236161
Created=2026-12-06 22:55:30
```

The tempo is very reliable. The phrase start ("step 1") is determined by a heuristic (changes in
timbre at phrase boundaries). If it is off by one or more beats, you can correct it with the Space
key in the calibration window.

### Fine-tuning by hand

**Test & Calibrate** opens a window where you can adjust things live:

* Press **Space** exactly when the first step (right arm forward) should begin
* **←/→** offset ±10 ms (with Shift ±100 ms)
* **↑/↓** tempo ±0.1 BPM (with Shift ±1)
* **R** restart music · **S** save · **Esc** close

The movement follows the actual playback position of the song, so it never drifts apart.

## Choreography (16 beats per cycle)

1–2 arms forward (back of hand) · 3–4 palms up · 5–6 hands on the shoulders ·
7–8 hands behind the head · 9–10 hands on the hips · 11–12 hands on the bottom ·
13–14 hip circle · 15–16 jump with a quarter turn ("¡Ey, Macarena!")

## Command line

`/s` full screen · `/p <hwnd>` preview · `/c` settings · `/w` calibration window ·
`/x <file.png> [phase]` saves all 16 steps as an image (developer helper)

