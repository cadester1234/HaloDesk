using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;

namespace HaloDesk
{
    public sealed class ProfileLayout
    {
        public List<WidgetSettings> Widgets { get; set; }
        public string WeatherLocation { get; set; }
        public string WeatherUnit { get; set; }
        public string NoteText { get; set; }
    }

    public sealed class AppProfile
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public ProfileLayout Layout { get; set; }
        public List<string> Applications { get; set; }
        public override string ToString() { return Name; }
    }

    public sealed class ProfileSettings
    {
        public ProfileSettings() { Automatic = true; Saved = new List<AppProfile>(); }
        public bool Automatic { get; set; }
        public string ActiveId { get; set; }
        public ProfileLayout Desktop { get; set; }
        public List<AppProfile> Saved { get; set; }
    }

    internal sealed class AppProfileManager
    {
        readonly OverlaySettings settings;
        readonly ProfileSettings profiles;
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

        internal AppProfileManager(OverlaySettings settings)
        {
            this.settings = settings;
            ProfileSettings stored = settings.Profiles ?? new ProfileSettings();
            ProfileLayout baseline = Capture();
            profiles = new ProfileSettings { Automatic = stored.Automatic, Desktop = Restore(stored.Desktop, baseline) };
            var paths = new HashSet<string>(Names);
            foreach (AppProfile entry in stored.Saved ?? Enumerable.Empty<AppProfile>())
            {
                Guid id;
                if (entry == null || !Guid.TryParseExact(entry.Id, "N", out id) || Find(entry.Id) != null || entry.Layout == null) continue;
                string name = (entry.Name ?? "").Trim();
                if (name.Length == 0 || name.Length > 60 || NameUsed(name, null)) continue;
                var profile = new AppProfile { Id = entry.Id, Name = name, Layout = Restore(entry.Layout, profiles.Desktop), Applications = new List<string>() };
                foreach (string input in entry.Applications ?? Enumerable.Empty<string>())
                {
                    string path = ExecutablePath(input);
                    if (path != null && paths.Add(path)) profile.Applications.Add(path);
                }
                profiles.Saved.Add(profile);
            }
            settings.Profiles = profiles;
            AppProfile active = profiles.Automatic ? null : Find(stored.ActiveId);
            profiles.ActiveId = active == null ? null : active.Id;
            Apply(active == null ? profiles.Desktop : active.Layout);
        }

        internal bool Automatic { get { return profiles.Automatic; } set { profiles.Automatic = value; } }
        internal IEnumerable<AppProfile> Saved { get { return profiles.Saved; } }
        internal AppProfile Active { get { return Find(profiles.ActiveId); } }

        AppProfile Find(string id) { return profiles.Saved.FirstOrDefault(p => p.Id == id); }

        static ProfileLayout Restore(ProfileLayout input, ProfileLayout baseline)
        {
            var widgets = new List<WidgetSettings>();
            foreach (WidgetSettings fallback in baseline.Widgets)
            {
                var widget = Clone(fallback);
                var saved = input == null || input.Widgets == null ? null : input.Widgets.FirstOrDefault(w => w != null && w.Id == widget.Id);
                if (saved != null) SettingsStore.ApplyWidget(widget, saved);
                widgets.Add(widget);
            }
            string location = ((input == null ? null : input.WeatherLocation) ?? baseline.WeatherLocation ?? "").Trim();
            string note = (input == null ? null : input.NoteText) ?? baseline.NoteText ?? "";
            string unit = (input == null ? null : input.WeatherUnit) ?? baseline.WeatherUnit;
            return new ProfileLayout { Widgets = widgets, WeatherUnit = unit == "F" ? "F" : "C",
                WeatherLocation = location.Substring(0, Math.Min(160, location.Length)),
                NoteText = note.Substring(0, Math.Min(OverlaySettings.MaxNoteLength, note.Length)) };
        }

        static WidgetSettings Clone(WidgetSettings source)
        {
            var widget = new WidgetSettings { Id = source.Id, Title = source.Title };
            SettingsStore.ApplyWidget(widget, source);
            return widget;
        }

        ProfileLayout Capture()
        {
            return new ProfileLayout { Widgets = settings.Widgets.Select(Clone).ToList(),
                WeatherLocation = settings.WeatherLocation, WeatherUnit = settings.WeatherUnit, NoteText = settings.NoteText };
        }

        internal void CaptureCurrent()
        {
            AppProfile active = Active;
            if (active == null) profiles.Desktop = Capture();
            else active.Layout = Capture();
        }

        void Apply(ProfileLayout layout)
        {
            // WidgetWindow holds these same instances throughout the app's lifetime.
            foreach (WidgetSettings widget in settings.Widgets)
            {
                WidgetSettings saved = layout.Widgets.Find(w => w.Id == widget.Id);
                if (saved != null) SettingsStore.ApplyWidget(widget, saved);
            }
            settings.WeatherLocation = layout.WeatherLocation;
            settings.WeatherUnit = layout.WeatherUnit;
            settings.NoteText = layout.NoteText;
        }

        internal bool Activate(AppProfile target)
        {
            string id = target == null ? null : target.Id;
            if (profiles.ActiveId == id) return false;
            CaptureCurrent();
            Apply(target == null ? profiles.Desktop : target.Layout);
            profiles.ActiveId = id;
            return true;
        }

        internal bool MatchForeground(string executable)
        {
            if (!Automatic) return false;
            string path = ExecutablePath(executable);
            if (path == null) return false;
            return Activate(profiles.Saved.FirstOrDefault(p => p.Applications.Contains(path, Names)));
        }

        static string ExecutablePath(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) return null;
            try
            {
                string path = input.Replace('/', '\\');
                if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) path = @"\\" + path.Substring(8);
                else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path.Substring(4);
                bool unc = path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\", StringComparison.Ordinal);
                bool drive = path.Length >= 3 && Char.IsLetter(path[0]) && path[1] == ':' && path[2] == '\\';
                if ((!unc && !drive) || !Names.Equals(Path.GetExtension(path), ".exe")) return null;
                return Path.GetFullPath(path);
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
            catch (SecurityException) { return null; }
        }

        bool NameUsed(string name, AppProfile except)
        {
            return Names.Equals(name, "Desktop") || profiles.Saved.Any(p => p != except && Names.Equals(p.Name, name));
        }

        string ValidateName(string input, AppProfile except)
        {
            string name = (input ?? "").Trim();
            if (name.Length == 0 || name.Length > 60) throw new ArgumentException("Enter a profile name of 1–60 characters.");
            if (NameUsed(name, except)) throw new ArgumentException("That profile name is already in use.");
            return name;
        }

        internal AppProfile Create(string input)
        {
            string name = ValidateName(input, null);
            CaptureCurrent();
            var profile = new AppProfile { Id = Guid.NewGuid().ToString("N"), Name = name, Layout = Capture(), Applications = new List<string>() };
            profiles.Saved.Add(profile);
            profiles.ActiveId = profile.Id;
            return profile;
        }

        internal void Rename(AppProfile profile, string name) { profile.Name = ValidateName(name, profile); }

        internal bool Delete(AppProfile profile)
        {
            if (profile == null) return false;
            bool changed = Active == profile && Activate(null);
            profiles.Saved.Remove(profile);
            return changed;
        }

        internal void Bind(AppProfile profile, string executable)
        {
            string path = ExecutablePath(executable);
            if (path == null) throw new ArgumentException("Choose a Windows executable (.exe).");
            var existing = profiles.Saved.FirstOrDefault(p => p.Applications.Contains(path, Names));
            if (existing != null && existing != profile) throw new ArgumentException("Already linked to “" + existing.Name + "”.");
            if (existing == null) profile.Applications.Add(path);
        }
    }
}
