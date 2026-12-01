using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace HaloDesk
{
    internal static class SmokeTest
    {
        [StructLayout(LayoutKind.Sequential)]
        struct NativePoint { public int X, Y; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(IntPtr desktop);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetStyle(IntPtr window, int index);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativePoint point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr previous, string cls, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        [STAThread]
        public static int Main()
        {
            string unique = "HaloDesk-test-" + Guid.NewGuid().ToString("N");
            string directory = Path.Combine(Path.GetTempPath(), unique);
            string settingsPath = Path.Combine(directory, "settings.json");
            var desktop = CreateDesktopW(unique, IntPtr.Zero, IntPtr.Zero, 0, 0x01FF, IntPtr.Zero);
            if (desktop == IntPtr.Zero)
            {
                Console.Error.WriteLine("Private desktop creation failed: " + new Win32Exception().Message);
                return 1;
            }
            try
            {
                Exception failure = null;
                var thread = new Thread((ThreadStart)delegate
                {
                    try
                    {
                        if (!SetThreadDesktop(desktop)) throw new Win32Exception();
                        Exercise(settingsPath);
                    }
                    catch (Exception ex) { failure = ex; }
                });
                thread.IsBackground = true;
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                if (!thread.Join(TimeSpan.FromSeconds(30))) throw new TimeoutException("Desktop tests exceeded 30 seconds.");
                if (failure != null) throw new InvalidOperationException("Desktop tests failed", failure);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                CloseDesktop(desktop);
                if (Directory.Exists(directory))
                {
                    foreach (string path in new[] { settingsPath, settingsPath + ".fresh" })
                        foreach (string suffix in new[] { "", ".tmp", ".bak" }) File.Delete(path + suffix);
                    Directory.Delete(directory);
                }
            }
        }

        private static void Exercise(string path)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var area = SystemParameters.WorkArea;
            var store = new SettingsStore(path);
            var config = SettingsStore.Defaults(area);
            foreach (WidgetSettings item in config.Widgets) item.Enabled = item.Id == "clock";
            WidgetSettings original = config.Widgets.Single(w => w.Id == "clock");
            original.X = area.Left + 18;
            original.Y = area.Top + 18;
            original.Width = 212;
            original.Height = 96;
            store.Save(config);

            var fixture = new Window {
                Title = "Smoke test fullscreen surface", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = 0, Top = 0,
                Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight,
                ShowInTaskbar = false, Background = Brushes.DarkBlue
            };
            fixture.Show();
            Drain();
            var fullscreenHandle = new WindowInteropHelper(fixture).Handle;

            try
            {
                using (var host = new AppHost(app, path))
                {
                    host.Start();
                    Drain();
                    var clock = VisibleWidgets(app).Single();
                    var hwnd = new WindowInteropHelper(clock).Handle;
                    Require(clock.Title.EndsWith("Clock"), "Only the enabled clock is visible on launch");
                    RequireStyle(hwnd, 0x080800A8, true, "Locked window is layered, click-through, topmost, nonactivating and tool-only");
                    Require(IsAbove(hwnd, fullscreenHandle), "Clock is above the borderless fullscreen fixture in native z-order");
                    var center = CenterOf(clock);
                    Require(GetAncestor(WindowFromPoint(center), 2) == fullscreenHandle, "Windows hit testing passes the locked clock through to fullscreen content");

                    var shortcut = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, "HaloDesk shortcuts");
                    uint pid;
                    GetWindowThreadProcessId(shortcut, out pid);
                    Require(shortcut != IntPtr.Zero && pid == Process.GetCurrentProcess().Id,
                            "Global shortcuts have a test-owned native message window");
                    VerifyRegistered(0x20);
                    VerifyRegistered(0x4F);
                    SendShortcut(shortcut, 2101, 0x20);
                    Drain();
                    var studio = app.Windows.OfType<Studio>().Single(w => w.IsVisible);
                    // Keep the tested point clear of the customization window, including on narrow monitors.
                    studio.Left = area.Right + 20;
                    Drain();
                    RequireStyle(hwnd, 0x20, false, "The editor makes the card interactive");
                    Require(GetAncestor(WindowFromPoint(center), 2) == hwnd, "Windows hit testing targets the editable card");
                    VerifyNativeMove(clock);

                    Click(Find<Button>(studio, "Edit Clock"));
                    Find<Slider>(studio, "Widget opacity, percent").Value = 43;
                    Click(Find<Button>(studio, "Panel color #293644"));
                    Click(Find<Button>(studio, "Text color #EBC6DC"));
                    var width = Find<TextBox>(studio, "Widget width");
                    width.Text = "235";
                    width.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, width, studio) {
                        RoutedEvent = Keyboard.LostKeyboardFocusEvent
                    });
                    Require(clock.Width == 235, "Studio width changes resize the live card");
                    var memoryToggle = Find<CheckBox>(studio, "Enable Memory");
                    memoryToggle.IsChecked = true;
                    Click(memoryToggle);
                    Drain();
                    Require(VisibleWidgets(app).Count == 2, "The widget toggle enables Memory");

                    var hide = Find<Button>(studio, "Show or hide all widgets");
                    Click(hide);
                    Drain();
                    Require(VisibleWidgets(app).Count == 0 && studio.IsVisible, "The editor hides the overlay while remaining accessible");
                    Click(hide);
                    Drain();
                    Require(VisibleWidgets(app).Count == 2, "The editor restores the same two widgets");

                    SendShortcut(shortcut, 2101, 0x20);
                    Drain();
                    RequireStyle(hwnd, 0x20, true, "Closing the editor restores click-through");
                    SendShortcut(shortcut, 2102, 0x4F);
                    Drain();
                    Require(VisibleWidgets(app).Count == 0, "Quick hide removes all cards");
                }

                var saved = store.Load(area);
                var restored = saved.Widgets.Single(w => w.Id == "clock");
                Require(!saved.Visible && saved.Widgets.Count(w => w.Enabled) == 2, "Saved overlay visibility is independent of per-widget toggles");
                Require(restored.X == original.X && restored.Y == original.Y && restored.Width == 235 &&
                        restored.Height == original.Height && Math.Abs(restored.Opacity - .43) < .001,
                        "Layout, edited size and opacity survive hide/show and shutdown");
                Require(restored.Background == "#293644" && restored.Foreground == "#EBC6DC", "Per-widget panel and text colors are saved");

                using (var restarted = new AppHost(app, path))
                {
                    restarted.Start();
                    Drain();
                    Require(VisibleWidgets(app).Count == 0, "The app restarts hidden");
                    restarted.ToggleVisibility();
                    Drain();
                    var clock = VisibleWidgets(app).Single(w => w.Title.EndsWith("Clock"));
                    Require(VisibleWidgets(app).Count == 2 && clock.Left == original.X && clock.Top == original.Y,
                            "Quick show after restart restores the saved arrangement");
                }
                fixture.Close();
                bool exitRan = false;
                using (var fresh = new AppHost(app, path + ".fresh"))
                {
                    app.Exit += delegate { fresh.Dispose(); exitRan = true; };
                    fresh.Start();
                    Drain();
                    Require(app.Windows.OfType<Studio>().Any(w => w.IsVisible), "First launch opens the studio");
                    Require(VisibleWidgets(app).Count > 0, "First launch shows the default widgets");
                    app.Dispatcher.BeginInvoke(new Action(app.Shutdown));
                    app.Run();
                }
                Require(exitRan && File.Exists(path + ".fresh"), "Application shutdown disposes the host and saves first-launch settings");
            }
            finally
            {
                if (!app.Dispatcher.HasShutdownStarted && !app.Dispatcher.HasShutdownFinished)
                {
                    if (fixture.IsVisible) fixture.Close();
                    app.Shutdown();
                }
            }
        }

        private static void VerifyNativeMove(WidgetWindow clock)
        {
            var hwnd = new WindowInteropHelper(clock).Handle;
            var transform = PresentationSource.FromVisual(clock).CompositionTarget;
            var original = clock.PointToScreen(new Point(0, 0));
            var target = new Point(original.X + 42, original.Y + 23);
            // Use the same physical-pixel move method as a captured widget drag, restricted to our card.
            if (!SetWindowPos(hwnd, IntPtr.Zero, (int)target.X, (int)target.Y, 0, 0, 0x0015))
                throw new InvalidOperationException("Native card move failed.");
            Drain();
            var expected = transform.TransformFromDevice.Transform(target);
            Require(Math.Abs(clock.Left - expected.X) < 1 && Math.Abs(clock.Top - expected.Y) < 1,
                    "Native card moves update WPF coordinates used when finishing a drag");
            if (!SetWindowPos(hwnd, IntPtr.Zero, (int)original.X, (int)original.Y, 0, 0, 0x0015))
                throw new InvalidOperationException("Native card restoration failed.");
            Drain();
        }

        private static List<WidgetWindow> VisibleWidgets(Application app)
        {
            return app.Windows.OfType<WidgetWindow>().Where(w => w.IsVisible).ToList();
        }

        private static T Find<T>(DependencyObject node, string name) where T : DependencyObject
        {
            var control = Walk(node).OfType<T>().FirstOrDefault(e => AutomationProperties.GetName(e) == name);
            if (control == null) throw new InvalidOperationException("Studio control missing: " + name);
            return control;
        }

        private static IEnumerable<DependencyObject> Walk(DependencyObject node)
        {
            yield return node;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in Walk(VisualTreeHelper.GetChild(node, i))) yield return child;
        }

        private static void Click(ButtonBase button)
        {
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        }

        private static void VerifyRegistered(uint key)
        {
            const int probe = 0x3271;
            if (RegisterHotKey(IntPtr.Zero, probe, 0x4003, key))
            {
                UnregisterHotKey(IntPtr.Zero, probe);
                throw new InvalidOperationException("The expected shortcut was available for duplicate registration.");
            }
            Require(Marshal.GetLastWin32Error() == 1409, "Windows confirmed the Ctrl+Alt shortcut registration for key 0x" + key.ToString("X2"));
        }

        private static void SendShortcut(IntPtr target, int id, int key)
        {
            // Deliver WM_HOTKEY to our own verified window without synthesizing desktop keyboard input.
            SendMessage(target, 0x0312, new IntPtr(id), new IntPtr((key << 16) | 3));
        }

        private static NativePoint CenterOf(Window window)
        {
            var p = window.PointToScreen(new Point(window.ActualWidth / 2, window.ActualHeight / 2));
            return new NativePoint { X = (int)p.X, Y = (int)p.Y };
        }

        private static bool IsAbove(IntPtr handle, IntPtr below)
        {
            // GW_HWNDNEXT visits windows below the current window in the same desktop's z-order.
            for (int i = 0; handle != IntPtr.Zero && i < 1000; i++)
            {
                if (handle == below) return true;
                handle = GetWindow(handle, 2);
            }
            return false;
        }

        private static void RequireStyle(IntPtr window, int mask, bool set, string message)
        {
            int masked = GetStyle(window, -20) & mask;
            Require(masked == (set ? mask : 0), message);
        }

        private static void Drain()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(140) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void Require(bool test, string message)
        {
            if (!test) throw new InvalidOperationException(message);
            Console.WriteLine("PASS  " + message);
        }
    }
}
