using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security;
using System.Security.Principal;

namespace HaloDesk
{
    internal static class DirectCpuTemperature
    {
        // This is called by the background sensor worker, never the WPF dispatcher.
        internal static double? Read()
        {
            var deadline = Stopwatch.StartNew();
            try
            {
                using (var pipe = new NamedPipeClientStream(".", DirectCpuProtocol.PipeName, PipeDirection.In,
                    PipeOptions.Asynchronous, TokenImpersonationLevel.Anonymous))
                {
                    pipe.Connect(75);
                    var owner = (SecurityIdentifier)pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
                    if (!owner.IsWellKnown(WellKnownSidType.LocalSystemSid)) return null;
                    var frame = new byte[DirectCpuProtocol.FrameSize];
                    int filled = 0;
                    while (filled < frame.Length)
                    {
                        int remaining = 1200 - (int)deadline.ElapsedMilliseconds;
                        if (remaining <= 0) return null;
                        var read = pipe.ReadAsync(frame, filled, frame.Length - filled);
                        if (!read.Wait(remaining) || read.Result == 0) return null;
                        filled += read.Result;
                    }
                    return DirectCpuProtocol.Decode(frame, DateTime.UtcNow);
                }
            }
            catch (TimeoutException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
            catch (InvalidOperationException) { }
            catch (AggregateException) { } // The local service may stop during an async read.
            return null;
        }
    }
}
