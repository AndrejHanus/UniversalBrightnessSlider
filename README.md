# Universal Brightness Slider

Monitor brightness from the Windows notification area, for Windows 10 and 11.

One slider per monitor or one slider for all of them, keyboard shortcuts and the
mouse wheel. Works with external monitors and laptop displays.

## Features

- **Instant response.** The slider repaints at once; each monitor is driven by
  its own worker thread, so the window never waits for the hardware.
- **One slider for all monitors.** Switch between separate sliders and a single
  one that sets every monitor to the same value.
- **Keyboard shortcuts.** Brightness up and down for all monitors, two presets
  with a fixed value, and up and down for each single monitor.
- **Mouse wheel over the tray icon.** Changes brightness without opening anything.
- **Run at Windows startup**, without administrator rights.
- **Nothing to install.** One small program file; it uses the .NET Framework
  that is already part of Windows.

## Download

Get the zip from [Releases](../../releases/latest), unpack it anywhere and start
`UniversalBrightnessSlider.exe`. A sun icon appears in the notification area
next to the clock.

The program is not code-signed, so Windows SmartScreen may show a warning the
first time it runs. If you prefer, build it yourself from the source (see below).

## Requirements

- Windows 10 or 11
- External monitors need **DDC/CI** switched on in their on-screen menu

## Using it

| Action | Result |
| --- | --- |
| Click the icon | Opens the sliders |
| Drag, or click the track | Sets the brightness |
| Wheel over a slider | Changes it by the configured step |
| Wheel over the icon | Changes all monitors without opening the window |
| Arrow keys, PageUp / PageDown | Fine adjustment |
| Tab | Moves between monitors |
| Esc | Closes the window |
| Right-click the icon | Menu: one slider for all monitors, settings, run at startup, detect monitors, exit |

"One slider for all" can also be switched directly in the slider window.

### Keyboard shortcuts

Open **Settings**, click a box and press the combination. It has to contain
Ctrl or Alt, or be a function key (F1 to F24). Backspace clears a shortcut.

## How it works

- A monitor always receives only the newest value. Values that became outdated
  in the meantime are skipped, so nothing queues up.
- External monitors are controlled over DDC/CI with a single command per change
  (VCP code 0x10). Laptop displays are controlled over WMI.
- After every DDC/CI command there is a 50 ms pause, as the DDC/CI standard
  asks for. It can be changed in `settings.ini` (`ddcdelayms`): raise it if a
  monitor skips changes, try a lower value if it is reliable.
- The wheel over the tray icon needs a mouse hook. It is installed only while
  the pointer is over the icon and removed when it leaves. The feature can be
  switched off in Settings.

## Files

| File | Purpose |
| --- | --- |
| `%APPDATA%\UniversalBrightnessSlider\settings.ini` | Settings |
| `%APPDATA%\UniversalBrightnessSlider\log.txt` | Log: monitors found, errors |

The log also opens from the tray menu. It is the first place to look when
something does not work.

## Demo mode

```
UniversalBrightnessSlider.exe --demo
```

Runs with three simulated monitors and does not touch the real ones. Useful for
trying the window and the settings.

## Building from source

Run `build.bat`. It uses the C# compiler that ships with Windows, so nothing has
to be installed; the code is therefore written in C# 5. Exit the application
from the tray menu before building.

The name is defined in `src\Program.cs` (`AppName`, `AppId` and the `Assembly`
lines at the top); the program file name is set in `build.bat`.

## Removing

Untick "Run at Windows startup" in the tray menu, exit the application, then
delete `UniversalBrightnessSlider.exe` and the folder
`%APPDATA%\UniversalBrightnessSlider`.
