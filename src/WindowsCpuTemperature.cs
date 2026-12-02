using System;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Security;
using System.Text.RegularExpressions;

namespace HaloDesk
{
    internal static class WindowsCpuTemperature
    {
        // Match the whole label: a CPU fan, voltage regulator, threshold or GPU zone is a different sensor.
        static readonly Regex CpuLabel = new Regex(
            @"^(?:CPU|Processor)(?:\s*#?\d+)?(?:\s*(?:Package|Die|Core)(?:\s*#?\d+)?)?(?:\s*(?:Temperature|Temp|Thermal Zone))?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex InstanceSuffix = new Regex(@"_\d+$", RegexOptions.CultureInvariant);
        static DateTime retryCounter, retryAcpi, retryIpmi;
        static readonly object sync = new object();

        internal static double? Read(out string source)
        {
            lock (sync)
            {
                source = "Windows CPU sensor (IPMI)";
                double? value = Query(ref retryIpmi, @"root\Hardware",
                    "SELECT Name, ElementName, CurrentReading, BaseUnits, UnitModifier, RateUnits, EnabledState FROM NumericSensor WHERE SensorType=2", IpmiSensor);
                if (value.HasValue) return value;
                source = "Windows CPU thermal zone";
                value = Query(ref retryCounter, @"root\cimv2",
                    "SELECT Name, HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation",
                    row => ZoneReading((string)row["Name"], row["HighPrecisionTemperature"], row["Temperature"]));
                if (value.HasValue) return value;
                value = Query(ref retryAcpi, @"root\wmi",
                    "SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature WHERE Active=TRUE",
                    row => ZoneReading((string)row["InstanceName"], row["CurrentTemperature"], null));
                if (!value.HasValue) source = "";
                return value;
            }
        }

        static double? Query(ref DateTime retry, string ns, string query, Func<ManagementBaseObject, double?> read)
        {
            if (DateTime.UtcNow < retry) return null;
            double? hottest = null;
            try
            {
                var timeout = TimeSpan.FromSeconds(1);
                var scope = new ManagementScope(@"\\.\" + ns, new ConnectionOptions { Timeout = timeout });
                var options = new EnumerationOptions { ReturnImmediately = true, Rewindable = false, Timeout = timeout };
                using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(query), options))
                using (var rows = searcher.Get())
                {
                    foreach (ManagementBaseObject row in rows)
                    using (row)
                    {
                        var value = read(row);
                        if (value.HasValue && (!hottest.HasValue || value.Value > hottest.Value)) hottest = value;
                    }
                }
            }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            catch (COMException) { }
            catch (SecurityException) { }
            if (!hottest.HasValue) retry = DateTime.UtcNow.AddMinutes(1);
            return hottest;
        }

        static bool NamedCpu(string name)
        {
            return !String.IsNullOrWhiteSpace(name) && name.Length <= 128 && CpuLabel.IsMatch(name.Trim());
        }

        internal static double? ZoneReading(string name, object tenthsK, object wholeK)
        {
            if (String.IsNullOrWhiteSpace(name)) return null;
            // Counters expose paths such as \_TZ.CPUT. ACPI WMI uses ACPI\ThermalZone\CPUT_0.
            // Only the leaf identifies the sensor; an ancestor can name a different device.
            int last = Math.Max(name.LastIndexOf('.'), name.LastIndexOf('\\'));
            string leaf = name.Substring(last + 1);
            if (name.StartsWith(@"ACPI\ThermalZone\", StringComparison.OrdinalIgnoreCase))
                leaf = InstanceSuffix.Replace(leaf, "");
            leaf = leaf.Trim().TrimEnd('_').ToUpperInvariant();
            if (!NamedCpu(leaf) && leaf != "TCPU" && leaf != "CPUT" && leaf != "CPUZ") return null;
            double? high = Number(tenthsK);
            double? whole = Number(wholeK);
            return Valid(high / 10 - 273.15) ?? Valid(whole - 273.15);
        }

        static double? IpmiSensor(ManagementBaseObject row)
        {
            double? enabled = Number(row["EnabledState"]);
            if (enabled == 3 || enabled == 6 || enabled == 9) return null;
            string label = row["ElementName"] as string;
            if (String.IsNullOrWhiteSpace(label) || String.Equals(label, "Temperature Sensor", StringComparison.OrdinalIgnoreCase))
                label = row["Name"] as string;
            if (Number(row["RateUnits"]) != 0) return null;
            return IpmiReading(label, Number(row["CurrentReading"]), Number(row["BaseUnits"]), Number(row["UnitModifier"]));
        }

        internal static double? IpmiReading(string name, double? current, double? units, double? modifier)
        {
            if (!NamedCpu(name) || !current.HasValue || !modifier.HasValue || modifier < -9 || modifier > 9) return null;
            double scaled = current.Value * Math.Pow(10, modifier.Value);
            if (units == 2) return Valid(scaled);
            if (units == 3) return Valid((scaled - 32) / 1.8);
            if (units == 4) return Valid(scaled - 273.15);
            return null;
        }

        static double? Number(object raw)
        {
            if (raw == null) return null;
            double n;
            return Double.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out n) ? (double?)n : null;
        }

        static double? Valid(double? celsius)
        {
            return celsius.HasValue && celsius > 0 && celsius < 150 ? celsius : null;
        }
    }
}
