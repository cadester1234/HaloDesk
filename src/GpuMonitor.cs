using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace HaloDesk
{
    internal sealed class GpuReading
    {
        public string Name = "";
        public double? UsagePercent, TemperatureC;
        internal string Key;

        internal static string AdapterKey(uint high, uint low, uint physical)
        {
            return String.Format(CultureInfo.InvariantCulture, "{0:X8}:{1:X8}:{2}", high, low, physical);
        }
    }

    internal sealed class GpuEngines
    {
        // Several processes can share an engine. Engines on an adapter can run in parallel.
        readonly Dictionary<string, Dictionary<uint, double>> totals = new Dictionary<string, Dictionary<uint, double>>();

        internal void Add(string instance, double percent)
        {
            if (String.IsNullOrEmpty(instance) || Double.IsNaN(percent) || Double.IsInfinity(percent) || percent < 0) return;
            string[] fields = instance.Split('_');
            uint high, low, physical, engine;
            if (fields.Length < 11 || fields[0] != "pid" || fields[2] != "luid" || fields[5] != "phys" ||
                fields[7] != "eng" || fields[9] != "engtype" ||
                !Hex(fields[3], out high) || !Hex(fields[4], out low) ||
                !UInt32.TryParse(fields[6], NumberStyles.None, CultureInfo.InvariantCulture, out physical) ||
                !UInt32.TryParse(fields[8], NumberStyles.None, CultureInfo.InvariantCulture, out engine)) return;
            string key = GpuReading.AdapterKey(high, low, physical);
            Dictionary<uint, double> engines;
            if (!totals.TryGetValue(key, out engines)) totals.Add(key, engines = new Dictionary<uint, double>());
            double previous;
            engines.TryGetValue(engine, out previous);
            engines[engine] = Math.Min(100, previous + percent);
        }

        static bool Hex(string part, out uint value)
        {
            value = 0;
            return part.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                UInt32.TryParse(part.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }

        internal GpuReading Select(List<GpuReading> adapters, string preferred)
        {
            // Even when a driver omits identity/temperature, its counters can still identify a GPU.
            foreach (var pair in totals)
            {
                GpuReading adapter = adapters.Find(a => a.Key == pair.Key);
                if (adapter == null)
                {
                    adapter = new GpuReading { Key = pair.Key };
                    adapters.Add(adapter);
                }
                double maximum = 0;
                foreach (double engine in pair.Value.Values) maximum = Math.Max(maximum, engine);
                adapter.UsagePercent = maximum;
            }
            return adapters.OrderByDescending(a => a.UsagePercent)
                .ThenByDescending(a => a.Key == preferred)
                .ThenByDescending(a => a.TemperatureC.HasValue)
                .ThenByDescending(a => !String.IsNullOrEmpty(a.Name))
                .FirstOrDefault() ?? new GpuReading();
        }
    }

    internal sealed class GpuMonitor : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct CounterValue { public uint Status; public double Value; }
        [StructLayout(LayoutKind.Sequential)]
        struct CounterItem { public IntPtr Name; public CounterValue Counter; }

        [DllImport("pdh.dll", ExactSpelling = true)] static extern uint PdhOpenQueryW(IntPtr source, UIntPtr user, out IntPtr query);
        [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern uint PdhAddEnglishCounterW(IntPtr query, string path, UIntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", ExactSpelling = true)]
        static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr output);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);

        readonly object sync = new object();
        IntPtr query, counter;
        bool sampled, disposed;
        DateTime retryAfter;
        string selected;

        public GpuReading Sample()
        {
            lock (sync)
            {
                if (disposed) return new GpuReading();
                var engines = new GpuEngines();
                if (DateTime.UtcNow >= retryAfter)
                {
                    if (query == IntPtr.Zero && PdhOpenQueryW(IntPtr.Zero, UIntPtr.Zero, out query) == 0)
                        if (PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", UIntPtr.Zero, out counter) != 0)
                            CloseQuery();
                    if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0)
                    {
                        CloseQuery();
                        retryAfter = DateTime.UtcNow.AddSeconds(15);
                    }
                    else
                    {
                        if (sampled) ReadCounters(engines);
                        sampled = true;
                    }
                }
                var result = engines.Select(GraphicsTemperature.ReadAdapters(), selected);
                selected = result.Key;
                return result;
            }
        }

        void ReadCounters(GpuEngines engines)
        {
            const uint moreData = 0x800007D2, formatDouble = 0x200;
            uint bytes = 0, count;
            if (PdhGetFormattedCounterArrayW(counter, formatDouble, ref bytes, out count, IntPtr.Zero) != moreData ||
                bytes == 0 || bytes > Int32.MaxValue) return;
            IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (PdhGetFormattedCounterArrayW(counter, formatDouble, ref bytes, out count, buffer) != 0) return;
                int stride = Marshal.SizeOf(typeof(CounterItem));
                if (count > bytes / stride) return;
                for (int i = 0; i < count; i++)
                {
                    var item = (CounterItem)Marshal.PtrToStructure(IntPtr.Add(buffer, i * stride), typeof(CounterItem));
                    if (item.Counter.Status <= 1) engines.Add(Marshal.PtrToStringUni(item.Name), item.Counter.Value);
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        void CloseQuery()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = counter = IntPtr.Zero;
            sampled = false;
        }

        public void Dispose()
        {
            lock (sync) { disposed = true; CloseQuery(); }
        }
    }
}
