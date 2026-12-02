using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace HaloDesk
{
    internal sealed class Desktop : IDisposable
    {
        private const int EditId = 2101, VisibilityId = 2102;
        private readonly HwndSource source;
        private readonly Action edit, toggle, foregroundChanged;
        private readonly WinEventCallback onForeground;
        private readonly IntPtr hook;
        private IntPtr lastForegroundWindow;
        private int lastForegroundPid;
        public readonly bool EditRegistered, ToggleRegistered;
        private bool disposed;

        public Desktop(Action edit, Action toggle, Action foregroundChanged)
        {
            this.edit = edit;
            this.toggle = toggle;
            this.foregroundChanged = foregroundChanged;
            RememberForeground(GetForegroundWindow());
            var options = new HwndSourceParameters("HaloDesk shortcuts");
            options.ParentWindow = new IntPtr(-3); // HWND_MESSAGE
            options.WindowStyle = 0;
            source = new HwndSource(options);
            source.AddHook(HandleMessage);
            const uint modifiers = 0x0001 | 0x0002 | 0x4000; // Alt + Ctrl + no repeat
            EditRegistered = RegisterHotKey(source.Handle, EditId, modifiers, 0x20);
            ToggleRegistered = RegisterHotKey(source.Handle, VisibilityId, modifiers, 0x4F);
            onForeground = Foreground;
            hook = SetWinEventHook(3, 3, IntPtr.Zero, onForeground, 0, 0, 2); // EVENT_SYSTEM_FOREGROUND, skip our process
        }

        private IntPtr HandleMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312 && !disposed)
            {
                if (w.ToInt32() == EditId) { handled = true; edit(); }
                if (w.ToInt32() == VisibilityId) { handled = true; toggle(); }
            }
            return IntPtr.Zero;
        }

        private void Foreground(IntPtr handle, uint kind, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            if (disposed) return;
            RememberForeground(hwnd);
            source.Dispatcher.BeginInvoke(foregroundChanged);
        }

        private void RememberForeground(IntPtr hwnd)
        {
            int pid = TargetProcess(hwnd);
            if (pid == 0) return;
            lastForegroundWindow = hwnd;
            lastForegroundPid = pid;
        }

        public Rect PrimaryArea { get { return WorkArea(Forms.Screen.PrimaryScreen); } }

        public Rect WorkArea(Forms.Screen screen)
        {
            var scale = source.CompositionTarget.TransformFromDevice;
            var r = screen.WorkingArea;
            return new Rect(scale.Transform(new Point(r.Left, r.Top)), scale.Transform(new Point(r.Right, r.Bottom)));
        }

        public void FitToScreens(WidgetSettings item)
        {
            var scale = source.CompositionTarget.TransformToDevice;
            var a = scale.Transform(new Point(item.X, item.Y));
            var b = scale.Transform(new Point(item.X + item.Width, item.Y + item.Height));
            var pixels = System.Drawing.Rectangle.FromLTRB((int)a.X, (int)a.Y, (int)b.X, (int)b.Y);
            var area = WorkArea(Forms.Screen.FromRectangle(pixels));
            item.Width = Math.Min(item.Width, area.Width);
            item.Height = Math.Min(item.Height, area.Height);
            item.X = Math.Max(area.Left, Math.Min(area.Right - item.Width, item.X));
            item.Y = Math.Max(area.Top, Math.Min(area.Bottom - item.Height, item.Y));
        }

        public static void Raise(Window window)
        {
            if (!window.IsVisible) return;
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
                SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
        }

        // A foreground app can switch to borderless fullscreen without changing focus.
        // Check native stacking order before touching it, and never activate a widget.
        public static bool ForegroundCoversWidget(System.Collections.Generic.IEnumerable<WidgetWindow> widgets)
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || (GetWindowLongW(foreground, -20) & 8) == 0) return false;
            NativeRect bounds;
            if (!GetWindowRect(foreground, out bounds)) return false;
            var screen = Forms.Screen.FromHandle(foreground).Bounds;
            if (bounds.Left > screen.Left + 1 || bounds.Top > screen.Top + 1 ||
                bounds.Right < screen.Right - 1 || bounds.Bottom < screen.Bottom - 1) return false;
            foreach (Window w in widgets)
            {
                if (!w.IsVisible) continue;
                IntPtr card = new WindowInteropHelper(w).Handle;
                NativeRect rect;
                if (!GetWindowRect(card, out rect) || rect.Left >= bounds.Right || rect.Right <= bounds.Left ||
                    rect.Top >= bounds.Bottom || rect.Bottom <= bounds.Top) continue;
                IntPtr above = GetWindow(card, 3); // GW_HWNDPREV
                for (int i = 0; above != IntPtr.Zero && i < 128; i++)
                {
                    if (above == foreground) return true;
                    above = GetWindow(above, 3);
                }
            }
            return false;
        }

        public IntPtr CurrentForeground()
        {
            var active = GetForegroundWindow();
            if (active != IntPtr.Zero) return active;
            // Windows can report the event before GetForegroundWindow returns a handle.
            return IsWindow(lastForegroundWindow) && TargetProcess(lastForegroundWindow) == lastForegroundPid
                ? lastForegroundWindow : IntPtr.Zero;
        }

        // Ignore Studio and transient notification-area windows so opening the tray
        // keeps the game or application the user was configuring.
        public static int TargetProcess(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return 0;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == GetCurrentProcessId()) return 0;
            var name = new StringBuilder(128);
            GetClassNameW(hwnd, name, name.Capacity);
            switch (name.ToString())
            {
                case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd":
                case "NotifyIconOverflowWindow": case "TopLevelWindowForOverflowXamlIsland":
                    return 0;
            }
            return (int)pid;
        }

        public static string ExecutablePath(int pid)
        {
            const int limitedQuery = 0x1000;
            IntPtr process = OpenProcess(limitedQuery, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                int size = 32768;
                var path = new StringBuilder(size);
                return QueryFullProcessImageNameW(process, 0, path, ref size) ? path.ToString() : null;
            }
            finally { CloseHandle(process); }
        }

        public static void Focus(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero && IsWindow(hwnd)) SetForegroundWindow(hwnd);
        }

        public void Dispose()
        {
            disposed = true;
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            if (EditRegistered) UnregisterHotKey(source.Handle, EditId);
            if (ToggleRegistered) UnregisterHotKey(source.Handle, VisibilityId);
            source.RemoveHook(HandleMessage);
            source.Dispose();
        }

        private delegate void WinEventCallback(IntPtr hook, uint eventId, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern int GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int length);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int process);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern bool QueryFullProcessImageNameW(IntPtr process, int flags, StringBuilder path, ref int length);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventCallback callback, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    }
}
