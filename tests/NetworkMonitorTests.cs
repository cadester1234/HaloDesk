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
            require(NetworkReading.Rate(1023, "auto-bytes") == "1023 B/s" &&
                    NetworkReading.Rate(1024, "auto-bytes") == "1 KiB/s" &&
                    NetworkReading.Rate(1073741824, "auto-bytes") == "1 GiB/s",
                "Automatic byte units switch at binary boundaries");
            require(NetworkReading.Rate(124, "auto-bits") == "992 bps" &&
                    NetworkReading.Rate(125, "auto-bits") == "1 Kbps" &&
                    NetworkReading.Rate(125000, "auto-bits") == "1 Mbps" &&
                    NetworkReading.Rate(125000000, "auto-bits") == "1 Gbps",
                "Automatic bit units convert eight bits per byte and switch at decimal boundaries");
            require(NetworkReading.Rate(1250000, "kilobits") == "10000 Kbps" &&
                    NetworkReading.Rate(1250000, "megabits") == "10 Mbps" &&
                    NetworkReading.Rate(1250000, "kilobytes") == "1250 KB/s" &&
                    NetworkReading.Rate(1250000, "megabytes") == 1.25.ToString(CultureInfo.CurrentCulture) + " MB/s",
                "Fixed decimal units distinguish bits and bytes and retain the selected scale");
            require(NetworkReading.Rate(1572864, "kibibytes") == "1536 KiB/s" &&
                    NetworkReading.Rate(1572864, "mebibytes") == 1.5.ToString(CultureInfo.CurrentCulture) + " MiB/s",
                "Fixed binary units use powers of 1024");
            require(NetworkReading.Rate(null, "megabits") == "—" && NetworkReading.Rate(0, "megabits") == "0 Mbps" &&
                    NetworkReading.Rate(1, "megabits") != NetworkReading.Rate(0, "megabits"),
                "Unavailable, idle and small active transfers have distinct fixed-unit readings");
            require(NetworkReading.Rate(1536, null) == NetworkReading.Rate(1536) &&
                    NetworkReading.Rate(1536, "unknown") == NetworkReading.Rate(1536),
                "Missing and unknown unit preferences preserve the original byte display");
        }
    }
}
