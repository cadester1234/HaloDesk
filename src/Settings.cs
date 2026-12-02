using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

namespace HaloDesk
{
    public sealed class WidgetSettings
    {
        public WidgetSettings() { FontName = "Segoe UI"; StyleId = "classic"; ShowClockDate = true; NetworkUnit = NetworkUnits.Default; }
        public string FontName { get; set; }
        public string StyleId { get; set; }
        public bool ShowClockDate { get; set; }
        public string NetworkUnit { get; set; }
        public bool TransparentBackground { get; set; }
        public string Id { get; set; }
        public string Title { get; set; }
        public string Background { get; set; }
        public string Foreground { get; set; }
        public bool Enabled { get; set; }
        public double Opacity { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    public sealed class OverlaySettings
    {
        public const int MaxNoteLength = 16384;
        public OverlaySettings()
        {
            SavedStyles = new List<WidgetPreset>();
            FavoriteStyleIds = new List<string>();
            WeatherUnit = "C";
            NoteText = "";
        }
        public string WeatherUnit { get; set; }
        public string IcueSensorLog { get; set; }
        public string NoteText { get; set; }
        public List<WidgetPreset> SavedStyles { get; set; }
        public List<string> FavoriteStyleIds { get; set; }
        public ProfileSettings Profiles { get; set; }
        public int Version { get; set; }
        public bool Visible { get; set; }
        public string WeatherLocation { get; set; }
        public List<WidgetSettings> Widgets { get; set; }
    }

    public sealed class WidgetData
    {
        public DateTime Now = DateTime.Now;
        public double? CpuPercent, MemoryPercent, MemoryUsedGiB, MemoryTotalGiB, CpuC, GpuC, TemperatureC;
        public int? RefreshHz;
        internal NetworkReading Network = new NetworkReading();
        internal GpuReading Gpu = new GpuReading();
        public int WeatherCode = -1;
        public string Place = "", Condition = "", DisplayName = "", WeatherError = "";
        public string WeatherUnit = "C", NoteText = "";
    }

    internal sealed class SettingsStore
    {
        private readonly string path;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };
        public bool FirstRun { get; private set; }

        public SettingsStore(string path) { this.path = path; }

        internal static OverlaySettings Defaults(Rect workArea)
        {
            string[] ids = { "clock", "date", "weather", "cpu", "memory", "temps", "display", "note", "network", "gpu" };
            string[] titles = { "Clock", "Date", "Weather", "CPU usage", "Memory", "Temperatures", "Display", "Notepad", "Network", "GPU" };
            string[] colors = { "#B3EBD0", "#C5DCC8", "#B3D7F5", "#A9E0BE", "#C5BEF2", "#EFC4A4", "#AED3EA", "#F5DFAC", "#9CDAD4", "#9DD8C8" };
            var settings = new OverlaySettings { Version = 3, Visible = true, WeatherLocation = "", Widgets = new List<WidgetSettings>() };
            double gap = 10, width = 218, height = 100, top = workArea.Top + 20;
            int perColumn = Math.Max(1, (int)((workArea.Height - 30) / (height + gap)));
            // Enabled cards start together. Disabled cards get their own free slots.
            int[] slots = { 0, 6, 3, 1, 4, 5, 2, 7, 8, 9 };
            for (int i = 0; i < ids.Length; i++)
            {
                int slot = slots[i];
                settings.Widgets.Add(new WidgetSettings {
                    Id = ids[i], Title = titles[i], Background = "#172021", Foreground = colors[i],
                    Opacity = 0.90, Enabled = slot < 3, Width = width, Height = height,
                    X = workArea.Right - 20 - width - (slot / perColumn) * (width + gap),
                    Y = top + (slot % perColumn) * (height + gap)
                });
            }
            return settings;
        }

        public OverlaySettings Load(Rect workArea)
        {
            var defaults = Defaults(workArea);
            var previous = Read(path) ?? Read(path + ".bak");
            FirstRun = previous == null;
            if (previous == null) return defaults;
            defaults.Visible = previous.Visible;
            string log = previous.IcueSensorLog;
            if (!String.IsNullOrWhiteSpace(log) && log.Length < 32767 && log.IndexOfAny(Path.GetInvalidPathChars()) == -1 &&
                Path.IsPathRooted(log) && String.Equals(Path.GetExtension(log), ".csv", StringComparison.OrdinalIgnoreCase))
                defaults.IcueSensorLog = log;
            defaults.WeatherUnit = previous.WeatherUnit == "F" ? "F" : "C";
            defaults.NoteText = previous.NoteText ?? "";
            if (defaults.NoteText.Length > OverlaySettings.MaxNoteLength) defaults.NoteText = defaults.NoteText.Substring(0, OverlaySettings.MaxNoteLength);
            WidgetStyles.Restore(defaults, previous.SavedStyles);
            WidgetStyles.RestoreFavorites(defaults, previous.FavoriteStyleIds);
            defaults.Profiles = previous.Profiles;
            defaults.WeatherLocation = (previous.WeatherLocation ?? "").Trim();
            if (defaults.WeatherLocation.Length > 160) defaults.WeatherLocation = defaults.WeatherLocation.Substring(0, 160);
            foreach (var item in defaults.Widgets)
            {
                var saved = previous.Widgets.FirstOrDefault(w => w != null && w.Id == item.Id);
                if (saved != null) ApplyWidget(item, saved);
            }
            return defaults;
        }

        internal static void ApplyWidget(WidgetSettings item, WidgetSettings saved)
        {
            item.Enabled = saved.Enabled;
            item.Opacity = Bound(saved.Opacity, 0, 1, item.Opacity);
            item.Width = Bound(saved.Width, 160, 1600, item.Width);
            item.Height = Bound(saved.Height, 80, 1000, item.Height);
            item.X = Bound(saved.X, -100000, 100000, item.X);
            item.Y = Bound(saved.Y, -100000, 100000, item.Y);
            if (WidgetStyles.ValidColor(saved.Background)) item.Background = saved.Background;
            if (WidgetStyles.ValidColor(saved.Foreground)) item.Foreground = saved.Foreground;
            item.StyleId = WidgetStyles.ValidStyle(saved.StyleId);
            item.FontName = WidgetStyles.ValidFont(saved.FontName);
            item.TransparentBackground = saved.TransparentBackground;
            item.ShowClockDate = saved.ShowClockDate;
            item.NetworkUnit = NetworkUnits.Normalize(saved.NetworkUnit);
        }

        private static double Bound(double n, double min, double max, double fallback)
        {
            return double.IsNaN(n) || double.IsInfinity(n) ? fallback : Math.Max(min, Math.Min(max, n));
        }

        private OverlaySettings Read(string filename)
        {
            try
            {
                if (!File.Exists(filename)) return null;
                var result = json.Deserialize<OverlaySettings>(File.ReadAllText(filename));
                return result != null && result.Widgets != null ? result : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (FormatException) { return null; }
        }

        public void Save(OverlaySettings settings)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string pending = path + ".tmp";
            File.WriteAllText(pending, json.Serialize(settings), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(pending, path, path + ".bak", true);
            else File.Move(pending, path);
        }
    }
}
