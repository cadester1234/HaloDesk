using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace HaloDesk
{
    // All timestamps are raw QueryPerformanceCounter ticks from the target's presents.
    internal sealed class FpsFrames
    {
        private sealed class Chain
        {
            internal readonly Queue<long> Times = new Queue<long>();
            internal long Last;
        }

        private readonly Dictionary<ulong, Chain> chains = new Dictionary<ulong, Chain>();
        private readonly int target;
        private readonly long frequency;
        private int columns, pidColumn, chainColumn, timeColumn;

        internal FpsFrames(int target, long frequency)
        {
            this.target = target;
            this.frequency = frequency;
        }

        internal void Accept(string line)
        {
            if (String.IsNullOrEmpty(line)) return;
            var fields = line.Split(',');
            if (fields[0] == "Application") {
                pidColumn = Array.IndexOf(fields, "ProcessID");
                chainColumn = Array.IndexOf(fields, "SwapChainAddress");
                timeColumn = Array.IndexOf(fields, "QPCTime");
                columns = Math.Min(pidColumn, Math.Min(chainColumn, timeColumn)) > 0 ? fields.Length : 0;
                return;
            }
            if (columns == 0 || fields.Length < columns) return;
            // Intel's CSV writer emits the first field (the executable name) unquoted.
            // Read the numeric fields from the right so names containing commas also work.
            int extra = fields.Length - columns;
            int pid;
            long stamp;
            ulong address;
            string chainText = fields[extra + chainColumn];
            if (!Int32.TryParse(fields[extra + pidColumn], NumberStyles.None, CultureInfo.InvariantCulture, out pid) || pid != target ||
                !chainText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                !UInt64.TryParse(chainText.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out address) ||
                !Int64.TryParse(fields[extra + timeColumn], NumberStyles.None, CultureInfo.InvariantCulture, out stamp) || stamp <= 0) return;

            Chain chain;
            if (!chains.TryGetValue(address, out chain)) {
                if (chains.Count >= 64) {
                    ulong oldest = 0;
                    long last = Int64.MaxValue;
                    foreach (var pair in chains) {
                        if (pair.Value.Last < last) { oldest = pair.Key; last = pair.Value.Last; }
                    }
                    chains.Remove(oldest);
                }
                chain = new Chain();
                chains.Add(address, chain);
            }
            if (stamp <= chain.Last) return;
            if (stamp - chain.Last > frequency * 2) chain.Times.Clear();
            chain.Times.Enqueue(stamp);
            chain.Last = stamp;
            while (chain.Times.Count > 2 && (stamp - chain.Times.Peek() > frequency || chain.Times.Count > 8192))
                chain.Times.Dequeue();
        }

        internal double? Read(long now)
        {
            Chain best = null;
            long latest = 0;
            foreach (var chain in chains.Values) latest = Math.Max(latest, chain.Last);
            foreach (var chain in chains.Values) {
                if (chain.Times.Count < 2 || chain.Last > now || now - chain.Last > frequency * 2 || latest - chain.Last > frequency) continue;
                if (best == null || chain.Times.Count > best.Times.Count ||
                    (chain.Times.Count == best.Times.Count && chain.Last > best.Last)) best = chain;
            }
            if (best == null) return null;
            return (best.Times.Count - 1) * (double)frequency / (best.Last - best.Times.Peek());
        }
    }

    internal sealed class FpsMonitor : IDisposable
    {
        private const string HelperFile = "PresentMon-2.6.0-x64.exe";
        private const string Digest = "B2A706BC6AD475749E3B7E3409263AA1E6906D45BDCF993F6DBC0F660188F1AF";
        private readonly object sync = new object();
        private readonly string toolsDirectory;
        private int target;
        private long revision, retryAfter;
        private bool disposed;
        private FpsFrames frames;
        private Thread worker;
        private string status = "No active app", retryStatus;

        public FpsMonitor() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HaloDesk", "Tools", "PresentMon-2.6.0")) { }
        internal FpsMonitor(string toolsDirectory) { this.toolsDirectory = toolsDirectory; }
        public string Status { get { lock (sync) return status; } }

        public double? Sample(int foregroundProcessId)
        {
            lock (sync) {
                if (disposed) return null;
                if (foregroundProcessId <= 0) { SetTarget(0); return null; }
                if (!Environment.Is64BitOperatingSystem) { status = "Requires 64-bit Windows"; return null; }
                SetTarget(foregroundProcessId);
                if (worker == null) {
                    worker = new Thread(Work) { IsBackground = true, Name = "HaloDesk FPS" };
                    worker.Start();
                }
                return frames == null ? null : frames.Read(Stopwatch.GetTimestamp());
            }
        }

        // Called under sync. Invalidate old readings synchronously even if ETW is still closing.
        private void SetTarget(int pid)
        {
            if (target == pid) return;
            target = pid;
            revision++;
            frames = null;
            status = pid == 0 ? "No active app" : "Waiting for frames";
            Monitor.PulseAll(sync);
        }

        public void Stop() { lock (sync) SetTarget(0); }

        private void Work()
        {
            while (true) {
                long version;
                int pid;
                lock (sync) {
                    if (disposed || target == 0) { worker = null; return; }
                    version = revision;
                    pid = target;
                    if (Stopwatch.GetTimestamp() < retryAfter) {
                        status = retryStatus;
                        Monitor.Wait(sync, 1000);
                        continue;
                    }
                    // Avoid starting traces for transient foreground changes while switching apps.
                    Monitor.Wait(sync, 200);
                    if (disposed || revision != version) continue;
                }
                try { Capture(pid, version); }
                catch (Exception) { BackOff(version, "Capture unavailable", 30); }
            }
        }

        private void BackOff(long version, string message, int seconds)
        {
            lock (sync) {
                if (revision != version || disposed) return;
                status = retryStatus = message;
                frames = null;
                retryAfter = Stopwatch.GetTimestamp() + seconds * Stopwatch.Frequency;
            }
        }

        private static ProcessStartInfo StartInfo(string path, string arguments)
        {
            return new ProcessStartInfo(path, arguments) {
                WorkingDirectory = Environment.SystemDirectory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
        }

        private void Capture(int pid, long version)
        {
            using (var helper = OpenHelper(toolsDirectory)) {
                string session = "HaloDesk-" + Guid.NewGuid().ToString("N");
                // The timer also bounds the lifetime of a session if HaloDesk is terminated abruptly.
                string arguments = "--process_id " + pid.ToString(CultureInfo.InvariantCulture) + " --session_name " + session +
                    " --output_stdout --no_console_stats --v1_metrics --qpc_time --no_track_display --no_track_input" +
                    " --no_track_gpu --terminate_on_proc_exit --timed 300 --terminate_after_timed";
                using (var process = new Process { StartInfo = StartInfo(helper.Name, arguments) }) {
                    var result = new FpsFrames(pid, Stopwatch.Frequency);
                    bool denied = false;
                    process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                        lock (sync) { if (frames == result) result.Accept(e.Data); }
                    };
                    process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) {
                        if (e.Data != null && e.Data.IndexOf("access denied", StringComparison.OrdinalIgnoreCase) >= 0)
                            lock (sync) denied = true;
                    };
                    lock (sync) {
                        if (disposed || revision != version) return;
                        frames = result;
                        status = "Waiting for frames";
                    }
                    process.Start();
                    try {
                        process.BeginOutputReadLine();
                        process.BeginErrorReadLine();
                        lock (sync) {
                            while (!disposed && revision == version && !process.HasExited) Monitor.Wait(sync, 500);
                        }
                    }
                    finally {
                        if (!process.HasExited) EndSession(process, helper.Name, session);
                    }
                    // Wait for both async pipe readers to drain before consulting stderr.
                    process.WaitForExit();
                    if (process.ExitCode != 0) {
                        BackOff(version, denied ? "Trace access denied" : "Capture unavailable", denied ? 120 : 30);
                    } else {
                        lock (sync) { if (frames == result) frames = null; }
                    }
                }
            }
        }

        private static void EndSession(Process capture, string path, string session)
        {
            // A switch can arrive before the trace exists. Retry the official session-specific
            // stop command once the child has had a chance to complete startup.
            for (int attempt = 0; attempt < 3 && !capture.HasExited; attempt++) {
                StopTrace(path, session);
                if (capture.WaitForExit(attempt == 0 ? 350 : 1000)) return;
            }
            if (!capture.HasExited) {
                capture.Kill();
                capture.WaitForExit();
                // Even a forced exit between ETW initialization and a stop request
                // must not leave a system trace session behind.
                StopTrace(path, session);
            }
        }

        private static void StopTrace(string path, string session)
        {
            using (var stop = Process.Start(StartInfo(path, "--session_name " + session + " --terminate_existing_session"))) {
                if (!stop.WaitForExit(1000)) stop.Kill();
            }
        }

        internal static FileStream OpenHelper(string directory)
        {
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, HelperFile);
            string license = Path.Combine(directory, "LICENSE.txt");
            if (!File.Exists(license)) InstallResource("HaloDesk.PresentMon.LICENSE.txt", license);
            if (File.Exists(path)) {
                var existing = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (MatchesRelease(existing)) return existing;
                existing.Dispose();
            }
            InstallResource("HaloDesk.PresentMon.exe", path);
            var verified = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (MatchesRelease(verified)) return verified;
            verified.Dispose();
            throw new InvalidDataException("Unexpected PresentMon release digest.");
        }

        private static bool MatchesRelease(Stream helper)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(helper)).Replace("-", "") == Digest;
        }

        private static void InstallResource(string name, string path)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var data = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
                    if (data == null) throw new InvalidDataException("Missing PresentMon resource.");
                    using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        data.CopyTo(output);
                }
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally { File.Delete(temporary); }
        }

        public void Dispose()
        {
            Thread thread;
            lock (sync) {
                disposed = true;
                SetTarget(0);
                Monitor.PulseAll(sync);
                thread = worker;
            }
            if (thread != null) thread.Join();
        }
    }
}
