using System;

namespace HaloDesk
{
    internal static class WindowsCpuTemperatureTests
    {
        internal static void Run(Action<bool, string> require)
        {
            require(Near(WindowsCpuTemperature.ZoneReading(@"\_TZ.CPUT", 3200u, 320u), 46.85) &&
                    Near(WindowsCpuTemperature.ZoneReading(@"ACPI\ThermalZone\CPUZ_0", 3215u, null), 48.35),
                "Windows reads explicitly named CPU zones and converts tenth-kelvin readings to Celsius");
            require(Near(WindowsCpuTemperature.ZoneReading(@"\_TZ.TCPU", 0u, 324u), 50.85) &&
                    !WindowsCpuTemperature.ZoneReading(@"\_TZ.CPU0", 9999u, null).HasValue,
                "Windows accepts valid whole-kelvin fallback and rejects unavailable or invalid temperatures");
            foreach (var label in new[] { @"\_TZ.TZ00", @"ACPI\ThermalZone\TZ01_0", @"\_SB.CPU0.TZ00",
                         @"\_TZ.SKIN", @"\_TZ.PCH", @"\_TZ.CPU VRM", @"\_TZ.GPU", "CPU Fan", "CPU/GPU", "SoC" })
                if (WindowsCpuTemperature.ZoneReading(label, 3240, 324).HasValue)
                    throw new Exception("A non-CPU thermal zone was accepted: " + label);
            require(true, "Unlabeled ACPI zones, CPU ancestors, and fan, GPU, chipset, case and SoC sensors are excluded");
            require(Near(WindowsCpuTemperature.IpmiReading("CPU1 Temp", 412, 2, -1), 41.2) &&
                    Near(WindowsCpuTemperature.IpmiReading("Processor 2 Temperature", 122, 3, 0), 50) &&
                    Near(WindowsCpuTemperature.IpmiReading("CPU Package", 32315, 4, -2), 50),
                "Explicit IPMI CPU sensors honor Celsius, Fahrenheit, Kelvin and their unit modifiers");
            require(!WindowsCpuTemperature.IpmiReading("CPU VRM Temp", 45, 2, 0).HasValue &&
                    !WindowsCpuTemperature.IpmiReading("CPU", 75, 5, 0).HasValue &&
                    !WindowsCpuTemperature.IpmiReading("CPU fan", 39, 2, 0).HasValue &&
                    !WindowsCpuTemperature.IpmiReading("CPU", null, 2, 0).HasValue &&
                    !WindowsCpuTemperature.IpmiReading("CPU", 0, 2, 0).HasValue,
                "IPMI component attribution, units and current-reading validity are required");
        }

        static bool Near(double? actual, double expected)
        {
            return actual.HasValue && Math.Abs(actual.Value - expected) < .001;
        }
    }
}
