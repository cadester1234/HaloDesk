using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace HaloDesk
{
    internal sealed class AppHost : IDisposable
    {
        private readonly Application app;
        private readonly SettingsStore store;
        private readonly Dictionary<string, WidgetWindow> windows = new Dictionary<string, WidgetWindow>();
        private readonly WidgetData data = new WidgetData();
        private readonly DispatcherTimer tick, saveTimer, raiseTimer;
        private PcMetrics metrics = new PcMetrics();
        private readonly FpsMonitor fps = new FpsMonitor();
        private NetworkMonitor network;
        private GpuMonitor gpu;
        private bool gpuBusy;
        private DateTime nextGpu;
        private AppProfileManager profiles;
        private bool networkBusy;
        private DateTime nextNetwork;
        private int targetPid;
        private string targetPath, targetName, weatherLocation;
        private OverlaySettings settings;
        private Studio studio;
        private Desktop desktop;
        private Forms.NotifyIcon tray;
        private Forms.ContextMenuStrip trayMenu;
        private System.Drawing.Icon icon;
        private Forms.ToolStripMenuItem visibilityAction;
        private bool editing, dirty, disposed, temperatureBusy, weatherBusy, saveErrorReported;
        private DateTime nextTemp, nextWeather, nextDisplay, nextSystem;
        private IntPtr previousWindow;

        public AppHost(Application app, string settingsPath)
        {
            this.app = app;
            store = new SettingsStore(settingsPath);
            tick = Timer(1000, Sample);
            saveTimer = Timer(450, Save);
            raiseTimer = Timer(250, delegate { raiseTimer.Stop(); RaiseWindows(); });
        }

        private static DispatcherTimer Timer(double milliseconds, Action action)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background);
            timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
            timer.Tick += delegate { action(); };
            return timer;
        }

        public void Start()
        {
            desktop = new Desktop(delegate { if (editing) CloseEditor(); else OpenEditor(); },
                ToggleVisibility, ForegroundChanged);
            settings = store.Load(desktop.PrimaryArea);
            profiles = new AppProfileManager(settings);
            weatherLocation = settings.WeatherLocation;
            data.WeatherUnit = settings.WeatherUnit;
            data.NoteText = settings.NoteText;
            foreach (var item in settings.Widgets)
            {
                desktop.FitToScreens(item);
                windows.Add(item.Id, new WidgetWindow(item, SelectWidget, LayoutChanged));
            }
            MakeTray();
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            TrackForeground();
            SyncWindows();
            if (store.FirstRun) { OpenEditor(); QueueSave(); }
            if (!desktop.EditRegistered || !desktop.ToggleRegistered)
            {
                var busy = new List<string>();
                if (!desktop.EditRegistered) busy.Add("Ctrl+Alt+Space");
                if (!desktop.ToggleRegistered) busy.Add("Ctrl+Alt+O");
                tray.ShowBalloonTip(5000, "Shortcut already in use", String.Join(" and ", busy)
                    + " could not be registered. Both controls are available in the tray menu.", Forms.ToolTipIcon.Info);
            }
        }

        private void MakeTray()
        {
            trayMenu = new Forms.ContextMenuStrip();
            var edit = trayMenu.Items.Add("Open overlay studio", null, delegate { OpenEditor(); }) as Forms.ToolStripMenuItem;
            edit.ShortcutKeyDisplayString = desktop.EditRegistered ? "Ctrl+Alt+Space" : "Shortcut unavailable";
            visibilityAction = trayMenu.Items.Add("", null, delegate { ToggleVisibility(); }) as Forms.ToolStripMenuItem;
            visibilityAction.ShortcutKeyDisplayString = desktop.ToggleRegistered ? "Ctrl+Alt+O" : "Shortcut unavailable";
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            var startup = new Forms.ToolStripMenuItem("Start with Windows");
            const string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
            string command = "\"" + typeof(AppHost).Assembly.Location + "\"";
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(runKey))
                    startup.Checked = key != null && String.Equals(key.GetValue("HaloDesk") as string, command, StringComparison.OrdinalIgnoreCase);
            }
            catch (System.Security.SecurityException) { startup.Enabled = false; }
            catch (UnauthorizedAccessException) { startup.Enabled = false; }
            startup.Click += delegate
            {
                try
                {
                    using (var key = Registry.CurrentUser.CreateSubKey(runKey))
                    {
                        if (startup.Checked) key.DeleteValue("HaloDesk", false);
                        else key.SetValue("HaloDesk", command, RegistryValueKind.String);
                    }
                    startup.Checked = !startup.Checked;
                }
                catch (Exception error)
                {
                    tray.ShowBalloonTip(4000, "Startup setting could not be changed", error.Message, Forms.ToolTipIcon.Warning);
                }
            };
            trayMenu.Items.Add(startup);
            trayMenu.Items.Add("Exit HaloDesk", null, delegate { app.Shutdown(); });
            using (var stream = typeof(AppHost).Assembly.GetManifestResourceStream("HaloDesk.ico"))
            {
                if (stream != null) icon = new System.Drawing.Icon(stream, 32, 32);
                else icon = System.Drawing.Icon.ExtractAssociatedIcon(typeof(AppHost).Assembly.Location);
            }
            tray = new Forms.NotifyIcon { Icon = icon, Text = "HaloDesk", ContextMenuStrip = trayMenu, Visible = true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) OpenEditor(); };
        }

        public void OpenEditor()
        {
            if (disposed) return;
            if (!editing)
            {
                TrackForeground();
                if (previousWindow == IntPtr.Zero) previousWindow = desktop.CurrentForeground();
                editing = true;
                if (studio == null)
                {
                    studio = new Studio(settings, SettingsChanged, ToggleVisibility, CloseEditor);
                    studio.AttachProfiles(profiles);
                }
                foreach (var w in windows.Values) w.SetEditing(true);
                var area = desktop.WorkArea(Forms.Screen.FromPoint(Forms.Cursor.Position));
                studio.WindowStartupLocation = WindowStartupLocation.Manual;
                studio.Width = Math.Min(studio.Width, area.Width);
                studio.Height = Math.Min(studio.Height, area.Height);
                studio.Left = area.Left + (area.Width - studio.Width) / 2;
                studio.Top = area.Top + (area.Height - studio.Height) / 2;
                studio.RefreshState();
                studio.Show();
            }
            Desktop.Raise(studio);
            studio.Activate();
            Desktop.Focus(new WindowInteropHelper(studio).Handle);
        }

        public void CloseEditor()
        {
            if (!editing) return;
            bool returnFocus = studio.IsActive;
            editing = false;
            foreach (var w in windows.Values) w.SetEditing(false);
            studio.Hide();
            Save();
            if (returnFocus) Desktop.Focus(previousWindow);
            app.Dispatcher.BeginInvoke(new Action(ForegroundChanged), DispatcherPriority.Background);
        }

        public void ToggleVisibility()
        {
            settings.Visible = !settings.Visible;
            SyncWindows();
            if (editing) { studio.RefreshState(); Desktop.Raise(studio); }
            QueueSave();
        }

        private void SelectWidget(string id)
        {
            if (editing) studio.SelectWidget(id);
        }

        private void LayoutChanged(string id)
        {
            var item = settings.Widgets.First(w => w.Id == id);
            desktop.FitToScreens(item);
            windows[id].ApplySettings();
            if (id == "display") { nextDisplay = DateTime.MinValue; Sample(); }
            if (editing) studio.RefreshState();
            QueueSave();
        }

        private void SettingsChanged(string id)
        {
            switch (id)
            {
            case "profile-layout":
                ApplyProfile();
                break;
            case "profiles":
                break;
            case "cpu-sensor-log":
                data.CpuC = null;
                nextTemp = DateTime.MinValue;
                UpdateCard("temps");
                Sample();
                break;
            case "weather-location":
                weatherLocation = settings.WeatherLocation;
                nextWeather = DateTime.MinValue;
                data.TemperatureC = null;
                data.Place = data.Condition = data.WeatherError = "";
                UpdateCard("weather");
                Sample();
                break;
            case "weather-unit":
                data.WeatherUnit = settings.WeatherUnit;
                UpdateCard("weather");
                break;
            case "note-text":
                data.NoteText = settings.NoteText;
                UpdateCard("note");
                break;
            case "styles":
                break;
            case "all-appearance":
                foreach (var window in windows.Values) window.ApplySettings();
                break;
            default:
                var item = settings.Widgets.First(w => w.Id == id);
                desktop.FitToScreens(item);
                windows[id].ApplySettings();
                SyncWindows();
                if (editing) Desktop.Raise(studio);
                break;
            }
            QueueSave();
        }

        private void SyncWindows()
        {
            foreach (var item in settings.Widgets)
            {
                var window = windows[item.Id];
                bool show = settings.Visible && item.Enabled;
                if (show && !window.IsVisible) { window.UpdateData(data); window.Show(); }
                if (!show && window.IsVisible) window.Hide();
            }
            visibilityAction.Text = settings.Visible ? "Hide overlay" : "Show overlay";
            if (!windows["gpu"].IsVisible) StopGpu();
            if (!windows["network"].IsVisible)
            {
                network = null;
                data.Network = new NetworkReading();
                nextNetwork = DateTime.MinValue;
            }
            if (!windows["fps"].IsVisible)
            {
                fps.Stop();
                data.Fps = null;
                data.FpsCaption = "";
            }
            bool active = windows.Values.Any(w => w.IsVisible);
            if (active)
            {
                if (!tick.IsEnabled)
                {
                    metrics = new PcMetrics();
                    data.CpuPercent = null;
                    nextSystem = nextDisplay = DateTime.MinValue;
                    tick.Start();
                }
                Sample();
            }
            else { tick.Stop(); raiseTimer.Stop(); }
        }

        private void Sample()
        {
            if (disposed || !settings.Visible) return;
            if (!editing && Desktop.ForegroundCoversWidget(windows.Values)) RaiseWindows();
            DateTime local = DateTime.Now;
            if (data.Now.Ticks / TimeSpan.TicksPerMinute != local.Ticks / TimeSpan.TicksPerMinute)
            {
                bool dayChanged = local.Date != data.Now.Date;
                data.Now = local;
                UpdateCard("clock");
                if (dayChanged) UpdateCard("date");
            }
            DateTime now = DateTime.UtcNow;
            if (windows["gpu"].IsVisible && !gpuBusy && now >= nextGpu) ReadGpu();
            if (windows["network"].IsVisible && !networkBusy && now >= nextNetwork) ReadNetwork();
            if (windows["fps"].IsVisible) ReadFps();
            if ((windows["cpu"].IsVisible || windows["memory"].IsVisible) && now >= nextSystem)
            {
                var pc = metrics.Sample();
                data.CpuPercent = pc.CpuPercent;
                data.MemoryPercent = pc.MemoryPercent;
                data.MemoryUsedGiB = pc.MemoryUsedGiB;
                data.MemoryTotalGiB = pc.MemoryTotalGiB;
                nextSystem = now.AddSeconds(2);
                UpdateCard("cpu");
                UpdateCard("memory");
            }
            if (windows["display"].IsVisible && now >= nextDisplay)
            {
                var screen = Forms.Screen.FromHandle(new WindowInteropHelper(windows["display"]).Handle);
                string device = screen.DeviceName.TrimEnd('\0');
                data.RefreshHz = PcMetrics.RefreshHz(device);
                data.DisplayName = "Monitor " + new String(device.Where(Char.IsDigit).ToArray())
                    + (screen.Primary ? "  ·  Primary" : "");
                nextDisplay = now.AddSeconds(10);
                UpdateCard("display");
            }
            if (windows["temps"].IsVisible && !temperatureBusy && now >= nextTemp) ReadTemperatures();
            if (windows["weather"].IsVisible && !weatherBusy && now >= nextWeather) ReadWeather();
        }

        private async void ReadNetwork()
        {
            if (network == null) network = new NetworkMonitor();
            var sampler = network;
            networkBusy = true;
            nextNetwork = DateTime.UtcNow.AddMilliseconds(750);
            try
            {
                var reading = await Task.Run((Func<NetworkReading>)sampler.Sample);
                if (disposed || network != sampler) return;
                data.Network = reading;
                UpdateCard("network");
            }
            finally { networkBusy = false; }
        }

        private void ReadFps()
        {
            data.Fps = fps.Sample(targetPid);
            data.FpsCaption = data.Fps.HasValue ? targetName : fps.Status;
            UpdateCard("fps");
        }

        private void StopGpu()
        {
            if (gpu == null) return;
            if (!gpuBusy) gpu.Dispose();
            gpu = null;
            data.Gpu = new GpuReading();
            nextGpu = DateTime.MinValue;
        }

        private async void ReadGpu()
        {
            if (gpu == null) gpu = new GpuMonitor();
            var sampler = gpu;
            gpuBusy = true;
            nextGpu = DateTime.UtcNow.AddMilliseconds(1500);
            try
            {
                var reading = await Task.Run((Func<GpuReading>)sampler.Sample);
                if (disposed || sampler != gpu) return;
                data.Gpu = reading;
                UpdateCard("gpu");
            }
            finally
            {
                gpuBusy = false;
                if (sampler != gpu) sampler.Dispose();
            }
        }

        private async void ReadTemperatures()
        {
            temperatureBusy = true;
            string log = settings.IcueSensorLog;
            nextTemp = DateTime.UtcNow.AddSeconds(5);
            try
            {
                var readings = await Task.Run(delegate { return PcMetrics.ReadTemperatures(log); });
                if (disposed || log != settings.IcueSensorLog) return;
                data.CpuC = readings.CpuC; data.GpuC = readings.GpuC;
            }
            catch (Exception) { data.CpuC = data.GpuC = null; }
            finally { temperatureBusy = false; }
            if (!disposed && windows["temps"].IsVisible) windows["temps"].UpdateData(data);
        }

        private async void ReadWeather()
        {
            string location = settings.WeatherLocation;
            if (String.IsNullOrWhiteSpace(location))
            {
                data.TemperatureC = null;
                data.WeatherError = "Set a location in Studio";
                nextWeather = DateTime.MaxValue;
                UpdateCard("weather");
                return;
            }
            weatherBusy = true;
            try
            {
                var result = await Task.Run(delegate { return WeatherMetrics.Fetch(location); });
                if (disposed || location != settings.WeatherLocation) return;
                data.TemperatureC = result.Available ? (double?)result.TemperatureC : null;
                data.Place = result.Place; data.Condition = result.Condition;
                data.WeatherCode = result.WeatherCode; data.WeatherError = result.Error;
                nextWeather = DateTime.UtcNow.AddMinutes(result.Available ? 15 : 2);
            }
            catch (Exception)
            {
                if (location == settings.WeatherLocation)
                {
                    data.TemperatureC = null; data.WeatherError = "Weather unavailable";
                    nextWeather = DateTime.UtcNow.AddMinutes(2);
                }
            }
            finally { weatherBusy = false; }
            if (!disposed && windows["weather"].IsVisible) windows["weather"].UpdateData(data);
        }

        private void UpdateCard(string id)
        {
            if (windows[id].IsVisible) windows[id].UpdateData(data);
        }

        private void ForegroundChanged()
        {
            if (disposed || profiles == null || tray == null) return;
            if (!editing) TrackForeground();
            if (!settings.Visible || !tick.IsEnabled) return;
            RaiseWindows();
            // Some fullscreen players promote their own window shortly after gaining focus.
            raiseTimer.Stop();
            raiseTimer.Start();
        }

        private void TrackForeground()
        {
            var hwnd = desktop.CurrentForeground();
            int pid = Desktop.TargetProcess(hwnd);
            if (pid == 0) return;
            bool changed = targetPid != pid || previousWindow != hwnd;
            previousWindow = hwnd;
            if (changed)
            {
                targetPid = pid;
                targetPath = Desktop.ExecutablePath(pid);
                targetName = String.IsNullOrEmpty(targetPath) ? "Process " + pid : Path.GetFileNameWithoutExtension(targetPath);
            }
            if (profiles.MatchForeground(targetPath)) { ApplyProfile(); QueueSave(); }
            else if (changed && windows["fps"].IsVisible) ReadFps();
        }

        private void ApplyProfile()
        {
            foreach (var item in settings.Widgets)
            {
                desktop.FitToScreens(item);
                windows[item.Id].ApplySettings();
            }
            data.NoteText = settings.NoteText;
            data.WeatherUnit = settings.WeatherUnit;
            if (weatherLocation != settings.WeatherLocation)
            {
                weatherLocation = settings.WeatherLocation;
                data.TemperatureC = null;
                data.Place = data.Condition = data.WeatherError = "";
                nextWeather = DateTime.MinValue;
            }
            nextDisplay = DateTime.MinValue;
            SyncWindows();
            foreach (var item in settings.Widgets) UpdateCard(item.Id);
            if (editing) studio.RefreshState();
        }

        private void RaiseWindows()
        {
            if (disposed) return;
            foreach (var w in windows.Values) Desktop.Raise(w);
            if (editing) Desktop.Raise(studio);
        }

        private void DisplayChanged(object sender, EventArgs e)
        {
            app.Dispatcher.BeginInvoke(new Action(delegate {
                if (disposed) return;
                foreach (var item in settings.Widgets)
                {
                    desktop.FitToScreens(item);
                    windows[item.Id].ApplySettings();
                }
                nextDisplay = DateTime.MinValue;
                Sample();
                QueueSave();
            }));
        }

        private void QueueSave()
        {
            dirty = true;
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void Save()
        {
            saveTimer.Stop();
            if (!dirty) return;
            try { profiles.CaptureCurrent(); store.Save(settings); dirty = false; saveErrorReported = false; }
            catch (IOException) { SaveFailed(); }
            catch (UnauthorizedAccessException) { SaveFailed(); }
        }

        private void SaveFailed()
        {
            if (saveErrorReported || tray == null) return;
            saveErrorReported = true;
            tray.ShowBalloonTip(4500, "Layout could not be saved", "Changes apply for this session. Check write access to your local HaloDesk settings folder.", Forms.ToolTipIcon.Warning);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            tick.Stop(); raiseTimer.Stop();
            fps.Dispose();
            StopGpu();
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            if (desktop != null) desktop.Dispose();
            foreach (var w in windows.Values) w.Close();
            if (studio != null) studio.Close();
            Save();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (trayMenu != null) trayMenu.Dispose();
            if (icon != null) icon.Dispose();
        }
    }
}
