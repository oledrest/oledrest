# Tests

`build.ps1 -Tests` builds them into `release\tests`. Each one prints `ok` or `FAIL` for every check.

## Show nothing on the screen

| Program | What it checks |
|---|---|
| `LogicTests` | detection, limits, settings and Undo (with pretend settings), screen modes (only with a real screen, not with Remote Desktop) |
| `ChangeTest` | windows that open, scroll and change |
| `Boards sim a\|b none\|dark\|light\|other` | two made-up desktops, 6 minutes played in seconds |
| `PageTest <brightness 0-255>\|dark` | reading and scrolling pages |
| `PageTest <picture.png> light\|dark` | the same with a picture of a real page |
| `SkyTest` | still, dark skies and photos stay free of patches, letters on them do not |
| `SleepTest` | the screen goes off and on again |

## Show something

| Program | What it shows |
|---|---|
| `LevelTest <empty folder> <picture.png>` | a small white square for a few seconds, to measure the dimming levels |
| `Boards real a\|b left\|right` | half the screen for 6.5 minutes, watches the running app |
| `RealCheck watch <seconds>` | nothing itself, but checks what is on your screen |
| `StartTest` | a black screen for 3 seconds and three small dark windows for a moment. The app starts, survives a cancelled shutdown and closes at a real one |
| `StartTest keyboards` | nothing, but loads other keyboards for a moment. Meant for a test machine |
| `StartTest settings` | Apply and Undo with the real settings of Windows. Runs only on GitHub's machine. With `store`: the way of the Store version |
| `WindowShot <empty folder> <picture.png>` | the app window for 3 seconds |
| `FitTest <empty folder>`, `KeyTest <empty folder>` | the screen fit window, the shortcut |

**`EngineTest` and `GameImpact` fill the whole screen with moving, changing colours** to measure late frames. Do not run them if flashing pictures can harm you or someone nearby.

`StoreTest.ps1` installs, checks and removes the Store version, and runs Microsoft's certification kit. Only for a test machine.

All of these run on GitHub's machine with the workflow `screen-tests`, except the two that measure late frames.

Do not run tests that read the screen while a game with anti-cheat is open.
