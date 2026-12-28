# OLEDRest

**OLEDRest by Plainly Useful is a free, open-source Windows app that slows burn-in on OLED TVs and monitors used with a PC.** It dims only what stands still and goes black when you are away. Website: [oledrest.com](https://oledrest.com)

![The OLEDRest window](docs/window.png)

## What it does

- **Dims what never moves.** Logos, health bars and toolbars that stay bright in one place for 3 minutes are slowly darkened. Text, menus and icons follow after 5 minutes. When they move, or when you point at them with the mouse, they are bright again. Light pages, photos and films are left alone. You choose how dark: Light, Normal or Strong.
- **Goes black when you are away**, even if a paused game or app keeps the screen awake. Or press Ctrl+Alt+B.
- **Sets up Windows for an OLED** in one click: screen-off time, dark mode, black background, hidden taskbar. Undo brings your old settings back.
- **Checks the screen fit:** best size and speed, and whether the edges are cut off.

![The same still picture without and with OLEDRest](docs/before-after.png)

## Get it

Download the zip from [Releases](../../releases), unpack it to a folder you keep, and open `OLEDRest.exe`. There is no installer, and it needs no administrator rights.

Windows may show "Windows protected your PC", because the file is not signed with a paid certificate. Each release lists its SHA-256, and you can also [build it yourself](#build-it-yourself).

It needs Windows 11, or Windows 10 version 2004 or newer, 64-bit.

## Questions

**Does it prevent burn-in?**
No app can promise that. Burn-in is uneven wear, and OLEDRest makes the brightest still parts wear more slowly. It cannot repair a screen. Keep the protection of the screen itself turned on, such as pixel shift and panel care.

**Does it slow down games?**
In a test with a full-screen 4K picture at 120 Hz, none of 9,685 frames were late, with up to 10 dark patches on screen. In a test that kept every processor core busy, one frame every 10 seconds took about 2 ms longer. These numbers come from one PC with an NVIDIA RTX 5070. Reports from other PCs are welcome.

**Can I use it with online games?**
Dimming in games is off until you turn it on. Known games with anti-cheat are found by name or by the anti-cheat files next to them, and then the screen is not read or dimmed. No list is complete, so add your other online games in part 3 of the window. Whether a tool like this is allowed is up to each game.

**Does it look at my screen?**
Yes, but only inside your PC. It looks at a small copy of the picture (about 480 × 270 dots) every 4 seconds, or every 10 seconds in full screen. It saves no pictures and has no internet code at all. See [PRIVACY.md](PRIVACY.md).

**Why is something not dimmed?**
It may not have been still for long enough, or it lies on a light or mid-grey background. OLEDRest leaves those alone, because dark spots on a light page would be worse than useless.

**Is this the same as the other OledRest on GitHub?**
No. [OledRest by Reset0047](https://github.com/Reset0047/OledRest) is a different free app by another developer, with extra settings for ASUS monitors. OLEDRest by Plainly Useful lives only here and at [oledrest.com](https://oledrest.com).

**Is the black screen locked?**
No. Press Windows+L when you leave.

## Good to know

- Tested on one PC so far. HDR, several screens, and AMD or Intel graphics still need testers: [tell me how it went](../../issues).
- Do not use it on a screen that must always be visible, such as one for security cameras or medical equipment.
- On a laptop, the screen-off time is changed only for when it is plugged in.
- A slideshow or Windows Spotlight background is left alone, because an app cannot put it back.
- To remove it: press Undo, turn off "Start with Windows", quit from the icon next to the clock, then delete the app and the folder `%LOCALAPPDATA%\OLEDRest`.

## How it works

Every few seconds the app takes one small picture of each screen and closes the connection again, because a connection that stays open can slow games down. For every dot it remembers how long it has been bright and unchanged. Dots that belong together become one patch, a soft dark window that lets every click through. The patches are left out of the app's own pictures, so it always sees what is really underneath.

| File | What is in it |
|---|---|
| `src/Capture.cs` | reads the screen |
| `src/Detector.cs` | finds what stands still |
| `src/Engine.cs` | decides when to look, dim or go black |
| `src/Overlay.cs` | the dark patches and the black screen |
| `src/Scene.cs`, `src/Presence.cs` | which app is in front, anti-cheat, calls, sound, controllers |
| `src/PcSettings.cs`, `src/Home.cs` | Windows settings and Undo |
| `src/Fit.cs` | screen fit |
| `src/Store.cs` | what is different in the Microsoft Store version |
| `src/App.cs` | the window |

## Build it yourself

It uses the compiler that is already part of Windows, so there is nothing to install:

```powershell
powershell -ExecutionPolicy RemoteSigned -File build.ps1
```

Add `-Pack` for the zip file or `-Tests` for the test programs. Some tests fill the screen with moving coloured boxes, so read [tests/README.md](tests/README.md) first.

## Licence

[MIT](LICENSE): use it, change it and share it, as long as you keep the licence text.
