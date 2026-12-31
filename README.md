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
| Fast texture filtering | NVIDIA's High performance setting, only for Fortnite |
| Always the highest Hz | NVIDIA's Preferred refresh rate, only for Fortnite |
| No FPS limit | Unlimited |
| Stretched resolution | Pick a size your monitor offers, like 1440 x 1080. Only Fortnite changes. Optional |
| Short view distance, low textures, HDR and dynamic resolution off, FPS counter | Only if you want them |
| Fast graphics card, fullscreen optimizations | Only shown when they can matter |

| Potato mode | What it changes |
| --- | --- |
| Potato builds | Performance mode with Meshes on Low, so builds and houses turn into simple blocks |
| Potato graphics | Every graphics setting in the game on its lowest |
| Fewer pixels | 3D resolution at 75% |
| Melted textures | Light, Medium or Strong. Texture LOD bias in NVIDIA's driver, only for Fortnite. Doesn't work on every PC, and Epic never said if it's okay in tournaments |

| Windows | What it changes |
| --- | --- |
| Monitor at its highest Hz | Goes back by itself after 15 seconds if you don't confirm the picture |
| Game Mode, background recording | On, and off |
| Mouse acceleration off | Same hand movement, same distance |
| No Sticky Keys or Filter Keys popup | The keyboard shortcuts for them |
| Faster windowed games | Windows 11's own option |
| Calls don't turn the game down | Windows normally makes everything quieter during a voice call |
| Transparency, animations, suggested apps and tips | Off |
| Notifications, ad tracking, Xbox button and recording, menu delay, key repeat, End task on the taskbar, startup apps that open right away | Only if you want them |

| Power and network | What it changes |
| --- | --- |
| High performance power plan | Windows' own plan. Not suggested on laptops, and left out on Ryzen 9 X3D, where it costs FPS |
| USB ports, PCIe and Wi-Fi stay awake | Power saving off while plugged in |
| All processor cores stay awake | Core parking off. Optional |
| Network card stays awake | Energy-Efficient Ethernet and similar off. Asks for permission |
| Network card doesn't collect packets | Interrupt moderation off. Optional, asks for permission |
| No sharing updates with other PCs | Delivery Optimization off. Asks for permission |
| Store apps can't run in the background | Windows 11. Microsoft only promises it for Windows Pro. Optional, asks for permission |
| Less data to Microsoft | Only what Windows needs to stay safe and up to date. For privacy, not for FPS. Optional, asks for permission |
| GPU scheduling, Edge only when you open it, widgets off, real shutdown, no power throttling, less reserved processor time | Optional, ask for permission |

**Is it working in the game?** Fortnite sometimes drops settings. The card on top of the Fortnite page tells you when a tweak is off again and puts it back with one click, or as soon as you close the game. It also shows how Fortnite really started: the rendering mode and fullscreen, from the game's own log.

**Startup apps** lists what starts together with Windows, so you can stop it. **Your PC** checks RAM speed, monitor Hz, rendering mode, internet, graphics driver, Resizable BAR, saved shaders, disk space and background apps, with a button that fixes each one as far as an app can.

Clearing the saved shaders can help when Fortnite keeps stuttering after an update. It's the only thing without an undo, so the app asks first. Games build new ones.

RAM speed and Resizable BAR are the two things Windows can't switch: they live in the BIOS. WyTWEAKS restarts straight into it, shows the steps first, and **Your PC** tells you afterwards if it worked.

## What it doesn't do

- It doesn't run as admin. Only the settings for the whole PC and the restart into the BIOS need permission, and Windows asks you each time. What that part may change is a fixed list in [source/Machine.cs](source/Machine.cs).
- It collects nothing. It only goes online to ask GitHub for a newer version, and downloads it when you press Update now.
- It doesn't touch Windows security, Fortnite's game files or the anti-cheat.
- It doesn't promise extra FPS. That depends on your PC.

## Windows warnings

The app is new and has no paid signature, so Windows may say it doesn't know it. Every new version starts from zero with that. If Smart App Control is on, Windows may block it. Leave Smart App Control on.

If an antivirus names a virus, don't switch it off. [Open an issue](https://github.com/WyNRGY/WyTWEAKS/issues) with the name of the antivirus and what it says, so it can be checked and reported as a mistake.

What you can check yourself:

- GitHub builds every version from the code you see here, and Microsoft Defender scans it there before it goes out. If Defender finds something, there is no release.
- From version 1.3 on, GitHub signs where each file came from. With the [GitHub CLI](https://cli.github.com): `gh attestation verify WyTWEAKS.exe --repo WyNRGY/WyTWEAKS`

## Put out an update

1. Change something and raise both version numbers in [source/Info.cs](source/Info.cs).
2. Write what's new in [RELEASE_NOTES.md](RELEASE_NOTES.md).
3. Push to `main`.

GitHub builds and tests every push. A version number that isn't out yet gets released when the tests pass, and everyone's app offers it. If updating to it doesn't work, the release is taken back by itself.

To build it on your own PC, run `source/build.ps1`. It uses the C# compiler that comes with Windows.

Not made or endorsed by Epic Games.
