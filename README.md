<img src="docs/logo.png" alt="WyTWEAKS" width="420">

Fortnite tweaks for Windows, made by wynrgy.

**[Download WyTWEAKS](https://github.com/WyNRGY/WyTWEAKS/releases/latest/download/WyTWEAKS.zip)** for Windows 10 and 11. Unzip it, close Fortnite, open WyTWEAKS.exe.

![The WyTWEAKS window](docs/window.png)

Tick what you want and press **Apply**. **Undo everything** puts your old settings back. New versions show up inside the app and install with one click.

## Tweaks

| Fortnite | What it changes |
| --- | --- |
| Real fullscreen | Fullscreen, VSync off. A stretched resolution is kept |
| Performance mode | The game's fastest rendering mode. Fortnite looks simpler |
| Low graphics | Shadows, effects, post processing, grass and motion blur off |
| NVIDIA Reflex on + Boost | Also turns off frame generation. NVIDIA cards only |
| Graphics card at full speed | NVIDIA's Prefer maximum performance, only for Fortnite |
| No FPS limit | Unlimited |
| Short view distance, low textures, HDR and dynamic resolution off, FPS counter | Only if you want them |
| Fast graphics card, fullscreen optimizations | Only shown when they can matter |

| Windows | What it changes |
| --- | --- |
| Monitor at its highest Hz | Goes back by itself after 15 seconds if you don't confirm the picture |
| High performance power plan | Windows' own plan. Not suggested on laptops |
| USB ports stay awake | USB power saving off while plugged in |
| Game Mode, background recording | On, and off |
| Mouse acceleration off | Same hand movement, same distance |
| No Sticky Keys or Filter Keys popup | The keyboard shortcuts for them |
| Faster windowed games | Windows 11's own option |
| Transparency, animations, suggested apps and tips | Off |
| GPU scheduling, notifications, ad tracking, Xbox button, End task on the taskbar | Only if you want them |

**Startup apps** lists what starts together with Windows, so you can stop it. **Your PC** checks RAM speed, monitor Hz, rendering mode, internet, graphics driver, disk space and background apps, with a button that fixes each one as far as an app can.

RAM speed is the one thing Windows can't switch: EXPO and XMP live in the BIOS. WyTWEAKS restarts straight into it, shows the steps first, and tells you afterwards if it worked.

## What it doesn't do

- It doesn't run as admin. Only GPU scheduling and the restart into the BIOS need permission, and Windows asks you each time.
- It collects nothing. It only goes online to ask GitHub for a newer version, and downloads it when you press Update now.
- It doesn't touch Windows security, Fortnite's game files or the anti-cheat.
- It doesn't promise extra FPS. That depends on your PC.

## Windows warnings

The app isn't signed, so Windows may warn you about it. If Smart App Control is on, Windows blocks it completely. Leave Smart App Control on.

## Put out an update

1. Change something and raise both version numbers in [source/Info.cs](source/Info.cs).
2. Write what's new in [RELEASE_NOTES.md](RELEASE_NOTES.md).
3. Push to `main`.

GitHub builds and tests every push. A version number that isn't out yet gets released when the tests pass, and everyone's app offers it. If updating to it doesn't work, the release is taken back by itself.

To build it on your own PC, run `source/build.ps1`. It uses the C# compiler that comes with Windows.

Not made or endorsed by Epic Games.
