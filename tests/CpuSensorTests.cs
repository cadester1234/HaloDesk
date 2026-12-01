using System;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace HaloDesk
{
    internal static class CpuSensorTests
    {
        static void Expect(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
            Console.WriteLine("PASS " + description);
        }

        static void Label(MemoryMappedViewAccessor view, int offset, string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value + "\0");
            view.WriteArray(offset, bytes, 0, bytes.Length);
        }

        static void HwTemp(MemoryMappedViewAccessor view, int i, uint device, string label, double value, string unit)
        {
            int record = 900 + 460 * i;
            view.Write(record, (uint)1);
            view.Write(record + 4, device);
            Label(view, record + 12, label);
            Label(view, record + 268, unit);
            view.Write(record + 284, value);
        }

        internal static void Run()
        {
            using (var map = MemoryMappedFile.CreateNew(null, 8192))
            using (var view = map.CreateViewAccessor())
            {
                view.Write(1536, 2U);
                view.Write(1540, 1U);
                view.Write(1544, 36f);
                view.Write(1548, 54f);
                Expect(CpuSensors.ReadCoreTemp(view) == 54, "Core Temp selects hottest reported core.");
                view.Write(2684, (byte)1);
                view.Write(1548, 131f);
                Expect(CpuSensors.ReadCoreTemp(view) == 55, "Core Temp Fahrenheit converted to Celsius.");
                view.Write(2685, (byte)1);
                Expect(!CpuSensors.ReadCoreTemp(view).HasValue, "A distance to TjMax never appears as an absolute temperature.");
                view.Write(2685, (byte)0);
                view.Write(1540, 512U);
                Expect(!CpuSensors.ReadCoreTemp(view).HasValue, "Invalid Core Temp layout ignored.");
            }
            using (var map = MemoryMappedFile.CreateNew(null, 8192))
            using (var view = map.CreateViewAccessor())
            {
                view.Write(0, 0x53695748U);
                view.Write(4, 2U);
                view.Write(8, 1U);
                view.Write(12, (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds);
                view.Write(20, 64U); view.Write(24, 392U); view.Write(28, 2U);
                view.Write(32, 900U); view.Write(36, 460U); view.Write(40, 4U); view.Write(44, 2000U);
                Label(view, 64 + 8, "CPU [#0]: Model: DTS");
                Label(view, 64 + 392 + 8, "GPU [#0]: Model");
                HwTemp(view, 0, 0, "Core Distance to TjMAX", 101, "C");
                HwTemp(view, 1, 0, "Core Max", 68, "C");
                HwTemp(view, 2, 0, "CPU Package", 131, "F");
                HwTemp(view, 3, 1, "CPU Package", 149, "C");
                Expect(CpuSensors.ReadHwinfo(view) == 55, "HWiNFO CPU package preferred and normalized despite GPU/relative fields.");
                view.Write(40, UInt32.MaxValue);
                Expect(!CpuSensors.ReadHwinfo(view).HasValue, "Oversize HWiNFO layout ignored.");
                view.Write(40, 4U);
                view.Write(12, 1L);
                Expect(!CpuSensors.ReadHwinfo(view).HasValue, "Stale HWiNFO poll ignored.");
                view.Write(0, 0x44414544U);
                Expect(!CpuSensors.ReadHwinfo(view).HasValue, "Inactive HWiNFO producer ignored.");
            }
        }
    }
}
