using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HaloDesk
{
    internal static class FontLibraryTests
    {
        internal static void Run(Action<bool, string> require)
        {
            string temporary = Path.Combine(Path.GetTempPath(), "HF-" + Guid.NewGuid().ToString("N").Substring(0, 16));
            Directory.CreateDirectory(temporary);
            string fonts = Path.Combine(temporary, "My fonts");
            try
            {
                var store = new FontLibrary(fonts);
                var systemFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                var regular = store.Import(Path.Combine(systemFonts, "consola.ttf"));
                var bold = store.Import(Path.Combine(systemFonts, "consolab.ttf"));
                require(regular.Key != bold.Key && regular.Name != bold.Name, "Same-family font faces have distinct names and selections");
                string alias = Path.Combine(temporary, "renamed.ttf");
                File.Copy(Path.Combine(systemFonts, "consola.ttf"), alias);
                require(store.Import(alias).Key == regular.Key && Directory.GetDirectories(fonts).Length == 2,
                    "Reimporting identical bytes under a different filename reuses the local font");
                var reopened = new FontLibrary(fonts);
                var entries = reopened.Choices().OfType<ImportedFont>().ToList();
                require(entries.Count == 2 && entries.Any(f => f.Key == regular.Key), "Imported fonts remain available when the library reopens");
                var typeface = new Typeface(reopened.Resolve(bold.Key), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                GlyphTypeface glyph;
                require(typeface.TryGetGlyphTypeface(out glyph) && String.Equals(Path.GetDirectoryName(glyph.FontUri.LocalPath), Path.Combine(fonts, bold.Key),
                    StringComparison.OrdinalIgnoreCase) && glyph.Weight == FontWeights.Bold, "WPF resolves the selected local face even with the system family installed");
                var image = new RenderTargetBitmap(200, 50, 96, 96, PixelFormats.Pbgra32);
                var drawing = new DrawingVisual();
                using (var painter = drawing.RenderOpen())
                    painter.DrawText(new FormattedText("HaloDesk", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        typeface, 24, Brushes.White, 1.0), new Point(2, 2));
                image.Render(drawing);
                var pixels = new byte[200 * 50 * 4];
                image.CopyPixels(pixels, 200 * 4, 0);
                require(pixels.Any(value => value != 0), "The imported typeface renders visible glyphs");
                string broken = Path.Combine(temporary, "broken.ttf");
                File.WriteAllBytes(broken, new byte[] { 0, 1, 0, 0 });
                bool rejected = false;
                try { store.Import(broken); }
                catch (Exception error) { if (!FontLibrary.IsFontError(error)) throw; rejected = true; }
                require(rejected && Directory.GetDirectories(fonts).Length == 2, "Invalid fonts leave the library intact");
                var settingsFile = new SettingsStore(Path.Combine(temporary, "settings.json"));
                var box = new Rect(0, 0, 1440, 900);
                var settings = SettingsStore.Defaults(box);
                var widget = settings.Widgets[0];
                widget.FontName = regular.Key;
                var saved = WidgetStyles.Save(settings, "Reading", widget);
                settings.FavoriteStyleIds.Add("cozy");
                settingsFile.Save(settings);
                var loaded = settingsFile.Load(box);
                var choices = WidgetStyles.Picker(loaded);
                require(loaded.Widgets[0].FontName == regular.Key && choices.Take(2).All(p => p.DisplayName.StartsWith("★")),
                    "Widget fonts and favorites survive a settings round trip; favorites appear first");
                WidgetStyles.Apply(loaded.Widgets[1], choices.Single(p => p.Id == saved.Id));
                require(loaded.Widgets[1].FontName == regular.Key, "A favorite restores the imported font on another widget");
                loaded.FavoriteStyleIds.Remove(saved.Id);
                require(WidgetStyles.Picker(loaded).Single(p => p.Id == saved.Id).DisplayName == "Reading",
                    "Removing a favorite preserves the saved style");
            }
            finally { Directory.Delete(temporary, true); }
        }
    }
}
