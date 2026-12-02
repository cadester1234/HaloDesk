using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Web.Script.Serialization;

namespace HaloDesk
{
    public sealed class PcSnapshot
    {
        public double? CpuPercent, MemoryPercent, MemoryUsedGiB, MemoryTotalGiB;
    }

    public sealed class TemperatureSnapshot
    {
        public double? CpuC, GpuC;
        public string Source = "";
    }

    public sealed class PcMetrics
    {
        private ulong previousTotal, previousIdle;
        private bool hasPrevious;
        private readonly object sampleLock = new object();

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length, Load;
            public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile;
            public ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        // Only the required members of the fixed-size Windows DEVMODEW are mapped.
        [StructLayout(LayoutKind.Explicit, Size = 220)]
        private struct DisplayMode
        {
            [FieldOffset(68)] public ushort Size;
            [FieldOffset(72)] public uint Fields;
            [FieldOffset(184)] public uint Frequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool EnumDisplaySettingsW(string name, int index, ref DisplayMode mode);

        // Windows' configured refresh rate for the supplied \\.\DISPLAYn device, in whole Hz.
        public static int? RefreshHz(string deviceName)
        {
            var mode = new DisplayMode { Size = (ushort)Marshal.SizeOf(typeof(DisplayMode)) };
            const uint frequencyField = 0x00400000;
            if (!EnumDisplaySettingsW(deviceName, -1, ref mode) || (mode.Fields & frequencyField) == 0 || mode.Frequency <= 1)
                return null;
            return (int)mode.Frequency;
        }

        // Reuse a single instance. CPU utilization is measured between two successful samples.
        public PcSnapshot Sample()
        {
            var result = new PcSnapshot();
            lock (sampleLock)
            {
                ulong idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    ulong total = kernel + user;
                    if (hasPrevious && total > previousTotal && idle >= previousIdle)
                    {
                        ulong elapsed = total - previousTotal;
                        ulong idleDelta = idle - previousIdle;
                        result.CpuPercent = 100.0 * (1.0 - Math.Min(idleDelta, elapsed) / (double)elapsed);
                    }
                    previousTotal = total;
                    previousIdle = idle;
                    hasPrevious = true;
                }
            }

            var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf(typeof(MemoryStatus)) };
            if (GlobalMemoryStatusEx(ref memory) && memory.TotalPhysical > 0 && memory.AvailablePhysical <= memory.TotalPhysical)
            {
                const double gibibyte = 1073741824.0;
                ulong used = memory.TotalPhysical - memory.AvailablePhysical;
                result.MemoryTotalGiB = memory.TotalPhysical / gibibyte;
                result.MemoryUsedGiB = used / gibibyte;
                result.MemoryPercent = used * 100.0 / memory.TotalPhysical;
            }
            return result;
        }

        private static readonly string[] MonitorProviders = { "LibreHardwareMonitor", "OpenHardwareMonitor" };
        private static readonly DateTime[] RetryProviderAfter = new DateTime[MonitorProviders.Length];
        private static readonly object sensorLock = new object();

        // May wait for an installed WMI provider. Run off the UI thread, at a slower sensor cadence.
        public static TemperatureSnapshot ReadTemperatures()
        {
            return ReadTemperatures(null);
        }

        public static TemperatureSnapshot ReadTemperatures(string icueLog)
        {
            lock (sensorLock)
            {
                var result = new TemperatureSnapshot { GpuC = GraphicsTemperature.Read() };
                if (result.GpuC.HasValue)
                    result.Source = "Windows graphics driver";
                string primarySource;
                result.CpuC = PrimaryCpuTemperature(icueLog, out primarySource);
                if (result.CpuC.HasValue)
                    result.Source = result.Source.Length == 0 ? primarySource : result.Source + " + " + primarySource;

                for (int index = 0; index < MonitorProviders.Length; index++)
                {
                    if (result.CpuC.HasValue && result.GpuC.HasValue)
                        break;
                    if (DateTime.UtcNow < RetryProviderAfter[index])
                        continue;

                    string provider = MonitorProviders[index];
                    TemperatureSnapshot readings = ReadMonitor(provider);
                    if (!readings.CpuC.HasValue && !readings.GpuC.HasValue)
                    {
                        RetryProviderAfter[index] = DateTime.UtcNow.AddMinutes(1);
                        continue;
                    }
                    bool usesProvider = (!result.CpuC.HasValue && readings.CpuC.HasValue) ||
                                        (!result.GpuC.HasValue && readings.GpuC.HasValue);
                    result.CpuC = result.CpuC ?? readings.CpuC;
                    result.GpuC = result.GpuC ?? readings.GpuC;
                    if (usesProvider)
                        result.Source = result.Source.Length == 0 ? provider : result.Source + " + " + provider;
                }
                if (!result.CpuC.HasValue)
                {
                    string cpuSource;
                    result.CpuC = CpuSensors.Read(out cpuSource);
                    if (!result.CpuC.HasValue && String.IsNullOrEmpty(icueLog))
                    {
                        result.CpuC = IcueCpuTemperature.Read(null);
                        cpuSource = "Corsair iCUE";
                    }
                    if (result.CpuC.HasValue)
                        result.Source = result.Source.Length == 0 ? cpuSource : result.Source + " + " + cpuSource;
                }
                return result;
            }
        }

        private static double? PrimaryCpuTemperature(string selectedLog, out string source)
        {
            double? value;
            if (!String.IsNullOrEmpty(selectedLog))
            {
                value = IcueCpuTemperature.Read(selectedLog);
                if (value.HasValue) { source = "Corsair iCUE"; return value; }
            }
            value = DirectCpuTemperature.Read();
            if (value.HasValue) { source = "HaloDesk CPU Sensor"; return value; }
            return WindowsCpuTemperature.Read(out source);
        }

        private static TemperatureSnapshot ReadMonitor(string provider)
        {
            var result = new TemperatureSnapshot();
            var timeout = TimeSpan.FromSeconds(2);
            var scope = new ManagementScope(@"\\.\root\" + provider, new ConnectionOptions { Timeout = timeout });
            var query = new ObjectQuery("SELECT Name, Parent, Value FROM Sensor WHERE SensorType='Temperature'");
            var options = new EnumerationOptions { ReturnImmediately = true, Rewindable = false, Timeout = timeout };
            int cpuRank = 0;
            int gpuRank = 0;
            try
            {
                using (var searcher = new ManagementObjectSearcher(scope, query, options))
                using (var rows = searcher.Get())
                {
                    foreach (ManagementBaseObject sensor in rows)
                    using (sensor)
                    {
                        string parent = Convert.ToString(sensor["Parent"], CultureInfo.InvariantCulture).ToLowerInvariant();
                        string name = Convert.ToString(sensor["Name"], CultureInfo.InvariantCulture).ToLowerInvariant();
                        double value;
                        if (!Double.TryParse(Convert.ToString(sensor["Value"], CultureInfo.InvariantCulture),
                            NumberStyles.Float, CultureInfo.InvariantCulture, out value)) continue;
                        // A missing reading can be exported as zero. Ignore relative "Distance to TjMax" channels.
                        if (!(value > 0 && value <= 180) || name.Contains("distance"))
                            continue;
                        if (parent.StartsWith("/intelcpu/") || parent.StartsWith("/amdcpu/") || parent.StartsWith("/cpu/"))
                        {
                            Choose(ref result.CpuC, ref cpuRank, value, CpuSensors.Rank(name));
                        }
                        else if (parent.StartsWith("/gpu"))
                        {
                            int rank = name == "gpu core" || name == "gpu package" ? 2 : name == "gpu" ? 1 : 0;
                            Choose(ref result.GpuC, ref gpuRank, value, rank);
                        }
                    }
                }
            }
            catch (ManagementException) { }
            catch (UnauthorizedAccessException) { }
            catch (COMException) { }
            catch (SecurityException) { }
            return result;
        }

        private static void Choose(ref double? reading, ref int previousRank, double value, int rank)
        {
            if (rank > 0 && (rank > previousRank || (rank == previousRank && (!reading.HasValue || value > reading.Value))))
            {
                previousRank = rank;
                reading = value;
            }
        }
    }

    internal static class GraphicsTemperature
    {
        // Definitions correspond to Microsoft's d3dkmthk.h. These calls only read driver-reported data.
        [StructLayout(LayoutKind.Sequential)]
        private struct Adapter
        {
            public uint Handle, LuidLow, LuidHigh, Sources, PrecisePresentRegions;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdapterList
        {
            public uint Count;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public Adapter[] Adapters;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdapterQuery
        {
            public uint Handle, Type;
            public IntPtr Data;
            public uint Size;
        }

        [StructLayout(LayoutKind.Explicit, Size = 64)]
        private struct AdapterPerformance
        {
            [FieldOffset(0)] public uint PhysicalAdapterIndex;
            [FieldOffset(56)] public uint TemperatureDeciC;
        }

        [DllImport("gdi32.dll")] private static extern int D3DKMTEnumAdapters(ref AdapterList adapters);
        [DllImport("gdi32.dll")] private static extern int D3DKMTQueryAdapterInfo(ref AdapterQuery query);
        [DllImport("gdi32.dll")] private static extern int D3DKMTCloseAdapter(ref uint handle);

        public static double? Read()
        {
            double? hottest = null;
            foreach (var adapter in ReadAdapters())
                if (adapter.TemperatureC.HasValue && (!hottest.HasValue || adapter.TemperatureC.Value > hottest.Value))
                    hottest = adapter.TemperatureC;
            return hottest;
        }

        internal static List<GpuReading> ReadAdapters()
        {
            var readings = new List<GpuReading>();
            var list = new AdapterList { Adapters = new Adapter[16] };
            bool haveHandles = false;
            const int registrySize = 4 * 260 * sizeof(char);
            int performanceSize = Marshal.SizeOf(typeof(AdapterPerformance));
            IntPtr buffer = Marshal.AllocHGlobal(registrySize);
            try
            {
                if (D3DKMTEnumAdapters(ref list) != 0)
                    return readings;

                haveHandles = true;
                for (int i = 0; i < list.Count && i < list.Adapters.Length; i++)
                {
                    var adapter = list.Adapters[i];
                    if (Query(adapter.Handle, 14, buffer, 4) && (Marshal.ReadInt32(buffer) & 5) != 1)
                        continue; // RenderSupported must be set and SoftwareDevice clear.
                    string name = "";
                    if (Query(adapter.Handle, 8, buffer, registrySize))
                        name = Marshal.PtrToStringUni(buffer, 260).Split('\0')[0].Trim();
                    int physicalCount = Query(adapter.Handle, 30, buffer, 4) ? Marshal.ReadInt32(buffer) : 1;
                    for (uint physical = 0; physical < Math.Max(1, Math.Min(32, physicalCount)); physical++)
                    {
                        var reading = new GpuReading { Name = name, Key = GpuReading.AdapterKey(adapter.LuidHigh, adapter.LuidLow, physical) };
                        Marshal.StructureToPtr(new AdapterPerformance { PhysicalAdapterIndex = physical }, buffer, false);
                        if (Query(adapter.Handle, 62, buffer, performanceSize))
                        {
                            var data = (AdapterPerformance)Marshal.PtrToStructure(buffer, typeof(AdapterPerformance));
                            double degrees = data.TemperatureDeciC / 10.0;
                            if (degrees > 0 && degrees <= 180) reading.TemperatureC = degrees;
                        }
                        readings.Add(reading);
                    }
                }
            }
            catch (EntryPointNotFoundException) { }
            finally
            {
                if (haveHandles)
                {
                    for (int i = 0; i < list.Count && i < list.Adapters.Length; i++)
                        D3DKMTCloseAdapter(ref list.Adapters[i].Handle);
                }
                Marshal.FreeHGlobal(buffer);
            }
            return readings;
        }

        private static bool Query(uint handle, uint type, IntPtr buffer, int size)
        {
            var query = new AdapterQuery { Handle = handle, Type = type, Data = buffer, Size = (uint)size };
            return D3DKMTQueryAdapterInfo(ref query) == 0;
        }
    }

    public sealed class WeatherSnapshot
    {
        public bool Available;
        public double TemperatureC;
        public int WeatherCode;
        public string Place = "", Condition = "", Error = "";
    }

    public static class WeatherMetrics
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        // Optional city geocoding is performed only when a location has been selected.
        // Fetch on a background thread. Open-Meteo supplies modelled current conditions.
        public static WeatherSnapshot Fetch(string location)
        {
            string place = (location ?? "").Trim();
            if (place.Length == 0)
                return Failed("", "Set a location");
            if (place.Length > 180)
                return Failed("", "Location is too long");

            try
            {
                double latitude, longitude;
                string[] pair = place.Split(',');
                if (pair.Length == 2 && double.TryParse(pair[0], NumberStyles.Float, Invariant, out latitude)
                    && double.TryParse(pair[1], NumberStyles.Float, Invariant, out longitude))
                {
                    if (!(Math.Abs(latitude) <= 90 && Math.Abs(longitude) <= 180))
                        return Failed(place, "Invalid coordinates");
                }
                else
                {
                    var geo = ReadJson("https://geocoding-api.open-meteo.com/v1/search?count=1&language=en&format=json&name="
                                       + Uri.EscapeDataString(place));
                    object results;
                    object[] matches = geo.TryGetValue("results", out results) ? results as object[] : null;
                    if (matches == null || matches.Length == 0)
                        return Failed(place, "Location not found");
                    var match = matches[0] as Dictionary<string, object>;
                    latitude = Number(match, "latitude");
                    longitude = Number(match, "longitude");
                    object name, country;
                    if (match.TryGetValue("name", out name) && name is string)
                        place = (string)name;
                    if (match.TryGetValue("country_code", out country) && country is string)
                        place += ", " + (string)country;
                }

                var forecast = ReadJson("https://api.open-meteo.com/v1/forecast?latitude=" + latitude.ToString("0.######", Invariant)
                                        + "&longitude=" + longitude.ToString("0.######", Invariant)
                                        + "&current=temperature_2m,weather_code&temperature_unit=celsius");
                object value;
                var current = forecast.TryGetValue("current", out value) ? value as Dictionary<string, object> : null;
                double temperature = Number(current, "temperature_2m");
                int code = checked((int)Number(current, "weather_code"));
                return new WeatherSnapshot { Available = true, Place = place, TemperatureC = temperature, WeatherCode = code,
                                             Condition = Describe(code) };
            }
            catch (WebException e)
            {
                if (e.Response != null)
                    e.Response.Dispose();
                return Failed(place, "Weather offline");
            }
            catch (InvalidDataException) { return Failed(place, "Weather unavailable"); }
            catch (IOException) { return Failed(place, "Weather unavailable"); }
            catch (InvalidOperationException) { return Failed(place, "Weather unavailable"); }
            catch (ArgumentException) { return Failed(place, "Weather unavailable"); }
            catch (FormatException) { return Failed(place, "Weather unavailable"); }
            catch (OverflowException) { return Failed(place, "Weather unavailable"); }
        }

        private static double Number(Dictionary<string, object> data, string key)
        {
            object value;
            double number;
            if (data == null || !data.TryGetValue(key, out value) || value == null ||
                !double.TryParse(Convert.ToString(value, Invariant), NumberStyles.Float, Invariant, out number) ||
                double.IsNaN(number) || double.IsInfinity(number))
                throw new InvalidDataException("Missing numeric weather field.");
            return number;
        }

        private static Dictionary<string, object> ReadJson(string url)
        {
            // HttpWebRequest snapshots these defaults at creation. Keep OS defaults on newer runtimes.
            if ((int)ServicePointManager.SecurityProtocol != 0)
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Timeout = 8000;
            request.ReadWriteTimeout = 8000;
            request.UserAgent = "HaloDesk/1.3";
            request.Accept = "application/json";
            request.AllowAutoRedirect = false;
            using (var response = request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                const int maxChars = 65536;
                var input = new char[maxChars];
                int length = reader.ReadBlock(input, 0, input.Length);
                if (length == input.Length)
                    throw new InvalidDataException("Weather response exceeds size limit.");
                var parsed = new JavaScriptSerializer().DeserializeObject(new string(input, 0, length)) as Dictionary<string, object>;
                if (parsed == null)
                    throw new InvalidDataException("Invalid weather response.");
                return parsed;
            }
        }

        private static WeatherSnapshot Failed(string place, string error)
        {
            return new WeatherSnapshot { Place = place, Error = error };
        }

        private static string Describe(int code)
        {
            switch (code)
            {
                case 0: return "Clear sky";
                case 1: return "Mostly clear";
                case 2: return "Partly cloudy";
                case 3: return "Overcast";
                case 45: case 48: return "Fog";
                case 51: case 53: case 55: return "Drizzle";
                case 56: case 57: return "Freezing drizzle";
                case 61: return "Light rain";
                case 63: return "Rain";
                case 65: return "Heavy rain";
                case 66: case 67: return "Freezing rain";
                case 71: return "Light snow";
                case 73: return "Snow";
                case 75: return "Heavy snow";
                case 77: return "Snow grains";
                case 80: case 81: case 82: return "Rain showers";
                case 85: case 86: return "Snow showers";
                case 95: return "Thunderstorm";
                case 96: case 99: return "Storm with hail";
                default: return "Conditions unavailable";
            }
        }
    }
}
