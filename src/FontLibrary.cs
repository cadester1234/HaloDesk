using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace HaloDesk
{
    internal sealed class ImportedFont
    {
        public string Key;
        public string Name;
        public string Label;
        public FontFamily Family;
        public override string ToString() { return Label; }
    }

    internal sealed class FontLibrary
    {
        public static readonly FontLibrary Current = new FontLibrary(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaloDesk", "Fonts"));
        static readonly Regex KeyPattern = new Regex(@"\Afont-[a-f0-9]{64}\z", RegexOptions.CultureInvariant);
        readonly string directory;
        readonly Dictionary<string, ImportedFont> imported = new Dictionary<string, ImportedFont>();
        bool loaded;

        internal FontLibrary(string directory) { this.directory = Path.GetFullPath(directory); }
        public static bool IsImportedKey(string key) { return key != null && KeyPattern.IsMatch(key); }

        public List<object> Choices()
        {
            Load();
            var list = new List<object>(WidgetStyles.Fonts);
            foreach (var group in imported.Values.GroupBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                bool duplicateName = group.Count() > 1;
                foreach (var entry in group)
                    entry.Label = entry.Name + (duplicateName ? " · " + entry.Key.Substring(5, 8) : " · Imported");
            }
            list.AddRange(imported.Values.OrderBy(f => f.Label, StringComparer.CurrentCultureIgnoreCase));
            return list;
        }

        public static string KeyOf(object choice)
        {
            var entry = choice as ImportedFont;
            return entry == null ? choice as string : entry.Key;
        }

        public FontFamily Resolve(string key)
        {
            if (!IsImportedKey(key)) return new FontFamily(WidgetStyles.ValidFont(key));
            Load();
            ImportedFont font;
            return imported.TryGetValue(key, out font) ? font.Family : new FontFamily(WidgetStyles.Fonts[0]);
        }

        void Load()
        {
            if (loaded) return;
            try
            {
                if (Directory.Exists(directory))
                    foreach (string folder in Directory.GetDirectories(directory))
                    {
                        string key = Path.GetFileName(folder);
                        if (!IsImportedKey(key)) continue;
                        string path = Path.Combine(folder, "face.ttf");
                        if (!File.Exists(path)) path = Path.Combine(folder, "face.otf");
                        if (!File.Exists(path)) continue;
                        try { imported[key] = ReadFont(path, key); }
                        catch (Exception error) { if (!IsFontError(error)) throw; }
                    }
                loaded = true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public ImportedFont Import(string source)
        {
            if (!SupportedExtension(source)) throw new ArgumentException("Choose a TrueType (.ttf) or OpenType (.otf) font.");
            Load();
            Directory.CreateDirectory(directory);
            string staging = Path.Combine(directory, ".import-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            string copyPath = Path.Combine(staging, "source");
            try
            {
                using (var input = File.OpenRead(source))
                using (var copy = new FileStream(copyPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    input.CopyTo(copy);
                string suffix, key;
                using (var bytes = File.OpenRead(copyPath))
                using (var sha = SHA256.Create())
                {
                    byte[] header = new byte[4];
                    if (bytes.Read(header, 0, header.Length) != 4) throw InvalidFont();
                    int signature = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
                    if (signature == 0x4F54544F) suffix = ".otf"; // OpenType with CFF outlines
                    else if (signature == 0x00010000 || signature == 0x74727565) suffix = ".ttf";
                    else throw InvalidFont();
                    bytes.Position = 0;
                    key = "font-" + BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                }
                string filename = "face" + suffix;
                string folder = Path.Combine(directory, key);
                string destination = Path.Combine(folder, filename);
                if (!File.Exists(destination))
                {
                    string namedCopy = Path.Combine(staging, filename);
                    File.Move(copyPath, namedCopy);
                    copyPath = namedCopy;
                    ReadFont(copyPath, key);
                    // WPF caches font directories. Publish each validated face in its own immutable directory.
                    Directory.CreateDirectory(folder);
                    try { File.Move(copyPath, destination); }
                    catch (IOException) { if (!File.Exists(destination)) throw; }
                }
                var font = ReadFont(destination, key);
                imported[key] = font;
                return font;
            }
            finally
            {
                if (File.Exists(copyPath)) File.Delete(copyPath);
                if (Directory.Exists(staging)) Directory.Delete(staging);
            }
        }

        static bool SupportedExtension(string path)
        {
            string extension = Path.GetExtension(path);
            return String.Equals(extension, ".ttf", StringComparison.OrdinalIgnoreCase)
                || String.Equals(extension, ".otf", StringComparison.OrdinalIgnoreCase);
        }

        static InvalidDataException InvalidFont() { return new InvalidDataException("Windows could not read this font."); }

        internal static bool IsFontError(Exception error)
        {
            return error is IOException || error is InvalidDataException || error is FormatException ||
                error is UnauthorizedAccessException || error is ArgumentException || error is NotSupportedException || error is COMException;
        }

        static ImportedFont ReadFont(string path, string key)
        {
            GlyphTypeface glyph;
            try { glyph = new GlyphTypeface(new Uri(path)); }
            // On .NET Framework, WPF can report an unreadable font table with this exception.
            catch (NullReferenceException) { throw InvalidFont(); }
            var baseUri = new Uri(Path.GetDirectoryName(path) + Path.DirectorySeparatorChar);
            // WPF's file-qualified family reference keeps identically named fonts in separate files distinct.
            foreach (string name in glyph.Win32FamilyNames.Values.Concat(glyph.FamilyNames.Values).Distinct())
            {
                var family = new FontFamily(baseUri, "./" + Path.GetFileName(path) + "#" + name.Replace(",", ",,"));
                var typeface = new Typeface(family, glyph.Style, glyph.Weight, glyph.Stretch);
                GlyphTypeface match;
                if (!typeface.TryGetGlyphTypeface(out match) || !match.FontUri.IsFile ||
                    !String.Equals(match.FontUri.LocalPath, path, StringComparison.OrdinalIgnoreCase)) continue;
                string face = LocalizedName(glyph.Win32FaceNames);
                string display = LocalizedName(glyph.Win32FamilyNames) ?? name;
                if (!String.IsNullOrEmpty(face) && !String.Equals(face, "Regular", StringComparison.OrdinalIgnoreCase))
                    display += " " + face;
                return new ImportedFont { Key = key, Name = display, Family = family, Label = display + " · Imported" };
            }
            throw InvalidFont();
        }

        static string LocalizedName(IDictionary<CultureInfo, string> names)
        {
            string name;
            return names.TryGetValue(CultureInfo.CurrentUICulture, out name) || names.TryGetValue(CultureInfo.GetCultureInfo("en-US"), out name)
                ? name : names.Values.FirstOrDefault();
        }
    }
}
