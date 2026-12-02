using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace HaloDesk
{
    public sealed class WidgetWindow : Window
    {
        private readonly WidgetSettings settings;
        private readonly Action<string> select;
        private readonly Action<string> layoutChanged;
        private readonly CardSurface card;
        private HwndSource source;
        private bool editing;
        private bool moving;
        private bool resizing;
        private NativePoint dragStart;
        private NativeRect startRect;
        private bool moved;

        public WidgetWindow(WidgetSettings settings, Action<string> select, Action<string> layoutChanged)
        {
            this.settings = settings;
            this.select = select;
            this.layoutChanged = layoutChanged;
            Title = "HaloDesk · " + settings.Title;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowActivated = false;
            ShowInTaskbar = false;
            Focusable = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            MinWidth = 160;
            MinHeight = 80;
            MaxWidth = 1600;
            MaxHeight = 1000;
            card = new CardSurface(settings);
            Content = card;
            SourceInitialized += OnSourceInitialized;
            PreviewMouseLeftButtonDown += StartDrag;
            PreviewMouseMove += TrackDrag;
            PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (moving || resizing) { FinishDrag(); e.Handled = true; }
            };
            LostMouseCapture += delegate { FinishDrag(); };
            ApplySettings();
        }

        public void ApplySettings()
        {
            if (!moving && !resizing)
            {
                Left = settings.X;
                Top = settings.Y;
                Width = Math.Max(MinWidth, Math.Min(MaxWidth, settings.Width));
                Height = Math.Max(MinHeight, Math.Min(MaxHeight, settings.Height));
            }
            card.ApplyTheme();
            ApplyInputMode();
        }

        public void SetEditing(bool enabled)
        {
            if (!enabled) FinishDrag();
            editing = enabled;
            Cursor = enabled ? Cursors.SizeAll : null;
            ApplyInputMode();
        }

        public void UpdateData(WidgetData data)
        {
            card.SetData(data);
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            source.AddHook(WindowMessage);
            ApplyInputMode();
        }

        private void ApplyInputMode()
        {
            if (source == null) return;
            // WS_EX_TRANSPARENT on a layered window passes mouse input to other processes too.
            int style = GetWindowLong(source.Handle, -20) | 0x08000000 | 0x80;
            style = editing && settings.Opacity > 0 ? style & ~0x20 : style | 0x20;
            SetWindowLong(source.Handle, -20, style);
        }

        private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x21) // WM_MOUSEACTIVATE
            {
                handled = true;
                return new IntPtr(3); // MA_NOACTIVATE keeps keyboard focus in Studio.
            }
            return IntPtr.Zero;
        }

        private bool AtGrip(Point point)
        {
            return (point.X >= ActualWidth - 24 && point.Y >= ActualHeight - 24)
                || (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        }

        private void StartDrag(object sender, MouseButtonEventArgs e)
        {
            if (!editing || source == null) return;
            if (!GetCursorPos(out dragStart) || !GetWindowRect(source.Handle, out startRect)) return;
            bool onGrip = AtGrip(e.GetPosition(card));
            select(settings.Id);
            if (!editing || !Mouse.Capture(card)) return;
            moving = !onGrip;
            resizing = onGrip;
            moved = false;
            e.Handled = true;
        }

        private void TrackDrag(object sender, MouseEventArgs e)
        {
            if (!editing || source == null) return;
            if (!moving && !resizing)
            {
                Cursor = AtGrip(e.GetPosition(card)) ? Cursors.SizeNWSE : Cursors.SizeAll;
                return;
            }
            NativePoint position;
            if (!GetCursorPos(out position)) return;
            int dx = position.X - dragStart.X;
            int dy = position.Y - dragStart.Y;
            if (!moved && dx == 0 && dy == 0) return;
            moved = true;
            if (moving)
            {
                // Physical screen deltas keep the cursor anchored when it crosses monitor boundaries.
                SetWindowPos(source.Handle, IntPtr.Zero, startRect.Left + dx, startRect.Top + dy,
                    0, 0, 0x0015); // NOSIZE | NOZORDER | NOACTIVATE
            }
            else
            {
                Matrix toDip = source.CompositionTarget.TransformFromDevice;
                Width = Math.Max(MinWidth, Math.Min(MaxWidth, (startRect.Right - startRect.Left + dx) * toDip.M11));
                Height = Math.Max(MinHeight, Math.Min(MaxHeight, (startRect.Bottom - startRect.Top + dy) * toDip.M22));
            }
            e.Handled = true;
        }

        private void FinishDrag()
        {
            if (!moving && !resizing) return;
            moving = resizing = false;
            if (Mouse.Captured == card) Mouse.Capture(null);
            if (!moved) return;
            settings.X = Left;
            settings.Y = Top;
            settings.Width = Width;
            settings.Height = Height;
            moved = false;
            layoutChanged(settings.Id);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int style);
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int w, int h, uint flags);

        private sealed class CardSurface : FrameworkElement
        {
            private Typeface normal, labelFace, valueFace;
            private static readonly Dictionary<string, Geometry> Icons = CreateIcons();
            private readonly WidgetSettings settings;
            private WidgetData data;
            private Brush surface, ink, secondary, track, edge;

            public CardSurface(WidgetSettings settings)
            {
                this.settings = settings;
                Focusable = false;
                ClipToBounds = true;
                TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            }

            public void SetData(WidgetData value)
            {
                data = value;
                if (IsVisible) InvalidateVisual();
            }

            public void ApplyTheme()
            {
                Color primary = ParseColor(settings.Foreground, Color.FromRgb(227, 245, 241));
                surface = Solid(ParseColor(settings.Background, Color.FromRgb(23, 29, 37)), 1);
                ink = Solid(primary, 1);
                secondary = Solid(primary, .76);
                track = Solid(primary, .15);
                edge = Solid(primary, .23);
                FontFamily family = FontLibrary.Current.Resolve(settings.FontName);
                bool bold = settings.StyleId == "gamer";
                normal = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                labelFace = new Typeface(family, FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.SemiBold, FontStretches.Normal);
                FontWeight valueWeight = bold ? FontWeights.Bold : settings.StyleId == "classic" ? FontWeights.Light : FontWeights.Normal;
                valueFace = new Typeface(family, FontStyles.Normal, valueWeight, FontStretches.Normal);
                // Applying opacity once to the whole surface also scales borders and overlapping marks together.
                Opacity = Math.Max(0, Math.Min(1, settings.Opacity));
                InvalidateVisual();
            }

            private static Color ParseColor(string value, Color fallback)
            {
                if (string.IsNullOrWhiteSpace(value)) return fallback;
                try { return (Color)ColorConverter.ConvertFromString(value); }
                catch (FormatException) { return fallback; }
                catch (NotSupportedException) { return fallback; }
            }

            private static Brush Solid(Color color, double opacity)
            {
                SolidColorBrush brush = new SolidColorBrush(color);
                brush.Opacity = opacity;
                brush.Freeze();
                return brush;
            }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                if (ActualWidth < 2 || ActualHeight < 2 || surface == null || Opacity == 0) return;
                // Preserve the typography's proportions while allowing independent width and height changes.
                double scale = Math.Min(ActualWidth / 224, ActualHeight / 112);
                // Extra notepad area should reveal more lines, without enlarging the text.
                if (settings.Id == "note") scale = Math.Min(1, scale);
                double w = ActualWidth / scale;
                double h = ActualHeight / scale;
                double mid = settings.Id == "note" ? 0 : (h - 112) / 2;
                dc.PushTransform(new ScaleTransform(scale, scale));
                if (!settings.TransparentBackground) DrawPanel(dc, w, h);
                dc.PushTransform(new TranslateTransform(0, mid));
                DrawContents(dc, w, h);
                dc.Pop();
                dc.Pop();
            }

            private void DrawPanel(DrawingContext dc, double w, double h)
            {
                var bounds = new Rect(.5, .5, w - 1, h - 1);
                var border = new Pen(edge, 1);
                switch (settings.StyleId)
                {
                    case "cyberpunk":
                        var panel = new StreamGeometry();
                        using (var path = panel.Open())
                        {
                            path.BeginFigure(new Point(10, .75), true, true);
                            path.PolyLineTo(new[] { new Point(w - .75, .75), new Point(w - .75, h - 12),
                                new Point(w - 12, h - .75), new Point(.75, h - .75), new Point(.75, 10) }, true, false);
                        }
                        dc.DrawGeometry(surface, new Pen(secondary, 1.25), panel);
                        dc.DrawRectangle(ink, null, new Rect(15, .75, 31, 2));
                        break;
                    case "cozy":
                        dc.DrawRoundedRectangle(surface, border, bounds, 20, 20);
                        dc.DrawRoundedRectangle(null, border, new Rect(4.5, 4.5, w - 9, h - 9), 16, 16);
                        break;
                    case "gamer":
                        dc.DrawRoundedRectangle(surface, border, bounds, 5, 5);
                        dc.DrawRoundedRectangle(ink, null, new Rect(1, 13, 3, h - 26), 1.5, 1.5);
                        var stripe = new Pen(edge, 3);
                        for (int i = 0; i < 3; i++)
                            dc.DrawLine(stripe, new Point(w - 15 - i * 6, 10), new Point(w - 20 - i * 6, 19));
                        break;
                    case "office":
                        dc.DrawRoundedRectangle(surface, border, bounds, 3, 3);
                        if (settings.Id != "clock")
                        {
                            double dividerY = (settings.Id == "note" ? 0 : (h - 112) / 2) + 32;
                            dc.DrawLine(border, new Point(16, dividerY), new Point(w - 16, dividerY));
                        }
                        break;
                    default:
                        dc.DrawRoundedRectangle(surface, border, bounds, 12, 12);
                        break;
                }
            }

            private void DrawContents(DrawingContext dc, double w, double h)
            {
                string id = settings.Id;
                if (id == "clock")
                {
                    DrawClock(dc, w);
                    return;
                }
                DrawIcon(dc, id, 16, 13, 15, secondary);
                string label = settings.Title ?? id;
                if (settings.StyleId != "cozy" && settings.StyleId != "office") label = label.ToUpper(CultureInfo.CurrentCulture);
                DrawText(dc, label, 38, 12, 10.5, labelFace, secondary, w - 54);
                switch (id)
                {
                    case "date": DrawDate(dc, w); break;
                    case "note": DrawNote(dc, w, h); break;
                    case "weather": DrawWeather(dc, w); break;
                    case "cpu": DrawUsage(dc, w, false); break;
                    case "memory": DrawUsage(dc, w, true); break;
                    case "temps": DrawTemperatures(dc, w); break;
                    case "gpu": DrawGpu(dc, w); break;
                    case "display": DrawDisplay(dc, w); break;
                    case "network": DrawNetwork(dc, w); break;
                    case "fps": DrawFps(dc, w); break;
                }
            }

            private void DrawClock(DrawingContext dc, double w)
            {
                DateTime now = CurrentTime();
                CultureInfo culture = CultureInfo.CurrentCulture;
                bool uses24Hour = culture.DateTimeFormat.ShortTimePattern.Contains("H");
                string time = now.ToString(uses24Hour ? "HH:mm" : "h:mm", culture);
                double timeY = settings.ShowClockDate ? 16 : 27;
                double end = DrawText(dc, time, 15, timeY, 43, valueFace, ink, w - 38);
                if (!uses24Hour)
                    DrawText(dc, now.ToString("tt", culture), end + 7, timeY + 31, 12, labelFace, secondary, w - end - 22);
                if (settings.ShowClockDate)
                    DrawText(dc, now.ToString("dddd, MMMM d", culture), 17, 73, 12, normal, secondary, w - 34);
            }

            private DateTime CurrentTime()
            {
                return data == null || data.Now == default(DateTime) ? DateTime.Now : data.Now;
            }

            private void DrawDate(DrawingContext dc, double w)
            {
                DateTime now = CurrentTime();
                CultureInfo culture = CultureInfo.CurrentCulture;
                double end = DrawText(dc, now.ToString("%d", culture), 15, 36, 43, valueFace, ink, 75);
                double x = end + 13;
                DrawText(dc, now.ToString("dddd", culture), x, 48, 16, labelFace, ink, w - x - 16);
                DrawText(dc, now.ToString("Y", culture), x, 74, 12, normal, secondary, w - x - 16);
            }

            private void DrawNote(DrawingContext dc, double w, double h)
            {
                string value = data == null ? null : data.NoteText;
                bool empty = String.IsNullOrEmpty(value);
                var text = new FormattedText(empty ? "Write a note in Studio" : value, CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, normal, 15, empty ? secondary : ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                text.MaxTextWidth = w - 34;
                text.MaxTextHeight = h - 50;
                text.Trimming = TextTrimming.WordEllipsis;
                dc.DrawText(text, new Point(17, 38));
            }

            private void DrawWeather(DrawingContext dc, double w)
            {
                double? temp = data == null ? null : data.TemperatureC;
                bool fahrenheit = data != null && data.WeatherUnit == "F";
                string unit = fahrenheit ? "°F" : "°C";
                if (temp.HasValue)
                {
                    if (fahrenheit) temp = temp.Value * 9.0 / 5.0 + 32;
                    double end = DrawNumber(dc, FormatNumber(temp), 16, w - 85);
                    DrawText(dc, unit, end + 2, 40, 17, normal, secondary, 30);
                    DrawIcon(dc, ConditionIcon(data.WeatherCode), w - 54, 35, 34, ink);
                    string description = String.Join(" · ", Nonempty(data.Place, data.Condition));
                    DrawText(dc, description, 17, 84, 12, normal, secondary, w - 34);
                    return;
                }
                DrawNumber(dc, "—", 16, w - 85);
                DrawText(dc, unit, 60, 40, 17, normal, secondary, 32);
                string error = data == null ? null : data.WeatherError;
                DrawText(dc, String.IsNullOrWhiteSpace(error) ? "Waiting for weather" : error,
                    17, 82, 12, normal, secondary, w - 34);
            }

            private static string[] Nonempty(string a, string b)
            {
                if (String.IsNullOrWhiteSpace(a)) return new[] { b ?? "" };
                if (String.IsNullOrWhiteSpace(b)) return new[] { a };
                return new[] { a, b };
            }

            private static string ConditionIcon(int code)
            {
                if (code == 0) return "sun";
                if (code == 1 || code == 2) return "partly";
                if (code == 45 || code == 48) return "fog";
                if ((code >= 71 && code <= 77) || code == 85 || code == 86) return "snow";
                if (code >= 95) return "storm";
                if (code >= 51) return "rain";
                return "weather";
            }

            private void DrawUsage(DrawingContext dc, double w, bool memory)
            {
                double? pct = data == null ? null : (memory ? data.MemoryPercent : data.CpuPercent);
                double end = DrawNumber(dc, FormatNumber(pct), 16, w - 60);
                DrawText(dc, "%", end + 4, 49, 17, normal, secondary, 26);
                // The bar represents the sampled share of all logical processors or physical memory.
                double span = w - 34;
                int segments = settings.StyleId == "office" || settings.StyleId == "cozy" ? 1 :
                    settings.StyleId == "gamer" ? 12 : 25;
                double step = span / segments;
                double fill = pct.HasValue ? Math.Max(0, Math.Min(1, pct.Value / 100)) * segments : 0;
                double barY = memory ? 78 : 86;
                for (int i = 0; i < segments; i++)
                {
                    Rect bar = new Rect(17 + i * step, barY, segments == 1 ? step : step - 2.4, 5);
                    dc.DrawRoundedRectangle(track, null, bar, 1.4, 1.4);
                    double proportion = Math.Max(0, Math.Min(1, fill - i));
                    if (proportion > 0)
                        dc.DrawRoundedRectangle(ink, null, new Rect(bar.X, bar.Y, bar.Width * proportion, bar.Height), 1.4, 1.4);
                }
                if (memory && data != null && data.MemoryUsedGiB.HasValue && data.MemoryTotalGiB.HasValue)
                {
                    string capacity = String.Format(CultureInfo.CurrentCulture, "{0:0.#} / {1:0.#} GiB",
                        data.MemoryUsedGiB.Value, data.MemoryTotalGiB.Value);
                    DrawText(dc, capacity, 17, 89, 10, normal, secondary, w - 34);
                }
            }

            private void DrawTemperatures(DrawingContext dc, double w)
            {
                double? cpu = data == null ? null : data.CpuC;
                double? gpu = data == null ? null : data.GpuC;
                double split = w / 2;
                MetricColumn(dc, 17, split - 27, "CPU", cpu, "°C");
                MetricColumn(dc, split + 13, split - 29, "GPU", gpu, "°C");
                dc.DrawLine(new Pen(track, 1), new Point(split, 39), new Point(split, 85));
            }

            private void DrawGpu(DrawingContext dc, double w)
            {
                var gpu = data == null ? null : data.Gpu;
                double split = w / 2;
                MetricColumn(dc, 17, split - 24, "Usage", gpu == null ? null : gpu.UsagePercent, "%");
                MetricColumn(dc, split + 6, split - 23, "Temperature", gpu == null ? null : gpu.TemperatureC, "°C");
                DrawText(dc, gpu == null || String.IsNullOrWhiteSpace(gpu.Name) ? "Graphics adapter" : gpu.Name,
                    17, 88, 11, normal, secondary, w - 34);
            }

            private void MetricColumn(DrawingContext dc, double x, double width, string label, double? value, string unit)
            {
                DrawText(dc, label, x, 37, 10.5, labelFace, secondary, width);
                double end = DrawText(dc, FormatNumber(value), x - 1, 49, 29, valueFace, ink, width - 16);
                if (value.HasValue) DrawText(dc, unit, end + 2, 56, 11, normal, secondary, width - (end - x) - 2);
            }

            private void DrawDisplay(DrawingContext dc, double w)
            {
                int? hz = data == null ? null : data.RefreshHz;
                double end = DrawNumber(dc, hz.HasValue ? hz.Value.ToString(CultureInfo.CurrentCulture) : "—",
                    16, w - 64);
                DrawText(dc, "Hz", end + 6, 49, 17, normal, secondary, 36);
                string display = data == null ? null : data.DisplayName;
                DrawText(dc, String.IsNullOrWhiteSpace(display) ? "Display refresh rate" : display,
                    17, 84, 12, normal, secondary, w - 34);
            }

            private static string FormatNumber(double? value)
            {
                return value.HasValue ? value.Value.ToString("0", CultureInfo.CurrentCulture) : "—";
            }

            private void DrawNetwork(DrawingContext dc, double w)
            {
                var reading = data == null ? null : data.Network;
                double column = (w - 32) / 2;
                DrawText(dc, "Download", 16, 36, 11, labelFace, secondary, column);
                DrawText(dc, "Upload", 16 + column, 36, 11, labelFace, secondary, column);
                DrawText(dc, NetworkReading.Rate(reading == null ? null : reading.Download), 16, 51, 17, valueFace, ink, column - 2);
                DrawText(dc, NetworkReading.Rate(reading == null ? null : reading.Upload), 16 + column, 51, 17, valueFace, ink, column);
                DrawText(dc, reading == null || String.IsNullOrEmpty(reading.Adapter) ? "No active adapter" : reading.Adapter,
                    17, 84, 12, normal, secondary, w - 34);
            }

            private void DrawFps(DrawingContext dc, double w)
            {
                double end = DrawNumber(dc, FormatNumber(data == null ? null : data.Fps), 16, w - 70);
                DrawText(dc, "FPS", end + 6, 49, 16, normal, secondary, 43);
                DrawText(dc, data == null || String.IsNullOrEmpty(data.FpsCaption) ? "Waiting for frames" : data.FpsCaption,
                    17, 84, 12, normal, secondary, w - 34);
            }

            private double DrawNumber(DrawingContext dc, string text, double x, double maxWidth)
            {
                return DrawText(dc, text, x, 29, 39, valueFace, ink, maxWidth);
            }

            private double DrawText(DrawingContext dc, string value, double x, double y, double size,
                Typeface face, Brush brush, double maxWidth)
            {
                if (String.IsNullOrEmpty(value) || maxWidth < 1) return x;
                FormattedText text = new FormattedText(value, CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                text.MaxTextWidth = maxWidth;
                text.MaxLineCount = 1;
                text.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(text, new Point(x, y));
                return x + text.WidthIncludingTrailingWhitespace;
            }

            private static Pen RoundPen(Brush brush, double thickness)
            {
                return new Pen(brush, thickness) { StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            }

            private static void DrawIcon(DrawingContext dc, string key, double x, double y, double size, Brush brush)
            {
                Geometry icon;
                if (!Icons.TryGetValue(key, out icon)) return;
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new ScaleTransform(size / 24, size / 24));
                dc.DrawGeometry(null, RoundPen(brush, 1.6), icon);
                dc.Pop();
                dc.Pop();
            }

            private static Dictionary<string, Geometry> CreateIcons()
            {
                const string cloud = "M6.4,18 A4.3,4.3 0 1 1 7,9.5 A6,6 0 0 1 18.4,9.8 A4.1,4.1 0 0 1 18.2,18 Z";
                Dictionary<string, string> paths = new Dictionary<string, string> {
                    {"date", "M4,5 H20 Q21,5 21,6 V20 Q21,21 20,21 H4 Q3,21 3,20 V6 Q3,5 4,5 Z M7,3 V7 M17,3 V7 M3,10 H21 M7,14 H10 M13,14 H16 M7,17 H10"},
                    {"note", "M5,3 H19 V16 L14,21 H5 Z M14,21 V16 H19 M8,8 H16 M8,11 H15"},
                    {"weather", cloud},
                    {"network", "M6,3 V19 M2,15 L6,19 L10,15 M17,21 V5 M13,9 L17,5 L21,9"},
                    {"gpu", "M2,5 H22 V17 H3 V20 M6,17 V20 H14 V17 M2,2 V17 M16,8 A3,3 0 1 1 15.99,8 M5,9 H9 M5,12 H9"},
                    {"fps", "M2,16 L7,16 L10,7 L14,19 L17,11 L22,11"},
                    {"cpu", "M6,5 H18 Q19,5 19,6 V18 Q19,19 18,19 H6 Q5,19 5,18 V6 Q5,5 6,5 Z M9,9 H15 V15 H9 Z M8,2 V5 M12,2 V5 M16,2 V5 M8,19 V22 M12,19 V22 M16,19 V22 M2,8 H5 M2,12 H5 M2,16 H5 M19,8 H22 M19,12 H22 M19,16 H22"},
                    {"memory", "M3,6 H21 V16 H3 Z M6,16 V19 M9,16 V19 M12,16 V19 M15,16 V19 M18,16 V19 M6,9 V13 M10,9 V13 M14,9 V13 M18,9 V13"},
                    {"temps", "M9,5 A3,3 0 0 1 15,5 V13.5 A5.5,5.5 0 1 1 9,13.5 Z M12,7 V17 M17,6 H20 M17,10 H19"},
                    {"display", "M3,4 H21 Q22,4 22,5 V16 Q22,17 21,17 H3 Q2,17 2,16 V5 Q2,4 3,4 Z M12,17 V21 M7,21 H17"},
                    {"sun", "M12,6.5 A5.5,5.5 0 1 1 11.99,6.5 Z M12,1 V3 M12,21 V23 M1,12 H3 M21,12 H23 M4.2,4.2 L5.7,5.7 M18.3,18.3 L19.8,19.8 M19.8,4.2 L18.3,5.7 M5.7,18.3 L4.2,19.8"},
                    {"partly", "M5,12 A5,5 0 1 1 14,8 M7,2 L7.6,3.4 M2.5,5 L4,5.8 M1,9 H3 M13,2 L12.5,3.1 M18,20 H8 A3.7,3.7 0 1 1 8.8,12.7 A5,5 0 0 1 18.4,12.9 A3.5,3.5 0 1 1 18,20 Z"},
                    {"fog", "M4,12 A4.2,4.2 0 0 1 7,7 A5.6,5.6 0 0 1 17.8,7.3 A3.7,3.7 0 0 1 20.8,12 M3,15 H21 M6,18.5 H18 M4,22 H14"},
                    {"rain", "M6,15 A3.7,3.7 0 1 1 7,7.8 A5.5,5.5 0 0 1 17.5,8 A3.5,3.5 0 0 1 18,15 Z M8,18 L6,21 M13,18 L11,21 M18,18 L16,21"},
                    {"snow", "M12,2 V22 M3.4,7 L20.6,17 M3.4,17 L20.6,7 M9,4 L12,7 L15,4 M9,20 L12,17 L15,20 M4,10 L7.7,9.5 L7,5.8 M17,18.2 L16.3,14.5 L20,14 M4,14 L7.7,14.5 L7,18.2 M17,5.8 L16.3,9.5 L20,10"},
                    {"storm", "M7,15 H5.8 A3.7,3.7 0 1 1 7,7.8 A5.5,5.5 0 0 1 17.5,8 A3.5,3.5 0 0 1 18,15 H16.5 M13,12 L9,17.5 H13 L10.5,22"}
                };
                Dictionary<string, Geometry> icons = new Dictionary<string, Geometry>();
                foreach (KeyValuePair<string, string> entry in paths)
                {
                    Geometry icon = Geometry.Parse(entry.Value);
                    icon.Freeze();
                    icons.Add(entry.Key, icon);
                }
                return icons;
            }
        }
    }
}
