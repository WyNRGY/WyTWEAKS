# WyTWEAKS

Fortnite tweaks for Windows, made by wynrgy.

**[Download WyTWEAKS](https://github.com/WyNRGY/WyTWEAKS/releases/latest/download/WyTWEAKS.zip)** for Windows 10 and 11. Unzip it, close Fortnite, open WyTWEAKS.exe.

![The WyTWEAKS window](docs/window.png)

Tick what you want, press **Apply selected**. **Undo everything** puts your old settings back.

| Tweak | What it changes |
| --- | --- |
| Fortnite in real fullscreen | Fullscreen, VSync off, NVIDIA Reflex on. A stretched resolution is kept |
| Fortnite low graphics | Shadows, effects, post processing, grass and motion blur off |
| High performance power plan | Windows' own plan. Not suggested on laptops |
| Windows Game Mode | On |
| Stop background recording | Xbox Game Bar only records when you ask it to |
| No Sticky Keys popup | Tapping Shift five times does nothing |
| Mouse acceleration off | Same hand movement, same distance |
| Faster windowed games | Windows 11's own option |
| Fortnite on the fast graphics card | Only shown on PCs with two graphics chips |

It also checks your RAM speed, monitor Hz, internet connection and background apps, and tells you what to fix yourself.

## What it doesn't do

- It never asks for admin rights.
- It never goes online and collects nothing.
- It doesn't touch Windows security, Fortnite's game files or the anti-cheat.
- It doesn't promise extra FPS. That depends on your PC.

## Windows warnings

The app isn't signed, so Windows may warn you about it. If Smart App Control is on, Windows blocks it completely. Leave Smart App Control on.

## Build it yourself

Run `source/build.ps1`. It uses the C# compiler that comes with Windows. Every push is built and tested on GitHub: see [tests/run.ps1](tests/run.ps1).

Not made or endorsed by Epic Games.
