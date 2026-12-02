using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;

namespace HaloDesk
{
    internal sealed class AdapterCounters
    {
        public string Id, Name;
        public long Received, Sent;
    }

    internal sealed class NetworkReading
    {
        public string Adapter = "";
        public double? Download, Upload;

        public static string Rate(double? bytesPerSecond, string unit = NetworkUnits.Default)
        {
            return NetworkUnits.Format(bytesPerSecond, unit);
        }
    }

    internal static class NetworkUnits
    {
        internal const string Default = "auto-bytes";

        private sealed class Unit
        {
            internal readonly string Key, Label;
            internal readonly double BytesPerUnit;
            internal readonly int Step;
            internal readonly string[] Suffixes;

            internal Unit(string key, string label, double bytesPerUnit, int step = 0, params string[] suffixes)
            {
                Key = key;
                Label = label;
                BytesPerUnit = bytesPerUnit;
                Step = step;
                Suffixes = suffixes;
            }
        }

        private static readonly Unit[] units = {
            new Unit(Default, "Auto (bytes/s)", 1, 1024, "B/s", "KiB/s", "MiB/s", "GiB/s"),
            new Unit("auto-bits", "Auto (bits/s)", 1.0 / 8, 1000, "bps", "Kbps", "Mbps", "Gbps"),
            new Unit("kilobits", "Kbps", 1000.0 / 8),
            new Unit("megabits", "Mbps", 1000000.0 / 8),
            new Unit("kilobytes", "KB/s", 1000),
            new Unit("megabytes", "MB/s", 1000000),
            new Unit("kibibytes", "KiB/s", 1024),
            new Unit("mebibytes", "MiB/s", 1024 * 1024)
        };

        internal static IEnumerable<KeyValuePair<string, string>> Choices
        {
            get { return units.Select(unit => new KeyValuePair<string, string>(unit.Key, unit.Label)); }
        }

        private static Unit Find(string key)
        {
            foreach (Unit unit in units)
                if (unit.Key == key) return unit;
            return units[0];
        }

        internal static string Normalize(string key) { return Find(key).Key; }

        internal static string Format(double? bytesPerSecond, string key)
        {
            if (!bytesPerSecond.HasValue || Double.IsNaN(bytesPerSecond.Value) ||
                Double.IsInfinity(bytesPerSecond.Value) || bytesPerSecond.Value < 0) return "—";

            Unit unit = Find(key);
            double value = bytesPerSecond.Value / unit.BytesPerUnit;
            var culture = CultureInfo.CurrentCulture;
            if (unit.Step > 0)
            {
                int index = 0;
                while (value >= unit.Step && index < unit.Suffixes.Length - 1) { value /= unit.Step; index++; }
                return value.ToString(index == 0 || value >= 100 ? "0" : "0.#", culture) + " " + unit.Suffixes[index];
            }

            string number = value > 0 && value < 0.01 ? "<" + 0.01.ToString("0.00", culture) :
                value.ToString(value < 10 ? "0.##" : value < 100 ? "0.#" : "0", culture);
            return number + " " + unit.Label;
        }
    }

    internal sealed class NetworkMonitor
    {
        private Dictionary<string, AdapterCounters> previous = new Dictionary<string, AdapterCounters>();
        private double previousTime;
        private string selected;

        public NetworkReading Sample()
        {
            var counters = new List<AdapterCounters>();
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    try
                    {
                        var stats = adapter.GetIPStatistics();
                        counters.Add(new AdapterCounters { Id = adapter.Id, Name = adapter.Name,
                            Received = stats.BytesReceived, Sent = stats.BytesSent });
                    }
                    catch (NetworkInformationException) { } // The interface can disappear during enumeration.
                }
            }
            catch (NetworkInformationException) { }
            return Measure(counters, (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
        }

        internal NetworkReading Measure(IEnumerable<AdapterCounters> counters, double time)
        {
            var current = new Dictionary<string, AdapterCounters>();
            var result = new NetworkReading();
            double elapsed = time - previousTime, best = -1;
            string winner = null;
            foreach (var adapter in counters)
            {
                current[adapter.Id] = adapter;
                if (result.Adapter.Length == 0) result.Adapter = adapter.Name;
                AdapterCounters old;
                if (!previous.TryGetValue(adapter.Id, out old) || elapsed <= 0 ||
                    adapter.Received < old.Received || adapter.Sent < old.Sent) continue;
                double down = (adapter.Received - old.Received) / elapsed;
                double up = (adapter.Sent - old.Sent) / elapsed;
                if (down + up < best || (down + up == best && adapter.Id != selected)) continue;
                best = down + up;
                winner = adapter.Id;
                result.Adapter = adapter.Name;
                result.Download = down;
                result.Upload = up;
            }
            selected = winner;
            previousTime = time;
            previous = current;
            return result;
        }
    }
}
