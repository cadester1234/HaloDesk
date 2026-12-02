using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace HaloDesk
{
    internal static class IcueCpuTemperatureTests
    {
        static void Expect(double? actual, double? expected, string message)
        {
            if (actual.HasValue != expected.HasValue || (expected.HasValue && Math.Abs(actual.Value - expected.Value) > .001))
                throw new Exception(message + " (received " + actual + ")");
            Console.WriteLine("PASS " + message);
        }

        internal static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "HaloDesk-iCUE-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string selected = Path.Combine(dir, "selected.csv");
            string first = Path.Combine(dir, "corsair_cue_first.csv");
            string second = Path.Combine(dir, "corsair_cue_second.csv");
            CultureInfo previous = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                var local = new DateTime(2026, 3, 28, 11, 14, 5, DateTimeKind.Local);
                DateTime now = local.ToUniversalTime();
                string stamp = "28/3/2026 11:14:05 AM";
                File.WriteAllText(selected, "Timestamp,\"CPU Package\",\"CPU Load\"\r\n" + stamp + ",44.25°C,1%\r\n", new UTF8Encoding(true));
                Expect(IcueCpuTemperature.ReadFile(selected, now), 44.25, "iCUE reads the vendor's timestamp, package name and Celsius format");
                var december = new DateTime(2026, 12, 1, 20, 11, 7, DateTimeKind.Local);
                File.WriteAllText(selected, "Timestamp,\"CPU Package\"\r\n1/12/2026 20:11:07 PM,42.00°C\r\n");
                Expect(IcueCpuTemperature.ReadFile(selected, december.ToUniversalTime()), 42, "US Windows iCUE produces a day-first date and redundant 24-hour PM suffix");
                File.WriteAllText(selected, "Timestamp,\"CPU Package\"\r\n12/1/2026 20:11:07 PM,42.00°C\r\n");
                Expect(IcueCpuTemperature.ReadFile(selected, december.ToUniversalTime()), null, "A January 12 iCUE reading cannot be revived by interpreting it as December 1");
                foreach (string midnight in new[] { "00:00:00 AM", "12:00:00 AM" })
                {
                    File.WriteAllText(selected, "Timestamp,\"CPU Package\"\r\n1/12/2026 " + midnight + ",39.00°C\r\n");
                    Expect(IcueCpuTemperature.ReadFile(selected, december.Date.ToUniversalTime()), 39, "iCUE reads midnight " + midnight);
                }
                string header = "Timestamp,\"GPU Core #0\",\"CPU Core #1\",\"CPU Package\",\"CPU \"\"Package\"\"\",\"CPU Package, limit\"\n";
                string row = stamp + ",121°C,78°C,40°C,\"113,0°F\",160°C\n";
                File.WriteAllText(selected, header + row + stamp + ",111°C,111°C,111°C,111°C,111°C");
                Expect(IcueCpuTemperature.ReadFile(selected, now), 45, "iCUE chooses the hottest duplicate package, ignores limits and incomplete writes, and converts Fahrenheit");
                File.WriteAllText(selected, "Timestamp;Intel Core i9 Package [°C];CPU Load\r\n" + stamp + ";51,5;10%\r\n", Encoding.Unicode);
                Expect(IcueCpuTemperature.ReadFile(selected, now), 51.5, "iCUE accepts UTF-16, localized separators and a unit in the header");
                Expect(IcueCpuTemperature.ReadFile(selected, now.AddMinutes(3)), null, "iCUE rejects expired rows even when the file was just written");
                Expect(IcueCpuTemperature.ReadFile(selected, now.AddMinutes(-1)), null, "iCUE rejects future readings");
                File.WriteAllText(selected, "Timestamp,CPU Package,CPU Load,GPU Temp,VRM CPU Temperature\n" + stamp + ",,10%,61°C,58°C\n");
                Expect(IcueCpuTemperature.ReadFile(selected, now), null, "An unavailable CPU never substitutes GPU, power or board measurements");
                File.WriteAllText(selected, "Timestamp,CPU Package\n" + stamp + ",59\n");
                Expect(IcueCpuTemperature.ReadFile(selected, now), null, "iCUE requires an explicit temperature unit");
                string latest = local.ToString("o", CultureInfo.InvariantCulture) + ",53°C\r\n";
                using (var writer = new StreamWriter(first, false, new UTF8Encoding(true)))
                {
                    writer.WriteLine("Timestamp,CPU Package");
                    for (int i = 0; i < 5000; i++) writer.WriteLine("2001-01-01T00:00:01Z,41°C");
                    writer.Write(latest);
                    writer.Flush();
                    Expect(IcueCpuTemperature.ReadFile(first, now), 53, "iCUE reads the newest complete row in a large actively open export");
                }
                File.WriteAllText(second, "Timestamp,CPU Package\n2001-01-01T00:00:01Z,41°C\n");
                File.SetLastWriteTimeUtc(second, DateTime.UtcNow.AddSeconds(2));
                Expect(IcueCpuTemperature.ReadDirectory(dir, now), 53, "Autodiscovery skips stale logs and checks matching iCUE filenames");
                File.WriteAllText(selected, "Timestamp,Core #0,Core #1\n" + stamp + ",52°C,54°C\n");
                Expect(IcueCpuTemperature.ReadFile(selected, now), 54, "A user-selected CPU core log provides its hottest core");
                File.WriteAllText(selected, "Timestamp,CPU Package\n" + stamp + ",NaN°C\n");
                Expect(IcueCpuTemperature.ReadFile(selected, now), null, "Non-numeric CPU values are ignored");
                DateTime live = DateTime.UtcNow;
                File.WriteAllText(first, "Timestamp,CPU Package\n" + live.ToString("o", CultureInfo.InvariantCulture) + ",46°C\n");
                Expect(IcueCpuTemperature.Read(second), 46, "Starting a new iCUE log replaces an expired linked session in the same folder");
                File.Delete(second);
                Expect(IcueCpuTemperature.Read(second), 46, "A removed iCUE log follows the active sibling export");
                Expect(IcueCpuTemperature.Read(selected), null, "A linked custom filename never switches to sibling logs");
                File.WriteAllText(second, "Timestamp,CPU Package\n" + live.AddSeconds(-30).ToString("o", CultureInfo.InvariantCulture) + ",39°C\n");
                File.SetLastWriteTimeUtc(second, live.AddSeconds(2));
                Expect(IcueCpuTemperature.ReadDirectory(dir, live), 46, "A copied file with newer metadata does not outrank a fresher iCUE sample");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
                File.Delete(selected);
                File.Delete(first);
                File.Delete(second);
                Directory.Delete(dir);
            }
        }
    }
}
