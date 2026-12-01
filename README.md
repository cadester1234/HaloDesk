# HaloDesk

A Windows tray app that puts a clock, weather and live PC readings over your desktop, videos and borderless-fullscreen games. Open the studio to arrange and style the widgets. Choose **Done** to send mouse input through them again.

**[Download HaloDesk.exe](https://github.com/cadester1234/HaloDesk/releases/latest/download/HaloDesk.exe)** · [Releases and checksums](https://github.com/cadester1234/HaloDesk/releases)

![HaloDesk Studio with the clock selected, widget switches, color swatches, opacity and dimensions](docs/studio.png)

## Getting started

1. Save the executable in a folder where you want to keep it and double-click it. HaloDesk runs as a regular user on Windows 10 or 11 with .NET Framework 4.7.2 or later. The executable is portable and unsigned.
2. The studio opens on first launch. Use the switches to choose your widgets. Drag a widget to move it, drag its lower-right corner to resize it, or enter exact dimensions. For a transparent panel, drag visible text or an icon to move it, or hold **Shift** while dragging to resize.
3. Press **Done** or **Esc** to return to the application underneath. Click the HaloDesk icon in the notification area to reopen the studio. The icon may be under the taskbar’s hidden-icons arrow.

| Action | Shortcut |
| --- | --- |
| Open or close the studio | **Ctrl + Alt + Space** |
| Show or hide all enabled widgets | **Ctrl + Alt + O** |

The studio and tray menu also have a **Hide overlay / Show overlay** button. Global visibility, individual widget switches and saved positions are independent. Right-click the tray icon for **Start with Windows** or **Exit HaloDesk**. Automatic startup is off by default. A second launch opens the existing instance.

Upgrading from 1.0? Choose **Exit HaloDesk** in the old tray menu, replace the executable, and start the new version. Your existing layout, colors, and weather location carry forward.

## Appearance

Select **Classic**, **Cyberpunk**, **Cozy**, **Gamer**, or **Office** to change a widget’s frame, typography and palette. Pick a different font, choose panel and text colors with the color pickers, use a swatch, or enter a hex value. **Transparent background** removes the panel while keeping the text and icons.

The opacity slider previews the same appearance you’ll see after closing Studio, including complete invisibility at 0%. Select the widget in the sidebar to make it visible again. Enter a **Style name** and choose **Save** to keep your combination in the Style list. **Apply style to all** copies the current appearance across the widgets, preserving each widget’s opacity, position, size, content and visibility.

## Widgets

| Widget | Reading |
| --- | --- |
| Clock | Local time in your Windows 12- or 24-hour format. Toggle **Show date on clock** to include the date. |
| Date | A separate calendar widget with the weekday, day, month and year. It can be enabled and positioned independently of the clock. |
| Weather | Current conditions in Fahrenheit or Celsius. Select Weather in the studio, enter a city or latitude and longitude, press **Apply**, then choose a unit and enable the widget. Unit changes apply to the current reading immediately. |
| CPU usage | Processor busy time sampled over a two-second interval. |
| Memory | Physical memory in use as a percentage and as used / total GiB. |
| Temperatures | CPU and GPU readings in °C where the hardware and drivers expose them. A dash indicates a missing reading. |
| Display | Configured refresh rate in whole Hz for the monitor containing this widget. Move it between monitors to inspect each display. |
| Notepad | Type or paste multiline text into the Notepad editor in Studio. The desktop widget updates as you type. Resize it to show more lines. Notes are saved locally with your layout. |

![Eight HaloDesk widgets with sample readings, showing several built-in styles](docs/widgets.png)

GPU temperature comes from the Windows graphics driver on supported hardware. CPU readings come from a running sensor provider. HaloDesk recognizes Libre Hardware Monitor and Open Hardware Monitor WMI sensors, Core Temp’s shared memory, and HWiNFO sensors with **Shared Memory Support** enabled. Core Temp supplies the hottest available core when it reports absolute temperatures. Other providers can supply a package or die reading, depending on the CPU. If there is no usable sensor, the widget displays a dash. [Core Temp](https://www.alcpu.com/CoreTemp/) · [HWiNFO](https://www.hwinfo.com/) · [Libre Hardware Monitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)

The display widget reports the configured monitor rate. Game FPS and instantaneous variable refresh rate are different measurements.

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
