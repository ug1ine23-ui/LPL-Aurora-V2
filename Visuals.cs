using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuroraLite
{
    internal static class ColorMath
    {
        public static Color Hsv(double hue, double sat, double value)
        {
            hue = ((hue % 360) + 360) % 360;
            sat = Clamp(sat);
            value = Clamp(value);
            double c = value * sat, x = c * (1 - Math.Abs(hue / 60 % 2 - 1)), m = value - c, r = 0, g = 0, b = 0;
            if (hue < 60)
            {
                r = c;
                g = x;
            }
            else if (hue < 120)
            {
                r = x;
                g = c;
            }
            else if (hue < 180)
            {
                g = c;
                b = x;
            }
            else if (hue < 240)
            {
                g = x;
                b = c;
            }
            else if (hue < 300)
            {
                r = x;
                b = c;
            }
            else
            {
                r = c;
                b = x;
            }

            return Color.FromRgb((byte)Math.Round(Clamp(r + m) * 255), (byte)Math.Round(Clamp(g + m) * 255), (byte)Math.Round(Clamp(b + m) * 255));
        }

        public static double Clamp(double x)
        {
            return Math.Max(0, Math.Min(1, x));
        }

        public static Color Multiply(Color c, double v)
        {
            v = Clamp(v);
            return Color.FromRgb((byte)Math.Round(c.R * v), (byte)Math.Round(c.G * v), (byte)Math.Round(c.B * v));
        }

        // Physical LED transfer curve: preserve hue and black, lift active RGB peaks above the visible floor.
        // Floor is user-observed, not a firmware-reported limit; zero bypasses the curve.
        public static Color VisibleLed(Color c, double floor)
        {
            floor = Math.Max(0, Math.Min(.50, floor));
            if (floor <= 0)
                return c;
            int peak = Math.Max(c.R, Math.Max(c.G, c.B));
            if (peak <= 3)
                return Colors.Black;
            double mapped = floor + (1 - floor) * Math.Pow((peak - 3) / 252.0, .78);
            double scale = 255 * mapped / peak;
            return Color.FromRgb((byte)Math.Min(255, Math.Round(c.R * scale)), (byte)Math.Min(255, Math.Round(c.G * scale)), (byte)Math.Min(255, Math.Round(c.B * scale)));
        }

        // Hash only the RGB bytes that the LEDs and the model display.
        public static int MixRgb(int hash, Color c)
        {
            return unchecked((hash ^ ((c.R << 16) | (c.G << 8) | c.B)) * 16777619);
        }

        public static int MixFrame(int hash, Color[] pixels)
        {
            foreach (var c in pixels)
                hash = MixRgb(hash, c);
            return hash;
        }

        public static int Peak(Color c)
        {
            return Math.Max(c.R, Math.Max(c.G, c.B));
        }

        public static Color Lerp(Color a, Color b, double t)
        {
            t = Clamp(t);
            return Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));
        }

        public static string Hex(Color c)
        {
            return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            v = Math.Max(r, Math.Max(g, b));
            double delta = v - Math.Min(r, Math.Min(g, b));
            s = v == 0 ? 0 : delta / v;
            if (delta == 0)
                h = 0;
            else if (v == r)
                h = 60 * ((g - b) / delta % 6);
            else if (v == g)
                h = 60 * ((b - r) / delta + 2);
            else
                h = 60 * ((r - g) / delta + 4);
            if (h < 0)
                h += 360;
        }
    }

    internal class KeyDef
    {
        public string Label;
        public ushort Code;
        public double X, Y, W;
        public int Slot = -1;
        public Color Paint = Color.FromRgb(224, 44, 72), Preview;
        public bool Selected;
        public KeyDef(string label, int code, double x, double y, double w)
        {
            Label = label;
            Code = (ushort)code;
            X = x;
            Y = y;
            W = w;
            Preview = Paint;
        }
    }

    internal static class KeyboardModel
    {
        public static List<KeyDef> Build()
        {
            var k = new List<KeyDef>();
            double x = 0;
            Action<string, int, double, int> add = (label, code, width, row) =>
            {
                k.Add(new KeyDef(label, code, x, row, width));
                x += width;
            };
            add("ESC", 41, 1, 0);
            for (int i = 0; i < 10; i++)
                add((i == 9 ? 0 : i + 1).ToString(), 30 + i, 1, 0);
            add("−", 45, 1, 0);
            add("=", 46, 1, 0);
            add("BACK", 42, 2, 0);
            add("INS", 73, 1, 0);
            x = 0;
            add("TAB", 43, 1.5, 1);
            foreach (char c in "QWERTYUIOP")
                add(c.ToString(), c - 'A' + 4, 1, 1);
            add("[", 47, 1, 1);
            add("]", 48, 1, 1);
            add("\\", 49, 1.5, 1);
            add("DEL", 76, 1, 1);
            x = 0;
            add("CAPS", 57, 1.75, 2);
            foreach (char c in "ASDFGHJKL")
                add(c.ToString(), c - 'A' + 4, 1, 2);
            add(";", 51, 1, 2);
            add("'", 52, 1, 2);
            add("ENTER", 40, 2.25, 2);
            add("PGUP", 75, 1, 2);
            x = 0;
            add("SHIFT", 225, 2.25, 3);
            foreach (char c in "ZXCVBNM")
                add(c.ToString(), c - 'A' + 4, 1, 3);
            add(",", 54, 1, 3);
            add(".", 55, 1, 3);
            add("/", 56, 1, 3);
            add("SHIFT", 229, 1.75, 3);
            add("↑", 82, 1, 3);
            add("PGDN", 78, 1, 3);
            x = 0;
            add("CTRL", 224, 1.25, 4);
            add("WIN", 227, 1.25, 4);
            add("ALT", 226, 1.25, 4);
            add("SPACE", 44, 6.25, 4);
            add("ALT", 230, 1.25, 4);
            add("FN", 0, 1.25, 4);
            x = 13;
            add("←", 80, 1, 4);
            add("↓", 81, 1, 4);
            add("→", 79, 1, 4);
            return k;
        }

        // Style coordinates use quarter-key units. A 65% board may reserve an unused row
        // above Esc. Infer the origin from the whole layout, independently of USB slot order.
        static int? RowOrigin(List<KeyDef> keys, ushort[] codes, ushort[] styles)
        {
            var votes = new Dictionary<int, int>();
            int anchors = 0;
            foreach (var k in keys)
            {
                if (k.Code == 0)
                    continue;
                int i = Array.IndexOf(codes, k.Code);
                if (i < 0 || Array.LastIndexOf(codes, k.Code) != i || styles[i] == 0)
                    continue;
                if (((styles[i] >> 4) & 127) != (int)(4 * k.X))
                    continue;
                int offset = (styles[i] >> 11) - (int)(4 * k.Y);
                int count;
                votes.TryGetValue(offset, out count);
                votes[offset] = count + 1;
                anchors++;
            }

            foreach (var vote in votes)
                if (vote.Value >= 8 && vote.Value * 2 > anchors)
                    return vote.Key;
            return null;
        }

        public static int Map(List<KeyDef> keys, ushort[] codes, ushort[] styles)
        {
            var used = new HashSet<int>();
            foreach (var k in keys)
                k.Slot = -1;
            int? origin = RowOrigin(keys, codes, styles);
            // Physical positions also work for remapped keys and Fn (no standard HID code).
            if (origin.HasValue)
                foreach (var k in keys)
                {
                    int match = -1;
                    for (int i = 0; i < codes.Length; i++)
                    {
                        if (codes[i] == 0 || codes[i] == 65535 || styles[i] == 0 || used.Contains(i))
                            continue;
                        if ((styles[i] >> 11) - origin.Value != (int)(4 * k.Y) || ((styles[i] >> 4) & 127) != (int)(4 * k.X))
                            continue;
                        if (match >= 0)
                        {
                            match = -1;
                            break;
                        }

                        match = i;
                    }

                    if (match >= 0)
                    {
                        k.Slot = match;
                        used.Add(match);
                    }
                }

            // With ambiguous geometry, only accept a unique keycode from the full device.
            foreach (var k in keys)
            {
                if (k.Slot >= 0 || k.Code == 0)
                    continue;
                int i = Array.IndexOf(codes, k.Code);
                if (i >= 0 && Array.LastIndexOf(codes, k.Code) == i && used.Add(i))
                    k.Slot = i;
            }

            return used.Count;
        }
    }

    internal sealed class KeyboardView : FrameworkElement
    {
        public readonly List<KeyDef> Keys = KeyboardModel.Build();
        public event Action SelectionChanged;
        Point start;
        bool dragging, add;
        HashSet<KeyDef> initial;
        Rect? drag;
        protected override Size MeasureOverride(Size available)
        {
            double w = Double.IsInfinity(available.Width) ? 800 : available.Width;
            double desired = Math.Max(160, w * 5.45 / 16.8);
            return new Size(w, Double.IsInfinity(available.Height) ? desired : Math.Min(available.Height, desired));
        }

        double Unit
        {
            get
            {
                return Math.Min((ActualWidth - 24) / 16, (ActualHeight - 24) / 5);
            }
        }

        Rect KeyRect(KeyDef k)
        {
            double u = Math.Max(1, Unit), ox = (ActualWidth - 16 * u) / 2, oy = (ActualHeight - 5 * u) / 2;
            return new Rect(ox + k.X * u + 3, oy + k.Y * u + 3, k.W * u - 6, u - 6);
        }

        // Keep key artwork and label geometry across frames. Only light colours change.
        sealed class KeyVisual
        {
            internal readonly LinearGradientBrush fill = new LinearGradientBrush(Colors.Black, Colors.Black, 90);
            internal readonly SolidColorBrush rim = new SolidColorBrush(), light = new SolidColorBrush(), glow = new SolidColorBrush();
            internal readonly Pen outline;
            internal KeyVisual()
            {
                outline = new Pen(rim, 1);
            }

            internal void Update(KeyDef k)
            {
                Color c = k.Preview;
                if (light.Color != c)
                {
                    light.Color = c;
                    glow.Color = Color.FromArgb(42, c.R, c.G, c.B);
                    fill.GradientStops[0].Color = ColorMath.Lerp(Color.FromRgb(37, 38, 49), c, .24);
                    fill.GradientStops[1].Color = ColorMath.Lerp(Color.FromRgb(17, 17, 24), c, .11);
                }

                var edge = k.Selected ? ColorMath.Lerp(c, Color.FromRgb(207, 211, 227), .43) : ColorMath.Lerp(Color.FromRgb(68, 70, 77), c, .65);
                if (rim.Color != edge)
                    rim.Color = edge;
                double stroke = k.Selected ? 1.25 : 1;
                if (outline.Thickness != stroke)
                    outline.Thickness = stroke;
            }
        }

        readonly KeyVisual[] art = Enumerable.Range(0, 67).Select(i => new KeyVisual()).ToArray();
        DrawingGroup legends;
        Size legendSize;
        double labelScale;
        internal void RefreshLights()
        {
            for (int i = 0; i < Keys.Count; i++)
                art[i].Update(Keys[i]);
        }

        protected override void OnRender(DrawingContext d)
        {
            base.OnRender(d);
            RefreshLights();
            d.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            double u = Math.Max(1, Unit), dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var edge = new Rect((ActualWidth - 16 * u) / 2 - 5, (ActualHeight - 5 * u) / 2 - 5, 16 * u + 10, 5 * u + 10);
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(10, 11, 18)), new Pen(new SolidColorBrush(Color.FromRgb(72, 70, 91)), 1), edge, 10, 10);
            if (legends == null || legendSize != RenderSize || dpi != labelScale)
            {
                legends = new DrawingGroup();
                legendSize = RenderSize;
                labelScale = dpi;
                var face = new Typeface("Segoe UI Semibold");
                using (var dc = legends.Open())
                    foreach (var k in Keys)
                    {
                        Rect r = KeyRect(k);
                        var text = new FormattedText(k.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, Math.Min(12, u * .27), Brushes.White, dpi);
                        if (text.Width > r.Width - 3)
                            text.SetFontSize(Math.Max(5, Math.Min(12, u * .27) * (r.Width - 3) / text.Width));
                        if (r.Width > 3)
                            dc.DrawText(text, new Point(r.Left + (r.Width - text.Width) / 2, r.Top + (r.Height - text.Height) / 2 - 2));
                    }

                legends.Freeze();
            }

            for (int i = 0; i < Keys.Count; i++)
            {
                var rect = KeyRect(Keys[i]);
                if (rect.Width < 1 || rect.Height < 1)
                    continue;
                var v = art[i];
                d.DrawRoundedRectangle(v.fill, v.outline, rect, 6, 6);
                var bar = new Rect(rect.Left + 6, rect.Bottom - 7, Math.Max(1, rect.Width - 12), 2);
                d.DrawRoundedRectangle(v.glow, null, new Rect(bar.X - 1, bar.Y - 2, bar.Width + 2, 6), 3, 3);
                d.DrawRoundedRectangle(v.light, null, bar, 1, 1);
            }

            d.DrawDrawing(legends);
            if (drag.HasValue)
                d.DrawRectangle(new SolidColorBrush(Color.FromArgb(35, 237, 72, 92)), new Pen(new SolidColorBrush(Color.FromRgb(237, 72, 92)), 1), drag.Value);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            start = e.GetPosition(this);
            dragging = true;
            add = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            initial = new HashSet<KeyDef>(Keys.Where(k => k.Selected));
            CaptureMouse();
            if (!add)
                foreach (var k in Keys)
                    k.Selected = false;
            var hit = Keys.FirstOrDefault(k => KeyRect(k).Contains(start));
            if (hit != null)
                hit.Selected = add ? !initial.Contains(hit) : true;
            Notify();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!dragging)
                return;
            var p = e.GetPosition(this);
            if ((p - start).Length < 5)
                return;
            drag = new Rect(start, p);
            foreach (var k in Keys)
                k.Selected = (add && initial.Contains(k)) || drag.Value.IntersectsWith(KeyRect(k));
            Notify();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (dragging)
            {
                dragging = false;
                drag = null;
                ReleaseMouseCapture();
                Notify();
                e.Handled = true;
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            dragging = false;
            drag = null;
            InvalidateVisual();
            base.OnLostMouseCapture(e);
        }

        public void Select(Func<KeyDef, bool> predicate)
        {
            foreach (var k in Keys)
                k.Selected = predicate(k);
            Notify();
        }

        void Notify()
        {
            InvalidateVisual();
            var f = SelectionChanged;
            if (f != null)
                f();
        }
    }

    internal sealed class ColorBoard : FrameworkElement
    {
        double hue = 350, sat = .85, val = 1;
        bool drag;
        int region;
        double renderedHue = -1;
        WriteableBitmap svBitmap;
        BitmapSource hueBitmap;
        int[] plane;
        // A full hue change only needs one HSV sample per column. Value scales each channel linearly.
        void UpdatePlane()
        {
            if (plane == null)
                plane = new int[256 * 160];
            if (svBitmap == null)
                svBitmap = new WriteableBitmap(256, 160, 96, 96, PixelFormats.Bgr32, null);
            for (int x = 0; x < 256; x++)
            {
                var c = SampleSv(hue, x / 255.0, 0);
                for (int y = 0; y < 160; y++)
                {
                    int v = 159 - y;
                    plane[y * 256 + x] = ((c.R * v + 79) / 159 << 16) | ((c.G * v + 79) / 159 << 8) | ((c.B * v + 79) / 159);
                }
            }

            svBitmap.WritePixels(new Int32Rect(0, 0, 256, 160), plane, 1024, 0);
        }

        public event Action<Color> Changed;
        public Color Color
        {
            get
            {
                return ColorMath.Hsv(hue, sat, val);
            }
        }

        Rect Sv
        {
            get
            {
                return new Rect(2, 2, Math.Max(1, ActualWidth - 37), Math.Max(1, ActualHeight - 4));
            }
        }

        Rect Hue
        {
            get
            {
                return new Rect(Math.Max(2, ActualWidth - 25), 2, 23, Math.Max(1, ActualHeight - 4));
            }
        }

        public void SetColor(Color c)
        {
            ColorMath.ToHsv(c, out hue, out sat, out val);
            InvalidateVisual();
        }

        // The same HSV function drives the visible pixels and drag coordinates; no gradient-angle mismatch.
        // 显示像素与拖拽坐标采用同一 HSV 公式。
        internal static Color SampleSv(double h, double x, double y)
        {
            return ColorMath.Hsv(h, ColorMath.Clamp(x), 1 - ColorMath.Clamp(y));
        }

        internal static Color SampleHue(double y)
        {
            return ColorMath.Hsv(ColorMath.Clamp(y) * 359.999, 1, 1);
        }

        static BitmapSource MakeBitmap(int w, int h, Func<int, int, Color> sample)
        {
            var pixels = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = sample(x, y);
                    int i = (y * w + x) * 4;
                    pixels[i] = c.B;
                    pixels[i + 1] = c.G;
                    pixels[i + 2] = c.R;
                    pixels[i + 3] = 255;
                }

            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
            b.Freeze();
            return b;
        }

        protected override void OnRender(DrawingContext d)
        {
            var rect = Sv;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            if (svBitmap == null || Math.Abs(renderedHue - hue) > .0001)
            {
                renderedHue = hue;
                UpdatePlane();
            }

            if (hueBitmap == null)
                hueBitmap = MakeBitmap(1, 360, (x, y) => SampleHue(y / 359.0));
            d.DrawImage(svBitmap, rect);
            d.DrawImage(hueBitmap, Hue);
            var p = new Point(rect.Left + sat * rect.Width, rect.Top + (1 - val) * rect.Height);
            d.DrawEllipse(null, new Pen(Brushes.Black, 3), p, 6, 6);
            d.DrawEllipse(null, new Pen(Brushes.White, 1.5), p, 6, 6);
            var hy = Hue.Top + hue / 360 * Hue.Height;
            d.DrawLine(new Pen(Brushes.Black, 4), new Point(Hue.Left - 2, hy), new Point(Hue.Right + 2, hy));
            d.DrawLine(new Pen(Brushes.White, 2), new Point(Hue.Left - 2, hy), new Point(Hue.Right + 2, hy));
        }

        internal void PickAt(Point p)
        {
            region = p.X >= Hue.Left - 4 ? 2 : 1;
            Move(p);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var p = e.GetPosition(this);
            drag = true;
            CaptureMouse();
            PickAt(p);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag)
                Move(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (drag)
            {
                Move(e.GetPosition(this));
                drag = false;
                ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            drag = false;
            base.OnLostMouseCapture(e);
        }

        void Move(Point p)
        {
            if (region == 2)
            {
                hue = ColorMath.Clamp((p.Y - Hue.Top) / Hue.Height) * 359.999;
                sat = 1;
                val = 1;
            }
            else
            {
                sat = ColorMath.Clamp((p.X - Sv.Left) / Sv.Width);
                val = 1 - ColorMath.Clamp((p.Y - Sv.Top) / Sv.Height);
            }

            InvalidateVisual();
            var f = Changed;
            if (f != null)
                f(Color);
        }
    }

    // Native area visualization and physical output share the same row-major calculation.
    // Convert the logical preview into the independently selected physical wiring order.
    // Default row-major matches the official protocol; alternatives require physical confirmation.
    internal static class PixelMapper
    {
        public static Color[] ToWire(Color[] logical, int rows, int cols, int order)
        {
            if (logical == null || logical.Length != rows * cols || rows < 1 || cols < 1 || order < 0 || order > 3)
                throw new ArgumentException("区域映射无效");
            var wire = new Color[logical.Length];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    int index = order == 1 ? y * cols + (y % 2 == 0 ? x : cols - 1 - x) : order == 2 ? x * rows + y : order == 3 ? x * rows + (x % 2 == 0 ? y : rows - 1 - y) : y * cols + x;
                    wire[index] = logical[y * cols + x];
                }

            return wire;
        }
    }

    internal sealed class MatrixView : FrameworkElement
    {
        public AudioSnapshot Audio = AudioSnapshot.Silence;
        public Color Accent = Color.FromRgb(240, 64, 90), Secondary = Colors.DeepSkyBlue;
        public double Gain = 1, Power = 1, Time, Pulse;
        public int Rows = 4, Cols = 98, Direction;
        public string Mode = "频谱";
        public bool Reverse, Flip;
        Color[] pixels;
        SolidColorBrush[] dots;
        int drawnRows, drawnCols;
        void UpdateDots(Color[] frame)
        {
            for (int i = 0; i < frame.Length; i++)
            {
                var c = frame[i];
                if (c.R == 0 && c.G == 0 && c.B == 0)
                    c = Color.FromRgb(36, 39, 47);
                if (dots[i].Color != c)
                    dots[i].Color = c;
            }
        }

        public Color[] Frame
        {
            get
            {
                return pixels;
            }

            set
            {
                pixels = value;
                if (dots != null && value != null && Rows == drawnRows && Cols == drawnCols && value.Length == dots.Length)
                    UpdateDots(value);
                else
                    InvalidateVisual();
            }
        }

        // Preserve empty bins and the black space above each column.
        internal static double SpectrumPixel(double band, double level, double gain, double y, int rows)
        {
            double height = Math.Sqrt(ColorMath.Clamp((band - .008) * 1.48));
            return ColorMath.Clamp(height * rows - (1 - y) * (rows - 1));
        }

        internal static Color[] CreateFrame(int rows, int cols, AudioSnapshot audio, Color accent, double gain, double power)
        {
            return BuildFrame(rows, cols, audio, accent, Colors.White, gain, power, 0, 0, "频谱", 0, false, false);
        }

        internal static Color[] BuildFrame(int rows, int cols, AudioSnapshot audio, Color accent, Color secondary, double gain, double power, double time, double pulse, string mode, int direction, bool reverse, bool flip, bool react = false, double visibleFloor = 0, Color[] reuse = null)
        {
            if (rows < 1 || cols < 1 || rows * cols > 1500)
                throw new ArgumentOutOfRangeException();
            if (mode == "位置校验")
            {
                reverse = false;
                flip = false;
                direction = 0;
            }

            bool music = EffectEngine.IsAudio(mode), strip = rows == 1 || cols == 1;
            var colors = reuse != null && reuse.Length == rows * cols ? reuse : new Color[rows * cols];
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    double nx = cols == 1 ? .5 : x / (double)(cols - 1), ny = rows == 1 ? .5 : y / (double)(rows - 1);
                    if (reverse)
                        nx = 1 - nx;
                    if (flip)
                        ny = 1 - ny;
                    // Strip follows the actual long axis, including vertical strips.
                    double u = cols == 1 ? ny : nx;
                    if (strip && (direction == 1 || direction == 3))
                        u = 1 - u;
                    Color c;
                    if (mode == "位置校验")
                    {
                        if (strip)
                        {
                            c = u < .13 ? Colors.Red : u > .87 ? Colors.Lime : Math.Abs(u - .5) < .045 ? Colors.White : Colors.Black;
                        }
                        else
                        {
                            bool left = nx < .15, right = nx > .85, top = ny < .18, bottom = ny > .82;
                            c = left && top ? Colors.Red : right && top ? Colors.Lime : left && bottom ? Colors.Blue : right && bottom ? Colors.Gold : Math.Abs(nx - .5) < .055 && Math.Abs(ny - .5) < .10 ? Colors.White : Colors.Black;
                        }

                        double calibration = power <= 0 ? 0 : Math.Max(visibleFloor, Math.Min(Math.Max(.40, visibleFloor + .05), power));
                        colors[y * cols + x] = ColorMath.Multiply(c, calibration);
                        continue;
                    }
                    else if (mode == "频谱")
                    {
                        double amplitude = ColorMath.Clamp(EffectEngine.Band(audio, u) * gain);
                        double on = strip ? amplitude : SpectrumPixel(amplitude, audio.Level, gain, ny, rows);
                        c = ColorMath.Multiply(ColorMath.Lerp(accent, secondary, u), on);
                    }
                    else
                        c = EffectEngine.AtPoint(mode, accent, accent, secondary, strip ? u : nx, strip ? .5 : ny, time, audio, gain, pulse, strip ? 0 : direction);
                    if (react && !music)
                        c = EffectEngine.MusicModulation(c, audio, gain, pulse);
                    var scaled = ColorMath.Multiply(c, power);
                    colors[y * cols + x] = music || react ? ColorMath.VisibleLed(scaled, visibleFloor) : scaled;
                }

            return colors;
        }

        protected override void OnRender(DrawingContext d)
        {
            var colors = Frame != null && Frame.Length == Rows * Cols ? Frame : BuildFrame(Rows, Cols, Audio, Accent, Secondary, Gain, Power, Time, Pulse, Mode, Direction, Reverse, Flip);
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            double padding = 12;
            double cell = Math.Max(.1, Math.Min((ActualWidth - padding * 2) / Cols, (ActualHeight - padding * 2) / Rows));
            double ox = (ActualWidth - Cols * cell) / 2, oy = (ActualHeight - Rows * cell) / 2;
            // One-dimensional strips remain narrow; a 2D matrix keeps square pixels and correct aspect ratio.
            var bounds = new Rect(ox - 4, oy - 4, Cols * cell + 8, Rows * cell + 8);
            d.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 17, 22)), new Pen(new SolidColorBrush(Color.FromRgb(50, 54, 65)), 1), bounds, 5, 5);
            if (dots == null || dots.Length != colors.Length)
                dots = Enumerable.Range(0, colors.Length).Select(i => new SolidColorBrush()).ToArray();
            drawnRows = Rows;
            drawnCols = Cols;
            UpdateDots(colors);
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Cols; x++)
                {
                    double gap = Math.Min(2, cell * .12);
                    var rect = new Rect(ox + x * cell + gap, oy + y * cell + gap, Math.Max(.05, cell - gap * 2), Math.Max(.05, cell - gap * 2));
                    d.DrawRoundedRectangle(dots[y * Cols + x], null, rect, Math.Min(2, cell * .18), Math.Min(2, cell * .18));
                }
        }
    }
}
