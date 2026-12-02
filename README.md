# HaloDesk

A Windows tray app that puts a clock, weather and live PC readings over your desktop, videos and borderless-fullscreen games. Open the studio to arrange and style the widgets. Choose **Done** to send mouse input through them again.

**[Download HaloDesk.exe](https://github.com/cadester1234/HaloDesk/releases/latest/download/HaloDesk.exe)** · [Releases and checksums](https://github.com/cadester1234/HaloDesk/releases)

![HaloDesk Studio with the Network widget selected and its speed unit control visible](docs/studio.png)

## Getting started

1. Save the executable in a folder where you want to keep it and double-click it. HaloDesk runs as a regular user on Windows 10 or 11 with .NET Framework 4.7.2 or later. The executable is portable and unsigned.
2. The studio opens on first launch. Use the switches to choose your widgets. Drag a widget to move it, drag its lower-right corner to resize it, or enter exact dimensions. For a transparent panel, drag visible text or an icon to move it, or hold **Shift** while dragging to resize.
3. Press **Done** or **Esc** to return to the application underneath. Click the HaloDesk icon in the notification area to reopen the studio. The icon may be under the taskbar’s hidden-icons arrow.

| Action | Shortcut |
| --- | --- |
| Open or close the studio | **Ctrl + Alt + Space** |
| Show or hide all enabled widgets | **Ctrl + Alt + O** |

The studio and tray menu also have a **Hide overlay / Show overlay** button. Global visibility, individual widget switches and saved positions are independent. Right-click the tray icon for **Start with Windows** or **Exit HaloDesk**. Automatic startup is off by default. A second launch opens the existing instance.

To upgrade, choose **Exit HaloDesk** in the old tray menu, replace the executable, and start the new version. Your widget layouts, favorites and linked apps carry over.

## Appearance

Select **Classic**, **Cyberpunk**, **Cozy**, **Gamer**, or **Office** to change a widget’s frame, typography and palette. Pick a different font, choose panel and text colors with the color pickers, use a swatch, or enter a hex value. **Transparent background** removes the panel while keeping the text and icons.

The opacity slider previews the same appearance you’ll see after closing Studio, including complete invisibility at 0%. Select the widget in the sidebar to make it visible again.

Choose **Import** beside Font to select a TrueType (`.ttf`) or OpenType (`.otf`) file. HaloDesk copies it to `%LOCALAPPDATA%\HaloDesk\Fonts`, applies it to the selected widget and makes it available throughout Studio. Enter a **Style name** and choose **Save favorite** to keep the current font, frame, colors and background choice together. The star beside Style adds or removes a preset from favorites. Favorites appear first in the Style menu. **Apply style to all** copies that appearance to every widget in the current layout. Each widget keeps its own opacity, position, size and content.

## Per-app layouts

Open **Profiles**, enter a name, and choose **Save as new** to copy the current layout. Choose **Link app…** and select the executable that owns the app or game window. A profile can have several linked applications. Select **Widgets** to edit its arrangement. Edits are saved as you work.

With **Switch with active app** enabled, focusing a linked executable activates its profile. Focusing an unlinked app restores **Desktop**. Matching uses the full executable path, so two programs with the same filename can have different layouts. Studio holds the selected layout while you edit. Turn automatic switching off to keep one profile active across applications.

A layout stores widget switches, positions, sizes, appearance, weather settings and notepad text. The quick show/hide shortcut, font library and favorite styles are shared across profiles.

## Widgets

| Widget | Reading |
| --- | --- |
| Clock | Local time in your Windows 12- or 24-hour format. Toggle **Show date on clock** to include the date. |
| Date | A separate calendar widget with the weekday, day, month and year. It can be enabled and positioned independently of the clock. |
| Weather | Current conditions in Fahrenheit or Celsius. Select Weather in the studio, enter a city or latitude and longitude, press **Apply**, then choose a unit and enable the widget. Unit changes apply to the current reading immediately. |
| CPU usage | Processor busy time sampled over a two-second interval. |
| GPU | The busiest hardware engine on the most active graphics adapter. The card shows its utilization, adapter name and temperature when the driver provides it. Enable this widget in Studio. |
| Memory | Physical memory in use as a percentage and as used / total GiB. |
| Temperatures | CPU and GPU readings in °C where the hardware and drivers expose them. A dash indicates a missing reading. |
| Display | Configured refresh rate in whole Hz for the monitor containing this widget. Move it between monitors to inspect each display. |
| Notepad | Type or paste multiline text into the Notepad editor in Studio. The desktop widget updates as you type. Resize it to show more lines. Notes are saved locally with your layout. |
| Network | Live download and upload speeds for the busiest active adapter, named on the card. Select **Network** in Studio to choose the speed units for both readings. Each layout remembers its choice. |

![HaloDesk’s ten widgets with sample readings, including GPU utilization, CPU and GPU temperatures, monitor refresh rate and network throughput](docs/widgets.png)

### How network speeds work

While the Network widget is visible, HaloDesk reads the byte counters Windows keeps for each active adapter about once a second. It divides the change in bytes received and sent by the elapsed time, then displays the adapter with the highest combined traffic. The reading includes all apps and local network transfers on that adapter. HaloDesk skips loopback and tunnel interfaces. It reads counters locally without sending test traffic or inspecting packets.

In **Studio → Network → Speed unit**, choose **Auto (bytes/s)** or **Auto (bits/s)** to scale each reading with traffic. The fixed choices are **Kbps**, **Mbps**, **KB/s**, **MB/s**, **KiB/s** and **MiB/s**. A transfer of 1,000,000 bytes per second displays as **8 Mbps**, **1 MB/s** or **0.95 MiB/s**.

### CPU temperature

On x64 Windows, open **Studio → Temperatures**, turn the widget on and choose **Set up CPU sensor…**. Approve the Windows prompts to install the signed PawnIO driver and the HaloDesk CPU Sensor service. Both installers are included in HaloDesk.exe. The tray app continues to run as a regular user. Direct monitoring works independently of other monitoring apps and CSV logging. [Libre Hardware Monitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/tag/v0.9.6) · [PawnIO](https://pawnio.eu/)

The service reads supported Intel or AMD temperature sensors when HaloDesk requests a sample. A dash means the app has no current reading. You can remove **HaloDesk CPU Sensor** in Windows Settings under **Apps**. PawnIO is a separate entry and might also be used by other software.

HaloDesk can also use CPU-labeled thermal zones or IPMI sensors provided by the PC firmware. If you already use monitoring software, these sources are supported.

- **Core Temp** supplies the hottest available core through its current or legacy shared-memory interface. When Core Temp reports distance to TjMax, HaloDesk uses the socket’s reported junction limit to calculate the temperature in °C. [Core Temp shared-memory documentation](https://www.alcpu.com/CoreTemp/developers.html)
- **HWiNFO** supplies package, die or core temperatures when **Shared Memory Support** is enabled. HaloDesk also recognizes older AMD package sensors labeled **CPU Package (TSI)** or **CPU 0**. [HWiNFO sensor guidance](https://www.hwinfo.com/forum/threads/cpu-temp-monitoring.827/)
- **Libre Hardware Monitor** and **Open Hardware Monitor** can supply CPU readings through their Windows Management Instrumentation (WMI) sensors. [Libre Hardware Monitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) · [Open Hardware Monitor](https://openhardwaremonitor.org/)
- **CORSAIR iCUE** can supply a CPU Package reading through **Settings → Sensor Logging**. Select **CPU Package**, choose a short interval such as five seconds and start logging. HaloDesk looks for recent `corsair_cue_*.csv` recordings in Documents. For another folder, select a recording using **Choose log…** in Studio. HaloDesk follows new timestamped recordings in that folder and accepts samples up to two minutes old. [CORSAIR’s sensor logging guide](https://www.corsair.com/us/en/explorer/diy-builder/how-tos/the-complete-guide-to-monitor-cpu-and-system-temperatures-in-icue/)

The GPU widget and the GPU field in Temperatures can use readings from the Windows graphics driver. GPU utilization is the percentage of time the busiest engine is working, whether a game is rendering or an application is decoding video. [Microsoft’s guide to GPU engines](https://devblogs.microsoft.com/directx/gpus-in-the-task-manager/)

### Fullscreen compatibility

HaloDesk uses topmost layered desktop windows. Borderless fullscreen keeps games and video on a presentation path that supports desktop overlays. For a game that takes exclusive ownership of the display, select **Borderless Fullscreen** to use the widgets. Windows secure desktops and protected presentation surfaces can also exclude desktop overlays. [Microsoft’s overview of fullscreen presentation](https://learn.microsoft.com/en-us/windows/win32/direct3ddxgi/for-best-performance--use-dxgi-flip-model)

## Local settings and weather

Settings are saved in `%LOCALAPPDATA%\HaloDesk\settings.json`. Weather is optional and starts with an empty location. Once enabled and visible, it sends the location you enter to Open-Meteo and refreshes current conditions roughly every 15 minutes. Hiding the overlay stops periodic polling. Local PC readings stay on the machine.

Weather data is provided by Open-Meteo under CC BY 4.0. Location search uses GeoNames via Open-Meteo. The bundled free API endpoint is for non-commercial use. [Open-Meteo](https://open-meteo.com/) · [Weather service terms](https://open-meteo.com/en/terms) · [GeoNames](https://www.geonames.org/) · [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)

## Build and test

Run these commands from the repository root on x64 Windows with Windows PowerShell. The build uses the Windows .NET Framework C# compiler and WPF assemblies. On the first build it downloads the pinned WiX 3.14.1 tools to `obj\wix-3.14.1` to package the optional sensor service. Subsequent builds reuse the verified archive. The output is `dist\HaloDesk.exe`.

```powershell
.\build.ps1
.\tests\run.ps1
```

The smoke tests create a private Windows desktop and temporary settings. They cover input pass-through, native stacking, shortcuts, layout switching and persistence, local font rendering, favorites, CPU sensor readings, GPU engine usage and network speed units.

The build verifies the pinned PawnIO and sensor-library binaries. The CPU service package includes the original library sources, module sources and licenses. To refresh the checked-in sensor dependencies from their original releases, run `python third_party/CpuSensor/restore.py`. [CPU service notices](third_party/CpuSensor/NOTICE.txt)
