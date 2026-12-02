using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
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

        public static string Rate(double? bytes)
        {
            if (!bytes.HasValue) return "—";
            string[] units = { "B/s", "KiB/s", "MiB/s", "GiB/s" };
            double value = bytes.Value;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return value.ToString(unit == 0 || value >= 100 ? "0" : "0.#", CultureInfo.CurrentCulture) + " " + units[unit];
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
