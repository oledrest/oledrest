# OLEDRest

**OLEDRest by Plainly Useful is a free, open-source Windows app that slows burn-in on OLED TVs and monitors used with a PC.** It dims only what stands still and goes black when you are away. Website: [oledrest.com](https://oledrest.com)

![A drawn desktop: icons, a channel logo and the taskbar stand still and get darker, the moving video does not. The mouse makes the taskbar bright again. Later the screen goes black.](docs/demo.webp)

*A drawing, sped up.*

## What it does

Choose your settings once. After that, OLEDRest decides by itself when to dim, when to go black and when to do nothing. [See what it does in every situation](https://oledrest.com/features).

- **Dims what never moves.** Logos, health bars and toolbars that stay bright in one place for 3 minutes are slowly darkened. Text, menus and icons follow after 5 minutes. When they move, or when you point at them with the mouse, they are bright again. Light pages, photos and films are left alone. You choose how dark: Light, Normal or Strong.
- **Goes black when you are away**, even if a paused game or app keeps the screen awake. Or press Ctrl+Alt+B.
- **Sets up Windows for an OLED** in one click: screen-off time, dark mode, black background, hidden taskbar. Undo brings your old settings back.
- **Checks the screen fit:** best size and speed, and whether the edges are cut off.

![The OLEDRest window](docs/window.png)

## Get it

Download the zip from [Releases](../../releases), unpack it to a folder you keep, and open `OLEDRest.exe`. There is no installer, and it needs no administrator rights.

Windows may show "Windows protected your PC" for a new app that it does not know yet and that has no paid certificate. Each release lists its SHA-256, and you can also [build it yourself](#build-it-yourself).

It needs Windows 11, or Windows 10 version 2004 or newer, 64-bit.

## Questions

**Does it prevent burn-in?**
No app can promise that. Burn-in is uneven wear, and OLEDRest makes the brightest still parts wear more slowly. It cannot repair a screen. Keep the protection of the screen itself turned on, such as pixel shift and panel care.

**Does it slow down games?**
In a test with a full-screen 4K picture at 120 Hz, none of 9,685 frames were late, with up to 10 dark patches on screen. In a test that kept every processor core busy, one frame every 10 seconds took about 2 ms longer. Measured on an NVIDIA RTX 5070.

**Can I use it with online games?**
Dimming in games is off until you turn it on. Known games with anti-cheat are found by name or by the anti-cheat files next to them, and then the screen is not read or dimmed. No list is complete, so add your other online games in part 3 of the window and play them in full screen: then that screen is not read either. Whether a tool like this is allowed is up to each game.

**Does it look at my screen?**
Yes, but only inside your PC. It saves no pictures of your screen and has no internet code at all. [PRIVACY.md](PRIVACY.md) lists everything it looks at.

**Why is something not dimmed?**
It may not have been still for long enough, or it lies on a light or mid-grey background. OLEDRest leaves those alone, because dark spots on a light page would be worse than useless.

**Where do I get the real OLEDRest?**
Here at github.com/oledrest/oledrest and at [oledrest.com](https://oledrest.com). We have no other GitHub page and no other website.

**Is the black screen locked?**
No. Press Windows+L when you leave.

## Good to know

- OLEDRest is a new app. [Tell us how it runs on your PC](../../issues/new/choose).
- Do not use it on a screen that must always be visible, such as one for security cameras or medical equipment.
- On a laptop, the screen-off time is changed only for when it is plugged in.
- A slideshow or Windows Spotlight background is left alone, because an app cannot put it back.
- To update: quit from the icon next to the clock, put the new files over the old ones and open it again. Your settings stay.
- To remove it: press Undo, turn off "Start with Windows", quit from the icon next to the clock, then delete the app and the folder `%LOCALAPPDATA%\OLEDRest`.

## What is in the source code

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
