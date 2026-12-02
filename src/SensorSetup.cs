using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace HaloDesk
{
    internal static class SensorSetup
    {
        const string DriverDigest = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";

        internal static bool Supported
        {
            get
            {
                string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ??
                    Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE");
                return Environment.Is64BitOperatingSystem && String.Equals(arch, "AMD64", StringComparison.OrdinalIgnoreCase);
            }
        }

        static bool Registered(string name)
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name))
                return key != null;
        }

        internal static bool Installed { get { return Registered("PawnIO") && Registered("HaloDeskCpuSensor"); } }

        // Only the Studio setup action calls this. Normal widget sampling never starts an installer.
        internal static void Install()
        {
            if (!Supported) throw new InvalidOperationException("Direct sensor setup requires x64 Windows.");
            string directory = Path.Combine(Path.GetTempPath(), "HaloDesk-Sensor-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                if (!Registered("PawnIO"))
                    InstallResource(directory, "PawnIO_setup.exe", "HaloDesk.PawnIOSetup.exe", DriverDigest, false);
                if (!Registered("PawnIO")) throw new InvalidOperationException("The CPU sensor driver was not installed.");
                InstallResource(directory, "HaloDeskCpuSensor.msi", "HaloDesk.CpuSensor.msi", null, true);
                if (!Installed) throw new InvalidOperationException("The CPU sensor service was not installed.");
            }
            finally { try { Directory.Delete(directory); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        static void InstallResource(string directory, string file, string resource, string pinnedDigest, bool msi)
        {
            string path = Path.Combine(directory, file);
            try
            {
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
                {
                    if (source == null) throw new InvalidDataException("This build has no CPU sensor installer.");
                    using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        source.CopyTo(output);
                    source.Position = 0;
                    using (var verify = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (var hash = SHA256.Create())
                    {
                        string expected = pinnedDigest ?? BitConverter.ToString(hash.ComputeHash(source)).Replace("-", "");
                        if (BitConverter.ToString(hash.ComputeHash(verify)).Replace("-", "") != expected)
                            throw new InvalidDataException("The sensor installer failed its integrity check.");
                        string system = Environment.SystemDirectory;
                        var info = new ProcessStartInfo {
                            FileName = msi ? Path.Combine(system, "msiexec.exe") : path,
                            Arguments = msi ? "/i \"" + path + "\" /qb /norestart" : "-install",
                            WorkingDirectory = system, UseShellExecute = true, Verb = "runas"
                        };
                        using (var process = Process.Start(info))
                        {
                            process.WaitForExit();
                            if (process.ExitCode == 1602) throw new Win32Exception(1223);
                            if (process.ExitCode != 0 && process.ExitCode != 3010)
                                throw new InvalidOperationException("Sensor setup returned error " + process.ExitCode + ".");
                        }
                    }
                }
            }
            finally { try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
}
