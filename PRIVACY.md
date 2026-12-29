# OLEDRest privacy

Last changed: 29 December 2026, version 1.0.1

**OLEDRest collects nothing and sends nothing.** It has no internet code, no account, no ads and no tracking. Everything below happens on your PC and stays there.

## What it looks at while it runs

- **A small copy of each screen**, about 480 × 270 dots, every few seconds. It finds bright things that never move. The copy stays in memory and is never saved.
- **How long the mouse, keyboard and game controllers have been quiet.** It shows when you are away. OLEDRest cannot see which keys you press, apart from its own Ctrl+Alt+B.
- **Which apps have a window on screen, and the names of files next to them.** It recognises games with anti-cheat and the apps on your list. Only the apps you add to your list are saved.
- **Whether sound is playing.** It avoids going black during a film. OLEDRest reads the loudness and does not record sound.
- **Whether Windows says the microphone, camera or screen recording is in use.** It avoids going black during a call. OLEDRest never opens them itself.

## What it saves on your PC

In the folder `%LOCALAPPDATA%\OLEDRest`, or for the Microsoft Store version in the `LocalState` folder that Windows gives to the app:

- **OLEDRest.settings.ini**: your choices, your list of apps, how long the screen has been on, and when the app last ran.
- **OLEDRest.undo.ini**: your old Windows settings, so Undo can bring them back. This includes the location of your old desktop background, which can contain your Windows user name.
- **OLEDRest.background…**: a copy of your old desktop background, in case the original is moved or deleted.

If you used the zip version before, the Store version copies these files once from the old folder, so that Undo and your list still work.

With "Start with Windows" turned on, Windows also keeps one entry with the location of the app.

If you send one of these files to somebody for help, look inside first and remove what is private.

## Removing everything

Press **Undo**, turn off **Start with Windows**, and quit from the icon next to the clock. Then delete the app and the folder `%LOCALAPPDATA%\OLEDRest`. For the Microsoft Store version, uninstall it in Windows: that also removes its folder. If the file it used for your background was moved, Windows may still be showing the copy in that folder, so choose a new background first.

## Who makes it

OLEDRest is published by Plainly Useful. Questions about this page: write at https://github.com/oledrest/oledrest/issues. Everybody can read what is written there, so leave out anything private.

## Other places

The site or store where you download OLEDRest, and any donation page, have their own privacy rules.
