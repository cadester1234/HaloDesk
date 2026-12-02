using System;
using System.Globalization;

namespace HaloDesk
{
    internal static class NetworkMonitorTests
    {
        static AdapterCounters Counter(string name, long received, long sent)
        {
            return new AdapterCounters { Id = name, Name = name, Received = received, Sent = sent };
        }

        internal static void Run(Action<bool, string> require)
        {
            var monitor = new NetworkMonitor();
            var first = monitor.Measure(new[] { Counter("Wi-Fi", 1000, 500), Counter("Ethernet", 20, 10) }, 10);
            require(!first.Download.HasValue, "Network waits for two samples before displaying a rate");
            var next = monitor.Measure(new[] { Counter("Wi-Fi", 5096, 1524), Counter("Ethernet", 220, 10) }, 12);
            require(next.Adapter == "Wi-Fi" && next.Download == 2048 && next.Upload == 512,
                "Network reports byte deltas per elapsed second on the busiest adapter");
            next = monitor.Measure(new[] { Counter("Ethernet", 220, 10), Counter("Wi-Fi", 5096, 1524) }, 13);
            require(next.Adapter == "Wi-Fi" && next.Download == 0 && next.Upload == 0, "Idle network retains its adapter and reports zero");
            next = monitor.Measure(new[] { Counter("Ethernet", 220, 1034) }, 14);
            require(next.Adapter == "Ethernet" && next.Upload == 1024, "Disconnecting an adapter switches to an available reading");
            next = monitor.Measure(new[] { Counter("Ethernet", 0, 0) }, 15);
            require(!next.Download.HasValue && !next.Upload.HasValue, "Network discards counter resets");
            next = monitor.Measure(new AdapterCounters[0], 16);
            require(next.Adapter == "" && !next.Download.HasValue && NetworkReading.Rate(null) == "—", "Disconnected network shows an unavailable reading");
            require(NetworkReading.Rate(1536) == 1.5.ToString("0.#", CultureInfo.CurrentCulture) + " KiB/s" &&
                    NetworkReading.Rate(0) == "0 B/s", "Network uses readable binary byte-rate units");
        }
    }
}
