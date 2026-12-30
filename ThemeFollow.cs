using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // The rail is a single retained drawing. Only brush colors change on a main color edit.
        static Brush FrostGrain()
        {
            const int n = 96;
            var random = new Random(652);
            var pixels = new byte[n * n * 4];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int value = random.Next(-10, 7);
                byte tone = (byte)(value > 0 ? 255 : 0);
                pixels[i] = pixels[i + 1] = pixels[i + 2] = tone;
                pixels[i + 3] = (byte)Math.Abs(value);
            }

            var image = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, pixels, n * 4);
            image.Freeze();
            var noise = new ImageBrush(image)
            {
                TileMode = TileMode.Tile,
                ViewportUnits = BrushMappingMode.Absolute,
                Viewport = new Rect(0, 0, n, n)
            };
            noise.Freeze();
            return noise;
        }

        static RadialGradientBrush SoftReflect(Color c)
        {
            return new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
        }

        readonly RadialGradientBrush stageLight = SoftReflect(Tone("1FFF2234"));
        readonly RadialGradientBrush railTint = SoftReflect(Tone("27FF6473"));
        Color? appliedAccent;
        void InstallAcrylic(DockPanel rail)
        {
            var pane = new DrawingGroup();
            var rect = new Rect(0, 0, 210, 900);
            using (var dc = pane.Open())
            {
                dc.PushClip(new RectangleGeometry(rect));
                dc.DrawRectangle(RailFill, null, rect);
                dc.DrawEllipse(SoftReflect(Tone("30EBF3FF")), null, new Point(22, -8), 244, 251);
                dc.DrawEllipse(railTint, null, new Point(225, 162), 225, 327);
                dc.DrawEllipse(SoftReflect(Tone("087A7D89")), null, new Point(-24, 655), 178, 356);
                dc.DrawRectangle(Wash(54, "16000000", "05FFFFFF", "00FFFFFF", "0E08080B"), null, rect);
                dc.DrawRectangle(FrostGrain(), null, rect);
                dc.DrawRectangle(Wash(0, "00000000", "1C05080A"), null, new Rect(200, 0, 10, 900));
                dc.DrawRectangle(Wash(90, "B5FFFFFF", "30D5E1F3", "56E8EEFF", "23A7ADBC"), null, new Rect(209, 0, 1, 900));
                dc.DrawRectangle(Wash(0, "8FFFFFFF", "20F5F9FF"), null, new Rect(0, 0, 210, 1));
                dc.Pop();
            }

            rail.Background = new DrawingBrush(pane)
            {
                Stretch = Stretch.Fill,
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = rect
            };
            rail.SnapsToDevicePixels = true;
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible)
                    FollowKeyboardColor(DisplayTint);
            };
            StateChanged += (s, e) =>
            {
                if (IsVisible && WindowState != WindowState.Minimized)
                    FollowKeyboardColor(DisplayTint);
            };
        }

        static string FollowPath
        {
            get
            {
                return Path.Combine(Path.GetDirectoryName(LookPath), "follow-light.dat");
            }
        }

        static bool ReadFollow(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return true;
                using (var f = File.OpenRead(path))
                    return f.ReadByte() != 0;
            }
            catch (IOException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }

        static void StoreFollow(string path, bool enabled)
        {
            if (enabled == ReadFollow(path))
                return;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(temp, new byte[] { (byte)(enabled ? 1 : 0) });
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        static Color AccentForUi(Color input)
        {
            // Keep the chosen hue, raising very dark primaries so black text remains legible.
            double h, s, v;
            ColorMath.ToHsv(input, out h, out s, out v);
            if (v < .015)
                return Color.FromRgb(180, 190, 204);
            var c = ColorMath.Hsv(h, Math.Min(.82, s), Math.Max(.87, v));
            while (.2126 * c.ScR + .7152 * c.ScG + .0722 * c.ScB < .27)
                c = ColorMath.Lerp(c, Colors.White, .10);
            return c;
        }

        void FollowKeyboardColor(Color color)
        {
            if (appearance == null || (!IsVisible && started) || WindowState == WindowState.Minimized)
                return;
            Color c = appearance.Follow ? AccentForUi(color) : lookColors[appearance.Theme];
            if (appliedAccent.HasValue && appliedAccent.Value == c)
                return;
            appliedAccent = c;
            ThemeLight.Color = daylight ? ColorMath.Lerp(c, Tone("142038"), .53) : ColorMath.Lerp(c, Colors.White, .36);
            ThemeEdge.Color = ColorMath.Lerp(c, Colors.Black, .42);
            ChangeStops(ActionFill, ColorMath.Lerp(c, Colors.White, .24), c, ColorMath.Lerp(c, Colors.Black, .07));
            // Templates can freeze their resource. Never share a brush that must stay mutable.
            Resources["AuroraAccent"] = ActionFill.Clone();
            ChangeStops(ActiveFill, Color.FromArgb(55, c.R, c.G, c.B), Color.FromArgb(34, c.R, c.G, c.B), Color.FromArgb(10, c.R, c.G, c.B));
            Resources["AuroraSelection"] = ActiveFill.Clone();
            if (overview != null && currentPage == OverviewPage)
                overview.Accent(c);
            stageLight.GradientStops[0].Color = Color.FromArgb(32, c.R, c.G, c.B);
            stageLight.GradientStops[1].Color = Color.FromArgb(0, c.R, c.G, c.B);
            var tint = railTint.GradientStops;
            tint[0].Color = Color.FromArgb(31, c.R, c.G, c.B);
            tint[1].Color = Color.FromArgb(0, c.R, c.G, c.B);
            var glass = ColorMath.Lerp(daylight ? Colors.White : Color.FromRgb(32, 36, 42), c, .043);
            ((GradientBrush)GlassFill).GradientStops[0].Color = Color.FromArgb(232, glass.R, glass.G, glass.B);
        }
    }
}
