using System;

namespace HaloDesk
{
    internal static class DirectCpuProtocolTests
    {
        internal static void Run(Action<bool, string> require)
        {
            DateTime now = DateTime.UtcNow;
            var frame = DirectCpuProtocol.Encode(47.125, now);
            require(DirectCpuProtocol.Decode(frame, now) == 47.125, "Local sensor protocol preserves a fresh package reading");
            require(DirectCpuProtocol.Decode(DirectCpuProtocol.Encode(null, now), now) == null &&
                    DirectCpuProtocol.Decode(DirectCpuProtocol.Encode(Double.NaN, now), now) == null,
                    "The service can report unavailable hardware without inventing a temperature");
            require(DirectCpuProtocol.Decode(frame, now.AddMinutes(1)) == null &&
                    DirectCpuProtocol.Decode(frame, now.AddMinutes(-1)) == null,
                    "Sensor client rejects stale and future readings");
            frame[0] = 0;
            require(DirectCpuProtocol.Decode(frame, now) == null &&
                    DirectCpuProtocol.Decode(new byte[0], now) == null,
                    "Sensor client rejects invalid protocol signatures and incomplete frames");
        }
    }
}
