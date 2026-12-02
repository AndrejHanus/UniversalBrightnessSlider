# Universal Brightness Slider for WIN11

Monitor brightness from the Windows notification area, for Windows 10 and 11.

**[Download UniversalBrightnessSlider.exe](https://github.com/AndrejHanus/UniversalBrightnessSlider/releases/latest/download/UniversalBrightnessSlider.exe)**

No installation: run the file and a sun icon appears next to the clock.

## What it does

- One slider per monitor, or one slider for all of them
- Reacts instantly; the window never waits for the monitor
- Keyboard shortcuts and mouse wheel, also directly over the tray icon
- External monitors and laptop displays
- Optional start with Windows

## Good to know

- External monitors need **DDC/CI** switched on in their on-screen menu.
- Settings and shortcuts are in the right-click menu of the icon.
- The program is not code-signed, so Windows may show a SmartScreen warning the first time.
- Something not working? Right-click the icon and choose **Open log**.
- To remove it, untick "Run at Windows startup", exit and delete the file.

## Building from source

Run `build.bat`. It uses the C# compiler that is part of Windows, so nothing has to be installed.
