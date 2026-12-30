using System;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Threading;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Windows.Controls;

namespace AuroraLite
{
    internal sealed partial class OverviewCanvas : FrameworkElement
    {
        const double W = 1360, H = 900;
        internal OverviewCanvas()
        {
            Width = W - 270;
            Height = H - 75;
            Focusable = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            MouseDown += Down;
            MouseMove += Move;
            MouseUp += (o, e) =>
            {
                if (drag > 0)
                {
                    drag = 0;
                    ReleaseMouseCapture();
                    Repaint();
                }
            };
            MouseLeave += (o, e) =>
            {
                Hover(-1);
            };
            LostMouseCapture += (o, e) =>
            {
                drag = 0;
                Repaint();
            };
            MouseWheel += (o, e) =>
            {
                if (panel == 0 && R(272, 145, 1088, 501).Contains(Local(e)))
                {
                    zoom = Math.Max(.84, Math.Min(1.1, zoom + Math.Sign(e.Delta) * .04));
                    Repaint();
                }
            };
            KeyDown += (o, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    if (panel != 0)
                        panel = 0;
                    else
                        Home();
                }
                else if (panel == 0 && e.Key == Key.Space && !e.IsRepeat)
                {
                    mode = 0;
                    Animate(to > .5 ? 0 : 1, -1, false);
                }
                else if (panel == 0 && e.Key == Key.Home)
                    Home();
                else if (panel == 0 && e.Key >= Key.D1 && e.Key <= Key.D6)
                    SelectLayer((int)e.Key - (int)Key.D1);
                Repaint();
            };
            Unloaded += (o, e) => Suspend();
        }

        int mode, cap, zone, drag, panel, sel = -1, hover = -1, lastKey = -1;
        double split, flat, zoom = 1, angle, downX, oldAngle;
        internal bool AllowMotion { get { return motion && SystemParameters.ClientAreaAnimation; } }
        bool motion = SystemParameters.ClientAreaAnimation, grid = true, rendering;
        int[] hues =
        {
            0,
            0,
            0
        };
        double[] power =
        {
            1,
            1,
            1
        };
        int cachedCap;
        void LimitCache()
        {
            if (cachedCap != cap)
            {
                foreach (var k in cache.Keys.Where(k => k.StartsWith("cap") || k.StartsWith("hero") || k.StartsWith("plan")).ToArray())
                    cache.Remove(k);
                cachedCap = cap;
            }

            if (rendering || drag > 0)
                return;
            if ((flat > .99 || split == 0) && cache.Count > 2)
            {
                var keep = (flat > .9 ? "plan" : "hero") + cap;
                foreach (var k in cache.Keys.Where(k => !k.StartsWith(keep) && !k.StartsWith("sample")).ToArray())
                    cache.Remove(k);
            }
        }

        string[] colors =
        {
            "FF2234",
            "66D9FF",
            "BF8BFF",
            "FFC16A",
            "F1F6FF",
            "FF2234",
            "FF2234",
            "FF2234"
        };
        string[] caps =
        {
            "烟黑果冻",
            "纯黑侧刻",
            "磨砂黑",
            "银白侧刻"
        };
        string[] zones =
        {
            "主键区",
            "前沿点阵",
            "背后灯条"
        };
        string[] layers =
        {
            "键帽",
            "磁轴",
            "定位板",
            "PCB 与灯珠",
            "填充层",
            "外壳"
        };
        string[] source =
        {
            "客服确认",
            "待实物确认",
            "系列参考",
            "客服确认",
            "系列参考",
            "实拍可见"
        };
        string[] info =
        {
            "Cherry 原厂高度，空格 6.25U。右 Shift 按布局为 1.75U。更换前核对轴心、裙边和卫星轴。",
            "轴心上下运动带动键帽。键帽能装上，不代表磁轴能互换。具体型号与行程待确认。",
            "开孔固定轴体，帮助按键保持对齐。图中开孔与板厚为示意，材质和固定方式待确认。",
            "下灯位靠近使用者。空格中间 1 颗、左右各 2 颗，与前沿四排点阵独立。",
            "夹心、轴下垫和底棉可能分散在不同位置，用来缓冲和吸音。图中合并展示，材质与顺序待确认。",
            "前沿近乎通长，竖向四排。按驱动 98 列绘制，背灯 12 个控制点。背板、接口与固定件待确认。"
        };
        List<KeyDef> keys = KeyboardModel.Build();
        HashSet<int> picked = new HashSet<int>();
        class Hit
        {
            public Rect R;
            public Action A;
            public int L;
            public Func<Point, bool> Check;
        }

        List<Hit> hits = new List<Hit>();
        void Bind(Rect r, Action a, int layer = -1, Func<Point, bool> check = null)
        {
            hits.Add(new Hit { R = r, A = a, L = layer, Check = check });
        }

        Hit Find(Point p)
        {
            for (int i = hits.Count - 1; i >= 0; i--)
            {
                var h = hits[i];
                if (h.R.Contains(p) && (h.Check == null || h.Check(p)))
                    return h;
            }

            return null;
        }

        Point Local(MouseEventArgs e)
        {
            Point q = e.GetPosition(this);
            return Pt(q.X + 270, q.Y + 75);
        }

        Point mouse;
        void Down(object o, MouseButtonEventArgs e)
        {
            Focus();
            mouse = Local(e);
            var hit = Find(mouse);
            if (e.ChangedButton == MouseButton.Right && panel == 0)
            {
                drag = 3;
                downX = mouse.X;
                oldAngle = angle;
            }
            else if (hit != null && e.ChangedButton == MouseButton.Left)
                hit.A();
            if (drag > 0)
                CaptureMouse();
            Repaint();
        }

        void Move(object o, MouseEventArgs e)
        {
            mouse = Local(e);
            if (drag == 1)
            {
                Scrub(mouse.X);
                return;
            }

            if (drag == 2)
            {
                Bright(mouse.X);
                return;
            }

            if (drag == 3)
            {
                angle = Math.Max(-8, Math.Min(8, oldAngle + (mouse.X - downX) / 21));
                Repaint();
                return;
            }

            var hit = Find(mouse);
            Cursor = hit == null ? Cursors.Arrow : Cursors.Hand;
            Hover(hit == null ? -1 : hit.L);
        }

        void Hover(int n)
        {
            if (n == hover)
                return;
            hover = n;
            Repaint();
        }

        void Repaint()
        {
            if (!sleeping)
                InvalidateVisual();
        }

        static double Clamp(double x)
        {
            return Math.Max(0, Math.Min(1, x));
        }

        void Scrub(double x)
        {
            Stop();
            if (release != null)
                release.Stop();
            pressed = false;
            mode = 0;
            sel = hover = -1;
            flat = 0;
            split = Clamp((x - 552) / 532);
            to = split;
            tt = 0;
            target = -1;
            focusAmt = 0;
            lights = endLights = 0;
            Array.Clear(prominence, 0, 6);
            Repaint();
        }

        void Bright(double x)
        {
            power[zone] = Clamp((x - 1092) / 156);
            Repaint();
        }

        void Home()
        {
            mode = 0;
            angle = 0;
            zoom = 1;
            hover = -1;
            Animate(0, -1, false);
        }

        void SelectLayer(int i)
        {
            mode = 0;
            Animate(1, i, false);
        }

        void Page(int n)
        {
            mode = n;
            zoom = 1;
            angle = 0;
            hover = -1;
            Animate(n == 1 ? .50 : n == 2 ? 1 : 0, n == 2 ? 1 : -1, n == 3);
        }

        void Stop()
        {
            if (rendering)
            {
                CompositionTarget.Rendering -= Tick;
                rendering = false;
            }

            watch.Stop();
        }

        readonly DrawingGroup drawing = new DrawingGroup();
        bool sleeping = true;
        internal void Suspend()
        {
            if (sleeping)
                return;
            Finish();
            if (release != null)
                release.Stop();
            pressed = false;
            hover = -1;
            drag = 0;
            sleeping = true;
            drawing.Children.Clear();
            cache.Clear();
            hits.Clear();
            ReleaseMouseCapture();
        }

        double from, to, ft, tt, focusAmt, fromFocus, lights, oldLights, endLights;
        double[] prominence = new double[6], oldProminence = new double[6];
        int target = -1;
        Stopwatch watch = new Stopwatch();
        void Animate(double v, int n, bool top)
        {
            Stop();
            if (release != null)
                release.Stop();
            pressed = false;
            from = split;
            ft = flat;
            to = v;
            tt = top ? 1 : 0;
            fromFocus = sel == n ? focusAmt : 0;
            sel = target = n;
            oldLights = lights;
            endLights = mode == 1 ? 1 : 0;
            Array.Copy(prominence, oldProminence, 6);
            if (!motion)
            {
                Step(1);
                return;
            }

            watch.Restart();
            CompositionTarget.Rendering += Tick;
            rendering = true;
        }

        void Step(double t)
        {
            t = Clamp(t);
            double q = t * t * (3 - 2 * t);
            split = from + (to - from) * q;
            flat = ft + (tt - ft) * q;
            focusAmt = fromFocus + ((target >= 0 ? 1.0 : 0) - fromFocus) * q;
            lights = oldLights + (endLights - oldLights) * q;
            for (int j = 0; j < 6; j++)
                prominence[j] = oldProminence[j] * (1 - q) + (target == j ? q : 0);
            Repaint();
        }

        void Finish()
        {
            if (rendering)
            {
                Step(1);
                Stop();
            }

            Repaint();
        }

        void Tick(object sender, EventArgs e)
        {
            double t = watch.Elapsed.TotalMilliseconds / 490;
            if (t >= 1)
                Finish();
            else
                Step(t);
        }

        readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
        BitmapSource Art(string n)
        {
            BitmapSource img;
            if (cache.TryGetValue(n, out img))
                return img;
            using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream(n + ".png"))
            {
                var f = BitmapFrame.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                img = f.Format == PixelFormats.Bgra32 ? (BitmapSource)f : new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0);
                img.Freeze();
            }

            cache[n] = img;
            return img;
        }

        // The red channel is baked into the offline render. Tint only illuminated pixels.
        BitmapSource Lit(string n)
        {
            if (n == "silverShell" || n == "shell" || n == "foam" || n == "plate")
                return Art(n);
            int amt = drag == 2 && zone == 0 ? (int)Math.Round(20 * power[0]) * 5 : (int)Math.Round(100 * power[0]);
            if ((hues[0] == 0 || colors[hues[0]] == "FF2234") && amt == 100)
                return Art(n);
            string id = n + "#" + colors[hues[0]] + "." + amt;
            BitmapSource img;
            if (cache.TryGetValue(id, out img))
                return img;
            foreach (var k in cache.Keys.Where(k => k.StartsWith(n + "#")).ToArray())
                cache.Remove(k);
            var src = Art(n);
            int w = src.PixelWidth, h = src.PixelHeight;
            var p = new byte[w * h * 4];
            src.CopyPixels(p, w * 4, 0);
            var c = C(colors[hues[0]]);
            double f = amt / 25500.0;
            for (int i = 0; i < p.Length; i += 4)
            {
                int val = p[i + 2] - Math.Max(p[i], p[i + 1]);
                if (val < 8 || p[i + 3] == 0)
                    continue;
                int gray = p[i + 2] - val;
                p[i + 2] = (byte)Math.Min(255, gray + c.R * val * f);
                p[i + 1] = (byte)Math.Min(255, p[i + 1] + Math.Max(0, c.G - 24) * val * f);
                p[i] = (byte)Math.Min(255, p[i] + Math.Max(0, c.B - 34) * val * f);
            }

            img = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4);
            img.Freeze();
            cache[id] = img;
            return img;
        }

        DrawingGroup pattern;
        DrawingContext d;
        static Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        static Color C(string s)
        {
            return B(s).Color;
        }

        static SolidColorBrush B(string s)
        {
            if (brushes.Count > 256)
                brushes.Clear();
            SolidColorBrush v;
            if (!brushes.TryGetValue(s, out v))
            {
                v = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#" + s));
                v.Freeze();
                brushes[s] = v;
            }

            return v;
        }

        const string white = "F3F4F6", muted = "A0A5AF", dim = "88909D", edge = "28FFFFFF";
        string red = "FF4052";
        static Brush Grad(string a, string b, int dir = 90)
        {
            return new LinearGradientBrush(C(a), C(b), dir);
        }

        static Pen P(string c, double w = 1)
        {
            return new Pen(B(c), w);
        }

        static Point Pt(double x, double y)
        {
            return new Point(x, y);
        }

        static Rect R(double x, double y, double w, double h)
        {
            return new Rect(x, y, w, h);
        }

        void Box(Rect r, Brush b, double rad = 0, string border = null)
        {
            d.DrawRoundedRectangle(b, border == null ? null : P(border), r, rad, rad);
        }

        bool day;
        internal void ChangeSurface(bool light)
        {
            day = light;
            pattern = null;
            Repaint();
        }

        string Surface(string value)
        {
            if (!day) return value;
            switch(value)
            {
                case "F0F1F3": return "23324B";
                case "E80D0F12": return "F7F9FC";
                case "F414161B": return "E9EFF7";
                case "EB181B20": case "1D2025": case "1F2229": return "FFFFFF";
                case "343842": case "2B2F37": return "CFDBEB";
            }
            if (value.Length == 8 && value[2] == '1' && value[0]=='F') return "FCFFFFFF";
            return value;
        }

        void Box(Rect r, string b, double rad = 0, string border = null)
        {
            Box(r, B(Surface(b)), rad, day && border == edge ? "4495A4BA" : border);
        }

        void Line(double a, double b, double x, double y, string c = edge, double w = 1)
        {
            d.DrawLine(P(c, w), Pt(a, b), Pt(x, y));
        }

        void Dot(double x, double y, double r, string c, string border = null)
        {
            d.DrawEllipse(B(c), border == null ? null : P(border), Pt(x, y), r, r);
        }

        void Halo(double x, double y, double w, double h, string c)
        {
            var v = C(c);
            var g = new RadialGradientBrush(v, Color.FromArgb(0, v.R, v.G, v.B));
            d.DrawEllipse(g, null, Pt(x, y), w, h);
        }

        void T(string s, double x, double y, double size = 14, string col = white, bool bold = false, int align = 0, double wrap = 0, string font = "Microsoft YaHei UI")
        {
            if (day && col != red)
                col = col == "15171A" ? "FFFFFF" : col == white ? "14223A" : "41546C";
            var ft0 = new FormattedText(s, CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, new Typeface(new FontFamily(font), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, B(col), 1.0);
            if (wrap > 0)
            {
                ft0.MaxTextWidth = wrap;
                ft0.LineHeight = size * 1.55;
            }

            d.DrawText(ft0, Pt(x - (align == 1 ? ft0.Width / 2 : align == 2 ? ft0.Width : 0), y));
        }

        void I(string g, double x, double y, double size = 16, string col = white)
        {
            T(g, x, y, size, col, false, 0, 0, "Segoe MDL2 Assets");
        }

        void Mono(string s, double x, double y, double size = 12, string color = muted, int align = 0)
        {
            T(s, x, y, size, color, false, align, 0, "Consolas");
        }

        void Button(string title, Rect r, Action action, bool active = false, string glyph = null)
        {
            bool over = panel == 0 && r.Contains(mouse);
            Box(r, active ? "F0F1F3" : over ? "343842" : "1F2229", 7, active ? "60FFFFFF" : edge);
            if (glyph != null)
                I(glyph, r.X + 12, r.Y + r.Height / 2 - 7, 14, active ? "15171A" : muted);
            T(title, r.X + r.Width / 2 + (glyph != null ? 10 : 0), r.Y + r.Height / 2 - 10, 14, active ? "15171A" : white, true, 1);
            Bind(r, action);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (sleeping)
                return;
            using (var ctx = drawing.Open())
                Draw(ctx);
            dc.DrawDrawing(drawing);
        }

        void Draw(DrawingContext dc)
        {
            d = dc;
            d.PushTransform(new TranslateTransform(-270, -75));
            hits.Clear();
            d.PushClip(new RectangleGeometry(R(0, 0, W, H)));
            Box(R(0, 0, W, H), "E80D0F12");
            Halo(824, 327, 765, 528, (day ? "10" : "28") + red);
            if (grid)
            {
                if (pattern == null)
                {
                    pattern = new DrawingGroup();
                    using (var ctx = pattern.Open())
                        for (int y = 103; y < 647; y += 22)
                            for (int x = 307; x < 1340; x += 22)
                                ctx.DrawEllipse(B(day ? "40516584" : "22C1CEDB"), null, Pt(x, y), .8, .8);
                    pattern.Freeze();
                }

                d.DrawDrawing(pattern);
            }

            LimitCache();
            Scene();
            Bar();
            Controls();
            if (panel != 0)
                Overlay();
            d.Pop();
            d.Pop();
            d = null;
        }
    }
}
