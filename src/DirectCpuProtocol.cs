using System;

namespace HaloDesk
{
    // The sensor service only sends one fixed-size reading to each connected client.
    internal static class DirectCpuProtocol
    {
        internal const string PipeName = "HaloDesk.CpuTemperature.v1";
        internal const int FrameSize = 16;
        private const uint Signature = 0x31555043; // CPU1 on Windows

        internal static byte[] Encode(double? value, DateTime sampledUtc)
        {
            var frame = new byte[FrameSize];
            Buffer.BlockCopy(BitConverter.GetBytes(Signature), 0, frame, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(sampledUtc.Ticks), 0, frame, 4, 8);
            int milliCelsius = value.HasValue && value > 0 && value < 180 ? (int)Math.Round(value.Value * 1000) : -1;
            Buffer.BlockCopy(BitConverter.GetBytes(milliCelsius), 0, frame, 12, 4);
            return frame;
        }

        internal static double? Decode(byte[] frame, DateTime nowUtc)
        {
            if (frame.Length != FrameSize || BitConverter.ToUInt32(frame, 0) != Signature) return null;
            long time = BitConverter.ToInt64(frame, 4);
            if (time < nowUtc.Ticks - 15 * TimeSpan.TicksPerSecond || time > nowUtc.Ticks + TimeSpan.TicksPerSecond) return null;
            int milliCelsius = BitConverter.ToInt32(frame, 12);
            return milliCelsius > 0 && milliCelsius < 180000 ? milliCelsius / 1000.0 : (double?)null;
        }
    }
}
