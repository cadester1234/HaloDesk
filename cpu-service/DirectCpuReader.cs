using System;
using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace HaloDesk.Sensors
{
    internal sealed class DirectCpuReader : IDisposable
    {
        private Computer computer;
        private static readonly Regex Core = new Regex(@"^(?:(?:(?:cpu\s+)?core|[pe]-core)(?:\s+#?\d+)?|ccd\d+ \(tdie\))$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal double? Sample()
        {
            if (computer == null)
            {
                computer = new Computer { IsCpuEnabled = true };
                computer.Open();
            }
            int bestRank = 0;
            double? best = null;
            foreach (var cpu in computer.Hardware)
            {
                if (cpu.HardwareType != HardwareType.Cpu) continue;
                cpu.Update();
                foreach (var sensor in cpu.Sensors)
                {
                    if (sensor.ValuesTimeWindow != TimeSpan.Zero) sensor.ValuesTimeWindow = TimeSpan.Zero;
                    if (sensor.SensorType != SensorType.Temperature) continue;
                    float? value = sensor.Value;
                    if (!value.HasValue || !(value > 0 && value < 180)) continue;
                    int rank = Rank(sensor.Name);
                    if (rank > 0 && (rank > bestRank || (rank == bestRank && value.Value > best.GetValueOrDefault())))
                    {
                        bestRank = rank;
                        best = value.Value;
                    }
                }
            }
            return best;
        }

        internal static int Rank(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "cpu package": case "core (tdie)": case "core (tctl/tdie)":
                case "cpu die": case "cpu die (average)": case "cpu (tctl/tdie)":
                    return 4;
                case "core (tctl)": case "ccds max (tdie)":
                    return 3;
                case "core max": case "cpu cores":
                    return 2;
                default:
                    return Core.IsMatch(name) ? 1 : 0;
            }
        }

        public void Dispose()
        {
            if (computer == null) return;
            var current = computer;
            computer = null;
            current.Close();
        }
    }
}
