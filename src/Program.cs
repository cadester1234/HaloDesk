using System;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows;

namespace HaloDesk
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            string instance = @"Local\HaloDesk.Studio." + WindowsIdentity.GetCurrent().User.Value;
            bool first;
            using (var request = new EventWaitHandle(false, EventResetMode.AutoReset, instance, out first))
            {
                if (!first) { request.Set(); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HaloDesk");
                using (var host = new AppHost(app, Path.Combine(folder, "settings.json")))
                {
                    var listener = ThreadPool.RegisterWaitForSingleObject(request, delegate {
                        if (!app.Dispatcher.HasShutdownStarted)
                            app.Dispatcher.BeginInvoke(new Action(host.OpenEditor));
                    }, null, Timeout.Infinite, false);
                    try
                    {
                        app.Startup += delegate { host.Start(); };
                        app.SessionEnding += delegate { host.Dispose(); };
                        app.Exit += delegate { host.Dispose(); };
                        app.Run();
                    }
                    finally { listener.Unregister(null); }
                }
            }
        }
    }
}
