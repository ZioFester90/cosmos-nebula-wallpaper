# Cosmos Wallpaper: a live space wallpaper for Windows 11 and 10

**A free, open-source animated wallpaper for Windows.** A glowing nebula drifts through
every color behind your desktop icons, with crisp twinkling stars, a rare shooting star and
faint space dust. It spans all your monitors as one continuous sky, ultrawide and mixed
resolutions included.

![Cosmos Wallpaper on a three-monitor desk](assets/hero.jpg)
<sub>The desks in these pictures are AI-generated. The sky on their screens is real: it was rendered by Cosmos Wallpaper itself.</sub>

- **Lightweight:** about 0.3% CPU and 1% GPU on a test PC. The nebula pauses on any monitor
  where a game or a full-screen window is open.
- **Nothing extra to install:** no Wallpaper Engine, no Lively, no Rainmeter. Just a small
  tray app and the Microsoft Edge that comes with Windows.
- **Multi-monitor:** one sky across every screen, the same star size on every one,
  resolutions and scaling detected on their own.
- **Updates itself** from this repository's releases, checked against a SHA-256.
- **No admin rights needed, no telemetry.**

<p align="center"><img src="assets/preview.png" width="576" alt="The nebula going through its colors (sped up)"></p>

It is the desktop companion of the [Cosmos Nebula theme](https://github.com/ZioFester90/cosmos-nebula-theme)
for the Claude desktop app: the same sky, at full resolution on every monitor.

## Install

1. Download `CosmosWallpaper-<version>.zip` from [Releases](https://github.com/ZioFester90/cosmos-nebula-wallpaper/releases/latest).
2. Extract it anywhere and run `CosmosWallpaper.exe`.

The first time, Windows may show *"Windows protected your PC"*. It does that for any app
not signed with a paid certificate. Choose **More info**, then **Run anyway**. If you'd
rather not, [build it yourself](#build-it-yourself) from this repository.

<p align="center"><img src="assets/setup.png" width="560" alt="Setup, with Lemì"></p>

Lemì, the little companion who signs our releases, walks you through setup: two choices
(an icon on the desktop, starting with Windows) and a few seconds of work. It installs
the app for your user only, with no admin needed:

- the app goes to `%LOCALAPPDATA%\Programs\Cosmos Wallpaper`, so it can update itself;
- it adds an icon on the desktop and **Cosmos Wallpaper** in the Start menu;
- it starts with Windows;
- it makes a still wallpaper of the same stars, one picture per monitor, in
  `Pictures\Cosmos Wallpaper`. From sign-in until the live sky starts, the stars are
  already there and only the nebula fades in.

You can delete the downloaded folder afterwards. Running a newer download over an
installed copy updates it and keeps your settings. To install with no window at all,
run `CosmosWallpaper.exe --silent`.

## Using it

Cosmos Wallpaper sits in the notification area, next to the clock. Windows 11 often tucks new
icons under the **^** arrow. To keep it in sight, drag it out, or turn it on in *Settings >
Personalization > Taskbar > Other system tray icons*.

- **Right-click** the icon for Pause/Resume, Restart the sky, Settings, Start with Windows
  and Quit.
- **Double-click** it, or open **Cosmos Wallpaper** from the desktop or the Start menu
  while it runs, to see the settings.

If you quit it, the still wallpaper stays. Start it again from the desktop or the Start menu.

### Settings

<img src="assets/settings.png" width="420" align="right" alt="The settings window">

Every change shows at once, with no restart.

**Look**
- nebula brightness
- color cycle: seconds for the whole color wheel
- motion speed
- amount of stars
- shooting stars: off, rare or normal
- space dust
- a ringed planet on the main monitor

**Performance**
- frames per second: 24, 30 or 60
- nebula at half resolution
- pause a monitor while a game or any window fills it
- pause on battery

**Monitors**
- which monitors show the sky
- rebuild the still wallpaper, after changing monitors or the amount of stars

**App**
- start with Windows
- desktop icon
- automatic updates, and check for updates now
- open the log folder
- uninstall

<br clear="right">

## Updates

**Update automatically** is on by default. The app asks GitHub for the latest release when
it starts and about once a day after that. If there's a newer one, it downloads the zip and
checks it against the SHA-256 published with the release. Then it puts the new files in
place and restarts itself. A download that doesn't match is refused and nothing changes.
That request is all it sends anywhere.

## How it works

![An ultrawide with a small monitor below it: the nebula runs on from one into the other](assets/hero-ultrawide.jpg)

- **Microsoft Edge**, part of Windows, draws the sky: a local page (`sky\index.html`) using
  WebGL2. It runs in kiosk mode and InPrivate, in one window over all your monitors.
- The app moves that window into the desktop's wallpaper layer, under the icons. That's the
  `WorkerW` window Explorer makes when it gets message `0x052C`, the same one other
  live-wallpaper apps use.
- **One sky for the whole desktop.** Everything is drawn in real pixels at the same scale on
  every monitor. Stars are the same size everywhere, and the nebula runs on from one
  monitor into the next.
- **Pausing.**
  - While a game or any window fills a monitor, that monitor's nebula pauses and the others
    go on.
  - Everything pauses while the screen is locked.
- **Recovery.** If Edge closes or crashes, the app opens the sky again within a couple of
  seconds. It also comes back after Explorer restarts.
- **What it used on one test PC:** about 0.3% of the CPU, about 1% of the GPU and about
  390 MB of memory for the app and its Edge together. The PC had a 3440x1440 and a
  2560x1440 monitor and an RTX 5080. Your numbers will differ.

### Limits

- The whole desktop has to fit in 16384 x 16384 pixels, WebGL's limit on most GPUs. That's
  the box around all your monitors. Three 4K monitors side by side fit; five don't.
- The nebula covers up to 4 monitors.
- The nebula runs on the GPU. On a slow or integrated GPU, lower the frames per second or
  turn on the half-resolution nebula.
- It needs Microsoft Edge, which comes with Windows. It was made and tested on Windows 11.
  Windows 10 should work too, but it hasn't been tested yet: if you try it, an issue
  saying how it went is welcome.

## Files and privacy

| Where | What |
| --- | --- |
| `%LOCALAPPDATA%\Programs\Cosmos Wallpaper` | The app and its sky page |
| `%LOCALAPPDATA%\CosmosWallpaper` | Settings, Edge's profile for the sky, and `log.txt`, which logs only problems: errors, Edge closing or crashing, monitor changes, updates |
| `Pictures\Cosmos Wallpaper` | The still wallpaper's pictures |

Nothing is collected or sent, apart from the update check above.

## Uninstall

Settings > **Uninstall...**: Lemì asks first, then removes the app, its data, the
shortcuts and the start with Windows. The still wallpaper stays as your wallpaper until you pick another in Windows'
settings.

## Build it yourself

Everything builds with the C# compiler that comes with Windows (.NET Framework 4.8), so no
SDK is needed:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

It makes `out\CosmosWallpaper\` (run `CosmosWallpaper.exe` from there), plus the release zip
and its `.sha256`.

| Path | What it is |
| --- | --- |
| `src\Program.cs` | The app: install, the icon and its menu, updates |
| `src\Sky.cs` | Keeps the live sky running behind the icons |
| `src\Native.cs` | What it asks of Windows: the wallpaper layer, monitors, full-screen windows |
| `src\Still.cs` | The still wallpaper |
| `src\Updater.cs` | Updates from GitHub Releases |
| `src\SettingsWindow.xaml`, `src\SettingsWindow.cs` | The settings window (WPF) |
| `src\Setup.cs` | Setup, and taking over from a copy already installed |
| `src\Lemi.cs`, `src\LemiWindow.xaml`, `src\LemiWindow.cs` | Lemì, drawn in vectors with its animations (not under the MIT License, see [LEMI.md](LEMI.md)), and the window it talks from |
| `src\Settings.cs` | Settings, paths, the log |
| `sky\` | The sky itself: `index.html`, `sky.js` (WebGL2), `planet.svg` |
| `tools\make-art.ps1` | Draws the pictures in `assets\` from the sky itself: the icon, the banner, the animated preview, and the sky put on the screens of the desk pictures (the desks are AI-generated pictures with green screens; the skies on them are the real thing) |
| `tools\icon.html` | The icon, drawn in CSS |

## License

The code is under the MIT License, see [LICENSE](LICENSE).

The Lemì character is not covered by it: its name, look and animations are all rights
reserved. See [LEMI.md](LEMI.md).
