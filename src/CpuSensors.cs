using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security;
using System.Text;

namespace HaloDesk
{
    internal static class CpuSensors
    {
        // Shared exports belong to the running monitor. Open read-only, then close after
        // each sample so ending a monitor immediately removes its data.
        internal static double? Read(out string source)
        {
            double? result = ReadMap("CoreTempMappingObjectEx", ReadCoreTemp)
                ?? ReadMap(@"Global\CoreTempMappingObjectEx", ReadCoreTemp)
                ?? ReadMap("CoreTempMappingObject", ReadCoreTemp)
                ?? ReadMap(@"Global\CoreTempMappingObject", ReadCoreTemp);
            if (result.HasValue) { source = "Core Temp (hottest core)"; return result; }
            result = ReadMap(@"Global\HWiNFO_SENS_SM2", ReadHwinfo);
            source = result.HasValue ? "HWiNFO" : "";
            return result;
        }

        private static double? ReadMap(string name, Func<MemoryMappedViewAccessor, double?> reader)
        {
            try
            {
                using (var map = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read))
                using (var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read))
                    return reader(view);
            }
            catch (FileNotFoundException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (SecurityException) { return null; }
        }

        // Core Temp's documented CoreTempSharedDataEx prefix. Values are floats and
        // layout is unchanged between the 32-bit and 64-bit producer.
        // https://www.alcpu.com/CoreTemp/developers.html
        internal static double? ReadCoreTemp(MemoryMappedViewAccessor view)
        {
            const int junctionLimits = 1024, coreCount = 1536, socketCount = 1540, temperatures = 1544;
            const int fahrenheit = 2684, distanceToMax = 2685;
            if (view.Capacity <= distanceToMax) return null;
            uint cores = view.ReadUInt32(coreCount), sockets = view.ReadUInt32(socketCount);
            long count = (long)cores * sockets;
            if (cores > 256 || sockets > 128 || count < 1 || count > 256) return null;
            bool isDistance = view.ReadByte(distanceToMax) != 0;
            bool inFahrenheit = view.ReadByte(fahrenheit) != 0;
            double? hottest = null;
            for (int i = 0; i < count; i++)
            {
                double value = view.ReadSingle(temperatures + 4 * i);
                if (isDistance)
                {
                    // Core Temp indexes TjMax by socket, and temperatures by socket then core.
                    double limit = view.ReadUInt32(junctionLimits + 4L * (i / cores));
                    if (inFahrenheit)
                    {
                        limit = (limit - 32) / 1.8;
                        value /= 1.8; // A temperature difference has no 32-degree offset.
                    }
                    // Older producers sometimes supplied a Celsius TjMax even in Fahrenheit mode.
                    if (limit < 55 || limit > 150 || value < 0) continue;
                    value = limit - value;
                }
                else if (inFahrenheit) value = (value - 32) / 1.8;
                if (Valid(value) && (!hottest.HasValue || value > hottest.Value)) hottest = value;
            }
            return hottest;
        }

        // HWiNFO's packed hwisenssm2.h interface. Newer layouts append fields to
        // each record, so use the published strides and original-language labels.
        internal static double? ReadHwinfo(MemoryMappedViewAccessor view)
        {
            const uint active = 0x53695748; // bytes H W i S
            if (view.Capacity < 44 || view.ReadUInt32(0) != active) return null;
            uint version = view.ReadUInt32(4);
            if (version != 1 && version != 2) return null;
            long poll = view.ReadInt64(12);
            double seconds = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            double tolerance = view.ReadUInt32(8) >= 1 && view.Capacity >= 48
                ? Math.Max(60, 3.0 * Math.Min(600000U, view.ReadUInt32(44)) / 1000) : 60;
            if (Math.Abs(seconds - poll) > tolerance) return null;

            uint sensorStart = view.ReadUInt32(20), sensorStride = view.ReadUInt32(24), sensors = view.ReadUInt32(28);
            uint valueStart = view.ReadUInt32(32), valueStride = view.ReadUInt32(36), values = view.ReadUInt32(40);
            if (!ValidSection(sensorStart, sensorStride, sensors, 264, 4096, view.Capacity)
                || !ValidSection(valueStart, valueStride, values, 316, 32768, view.Capacity)) return null;
            var cpuGroups = new bool[sensors];
            for (int i = 0; i < sensors; i++)
            {
                string device = TextAt(view, sensorStart + (long)i * sensorStride + 8, 128);
                cpuGroups[i] = device.StartsWith("CPU [#", StringComparison.OrdinalIgnoreCase);
            }
            int bestRank = 0;
            double? best = null;
            for (int i = 0; i < values; i++)
            {
                long record = valueStart + (long)i * valueStride;
                if (view.ReadUInt32(record) != 1) continue; // SENSOR_TYPE_TEMP
                uint group = view.ReadUInt32(record + 4);
                if (group >= sensors || !cpuGroups[group]) continue;
                int rank = Rank(TextAt(view, record + 12, 128));
                if (rank == 0 || rank < bestRank) continue;
                string unit = TextAt(view, record + 268, 16).Trim();
                double celsius = view.ReadDouble(record + 284);
                if (unit.EndsWith("F", StringComparison.OrdinalIgnoreCase)) celsius = (celsius - 32) / 1.8;
                else if (!unit.EndsWith("C", StringComparison.OrdinalIgnoreCase)) continue;
                if (Valid(celsius) && (rank > bestRank || !best.HasValue || celsius > best.Value))
                {
                    bestRank = rank;
                    best = celsius;
                }
            }
            // Discard a sample if the producer finished a new poll or closed while reading.
            return view.ReadInt64(12) == poll && view.ReadUInt32(0) == active ? best : null;
        }

        private static bool ValidSection(uint start, uint stride, uint count, uint minimumStride, uint limit, long capacity)
        {
            return start >= 44 && count <= limit && stride >= minimumStride
                && start + (long)stride * count <= capacity;
        }

        private static string TextAt(MemoryMappedViewAccessor view, long pos, int size)
        {
            var bytes = new byte[size];
            view.ReadArray(pos, bytes, 0, size);
            int end = Array.IndexOf(bytes, (byte)0);
            return Encoding.Default.GetString(bytes, 0, end < 0 ? size : end);
        }

        internal static int Rank(string label)
        {
            string name = label.Trim().ToLowerInvariant();
            if (name.Contains("distance") || name.Contains("limit") || name.Contains("tjmax")
                || name.Contains("critical") || name.Contains("throttl") || name.Contains("vrm")
                || name.Contains("gt core") || name.Contains("gpu") || name.Contains("uncore")) return 0;
            if (name == "cpu package" || name == "cpu package (tsi)" || name == "cpu (tdie)"
                || name == "cpu (tctl/tdie)" || name == "core (tctl/tdie)" || name == "core (tdie)"
                || name == "cpu die (average)" || name == "cpu die" || name == "package") return 3;
            if (name.Contains("ccd") || name.Contains("tctl") || name.Contains("tdie") || name.Contains("core max")
                || name.Contains("core average") || name.Contains("cores average")) return 2;
            uint socket;
            bool numberedCpu = name.StartsWith("cpu ", StringComparison.Ordinal) && UInt32.TryParse(name.Substring(4), out socket);
            return name.Contains("core") || name == "cpu" || numberedCpu ? 1 : 0;
        }

        private static bool Valid(double value) { return value > 0 && value < 180; }
    }
}
