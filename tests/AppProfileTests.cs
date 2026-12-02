using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace HaloDesk
{
    internal static class AppProfileTests
    {
        static void Expect(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
            Console.WriteLine("PASS " + description);
        }

        static void Reject(Action action, string description)
        {
            try { action(); }
            catch (ArgumentException) { Expect(true, description); return; }
            throw new Exception(description);
        }

        internal static void Run()
        {
            Rect area = new Rect(0, 0, 1920, 1080);
            OverlaySettings settings = SettingsStore.Defaults(area);
            settings.Visible = false;
            settings.NoteText = "desktop notes";
            var manager = new AppProfileManager(settings);
            WidgetSettings clock = settings.Widgets.First(w => w.Id == "clock");
            WidgetSettings network = settings.Widgets.First(w => w.Id == "network");
            clock.X = 50;
            network.NetworkUnit = "mebibytes";
            var work = manager.Create("Work");
            manager.Bind(work, @"C:\Office\Editor.exe");
            manager.Bind(work, @"c:\OFFICE\editor.exe");
            Expect(work.Applications.Count == 1, "Executable bindings are case insensitive.");
            clock.X = 180;
            clock.Opacity = .12;
            clock.Enabled = false;
            clock.ShowClockDate = false;
            clock.TransparentBackground = true;
            settings.WeatherLocation = "Boston";
            settings.WeatherUnit = "F";
            settings.NoteText = "work notes";
            network.NetworkUnit = "megabits";
            var game = manager.Create("Game");
            Reject(delegate { manager.Bind(game, @"C:\Office\Editor.exe"); }, "Linking an already assigned app preserves its profile.");
            Reject(delegate { manager.Bind(game, "game.exe"); }, "Only a complete executable path can bind a profile.");
            Reject(delegate { manager.Rename(game, "DESKTOP"); }, "The desktop profile keeps a distinct name.");
            manager.Bind(game, @"D:\Games\Editor.exe");
            settings.NoteText = "game notes";
            clock.X = 600;
            network.NetworkUnit = "kilobytes";
            Expect(!manager.MatchForeground(null) && !manager.MatchForeground("Editor.exe") && manager.Active == game,
                "An inaccessible foreground executable leaves the current layout intact.");
            Expect(manager.MatchForeground(@"\\?\C:\OFFICE\editor.exe") && manager.Active == work && clock.X == 180 &&
                clock.Opacity == .12 && !clock.Enabled && !clock.ShowClockDate && clock.TransparentBackground && settings.WeatherUnit == "F" &&
                settings.WeatherLocation == "Boston" && settings.NoteText == "work notes", "An exact foreground path restores the entire linked layout.");
            Expect(!manager.MatchForeground(@"C:\Office\Editor.exe"), "Repeated foreground notifications leave the live layout alone.");
            Expect(manager.MatchForeground(@"C:\Other\Editor.exe") && manager.Active == null && clock.X == 50 && clock.Enabled &&
                settings.NoteText == "desktop notes" && !settings.Visible && ReferenceEquals(clock, settings.Widgets.First(w => w.Id == "clock")),
                "An unlinked app restores desktop settings and preserves global visibility and live widget instances.");
            Expect(manager.MatchForeground(@"D:\Games\Editor.exe") && clock.X == 600 && settings.NoteText == "game notes",
                "Identically named applications in different folders get distinct layouts.");
            Expect(network.NetworkUnit == "kilobytes" &&
                work.Layout.Widgets.Single(w => w.Id == "network").NetworkUnit == "megabits" &&
                settings.Profiles.Desktop.Widgets.Single(w => w.Id == "network").NetworkUnit == "mebibytes",
                "Desktop and linked applications keep independent Network unit choices.");
            manager.Automatic = false;
            Expect(!manager.MatchForeground(@"C:\Office\Editor.exe") && manager.Active == game, "Manual mode holds the selected layout.");
            manager.Rename(game, "Games");

            var file = Path.Combine(Path.GetTempPath(), "HaloDesk-profiles-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var store = new SettingsStore(file);
                manager.CaptureCurrent();
                store.Save(settings);
                OverlaySettings loaded = store.Load(area);
                var restored = new AppProfileManager(loaded);
                Expect(restored.Active.Name == "Games" && loaded.NoteText == "game notes" && !loaded.Visible,
                    "Manual selection, profile edits, and global visibility survive a disk round trip.");
                restored.Automatic = true;
                restored.CaptureCurrent();
                // Older installations could have the retired frame-rate card enabled in any layout.
                var retiredCard = new WidgetSettings { Id = "fps", Enabled = true };
                loaded.Widgets.Add(retiredCard);
                loaded.Profiles.Desktop.Widgets.Add(retiredCard);
                loaded.Profiles.Saved.First(p => p.Name == "Work").Layout.Widgets.Add(retiredCard);
                store.Save(loaded);
                loaded = store.Load(area);
                // A release adds a widget or the stored profile contains an invalid value.
                var storedWork = loaded.Profiles.Saved.First(p => p.Name == "Work");
                storedWork.Layout.Widgets.RemoveAll(w => w.Id == "memory");
                storedWork.Layout.Widgets.First(w => w.Id == "clock").Opacity = 55;
                restored = new AppProfileManager(loaded);
                Expect(loaded.Widgets.All(w => w.Id != "fps") &&
                    loaded.Profiles.Desktop.Widgets.All(w => w.Id != "fps") &&
                    loaded.Profiles.Saved.All(p => p.Layout.Widgets.All(w => w.Id != "fps")) &&
                    loaded.Widgets.Single(w => w.Id == "network").NetworkUnit == "mebibytes",
                    "Upgrading removes the retired card from the desktop and app layouts while preserving network preferences.");
                Expect(restored.Active == null && loaded.NoteText == "desktop notes", "Automatic startup recovers the desktop between applications.");
                restored.MatchForeground(@"C:\Office\Editor.exe");
                Expect(loaded.Widgets.Single(w => w.Id == "network").NetworkUnit == "megabits",
                    "An application restores its saved Network unit after a restart.");
                Expect(restored.Active.Name == "Work" && loaded.Widgets.First(w => w.Id == "clock").Opacity == 1 &&
                    restored.Active.Layout.Widgets.Any(w => w.Id == "memory"), "Saved profiles migrate missing widgets and validate stored values.");
                Expect(restored.Delete(restored.Active) && restored.Active == null && loaded.NoteText == "desktop notes" &&
                    !restored.MatchForeground(@"C:\Office\Editor.exe"), "Deleting the active profile returns to desktop and removes its bindings.");
            }
            finally
            {
                foreach (string suffix in new[] { "", ".tmp", ".bak" }) if (File.Exists(file + suffix)) File.Delete(file + suffix);
            }
        }
    }
}
