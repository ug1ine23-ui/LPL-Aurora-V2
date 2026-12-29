using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LedColors = System.Windows.Media.Colors;
using System.Windows.Media.Imaging;

// 只加载当前编译好的程序，不启动驱动。测试到封包为止，不打开或写入 USB。
partial class Walkthrough
{
    delegate byte[] Pack(byte area, int packet, Color[] colors, bool[] mask, int start, byte[] buffer);
    delegate Color[] Map(Color[] colors, int rows, int columns, int order);

    static object Area(byte id, int rows, int columns)
    {
        var type = app.GetType("AuroraLite.LightingArea", true);
        return Activator.CreateInstance(type, id, (byte)1, rows, columns);
    }

    static void CheckRouting()
    {
        var areas = (IList)Get(Field("device"), "Areas");
        Check(areas.Count == 0, "test needs an empty device");
        var front = Area(3, 4, 98);
        var rear = Area(1, 1, 12);
        try
        {
            Call("OpenRailColor", 2);
            areas.Add(rear);
            foreach (var invalid in new[] { Area(0, 4, 98), Area(2, 4, 97), Area(2, 4, 99), Area(2, 2, 196) })
            {
                areas.Add(invalid);
                Check(Call("TargetArt") == null, "front must not fall back to rear");
                areas.Remove(invalid);
            }

            areas.Add(front);
            Check(Call("TargetArt") == front, "front id from current device");
            areas.Add(Area(4, 4, 98));
            Check(Call("TargetArt") == null, "ambiguous front");
            areas.RemoveAt(2);
            Call("OpenRailColor", 3);
            Check(Call("TargetArt") == rear, "rear id from current device");
            areas.Remove(rear);
            foreach (var invalid in new[] { Area(1, 1, 11), Area(1, 1, 13), Area(1, 2, 6) })
            {
                areas.Add(invalid);
                Check(Call("TargetArt") == null, "rear must not fall back to front");
                areas.Remove(invalid);
            }
            Console.WriteLine("PASS missing, ambiguous, reordered, wrong-size and same-size wrong-shape areas");
        }
        finally
        {
            areas.Clear();
        }
    }

    static FrameworkElement GridView { get { return (FrameworkElement)Field("pixelGrid"); } }
    static Color[] Pixels { get { return (Color[])Get(Field("CurrentArt"), "Pixels"); } }

    static Point Center(int index)
    {
        var rect = (Rect)Run(Get(GridView, "Layout"), "Cell", index);
        return new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
    }

    static void Dot(int index, bool erase = false)
    {
        Check((bool)Run(GridView, "StartStroke", Center(index), erase), "hit " + index);
        Run(GridView, "EndStroke");
    }

    static void Drag(int start, int end)
    {
        Check((bool)Run(GridView, "StartStroke", Center(start), false), "start drag");
        Run(GridView, "ContinueStroke", Center(end));
        Run(GridView, "EndStroke");
    }

    // 遍历实际 HID 的 15 点分包。末包复用上一包的缓冲，检查补位的四个字节是否全部为零。
    static void CheckPackets(Pack pack, byte area, Color[] wire, byte[] buffer, int wanted, Color ink)
    {
        for (int start = 0; start < wire.Length; start += 15)
        {
            pack(area, start / 15, wire, null, start, buffer);
            if (buffer[0] != 5 || buffer[1] != 5 || buffer[2] != area || buffer[3] != start / 15)
                throw new Exception("packet header");
            for (int j = 0; j < 15; j++)
            {
                int n = start + j, offset = 4 + j * 4;
                Color c = n == wanted ? ink : LedColors.Black;
                if (buffer[offset] != c.B || buffer[offset + 1] != c.G || buffer[offset + 2] != c.R
                    || buffer[offset + 3] != (n < wire.Length ? 255 : 0))
                    throw new Exception("wrong spot or nonzero tail at " + n + " for " + wanted);
            }
        }
    }

    static void CheckEach(int rows, int cols, byte id)
    {
        object area = Area(id, rows, cols);
        var pack = (Pack)Delegate.CreateDelegate(typeof(Pack),
            app.GetType("AuroraLite.AuroraDevice").GetMethod("FramePacket", BindingFlags.NonPublic | BindingFlags.Static));
        var map = (Map)Delegate.CreateDelegate(typeof(Map), app.GetType("AuroraLite.PixelMapper").GetMethod("ToWire"));
        var ink = Color.FromRgb(235, 58, 117);
        Call("SetZoneColor", ink, false, false);
        Check(Pixels.Length == rows * cols && Pixels.All(c => c == LedColors.Black), "start empty");
        var buffer = new byte[64];
        for (int transform = 0; transform < 4; transform++)
        {
            ((CheckBox)Field("stripReverse")).IsChecked = (transform & 1) != 0;
            ((CheckBox)Field("stripFlip")).IsChecked = (transform & 2) != 0;
            for (int i = 0; i < rows * cols; i++)
            {
                Dot(i);
                var frame = (Color[])Call("OutputFrame", area, silence, 1.0, 0.0, "灯条设计", 0, false);
                Check(frame[i] == ink && frame.Count(c => c != LedColors.Black) == 1, "single dot " + i);
                Check(frame.SequenceEqual((Color[])Get(Field("artPreview"), "Frame")), "preview mismatch " + i);
                int y = i / cols, x = i % cols;
                int[] addresses = {
                    i,
                    y * cols + (y % 2 == 0 ? x : cols - x - 1),
                    x * rows + y,
                    x * rows + (x % 2 == 0 ? y : rows - y - 1)
                };
                for (int order = 0; order < 4; order++)
                    CheckPackets(pack, id, map(frame, rows, cols, order), buffer, addresses[order], ink);
                Dot(i, true);
                Check(Pixels.All(c => c == LedColors.Black), "erase " + i);
            }
        }
        ((CheckBox)Field("stripReverse")).IsChecked = false;
        ((CheckBox)Field("stripFlip")).IsChecked = false;
        Console.WriteLine("PASS {0} x {1}, all centers x 4 orientations x 4 wire orders = {2}", rows, cols, rows * cols * 16);
    }

    static void CheckLayout(int rows, int cols, bool zoom)
    {
        ((CheckBox)Field("magnify")).IsChecked = zoom;
        foreach (Size dim in new[] { new Size(980, 720), new Size(1360, 900) })
        {
            root.Measure(dim);
            root.Arrange(new Rect(dim));
            root.UpdateLayout();
            var layout = Get(GridView, "Layout");
            var start = (Rect)Run(layout, "Cell", 0);
            var end = (Rect)Run(layout, "Cell", rows * cols - 1);
            Check(start.Width >= 5 && end.Right <= GridView.ActualWidth + .01, "grid size " + dim);
            Func<Point, int> hit = point => (int)Run(layout, "Hit", point);
            Check(hit(new Point(start.Left - .01, start.Top)) == -1, "left margin");
            Check(hit(new Point(start.Left, start.Top - .01)) == -1, "top margin");
            Check(hit(new Point(end.Right + .01, end.Bottom - .01)) == -1, "right margin");
            Check(hit(new Point(end.Left, end.Bottom + .01)) == -1, "bottom margin");
            for (int i = 0; i < rows * cols; i++)
            {
                var rect = (Rect)Run(layout, "Cell", i);
                Check(hit(new Point(rect.Left + .01, rect.Top + .01)) == i, "cell begins " + i);
                Check(hit(new Point(rect.Right - .01, rect.Bottom - .01)) == i, "cell ends " + i);
                Point point = Center(i);
                foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
                    Check(hit(new Point(Math.Round(point.X * scale) / scale, Math.Round(point.Y * scale) / scale)) == i, "DPI " + scale);
                if (!zoom)
                {
                    Point absolute = GridView.TranslatePoint(point, root);
                    // 离屏树没有活动 HWND，InputHitTest 会返回 null。用视觉树检查遮挡与滚动裁剪。
                    var hitUi = VisualTreeHelper.HitTest(root, absolute);
                    Check(hitUi != null && hitUi.VisualHit == GridView && GridView.IsHitTestVisible && GridView.IsEnabled,
                        "grid obscured " + dim + " cell " + i + " at " + absolute);
                }
            }
        }
        ((CheckBox)Field("magnify")).IsChecked = false;
        Layout();
    }

    static void Still(string name)
    {
        Draw();
        Pic(name);
    }

    static void Dots()
    {
        Safe();
        CheckRouting();
        Call("OpenRailColor", 2);
        Layout();
        ButtonText("清空重画");
        Still("front-empty");
        CheckLayout(4, 98, false);
        CheckLayout(4, 98, true);
        CheckEach(4, 98, 2);
        Call("SetZoneColor", Color.FromRgb(255, 34, 52), false, false);
        Dot(146);
        Still("front-one");
        Check(((TextBlock)Field("playSummary")).Text.Contains("1 / 392"), "single count");
        Call("SetZoneColor", LedColors.DeepSkyBlue, false, false);
        Check(Pixels[146].R == 255 && Pixels.Count(c => c != LedColors.Black) == 1, "changed prior dot");
        Dot(147);
        ButtonText("撤销");
        Check(Pixels[146].R == 255 && Pixels[147] == LedColors.Black, "undo dot");
        ButtonText("清空重画");
        Drag(0, 97);
        Check(Pixels.Take(98).All(c => c == LedColors.DeepSkyBlue) && Pixels.Skip(98).All(c => c == LedColors.Black), "fast drag skips");
        ButtonText("撤销");
        Check(Pixels.All(c => c == LedColors.Black), "undo entire stroke");
        Run(GridView, "StartStroke", Center(0), false);
        Run(GridView, "ContinueStroke", new Point(-10, -10));
        Run(GridView, "ContinueStroke", Center(391));
        Run(GridView, "EndStroke");
        Check(Pixels.Count(c => c != LedColors.Black) == 2, "drag outside");
        Dot(97); Dot(294);
        Still("front-corners");
        var corners = Pixels.ToArray();
        ButtonText("清空重画");
        ButtonText("撤销");
        Check(corners.SequenceEqual(Pixels), "undo clear");
        ButtonText("清空重画");
        // 仅通过编辑器下笔。红色波形和白色端点都来自真实画布数据。
        Call("SetZoneColor", Color.FromRgb(255, 34, 52), false, false);
        for (int i = 0; i < 98; i++)
        {
            int[] wave = { 2,2,2,1,1,0,0,1,2,3,3,2,2,2 };
            Dot(wave[i % wave.Length] * 98 + i);
        }
        Call("SetZoneColor", LedColors.White, false, false);
        foreach (int k in new[] { 0,97,294,391 }) Dot(k);
        Check(Pixels.Count(c => c != LedColors.Black) == 102, "wave size");
        Still("front-art");
        var front = Pixels.ToArray();

        Call("OpenRailColor", 3);
        Layout();
        ButtonText("清空重画");
        CheckLayout(1, 12, false);
        CheckEach(1, 12, 1);
        Call("SetZoneColor", LedColors.DeepSkyBlue, false, false);
        Dot(11);
        Still("rear-one");
        Dot(0); Dot(3); Dot(8);
        Still("rear-four");
        Check(Pixels.Count(c => c != LedColors.Black) == 4, "rear count");
        Check(((Color[])Get(Field("panelArt"), "Pixels")).SequenceEqual(front), "rear touched front");

        var preset = (string[])Call("Presets");
        ButtonText("清空重画");
        Call("ApplyPreset", (object)preset);
        Check(((Color[])Get(Field("panelArt"), "Pixels")).SequenceEqual(front), "front preset");
        Check(Pixels.Count(c => c != LedColors.Black) == 4, "rear preset");
        Call("OpenRailColor", 2);
        Layout();
        Call("ChangeMotion", 3);
        Check(!(bool)Run(GridView, "StartStroke", new Point(1, 1), false), "drawing over text");
        ButtonText("清空重画");
        ButtonText("撤销");
        Check(Pixels.SequenceEqual(front) && (int)Get(Field("CurrentArt"), "Motion") == 3, "undo from subtitle");
        ButtonText("返回手绘");
        Check(Pixels.SequenceEqual(front), "return to drawing");
        Safe();
        Console.WriteLine("PASS clicks, edges, zoom, DPI rounding, drag, erase, undo, persistence and zone isolation");
    }
}

