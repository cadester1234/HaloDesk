using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;

namespace HaloDesk.Sensors
{
    internal sealed class DirectCpuService : ServiceBase
    {
        private readonly ManualResetEvent stopping = new ManualResetEvent(false);
        private Thread worker;
        private DirectCpuReader reader;
        private double? lastValue;
        private DateTime sampledUtc;
        private long retryAt;

        internal DirectCpuService()
        {
            ServiceName = "HaloDeskCpuSensor";
            CanShutdown = true;
            AutoLog = false;
        }

        [DllImport("kernel32.dll")]
        private static extern bool SetDefaultDllDirectories(uint flags);

        public static void Main()
        {
            // Only the protected installation directory and System32 supply native DLLs.
            if (!SetDefaultDllDirectories(0x200 | 0x800)) return;
            Environment.CurrentDirectory = Environment.SystemDirectory;
            using (var service = new DirectCpuService()) Run(service);
        }

        protected override void OnStart(string[] args)
        {
            if (worker != null && worker.IsAlive) throw new InvalidOperationException("CPU reader is still stopping.");
            stopping.Reset();
            worker = new Thread(Serve) { IsBackground = true, Name = "HaloDesk CPU temperature" };
            worker.Start();
        }

        protected override void OnStop()
        {
            stopping.Set();
            if (worker != null) worker.Join(2500);
        }

        protected override void OnShutdown() { OnStop(); }

        internal static PipeSecurity ReaderSecurity()
        {
            var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
            var acl = new PipeSecurity();
            acl.SetOwner(system);
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AnonymousSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            acl.AddAccessRule(new PipeAccessRule(system, PipeAccessRights.FullControl, AccessControlType.Allow));
            acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null),
                PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
            return acl;
        }

        private void Serve()
        {
            var security = ReaderSecurity();
            try
            {
                while (!stopping.WaitOne(0))
                {
                    try
                    {
                        using (var pipe = new NamedPipeServerStream(DirectCpuProtocol.PipeName, PipeDirection.Out, 1,
                            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 256, security))
                        {
                            var connection = pipe.BeginWaitForConnection(null, null);
                            using (var ready = connection.AsyncWaitHandle)
                            {
                                var waits = new WaitHandle[] { stopping, ready };
                                int signaled = WaitHandle.WaitAny(waits, reader == null ? Timeout.Infinite : 30000);
                                if (signaled == WaitHandle.WaitTimeout)
                                {
                                    // Release hardware handles while no HaloDesk needs readings.
                                    ReleaseReader();
                                    signaled = WaitHandle.WaitAny(waits);
                                }
                                if (signaled == 0) return;
                                pipe.EndWaitForConnection(connection);
                            }
                            byte[] frame = GetReading();
                            // One small frame fits in the outbound pipe buffer. Closing the
                            // handle lets the reader drain it without waiting for an acknowledgement.
                            pipe.Write(frame, 0, frame.Length);
                        }
                    }
                    catch (IOException) { stopping.WaitOne(250); }
                    catch (UnauthorizedAccessException) { stopping.WaitOne(2000); }
                    catch (SecurityException) { stopping.WaitOne(2000); }
                }
            }
            finally { ReleaseReader(); }
        }

        private byte[] GetReading()
        {
            if (Stopwatch.GetTimestamp() >= retryAt)
            {
                try
                {
                    if (reader == null) reader = new DirectCpuReader();
                    lastValue = reader.Sample();
                }
                catch (Exception) { lastValue = null; }
                sampledUtc = DateTime.UtcNow;
                if (!lastValue.HasValue) ReleaseReader();
                retryAt = Stopwatch.GetTimestamp() + (lastValue.HasValue ? 3L : 15L) * Stopwatch.Frequency;
            }
            return DirectCpuProtocol.Encode(lastValue, sampledUtc);
        }

        private void ReleaseReader()
        {
            if (reader != null)
            {
                try { reader.Dispose(); }
                catch (Exception) { }
                reader = null;
            }
            lastValue = null;
            retryAt = 0;
        }
    }
}
