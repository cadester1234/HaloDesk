using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HaloDesk
{
    public sealed class WidgetPreset
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string StyleId { get; set; }
        public string FontName { get; set; }
        public string Background { get; set; }
        public string Foreground { get; set; }
        public bool TransparentBackground { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore]
        public string DisplayName { get; private set; }
        internal WidgetPreset ForPicker(bool favorite)
        {
            var item = (WidgetPreset)MemberwiseClone();
            item.DisplayName = favorite ? "★ " + Name : Name;
            return item;
        }
        public override string ToString() { return Name; }
    }

    public static class WidgetStyles
    {
        public const int MaxNameLength = 48;
        public static readonly string[] Fonts = { "Segoe UI", "Consolas", "Georgia", "Bahnschrift", "Calibri", "Cambria", "Arial", "Verdana", "Trebuchet MS", "Courier New" };
        static readonly WidgetPreset[] BuiltIns = {
            Theme("classic", "Classic", "#172021", "#B3EBD0", "Segoe UI"),
            Theme("cyberpunk", "Cyberpunk", "#151026", "#67F7EB", "Consolas"),
            Theme("cozy", "Cozy", "#352823", "#F8D9B5", "Georgia"),
            Theme("gamer", "Gamer", "#171D19", "#C1F775", "Bahnschrift"),
            Theme("office", "Office", "#F3F5F8", "#23364B", "Calibri")
        };

        static WidgetPreset Theme(string id, string name, string background, string foreground, string font)
        {
            return new WidgetPreset { Id = id, StyleId = id, Name = name, Background = background, Foreground = foreground, FontName = font };
        }

        internal static string ValidFont(string name)
        {
            if (FontLibrary.IsImportedKey(name)) return name;
            return Fonts.FirstOrDefault(f => String.Equals(f, name, StringComparison.OrdinalIgnoreCase)) ?? Fonts[0];
        }

        internal static string ValidStyle(string id) { return BuiltIns.Any(s => s.Id == id) ? id : "classic"; }
        internal static bool ValidColor(string hex) { return hex != null && Regex.IsMatch(hex, @"\A#[a-fA-F0-9]{6}\z"); }

        public static List<WidgetPreset> All(OverlaySettings settings)
        {
            var list = new List<WidgetPreset>(BuiltIns);
            list.AddRange(settings.SavedStyles);
            return list;
        }

        internal static List<WidgetPreset> Picker(OverlaySettings settings)
        {
            var favorites = new HashSet<string>(settings.FavoriteStyleIds, StringComparer.Ordinal);
            return All(settings).OrderByDescending(p => favorites.Contains(p.Id)).Select(p => p.ForPicker(favorites.Contains(p.Id))).ToList();
        }

        internal static void RestoreFavorites(OverlaySettings settings, List<string> ids)
        {
            if (ids == null) return;
            var valid = new HashSet<string>(All(settings).Select(p => p.Id), StringComparer.Ordinal);
            foreach (string id in ids)
                if (valid.Remove(id)) settings.FavoriteStyleIds.Add(id);
        }

        public static void Apply(WidgetSettings widget, WidgetPreset preset)
        {
            widget.StyleId = preset.StyleId;
            widget.FontName = preset.FontName;
            widget.Background = preset.Background;
            widget.Foreground = preset.Foreground;
            widget.TransparentBackground = preset.TransparentBackground;
        }

        public static WidgetPreset Save(OverlaySettings settings, string name, WidgetSettings widget)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > MaxNameLength) throw new ArgumentException("Enter a style name of 1 to 48 characters.");
            if (BuiltIns.Any(s => String.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Choose a different name for your saved style.");
            var preset = settings.SavedStyles.FirstOrDefault(s => String.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (preset == null)
            {
                preset = new WidgetPreset { Id = "user-" + Guid.NewGuid().ToString("N") };
                settings.SavedStyles.Add(preset);
            }
            preset.Name = name;
            Copy(widget, preset);
            if (!settings.FavoriteStyleIds.Contains(preset.Id)) settings.FavoriteStyleIds.Add(preset.Id);
            return preset;
        }

        public static void ApplyToAll(OverlaySettings settings, WidgetSettings source)
        {
            var appearance = new WidgetPreset();
            Copy(source, appearance);
            foreach (var widget in settings.Widgets) Apply(widget, appearance);
        }

        static void Copy(WidgetSettings widget, WidgetPreset preset)
        {
            preset.StyleId = widget.StyleId;
            preset.FontName = widget.FontName;
            preset.Background = widget.Background;
            preset.Foreground = widget.Foreground;
            preset.TransparentBackground = widget.TransparentBackground;
        }

        internal static void Restore(OverlaySettings settings, List<WidgetPreset> saved)
        {
            if (saved == null) return;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(BuiltIns.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var s in saved)
            {
                if (s == null || !ValidColor(s.Background) || !ValidColor(s.Foreground)) continue;
                s.Name = (s.Name ?? "").Trim();
                if (s.Name.Length == 0 || s.Name.Length > MaxNameLength || !names.Add(s.Name)) continue;
                if (s.Id == null || !s.Id.StartsWith("user-", StringComparison.Ordinal) || !ids.Add(s.Id))
                {
                    s.Id = "user-" + Guid.NewGuid().ToString("N");
                    ids.Add(s.Id);
                }
                s.StyleId = ValidStyle(s.StyleId);
                s.FontName = ValidFont(s.FontName);
                settings.SavedStyles.Add(s);
            }
        }
    }
}
