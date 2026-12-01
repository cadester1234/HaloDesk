# HaloDesk

A Windows tray app that puts a clock, weather and live PC readings over your desktop, videos and borderless-fullscreen games. Open the studio to arrange and style the widgets. Choose **Done** to send mouse input through them again.

**[Download HaloDesk.exe](https://github.com/cadester1234/HaloDesk/releases/latest/download/HaloDesk.exe)** · [Releases and checksums](https://github.com/cadester1234/HaloDesk/releases)

![HaloDesk Studio with the clock selected, widget switches, color swatches, opacity and dimensions](docs/studio.png)

## Getting started

1. Save the executable in a folder where you want to keep it and double-click it. HaloDesk runs as a regular user on Windows 10 or 11 with .NET Framework 4.7.2 or later. The executable is portable and unsigned.
2. The studio opens on first launch. Use the switches to choose your widgets. Drag a widget by its body to move it and drag its lower-right corner to resize it. You can also enter exact dimensions. Choose a swatch or type a hex color for the panel and text, then adjust opacity.
3. Press **Done** or **Esc** to return to the application underneath. Click the HaloDesk icon in the notification area to reopen the studio. The icon may be under the taskbar’s hidden-icons arrow.

| Action | Shortcut |
| --- | --- |
| Open or close the studio | **Ctrl + Alt + Space** |
| Show or hide all enabled widgets | **Ctrl + Alt + O** |

The studio and tray menu also have a **Hide overlay / Show overlay** button. Global visibility, individual widget switches and saved positions are independent. Right-click the tray icon for **Start with Windows** or **Exit HaloDesk**. Automatic startup is off by default. A second launch opens the existing instance.

## Widgets

| Widget | Reading |
| --- | --- |
| Clock | Local time in your Windows 12- or 24-hour format, with weekday and date. |
| Weather | Current conditions and temperature in °C. Select Weather in the studio, enter a city or latitude and longitude, press **Apply**, and enable its switch. |
| CPU usage | Processor busy time sampled over a two-second interval. |
| Memory | Physical memory in use as a percentage and as used / total GiB. |
| Temperatures | CPU and GPU readings in °C where the hardware and drivers expose them. A dash indicates a missing reading. |
| Display | Configured refresh rate in whole Hz for the monitor containing this widget. Move it between monitors to inspect each display. |

![Examples of the six HaloDesk widgets using sample readings](docs/widgets.png)

GPU temperature comes from the Windows graphics driver on supported hardware. For CPU temperatures, HaloDesk can read the WMI sensors of a running Libre Hardware Monitor or Open Hardware Monitor instance. These providers can also supply a GPU reading. HaloDesk installs no driver. The display widget shows the configured mode rate. Game FPS and instantaneous variable refresh rate are different measurements.

HaloDesk uses topmost layered desktop windows. Borderless fullscreen keeps games and video on a presentation path that supports desktop overlays. For a game that takes exclusive ownership of the display, select **Borderless Fullscreen** to use the widgets. Windows secure desktops and protected presentation surfaces can also exclude desktop overlays. [Microsoft’s overview of fullscreen presentation](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/for-best-performance--use-dxgi-flip-model)

## Local settings and weather

Settings are saved in `%LOCALAPPDATA%\HaloDesk\settings.json`. Weather is optional and starts with an empty location. Once enabled and visible, it sends the location you enter to Open-Meteo and refreshes current conditions roughly every 15 minutes. Hiding the overlay stops periodic polling. Local PC readings stay on the machine.

Weather data is provided by Open-Meteo under CC BY 4.0. Location search uses GeoNames via Open-Meteo. The bundled free API endpoint is for non-commercial use. [Open-Meteo](https://open-meteo.com/) · [Weather service terms](https://open-meteo.com/en/terms) · [GeoNames](https://www.geonames.org/) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)

## Build and test

Run these commands from the repository root in Windows PowerShell. The build uses the Windows .NET Framework C# compiler and WPF assemblies. It outputs `dist\HaloDesk.exe` without a package restore.

```powershell
.\build.ps1
.\tests\run.ps1
```

The smoke tests create a private Windows desktop and temporary settings. They check input pass-through, native stacking above a borderless-fullscreen window, editing, keyboard shortcut dispatch, and layout persistence.
