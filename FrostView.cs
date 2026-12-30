using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;

namespace AuroraLite
{
    // 点阵和机身分层，刷新灯效时无需重绘整张键盘。
    internal sealed class FrostView : FrameworkElement
    {
        const int W = 1080;
        readonly int H;
        const double U = W / 18.0;
        readonly int[] pixels;
        readonly WriteableBitmap picture;
        readonly int[] colors = new int[67];
        readonly BitmapSource panel, wing;
        struct Sample
        {
            internal int index, baseRgb, alpha, light;
        }

        readonly List<Sample>[] lookup = new List<Sample>[67];
        readonly int[] grid = new int[64 * 5];
        internal readonly int CapIndex;
        internal double Scale = 1;

        // 默认视角和旋转网格读取同一张实时贴图。坐标原点在键盘中心，1 U 等于一个字母键的间距。
        internal BitmapSource Surface { get { return picture; } }
        internal Point SurfaceUV(double x, double y, double z)
        {
            double u = Studio ? x : .99345 * x - .11425 * y;
            double v = Studio ? Elev * y + .6946584 * z :
                .7163 * (.11425 * x + .99345 * y) + .698 * (z + .36);
            return new Point(.5 + u / 18, .5 - v * U / H);
        }
        // Studio.png: the film's actual 46 degree orthographic shot, 18 units across.
        const double Elev = .7193398;
        bool Studio
        {
            get
            {
                return CapIndex == 0;
            }
        }

        int Locate(double x, double y, int[] map)
        {
            if (Studio)
            {
                int col0 = (int)Math.Floor((x + 8) * 4), row0 = (int)Math.Floor(2.5 - (y - .408) / Elev);
                return row0 < 0 || row0 >= 5 || col0 < 0 || col0 >= 64 ? -1 : map[row0 * 64 + col0];
            }

            // Inverse of Model.py's camera at (-3.45,-30,31). Front skirt and
            // top surface share a center between the two projected heights.
            double v = (y - .698 * .945) / .7163;
            int col = (int)Math.Floor((.99345 * x + .11425 * v + 8) * 4);
            int row = (int)Math.Floor(2.5 + .11425 * x - .99345 * v);
            return row < 0 || row >= 5 || col < 0 || col >= 64 ? -1 : map[row * 64 + col];
        }

        double Unit
        {
            get
            {
                return Math.Min(ActualWidth / 17.65, ActualHeight / (Studio ? 5.92 : 7.08)) * Scale;
            }
        }

        int[] targets = new int[0];
        readonly IList<KeyDef> layout;
        internal void FocusKeys(int[] next)
        {
            targets = next;
            InvalidateVisual();
        }

        internal int ZoneHit(Point p)
        {
            double u = Unit;
            if (u <= 0)
                return -1;
            double x = (p.X - ActualWidth * .5) / u, y = (p.Y - ActualHeight * .5) / u + .09;
            if (!Studio)
            {
                y += x * .0824;
            }

            if (Math.Abs(x) > 8.04)
                return -1;
            if (Math.Abs(y - 2.299) < .305)
                return 1;
            if (Studio && Math.Abs(y + 2.43) < .095)
                return 2;
            return -1;
        }

        internal int Hit(Point p)
        {
            double u = Unit;
            return u <= 0 ? -1 : Locate((p.X - ActualWidth * .5) / u, (ActualHeight * .5 - p.Y) / u - .09, grid);
        }

        internal void TestHits(IList<KeyDef> layout)
        {
            if (Studio && (ZoneHit(new Point(ActualWidth * .5, ActualHeight * .5 + (2.299 - .09) * Unit)) != 1 || ZoneHit(new Point(ActualWidth * .5, ActualHeight * .5 + (-2.43 - .09) * Unit)) != 2))
                throw new Exception("Front/rear hit zones");
            for (int i = 0; i < layout.Count; i++)
            {
                var k = layout[i];
                double x = k.X + k.W / 2 - 8, y = 2 - k.Y;
                double cx = ActualWidth * .5 + Unit * (.99345 * x - .11425 * y);
                double cy = ActualHeight * .5 - Unit * (.09 + .7163 * (.11425 * x + .99345 * y) + .698 * 1.13);
                if (Studio)
                {
                    cx = ActualWidth * .5 + Unit * x;
                    cy = ActualHeight * .5 - Unit * (.09 + Elev * y + .408);
                }

                if (Hit(new Point(cx, cy)) != i || lookup[i].Count == 0)
                    throw new Exception("Frost hit " + i);
                if (!Studio)
                    continue;
                // The emitting surface is projected below the legend, including
                // the extra four illuminated positions under the space bar.
                int side = k.Code == 44 ? 2 : 0;
                for (int d = -side; d <= side; d++)
                {
                    double tx = x + d, ty = Elev * y + .046;
                    if (!lookup[i].Exists(sample =>
                    {
                        double sx = (sample.index % W + .5 - W / 2) / U, sy = (H / 2 - sample.index / W - .5) / U;
                        return sample.light > 25 && Math.Abs(sx - tx) < .12 && Math.Abs(sy - ty) < .15;
                    }))
                        throw new Exception("Missing projected light " + k.Label + " " + d);
                }
            }
        }

        internal FrostView(IList<KeyDef> keys, int style, BitmapSource front, BitmapSource rear)
        {
            CapIndex = style;
            layout = keys;
            H = Studio ? 445 : 456;
            pixels = new int[W * H];
            picture = new WriteableBitmap(W, H, 96, 96, PixelFormats.Pbgra32, null);
            panel = front;
            wing = rear;
            IsHitTestVisible = false;
            for (int j = 0; j < grid.Length; j++)
                grid[j] = -1;
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                lookup[i] = new List<Sample>();
                colors[i] = -1;
                for (int j = 0; j < (int)(k.W * 4); j++)
                    grid[(int)k.Y * 64 + (int)(k.X * 4) + j] = i;
            }

            using (var file = Assembly.GetExecutingAssembly().GetManifestResourceStream(Studio ? "Mantello.Studio.png" : "hero" + style + ".png"))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.StreamSource = file;
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.DecodePixelWidth = W;
                image.EndInit();
                image.Freeze();
                var scaled = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
                scaled.CopyPixels(new Int32Rect(0, 0, W, H), pixels, W * 4, 0);
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                int p = pixels[i], r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
                int energy = r - Math.Max(g, b);
                if (energy < 6)
                    continue;
                double x = (i % W + .5 - W / 2) / U, y = (H / 2 - i / W - .5) / U;
                // 灯珠朝向用户。按灯面投影定位发光点，点击命中仍按键帽顶面计算。
                double sampleY = Studio ? y + .25 : y;
                int key = Locate(x, sampleY, grid);
                if (key < 0)
                    key = Locate(x, sampleY + .21, grid);
                if (key < 0)
                    key = Locate(x, sampleY - .18, grid);
                if (key < 0)
                {
                    double best = Double.MaxValue;
                    for (int j = 0; j < keys.Count; j++)
                    {
                        var k = keys[j];
                        double x0 = k.X + k.W / 2 - 8, y0 = 2 - k.Y;
                        double dx = Math.Max(0, Math.Abs((Studio ? x0 : .99345 * x0 - .11425 * y0) - x) - k.W * .46);
                        double dy = Studio ? Elev * y0 + .408 - y : .7163 * (.11425 * x0 + .99345 * y0) + .698 * .9 - y;
                        if (dx * dx + dy * dy < best)
                        {
                            best = dx * dx + dy * dy;
                            key = j;
                        }
                    }
                }

                int neutral = r - energy;
                lookup[key].Add(new Sample { index = i, alpha = p & unchecked((int)0xff000000), baseRgb = neutral * 0x10101, light = energy });
            }
        }

        internal void Paint(Color[] frame)
        {
            bool dirty = false;
            for (int i = 0; i < 67; i++)
            {
                Color c = frame[i];
                int rgb = (c.R << 16) | (c.G << 8) | c.B;
                if (colors[i] == rgb)
                    continue;
                dirty = true;
                colors[i] = rgb;
                var group = lookup[i];
                for (int j = 0; j < group.Count; j++)
                {
                    var sample = group[j];
                    int e = sample.light;
                    pixels[sample.index] = sample.alpha | (sample.baseRgb + (((c.R * e / 255) << 16) | ((c.G * e / 255) << 8) | (c.B * e / 255)));
                }
            }

            if (dirty)
                picture.WritePixels(new Int32Rect(0, 0, W, H), pixels, W * 4, 0);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double u = Unit, x = ActualWidth * .5, y = ActualHeight * .5 - .09 * u;
            if (u <= 0)
                return;
            if (Studio)
            {
                dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(225, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)), null, new Point(x, y + 2.36 * u), 9.6 * u, 1.24 * u);
                dc.DrawImage(wing, new Rect(x - 7.88 * u, y - 2.46 * u, 15.76 * u, .061 * u));
                dc.DrawImage(picture, new Rect(x - 9 * u, y - H / (2 * U) * u, 18 * u, H / U * u));
                dc.DrawImage(panel, new Rect(x - 7.94 * u, y + 2.085 * u, 15.88 * u, .428 * u));
            }
            else
            {
                dc.PushTransform(new RotateTransform(-4.71, x, y));
                dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(230, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)), null, new Point(x, y + 2.13 * u), 9 * u, 1.14 * u);
                dc.DrawImage(wing, new Rect(x - 7.9 * u, y - 2.25 * u, 15.64 * u, .066 * u));
                dc.Pop();
                dc.DrawImage(picture, new Rect(x - 9 * u, y - 3.8 * u, 18 * u, 7.6 * u));
                double cx = x + .337 * u, cy = y + 2.285 * u;
                dc.PushTransform(new RotateTransform(-4.71, cx, cy));
                dc.DrawImage(panel, new Rect(cx - 7.84 * u, cy - .224 * u, 15.68 * u, .448 * u));
                dc.Pop();
            }

            if (targets.Length == 0)
                return;
            var ring = new Pen(Brushes.White, 1.6);
            var outline = new Pen(new SolidColorBrush(Color.FromArgb(167, 0, 0, 0)), 3.7);
            foreach (int n in targets)
            {
                if (n < 0 || n >= layout.Count)
                    continue;
                var k = layout[n];
                double tx = k.X + k.W / 2 - 8, ty = 2 - k.Y;
                double ox = x + u * (Studio ? tx : .99345 * tx - .11425 * ty);
                double oy = y - u * (Studio ? Elev * ty + .408 : .7163 * (.11425 * tx + .99345 * ty) + .698 * 1.05);
                var area = new Rect(ox - (k.W - .066) * u / 2, oy - .34 * u, (k.W - .066) * u, .68 * u);
                if (!Studio)
                    dc.PushTransform(new RotateTransform(-4.71, ox, oy));
                dc.DrawRoundedRectangle(null, outline, area, 4, 4);
                dc.DrawRoundedRectangle(null, ring, area, 4, 4);
                if (!Studio)
                    dc.Pop();
            }
        }
    }
}
