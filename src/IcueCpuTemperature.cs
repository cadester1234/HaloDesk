using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace HaloDesk
{
    internal static class IcueCpuTemperature
    {
        // iCUE's Sensor Logging export uses a Timestamp field and named sensor columns.
        // Only inspect the header and latest complete row, even for long-running logs.
        const int BlockBytes = 64 * 1024;
        static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(2);
        static readonly CultureInfo DayFirst = CultureInfo.GetCultureInfo("en-GB");
        static readonly Regex AbsoluteDate = new Regex(@"\d{1,4}[-/.]\d{1,2}[-/.]\d{1,4}");
        static readonly Regex ClockWithPeriod = new Regex(@"\b(\d{1,2})(:\d{2}:\d{2}(?:\.\d{1,7})?)\s+(AM|PM)$", RegexOptions.IgnoreCase);
        static readonly Regex UnitAtEnd = new Regex(@"[\[(]?\s*°\s*([cf])\s*[\])]?$", RegexOptions.IgnoreCase);
        static readonly Regex NumberedCore = new Regex(@"\b(?:p\s*core|e\s*core|core)\s*\d+\b");

        internal static double? Read(string selectedLog)
        {
            var now = DateTime.UtcNow;
            if (String.IsNullOrWhiteSpace(selectedLog))
                return ReadDirectory(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), now);
            double? selected = ReadFile(selectedLog, now);
            if (selected.HasValue) return selected;
            try
            {
                // Starting a new logging session creates another corsair_cue_*.csv.
                // A custom-named export remains bound to the exact path the user picked.
                if (Path.IsPathRooted(selectedLog) && Path.GetFileName(selectedLog).StartsWith("corsair_cue_", StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(Path.GetExtension(selectedLog), ".csv", StringComparison.OrdinalIgnoreCase))
                    return ReadDirectory(Path.GetDirectoryName(selectedLog), now);
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            return null;
        }

        internal static double? ReadDirectory(string directory, DateTime now)
        {
            if (String.IsNullOrWhiteSpace(directory)) return null;
            double? best = null;
            DateTime latest = DateTime.MinValue;
            try
            {
                var recent = new DirectoryInfo(directory).EnumerateFiles("corsair_cue_*.csv", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(f => f.LastWriteTimeUtc).Take(8);
                foreach (var file in recent)
                {
                    DateTime stamp;
                    double? value = ReadFile(file.FullName, now, out stamp);
                    if (value.HasValue && stamp > latest) { best = value; latest = stamp; }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            return best;
        }

        internal static double? ReadFile(string path, DateTime now)
        {
            DateTime stamp;
            return ReadFile(path, now, out stamp);
        }

        static double? ReadFile(string path, DateTime now, out DateTime stamp)
        {
            stamp = DateTime.MinValue;
            try
            {
                if (!Path.IsPathRooted(path) || !String.Equals(Path.GetExtension(path), ".csv", StringComparison.OrdinalIgnoreCase)) return null;
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long length = file.Length;
                    byte[] head = Block(file, 0, length);
                    Encoding encoding = Encoding.UTF8;
                    if (head.Length >= 2 && head[0] == 0xff && head[1] == 0xfe) encoding = Encoding.Unicode;
                    if (head.Length >= 2 && head[0] == 0xfe && head[1] == 0xff) encoding = Encoding.BigEndianUnicode;
                    string start = encoding.GetString(head).TrimStart('\uFEFF');
                    int eol = start.IndexOf('\n');
                    if (eol < 0) return null;
                    string header = start.Substring(0, eol).TrimEnd('\r');
                    string tail = start.Substring(eol + 1);
                    if (length > head.Length)
                    {
                        long offset = length - BlockBytes;
                        if (encoding != Encoding.UTF8) offset -= offset % 2;
                        tail = encoding.GetString(Block(file, offset, length));
                        int partial = tail.IndexOf('\n');
                        if (partial < 0) return null;
                        tail = tail.Substring(partial + 1);
                    }
                    // The producer may be writing the final line during this read. A row
                    // is committed by its line ending, not by seeing part of a number.
                    int complete = tail.LastIndexOf('\n');
                    if (complete < 0) return null;
                    string last = tail.Substring(0, complete).TrimEnd('\r', '\n');
                    last = last.Substring(last.LastIndexOf('\n') + 1);
                    return Parse(header, last, now, out stamp);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            return null;
        }

        static byte[] Block(FileStream stream, long offset, long length)
        {
            stream.Position = offset;
            var bytes = new byte[(int)Math.Min(BlockBytes, length - offset)];
            int filled = 0;
            while (filled < bytes.Length)
            {
                int read = stream.Read(bytes, filled, bytes.Length - filled);
                if (read == 0) break;
                filled += read;
            }
            if (filled != bytes.Length) Array.Resize(ref bytes, filled);
            return bytes;
        }

        static List<string> Fields(string line, char delimiter)
        {
            var fields = new List<string>();
            var field = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = !quoted;
                }
                else if (!quoted && c == delimiter) { fields.Add(field.ToString().Trim()); field.Clear(); }
                else field.Append(c);
            }
            if (quoted) return null;
            fields.Add(field.ToString().Trim());
            return fields;
        }

        static double? Parse(string header, string last, DateTime now, out DateTime stamp)
        {
            stamp = DateTime.MinValue;
            // The first header is Timestamp. Reading the delimiter after that field
            // also handles an escaped delimiter inside a later sensor name.
            int separator = header.IndexOfAny(new[] { ',', ';', '\t' });
            if (separator < 0) return null;
            char delimiter = header[separator];
            var names = Fields(header, delimiter);
            var values = Fields(last, delimiter);
            if (names == null || values == null || names.Count != values.Count || values.Count < 2 || !Fresh(values[0], now, out stamp)) return null;
            double? best = null;
            int bestRank = 0;
            for (int i = 1; i < names.Count; i++)
            {
                var headerUnit = UnitAtEnd.Match(names[i]);
                string name = headerUnit.Success ? names[i].Substring(0, headerUnit.Index) : names[i];
                int rank = Rank(name);
                if (rank == 0 || rank < bestRank) continue;
                string unit = headerUnit.Success ? headerUnit.Groups[1].Value : "";
                double value;
                if (!Temperature(values[i], unit, out value)) continue;
                if (rank > bestRank || !best.HasValue || value > best.Value) { bestRank = rank; best = value; }
            }
            return best;
        }

        static bool Fresh(string text, DateTime now, out DateTime timestamp)
        {
            timestamp = DateTime.MinValue;
            if (text.IndexOf(':') < 0 || !AbsoluteDate.IsMatch(text)) return false;
            // iCUE 5 on US Windows writes d/M/yyyy with both a 24-hour clock
            // and AM/PM, e.g. "1/12/2026 20:11:07 PM" on December 1.
            var clock = ClockWithPeriod.Match(text);
            if (clock.Success)
            {
                int hour = Int32.Parse(clock.Groups[1].Value, CultureInfo.InvariantCulture);
                bool pm = clock.Groups[3].Value.Equals("PM", StringComparison.OrdinalIgnoreCase);
                if (hour > 23 || (!pm && hour > 12) || (pm && hour == 0)) return false;
                if (hour == 12 && !pm) hour = 0;
                else if (pm && hour < 12) hour += 12;
                text = text.Substring(0, clock.Index) + hour.ToString("00", CultureInfo.InvariantCulture) + clock.Groups[2].Value;
            }
            DateTimeOffset stamp;
            const DateTimeStyles styles = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal;
            // An unambiguous localized date may need a fallback. Once the vendor
            // format parses, its age is definitive; never swap month/day to revive it.
            if (!DateTimeOffset.TryParse(text, DayFirst, styles, out stamp) &&
                !DateTimeOffset.TryParse(text, CultureInfo.CurrentCulture, styles, out stamp) &&
                !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, styles, out stamp)) return false;
            timestamp = stamp.UtcDateTime;
            TimeSpan age = now - timestamp;
            return age >= TimeSpan.FromSeconds(-5) && age <= MaxAge;
        }

        static int Rank(string label)
        {
            string name = Regex.Replace(label.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();
            if (Regex.IsMatch(name, @"\b(gpu|graphics|coolant|liquid|pump|vrm|limit|critical|maximum|minimum|max|min|distance|tjmax|throttle|throttling|margin|load|power)\b")) return 0;
            bool cpu = Regex.IsMatch(name, @"\b(cpu|intel|ryzen|epyc|xeon|athlon|threadripper)\b");
            if (cpu && Regex.IsMatch(name, @"\b(package|die|tdie|tctl)\b")) return 3;
            if (name == "cpu" || (cpu && Regex.IsMatch(name, @"\b(temp|temperature)\b"))) return 2;
            return NumberedCore.IsMatch(name) && (cpu || name.StartsWith("core ") || name.StartsWith("p core ") || name.StartsWith("e core ")) ? 1 : 0;
        }

        static bool Temperature(string text, string headerUnit, out double celsius)
        {
            celsius = 0;
            string unit = headerUnit;
            if (text.EndsWith("C", StringComparison.OrdinalIgnoreCase) || text.EndsWith("F", StringComparison.OrdinalIgnoreCase))
            {
                unit = text.Substring(text.Length - 1);
                text = text.Substring(0, text.Length - 1).TrimEnd().TrimEnd('°', '\uFFFD').TrimEnd();
            }
            if (unit.Length == 0) return false;
            // Sensor output can use the OS decimal comma even when the CSV delimiter
            // is a comma and the value itself is quoted. Group separators are invalid.
            if (!Double.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out celsius)) return false;
            if (unit.Equals("F", StringComparison.OrdinalIgnoreCase)) celsius = (celsius - 32) / 1.8;
            return celsius > 0 && celsius < 180;
        }
    }
}
