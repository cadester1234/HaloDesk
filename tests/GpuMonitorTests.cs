using System;
using System.Collections.Generic;

namespace HaloDesk
{
    internal static class GpuMonitorTests
    {
        internal static void Run(Action<bool, string> require)
        {
            string first = GpuReading.AdapterKey(0, 5, 0);
            string second = GpuReading.AdapterKey(0, 6, 0);
            string linked = GpuReading.AdapterKey(0, 5, 1);
            var adapters = new List<GpuReading> {
                new GpuReading { Key = first, Name = "First", TemperatureC = 48 },
                new GpuReading { Key = second, Name = "Second", TemperatureC = 63 },
                new GpuReading { Key = linked, Name = "Linked", TemperatureC = 65 }
            };
            var engines = new GpuEngines();
            engines.Add("pid_1_luid_0x00000000_0x00000005_phys_0_eng_0_engtype_3D", 35.25);
            engines.Add("pid_2_luid_0x00000000_0x00000005_phys_0_eng_0_engtype_3D", 32.75);
            engines.Add("pid_2_luid_0x00000000_0x00000005_phys_0_eng_1_engtype_Copy", 18);
            engines.Add("pid_3_luid_0x00000000_0x00000006_phys_0_eng_0_engtype_3D", 55);
            engines.Add("pid_4_luid_0x00000000_0x00000005_phys_1_eng_0_engtype_3D", 58);
            engines.Add("not an engine", 100);
            engines.Add("pid_2_luid_0x00000000_0x00000005_phys_0_eng_1_engtype_Copy", Double.NaN);
            var winner = engines.Select(adapters, second);
            require(winner.Key == first && winner.UsagePercent == 68 && winner.TemperatureC == 48,
                "GPU sums processes per engine, reports the busiest engine, and pairs its physical adapter's temperature");
            engines.Add("pid_1_luid_0x00000000_0x00000005_phys_1_eng_0_engtype_3D", 70);
            winner = engines.Select(adapters, first);
            require(winner.Key == linked && winner.UsagePercent == 100 && winner.TemperatureC == 65,
                "Linked GPUs sharing a LUID remain independent and utilization stays within 100 percent");
            engines.Add("pid_6_luid_0x00000000_0x12345678_phys_0_eng_0_engtype_3D", 100);
            winner = engines.Select(adapters, GpuReading.AdapterKey(0, 0x12345678, 0));
            require(winner.UsagePercent == 100 && !winner.TemperatureC.HasValue && winner.Name == "",
                "An unmatched GPU counter never borrows another adapter's name or temperature");
            require(!new GpuEngines().Select(new List<GpuReading>(), null).UsagePercent.HasValue,
                "Unavailable GPU counters remain distinct from measured zero");
        }
    }
}
