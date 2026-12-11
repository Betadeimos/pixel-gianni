# Pixel Gianni

A little pixel-art tabby cat that lives on your Windows taskbar. He's modelled on a real cat, Gianni: a heavy sleeper by day, zoomy at night, obsessed with food, and a champion kneader.

![Gianni's animations](assets/atlas_preview.png)

## Download

Grab **PixelGianni.exe** from the [latest release](../../releases/latest) and double-click it. That's it:

- **Single file.** On first run it copies itself to `%LOCALAPPDATA%\Programs\PixelGianni` and adds **Pixel Gianni** to the Start menu, so you can delete the download afterwards.
- **Updating:** download the new exe and run it (even if the browser named it `PixelGianni (1).exe`). It replaces the running Gianni and keeps his memory. Running an older copy just brings the current Gianni back.
- **No admin rights.** Everything is saved to your own user profile (`HKCU\Software\PixelGianni`).
- Runs on Windows 10 and 11 (uses the .NET Framework that ships with Windows).

The first time, Windows SmartScreen may say *"Windows protected your PC"* because the exe isn't code-signed. Click **More info → Run anyway**.

## What he does

- Walks, runs, sits, grooms, stretches, yawns, kneads, rolls on his back and naps on the taskbar.
- Jumps onto open windows, climbs up the side of tall ones, and rides along when you move them. Falls off when you close them.
- Has needs that change over time: hunger, love, fun and energy. They're remembered between sessions.
- Follows a daily rhythm: sleepy during the day, waking up toward evening, zoomies at night.
- Hides when a fullscreen app (game, video, presentation) is in front.
- Never takes keyboard focus, so he won't interrupt your typing.

## How to interact

| Action | What happens |
|---|---|
| Click him | He reacts. Asleep, he often sleeps through it (three quick clicks wake him). |
| Click him 4+ times quickly | He gets annoyed. |
| Move the cursor over him | Petting: purrs, hearts, often kneading. |
| Drag him | Picked up by the scruff; drop him anywhere. |
| Right-click him or the tray icon | Menu: play with yarn, chase cursor, come here, nap, feed, status, size, start with Windows, send away, quit. |
| Double-click the tray icon | He comes to your cursor. |
| Menu → Send Gianni away | He leaves; the tray icon stays, greyed out. Click it (or run the exe again) to bring him back. |
| Menu → Quit completely | Closes the app, tray icon included. |

Feed him when he shows the fish bubble, and play with the yarn ball in the evening when he's most lively.

To uninstall: right-click Gianni → **Quit completely**, turn off **Start with Windows** first if it's on, then delete `%LOCALAPPDATA%\Programs\PixelGianni` and the **Pixel Gianni** Start menu shortcut.

## Building from source

No SDK needed. `build.bat` uses the C# compiler that ships with Windows:

```bat
build.bat
```

This produces `PixelGianni.exe` with the sprite atlas embedded. A build next to `build.bat` runs in place and doesn't install itself. Bump the version in `src/Version.cs` for each release.

To regenerate the sprite atlas from the sprite sheets (needs Python with Pillow, numpy and scipy):

```bat
python tools\extract_frames.py
```

## Project layout

- `src/` — C# source (WinForms, layered windows).
  - `PixelGianni.cs` — window, rendering, core behaviours, menu.
  - `CatLife.cs` — needs, daily rhythm, windows as furniture, food.
  - `CatMoves.cs` — kneading, yawning, climbing and other moves.
  - `World.cs` — finding window top edges he can stand on.
- `assets/` — the built sprite atlas and icon.
- `tools/extract_frames.py` — turns the sprite sheets into the atlas.
- `*.png` in the root — the source sprite sheets.
- `prompts/` — prompts used to generate extra animation sheets.
