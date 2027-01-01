using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotifyIcon = System.Windows.Forms.NotifyIcon;
using Button = System.Windows.Controls.Button;
using Application = System.Windows.Application;
using TextBox = System.Windows.Controls.TextBox;
using Color = System.Windows.Media.Color;

// 独立离屏测试。用反射驱动发布版的控件，避免在运行包中加入录制逻辑。
// 每个场景由独立进程执行。控件名称或页面改名时，对应检查应同步调整。
partial class Walkthrough
{
    const BindingFlags M = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Window window;
    static Assembly app;
    static FrameworkElement root;
    static object silence;
    static string dir;
    static object Get(object t, string key)
    {
        var typ = t.GetType();
        var f = typ.GetField(key, M);
        if (f != null)
            return f.GetValue(t);
        var p = typ.GetProperty(key, M);
        if (p == null)
            throw new Exception(typ + "." + key);
        return p.GetValue(t, null);
    }

    static object Field(string name)
    {
        return Get(window, name);
    }

    static void Set(string name, object val)
    {
        window.GetType().GetField(name, M).SetValue(window, val);
    }

    static object Run(object t, string method, params object[] args)
    {
        var m = t.GetType().GetMethods(M).Single(x => x.Name == method && x.GetParameters().Length == args.Length);
        return m.Invoke(t, args);
    }

    static object Call(string name, params object[] args)
    {
        return Run(window, name, args);
    }

    static void Check(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
    }

    static void Safe()
    {
        foreach (string s in new[]
        {
            "started",
            "live",
            "busy",
            "sending",
            "backgroundLogin",
            "closing"
        }

        )
            Check(!(bool)Field(s), s);
        Check((!(bool)Get(Field("device"), "Connected") || Get(Field("device"),"stream") is CandidateReports) && !(bool)Get(Field("audio"), "Starting") && !(bool)Get(Field("audio"), "Running"), "not isolated");
    }

    static int viewWidth = 1360, viewHeight = 900;
    static double testScale = 1;
    static void Layout()
    {
        root.Measure(new Size(viewWidth, viewHeight));
        root.Arrange(new Rect(0, 0, viewWidth, viewHeight));
        root.UpdateLayout();
    }

    static void Nav(string name)
    {
        var nav = (IDictionary)Field("nav");
        if (nav.Contains(name))
            Click((Button)nav[name]);
        else
            Call("Navigate", name);
        Check((string)Field("currentPage") == name, "Navigation " + name);
        Layout();
    }

    static void Click(Button b)
    {
        Check(b != null && b.IsEnabled, "Disabled button");
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout();
    }

    static void Click(string list, int i)
    {
        Click((Button)((IList)Field(list))[i]);
    }

    static IEnumerable<T> Walk<T>(DependencyObject node)
        where T : FrameworkElement
    {
        if (node is FrameworkElement && ((FrameworkElement)node).Visibility != Visibility.Visible)
            yield break;
        if (node is T)
            yield return (T)node;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            foreach (T t in Walk<T>(VisualTreeHelper.GetChild(node, i)))
                yield return t;
    }

    static FrameworkElement Page
    {
        get
        {
            return (FrameworkElement)((IDictionary)Field("pages"))[Field("currentPage")];
        }
    }

    static void ButtonText(string text)
    {
        var target = Walk<Button>(Page).FirstOrDefault(b => b.Content is string && b.Content.ToString().Contains(text));
        if (target == null)
            throw new Exception("Missing " + text + ": " + String.Join(" / ", Walk<Button>(Page).Select(x => x.Content as string).Where(x => !String.IsNullOrEmpty(x)).Take(40)));
        Click(target);
    }

    static void Scroll(double y)
    {
        var sc = Walk<ScrollViewer>(Page).First();
        sc.ScrollToVerticalOffset(y);
        Layout();
    }

    static double t = 5;
    static void Draw(double dt = .04)
    {
        t += dt;
        Set("labNext", 0.0);
        if ((string)Field("currentPage") == "灯条设计")
            Call("PreviewArt");
        Call("DrawLab", t, dt, silence, (string)Field("effect"), false);
    }

    static void Pic(string name, bool movie = false)
    {
        Layout();
        Safe();
        double scale = movie ? 1.25 : testScale;
        var bmp = new RenderTargetBitmap((int)(viewWidth * scale), (int)(viewHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        BitmapEncoder enc = movie ? (BitmapEncoder)new JpegBitmapEncoder
        {
            QualityLevel = 96
        }

        : new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using (var file = File.Create(Path.Combine(dir, movie ? "motion" : "shots", name + (movie ? ".jpg" : ".png"))))
            enc.Save(file);
        bmp.Clear();
        if (!movie)
            Console.WriteLine("PASS " + name);
    }

    static void Frame(string scene, int n)
    {
        Pic(scene + n.ToString("000"), true);
    }

    // 依次验证六个部件的选中状态，导出拆开、聚焦和合拢的过渡帧。
    static void Overview()
    {
        Nav("结构总览");
        object obj = Field("overview");
        if (!(bool)Get(obj, "motion"))
            obj.GetType().GetField("motion", M).SetValue(obj, true);
        Frame("open", 0);
        Action<int, int> tap = (x, y) =>
        {
            var hit = Run(obj, "Find", new Point(x, y));
            Check(hit != null, "hit " + x);
            ((Action)Get(hit, "A"))();
            Run(obj, "Repaint");
            Layout();
        };
        Action<string> animate = name =>
        {
            Check((bool)Get(obj, "rendering"), "Animation start " + name);
            for (int i = 1; i <= 12; i++)
            {
                Run(obj, "Step", Math.Min(1, i / 12.25));
                Frame(name, i);
            }

            Run(obj, "Finish");
            Frame(name, 13);
            Check(!(bool)Get(obj, "rendering"), "Animation did not stop");
        };
        tap(438, 688);
        animate("open");
        Check((double)Get(obj, "split") == 1, "expand");
        tap(623, 108);
        animate("led");
        Check((int)Get(obj, "sel") == 3, "pcb focus");
        int[] xs =
        {
            335,
            418,
            507,
            631,
            750,
            840
        };
        for (int i = 0; i < 6; i++)
        {
            tap(xs[i], 110);
            Run(obj, "Finish");
            Check((int)Get(obj, "sel") == i, "Layer " + i);
            Pic("layer" + i);
        }

        tap(350, 687);
        animate("close");
        Check((double)Get(obj, "split") == 0, "collapse");
        for (int i = 0; i < 3; i++)
        {
            tap(357 + i * 105, 815);
            Check((int)Get(obj, "cap") == i, "cap style");
            Frame("cap", i);
        }

        tap(675, 815);
        Check((int)Get(obj, "cap") == 3, "silver overview");
        tap(843,813);
        Pic("silver-overview");
        tap(438,686);
        Run(obj,"Finish");
        Pic("silver-layers");
        tap(343,686);
        Run(obj,"Finish");
        tap(369, 815);
        tap(843, 813);
        tap(1275, 753);
        Frame("cap", 3);
        tap(799, 813);
        tap(1275, 753);
        tap(675, 747);
        Pic("capfit");
        tap(381, 355);
        Safe();
    }

    static void PickEnter()
    {
        var model = Field("model");
        var fw = (FrameworkElement)model;
        double u = Math.Min(fw.ActualWidth / 17.65, fw.ActualHeight / 5.92);
        var pt = new Point(fw.ActualWidth * .5 + 5.875 * u, fw.ActualHeight * .5 - .498 * u);
        int k = (int)Run(model, "HitKey", pt);
        Check(k >= 0 && ((string)Get(((IList)Get(Field("keyboard"), "Keys"))[k], "Label")) == "ENTER", "Enter hit " + k);
        ((Action<int>)Get(model, "Pick"))(k);
        Layout();
    }

    // 通过应用自己的键帽命中与调色逻辑检查单键和灯带。
    static void Colors()
    {
        Nav("灯条设计");
        Call("OpenRailColor", 0);
        Layout();
        Click("studioSwatches", 0);
        Draw();
        Frame("key", 0);
        Pic("enter-original");
        var colors = ((Color[])Get(Field("model"), "latestKeys")).ToArray();
        var recipe = (string[])Call("Presets");
        PickEnter();
        Draw();
        Frame("key", 1);
        Pic("enter-selected");
        Check(colors.SequenceEqual((Color[])Get(Field("model"), "latestKeys")) &&
            recipe.SequenceEqual((string[])Call("Presets")) &&
            ((double[])Field("keyFlash")).All(x => x == 0) &&
            ((int[])Get(Field("model"), "focusKeys")).Length == 1, "Select without recoloring");
        var board = (IList)Get(Field("keyboard"), "Keys");
        var before = board.Cast<object>().Select(k => (Color)Get(k, "Paint")).ToArray();
        Click("studioSwatches", 6);
        Draw();
        Frame("key", 2);
        Pic("blue-enter");
        Check(board.Cast<object>().Where((k, i) => !before[i].Equals(Get(k, "Paint"))).Count() == 1, "Single key recolor");
        ButtonText("全部按键");
        Click("studioSwatches", 6);
        Draw();
        Frame("key", 3);
        ButtonText("三处同色");
        Draw();
        Frame("key", 4);
        Pic("ice-matched");
        Check((Color)Get(Field("panelArt"), "Ink") == (Color)Field("paint") && (Color)Get(Field("lineArt"), "Ink") == (Color)Field("paint"), "All zones");
        Click("studioSwatches", 0);
        ButtonText("三处同色");
        Draw();
        Frame("key", 5);
        Call("OpenRailColor", 1);
        Click("studioSwatches", 7);
        Draw();
        Pic("secondary");
        Call("OpenRailColor", 2);
        Layout();
        ButtonText("心跳");
        Draw();
        Pic("heartbeat");
        ((TextBox)Field("caption")).Text = "MANTELLO    65    MANTELLO";
        Call("ChangeMotion", 3);
        Layout();
        Scroll(10000);
        Draw();
        Pic("text-edit");
        Scroll(0);
        var panel = Field("panelArt");
        for (int i = 0; i < 63; i++)
        {
            Run(panel, "Advance", .04);
            Draw();
            Frame("ticker", i);
        }

        Pic("ticker-live");
        Call("OpenRailColor", 3);
        Layout();
        Click("studioSwatches", 7);
        Draw();
        Pic("rear");
        Call("OpenRailColor", 0);
        Click("studioSwatches", 0);
        Draw();
        ButtonText("单键与灯效");
        Draw();
        Scroll(10000);
        Pic("effects");
        Call("ChooseEffect", "渐变");
        var main = (Color)Field("paint");
        recipe = (string[])Call("Presets");
        PickEnter();
        Check(recipe.SequenceEqual((string[])Call("Presets")) && (Color)Field("paint") == main &&
            ((double[])Field("keyFlash")).All(x => x == 0), "Selection during gradient");
        Run(Field("model"), "View", -5d, 38d, 1d);
        Draw();
        Check(Get(Field("model"), "focusOutline") != null, "Rotated outline");
        Pic("outline-3d");
    }

    // 旋钮和文本框应相互更新，离线时不得提交到键盘。
    static void Keys()
    {
        Nav("性能设置");
        Draw();
        var recipe = (string[])Call("Presets");
        var keys = (IList)Get(Field("keyboard"), "Keys");
        var sel = (ComboBox)Field("travelScope");
        var type = (ComboBox)Field("travelType");
        var v = (IList)Field("values");
        Func<int, decimal> mm = i => decimal.Parse(((TextBox)v[i]).Text, CultureInfo.InvariantCulture);
        Func<string> marked = () => String.Concat(((int[])Get(Field("model"), "focusKeys"))
            .Select(k => (string)Get(keys[k], "Label")).OrderBy(x => x));
        Click("profileButtons", 2);
        Draw();
        Check(sel.SelectedIndex == 1 && marked() == "ADSW" && type.SelectedIndex == 1 &&
            mm(1) == .70m && mm(2) == .50m && mm(3) == .50m, "FPS profile");
        Pic("profile-fps");
        viewWidth = 980; viewHeight = 720; testScale = 1.5;
        Layout(); Draw(); Pic("profile-small");
        viewWidth = 1360; viewHeight = 900; testScale = 1.25;
        Layout(); Draw(); Pic("profile-125");
        testScale = 1;
        Layout(); Draw();
        Click("profileButtons", 0);
        Draw();
        Check(sel.SelectedIndex == 1 && marked() == "ADSW" && type.SelectedIndex == 0 && mm(0) == 1.5m, "Normal on WASD");
        Pic("profile-normal");
        Click("profileButtons", 1);
        Draw();
        Check(sel.SelectedIndex == 2 && marked() == "ABCDEFGHIJKLMNOPQRSTUVWXYZ" && type.SelectedIndex == 0 && mm(0) == 2m, "Typing profile");
        Pic("profile-type");
        sel.SelectedIndex = 3;
        Check(((int[])Get(Field("model"), "focusKeys")).Length == 4 && mm(0) == 2m, "Arrow group");
        Click("profileButtons", 2);
        Draw();
        Frame("dial", 0);
        PickEnter();
        Draw();
        Check(sel.SelectedIndex == 0 && marked() == "ENTER" && !((Button)Field("applyKeys")).IsEnabled &&
            recipe.SequenceEqual((string[])Call("Presets")) && ((double[])Field("keyFlash")).All(x => x == 0),
            "Single key, offline write lock and no flash");
        Pic("profile-single");
        Call("ShowKeyMode", 8);
        // 通过合成表单值验证读数不一致及写入前的范围检查，保持离线。
        Click("profileButtons", 2);
        Call("ClearDeviceFields");
        Check(Field("suggestion") != null, "Keep suggestion during read");
        var mixed = new byte[4][];
        for (int i = 0; i < mixed.Length; i++)
        {
            mixed[i] = new byte[27];
            mixed[i][0] = 4;
            mixed[i][1] = 2;
            mixed[i][3] = (byte)i;
            mixed[i][4] = (byte)(i % 2);
            mixed[i][15] = (byte)(70 + i);
            mixed[i][17] = (byte)(100 + i);
            BitConverter.GetBytes((ushort)(2900 - i * 100)).CopyTo(mixed[i], 23);
        }
        Call("DisplaySetting", (object)mixed);
        Set("keySnapshot", mixed);
        Call("RefreshTravel");
        Check(Call("TravelWarning") != null, "Mixed values left unfilled");
        Call("LoadProfile");
        Check((int)Get(Field("travelDial"), "Maximum") == 2497 &&
            (int)Get(Field("travelDial"), "Minimum") == 73 && Call("TravelWarning") == null, "Common range from individual readings");
        BitConverter.GetBytes((ushort)750).CopyTo(mixed[1], 23);
        Check(Call("TravelWarning") != null, "One incompatible key blocks preset");
        Set("keySnapshot", null);
        PickEnter();
        type = (ComboBox)Field("travelType");
        type.SelectedIndex = 1;
        Call("FocusTravel", 2);
        Frame("dial", 1);
        var dial = (FrameworkElement)Field("travelDial");
        var fields = (IList)Field("values");
        // 转角按两端死区内的有效 RT 行程计算，保留独立的上限断言。
        int limit = (int)Get(dial, "Maximum");
        Check(limit == 3200, "Offline RT range with 0.100 mm dead zones");
        for (int i = 0; i <= 44; i++)
        {
            double f = i / 44.0;
            double a = (-135 + 270 * (300 + 900 * (f * f * (3 - 2 * f))) / limit) * Math.PI / 180;
            Run(dial, "FromPoint", new Point(dial.ActualWidth / 2 + 76 * Math.Sin(a), dial.ActualHeight / 2 - 76 * Math.Cos(a)));
            Check((int)Get(dial, "Value") == 1000 * decimal.Parse(((TextBox)fields[2]).Text, CultureInfo.InvariantCulture), "Knob to field");
            Frame("dial", i + 2);
        }

        Check((int)Get(dial, "Value") == 1200 && !(bool)Get(Field("applyKeys"), "IsEnabled"), "Dial final value and write lock");
        Pic("dial-final");
        ((TextBox)fields[2]).Text = "0.425";
        Check((int)Get(dial, "Value") == 425, "field to knob");
        Frame("dial", 47);
        ButtonText("起始与触底死区");
        Call("FocusTravel", 4);
        Pic("deadzone");
        ((ComboBox)Field("travelType")).SelectedIndex = 0;
        Pic("standard");
        Click((Button)Field("expandModes"));
        foreach (int i in new[]
        {
            0,
            1,
            3,
            4,
            5,
            6,
            7
        }

        )
        {
            Click("modeTabs", i);
            Draw();
            Pic("bind" + i);
        }
    }

    // 合成音频只送进分析器，不启动系统回环。
    static void Music()
    {
        Nav("音乐与点阵");
        Draw();
        PickEnter();
        Check(((int[])Get(Field("model"), "focusKeys")).Length == 1 &&
            ((double[])Field("keyFlash")).All(x => x == 0), "Music focus without flash");
        PickEnter();
        Call("ChooseEffect", "五频跃动");
        object analyzer = Activator.CreateInstance(app.GetType("AuroraLite.BeatSource", true), true);
        object env = Field("envelope");
        var meter = Field("spectrum");
        var matrix = (FrameworkElement)Field("matrix");
        matrix.Height = 82;
        var states = new HashSet<string>();
        Set("transitionFrom", null);
        double peak = 0;
        for (int i = -28; i < 91; i++)
        {
            Run(analyzer, "Next");
            object raw = Run(analyzer, "Next");
            object a = Run(env, "Advance", raw, .04);
            Set("effectTime", 2.0 + .04 * i);
            peak = (bool)Get(raw, "Beat") ? 1 : peak * Math.Exp(-.28);
            Set("beatPulse", peak);
            Call("UpdateKeyColors", t, a, 1.0, 0, false, .35);
            Call("UpdateMatrixPreview", t, a, 1.0, .35, "五频跃动", 0, false, true);
            ((TextBlock)Field("statusAudio")).Text = "离线模拟节拍 · 未采集系统音频";
            ((Button)Field("audioBtn")).Content = "试听灯效";
            t += .04;
            Set("labNext", 0.0);
            Call("DrawLab", t, .04, a, "五频跃动", false);
            states.Add(String.Join(",", Enumerable.Range(0, 5).Select(j => Run(meter, "Band", j).ToString())));
            if (i >= 0)
                Frame("beat", i);
            if (i == 54)
                Pic("fiveband");
        }

        Check(states.Count > 15, "Static spectrum");
        Console.WriteLine("Distinct spectrum readings " + states.Count);
        ButtonText("调整音乐配色");
        Scroll(260);
        Pic("music-palette");
        ButtonText("更多调节与效果示例");
        Scroll(650);
        Pic("music-fx");
        ButtonText("高级设置");
        Scroll(5000);
        Pic("music-advanced");
    }

    // 用同一份合成配色对照旧版与新版，前沿显示五个心形（105 个亮点）。
    // 直接调用测试窗口的绘制入口，不加载用户配置，不发往键盘。
    static void Reference()
    {
        Nav("灯条设计");
        Call("OpenRailColor", 0);
        Call("SetZoneColor", System.Windows.Media.Colors.Red, true, false);
        Call("ChangeSecondary", System.Windows.Media.Colors.Red, true);
        Call("OpenRailColor", 2);
        ((TextBox)Field("caption")).Text = "♥♥♥♥♥";
        Call("Stamp");
        Nav("3D 试灯台");
        Set("labNext", 0.0);
        Set("nextLabReadout", 0.0);
        Call("DrawLab", 5.0, .04, silence, "灯条设计", false);
        var pixels = (Color[])Get(Field("enlarged"), "Frame");
        Check(pixels.Length == 392 && pixels.Count(c => c.R != 0) == 105, "heart matrix");
        Pic("red");
        var model = (FrameworkElement)Field("model");
        Run(model, "View", 6.0, 46.0, 1.0);
        Pic("red-turn");
        if (app.GetName().Version.Build < 4)
            return;
        Call("ShowProduct");
        Layout();
        double u = Math.Min(model.ActualWidth / 17.65, model.ActualHeight / 5.92);
        var at = new Point(model.ActualWidth / 2 + 5.875 * u, model.ActualHeight / 2 - .498 * u);
        Run(model, "BeginPointer", at);
        Run(model, "MovePointer", at + new Vector(5, 2));
        Run(model, "EndPointer", at + new Vector(5, 2));
        Check((bool)Get(model, "Home") && ((int[])Get(model, "focusKeys")).Length == 1, "reference pick");
        Pic("red-picked");
        var bitmap = ((ImageBrush)Get(model, "faceAtlas")).ImageSource;
        var point = at;
        Run(model, "BeginPointer", at);
        for (int i = 0; i <= 59; i++)
        {
            double f = i / 59.0;
            f = f * f * (3 - 2 * f);
            point = at + new Vector(9 + f * 90, -f * 92);
            Run(model, "MovePointer", point);
            Frame("orbit", i);
        }
        Run(model, "EndPointer", point);
        Pic("red-side");
        Run(model, "ZoomBy", 120);
        Pic("red-zoom");
        Check(bitmap == ((ImageBrush)Get(model, "faceAtlas")).ImageSource, "reference material");
        ButtonText("恢复视角");
        Pic("red-reset");
        Run(model, "BeginPointer", at);
        Run(model, "EndPointer", at);
        Pic("red-clear");
        Check(((int[])Get(model, "focusKeys")).Length == 0, "reference deselect");
    }

    // 覆盖原先会切换到旧模型的手势。所有坐标均使用 WPF 逻辑像素。
    static void Orbit()
    {
        Nav("3D 试灯台");
        Draw();
        Pic("home");
        var m = (FrameworkElement)Field("model");
        var caps = Get(m, "caps");
        var atlas = (ImageBrush)Get(m, "faceAtlas");
        var texture = atlas.ImageSource;
        var colors = ((Color[])Get(m, "latestKeys")).ToArray();
        var saved = (string[])Call("Presets");
        Action verify = () =>
        {
            Check((bool)Get(m, "HasMesh") && !(bool)Get(m, "ProductView") &&
                  Get(m, "caps") == caps && atlas.ImageSource == texture, "swapped model or texture");
            Check(saved.SequenceEqual((string[])Call("Presets")) &&
                  colors.SequenceEqual((Color[])Get(m, "latestKeys")) &&
                  ((double[])Field("keyFlash")).All(x => x == 0), "interaction changed colors");
            Run(m, "TestOrbitHits");
        };
        verify();
        double u = Math.Min(m.ActualWidth / 17.65, m.ActualHeight / 5.92);
        var p = new Point(m.ActualWidth / 2 + 5.875 * u, m.ActualHeight / 2 - .498 * u);
        int enter = (int)Run(m, "HitKey", p);
        Check(enter >= 0 && (string)Get(((IList)Get(Field("keyboard"), "Keys"))[enter], "Label") == "ENTER", "enter position");
        var wobble = p + new Vector(6, 2);
        Run(m, "BeginPointer", p);
        Run(m, "MovePointer", wobble);
        Run(m, "EndPointer", wobble);
        Draw();
        Pic("selected");
        verify();
        Check((bool)Get(m, "Home") && ((int[])Get(m, "focusKeys")).SequenceEqual(new[] { enter }), "wobble");
        Run(m, "ZoomBy", 120);
        Pic("zoomed");
        Check((bool)Get(m, "Home") && Math.Abs((double)Get(m, "Magnification") - 1.1) < .001, "zoom");
        verify();
        Run(m, "ZoomBy", -120);
        Run(m, "BeginPointer", p);
        var end = p;
        for (int i = 0; i <= 42; i++)
        {
            double t = i / 42.0;
            t = t * t * (3 - 2 * t);
            end = p + new Vector(9 + 16 * t / .28, -18 * t / .25);
            Run(m, "MovePointer", end);
            Frame("gesture", i);
        }
        Run(m, "EndPointer", end);
        verify();
        Check(!(bool)Get(m, "Home") && (double)Get(m, "Angle") > 15 &&
            ((int[])Get(m, "focusKeys")).SequenceEqual(new[] { enter }), "drag changed selection");
        Pic("rotated");
        var rotation = (double)Get(m, "Angle");
        Run(m, "ZoomBy", -120);
        verify();
        Check((double)Get(m, "Angle") == rotation && !(bool)Get(m, "Home"), "wheel reset rotation");
        Run(m, "ZoomBy", 120);
        ButtonText("恢复视角");
        Draw();
        verify();
        Run(m, "BeginPointer", p);
        Run(m, "EndPointer", p);
        Check((bool)Get(m, "Home") && ((int[])Get(m, "focusKeys")).Length == 0, "reset and deselect");
        Pic("reset");
        Run(m, "View", 6.0, 46.0, 1.0);
        verify();
        Pic("turned");
        Run(m, "View", -27.0, 25.0, 1.0);
        Pic("oblique");
        foreach (var view in new[] { "前沿", "背面", "俯视" })
        {
            ButtonText(view);
            Pic(view == "前沿" ? "front" : view == "背面" ? "rear-orbit" : "top");
        }
        verify();
        for (int i = 1; i <= 2; i++)
        {
            Run(m, "Product", i, 1.0);
            Pic("finish" + i);
            Run(m, "TestOrbitHits");
            Run(m, "View", -15.0, 25.0, 1.0);
            Pic("side" + i);
        }
        ButtonText("恢复视角");
        var toggle = (Button)((IList)Field("finishButtons")).Cast<Button>().First(b => Walk<Button>(Page).Contains(b));
        Click(toggle);
        Pic("silver-orbit");
        Run(m, "TestOrbitHits");
        Check((int)Get(Get(m,"frost"),"CapIndex")==3 && saved.SequenceEqual((string[])Call("Presets")) &&
            colors.SequenceEqual((Color[])Get(m,"latestKeys")), "finish changed lighting");
        Run(m,"View", -15.0, 25.0, 1.0);
        Pic("silver-side");
        Click(toggle);
        Check((double)Get(m,"angle")==-15 && (int)Get(Get(m,"frost"),"CapIndex")==0, "finish reset angle");
        ButtonText("恢复视角");
        viewWidth = 980;
        viewHeight = 720;
        testScale = 1.5;
        Layout();
        Run(m, "TestOrbitHits");
        Pic("compact-orbit");
        Run(m, "View", 6.0, 46.0, 1.0);
        Run(m, "TestOrbitHits");
        Pic("compact-turn");

        // 小预览保持按需加载，点击或轻微偏移不会触发三维切换。
        Nav("音乐与点阵");
        Draw();
        m = (FrameworkElement)Field("model");
        var switcher = ((IList)Field("finishButtons")).Cast<Button>().First(b => !Object.ReferenceEquals(b,toggle));
        Click(switcher);
        Pic("silver-music");
        Run(m, "TestProduct");
        Click(switcher);
        var small = new Point(m.ActualWidth / 2, m.ActualHeight / 2);
        var smallTexture = ((ImageBrush)Get(m, "faceAtlas")).ImageSource;
        var smallColors = ((Color[])Get(m, "latestKeys")).ToArray();
        Check((bool)Get(m, "ProductView"), "small home");
        Run(m, "BeginPointer", small);
        Run(m, "MovePointer", small + new Vector(5, 1));
        Run(m, "EndPointer", small + new Vector(5, 1));
        Check((bool)Get(m, "ProductView") && ((int[])Get(m, "focusKeys")).Length == 1, "small click");
        Run(m, "BeginPointer", small);
        Run(m, "MovePointer", small + new Vector(32, 0));
        Run(m, "EndPointer", small + new Vector(32, 0));
        Layout();
        Run(m, "TestOrbitHits");
        Check(!(bool)Get(m, "ProductView") && smallTexture == ((ImageBrush)Get(m, "faceAtlas")).ImageSource &&
            smallColors.SequenceEqual((Color[])Get(m, "latestKeys")) && ((int[])Get(m, "focusKeys")).Length == 1, "small drag");
        Pic("small-drag");
    }

    static void Rotate()
    {
        Nav("3D 试灯台");
        Draw();
        var unchanged = (string[])Call("Presets");
        PickEnter();
        Check(unchanged.SequenceEqual((string[])Call("Presets")) &&
            ((int[])Get(Field("model"), "focusKeys")).Length == 1 &&
            ((double[])Field("keyFlash")).All(x => x == 0), "3D focus without flash");
        PickEnter();
        Check(((int[])Get(Field("model"), "focusKeys")).Length == 0, "3D deselect");
        Call("Demo", true);
        for (int i = 0; i < 92; i++)
            Call("StepDemo");
        for (int i = 0; i < 76; i++)
        {
            double q = i / 75.0;
            q = q * q * (3 - 2 * q);
            Run(Field("model"), "View", 180 * q, 46 - 27 * q, 1.02);
            Draw();
            Frame("spin", i);
            if (i == 13 || i == 37 || i == 75)
                Pic("view" + i);
        }

        Check((double)Get(Field("model"), "Angle") == 180, "rotation");
        Call("Demo", false);
    }

    // 用模拟按键数据检查逐键状态，实际触发行程需另测。
    static void TestKeys()
    {
        Nav("按键测试");
        int idx = 0;
        var kb = (IList)Get(Field("keyboard"), "Keys");
        foreach (var key in kb)
            key.GetType().GetField("Slot", M).SetValue(key, idx++);
        Call("BeginCheck", true);
        Action update = () =>
        {
            Call("RefreshCheck");
            ((TextBlock)Field("checkText")).Text = "离线演示 · 合成行程，非实机读数";
            Draw();
        };
        update();
        Frame("test", 0);
        int n = 0;
        foreach (string s in new[]
        {
            "W",
            "A",
            "S",
            "D",
            "ENTER"
        }

        )
        {
            int i = kb.Cast<object>().ToList().FindIndex(k => Get(k, "Label").ToString() == s);
            var m = window.GetType().GetMethod("ObserveSample", M);
            var ps = m.GetParameters();
            foreach (int depth in new[]
            {
                420,
                960,
                1750,
                0
            }

            )
            {
                object[] vals =
                {
                    i,
                    depth,
                    depth == 0 ? 0 : 1
                };
                for (int j = 0; j < 3; j++)
                    vals[j] = Convert.ChangeType(vals[j], ps[j].ParameterType);
                m.Invoke(window, vals);
                update();
                Frame("test", ++n);
            }
        }

        Pic("keys-five");
        Check(((IEnumerable)Field("checkedKeys")).Cast<bool>().Count(b => b) == 5, "test keys");
    }

    // 把设备历史样本填入离线页面。保留未连接状态，并验证写入按钮不可用。
    static void Extra()
    {
        Nav("设备与日志");
        Call("ResetLamps");
        Call("AddLamp", (byte)2, "下灯条");
        Call("AddLamp", (byte)1, "背后灯条");
        var old = (IDictionary)Field("lampReadings");
        old[(byte)0] = new byte[]
        {
            1,
            14,
            25,
            50,
            0,
            1
        };
        old[(byte)1] = new byte[]
        {
            1,
            5,
            30,
            100,
            0,
            1
        };
        old[(byte)2] = new byte[]
        {
            1,
            1,
            13,
            50,
            0,
            1
        };
        ((ComboBox)Field("lampPicker")).SelectedIndex = 1;
        Call("ShowLamp");
        Layout();
        Check(((Slider)Field("lampBrightness")).Value == 13 && !((Button)Field("baseBtn")).IsEnabled, "historical sample locked");
        ((TextBlock)Field("detail")).Text = "历史记录   /   12 月 29 日 11:07   /   非实时读数";
        ((TextBlock)Field("lampStatus")).Text = "历史记录回放。设备未连接，禁用写入。";
        Pic("sample-lamps");
        Call("ResetLamps");
        Nav("功能导览");
        for (int i = 0; i < 6; i++)
        {
            Click("steps", i);
            Set("startTour", 0.0);
            Set("tourPlaying", true);
            Call("TourFrame", 1.4);
            Pic("lesson" + i);
        }

        Nav("灯光工作室");
        ButtonText("WASD");
        Call("EditChannel", false);
        Call("EditStudioColor", System.Windows.Media.Colors.DeepSkyBlue, true);
        Set("transitionFrom", null);
        Call("UpdateKeyColors", t, silence, 1.0, 0, false, .35);
        Draw();
        Pic("wasd");
        ButtonText("全键");
        Call("ChooseEffect", "波浪");
        Set("effectTime", 1.4);
        Set("transitionFrom", null);
        Call("UpdateKeyColors", t, silence, 1.0, 0, false, .35);
        Draw();
        Scroll(5000);
        Pic("wave");
        Call("OpenRailColor", 2);
        Layout();
        ButtonText("光波");
        Draw();
        Pic("wavestrip");
        Scroll(5000);
        Draw();
        Pic("paint-tools");
        Call("OpenRailColor", 3);
        Layout();
        ButtonText("箭头");
        Draw();
        Scroll(5000);
        Draw();
        Pic("rear-tools");
    }

    static void SettleTheme()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(490) };
        timer.Tick += (s,e) => {timer.Stop(); frame.Continue=false;};
        timer.Start();
        Dispatcher.PushFrame(frame);
        Layout();
    }

    // Render the actual WPF controls and dispatcher animation, never the desktop.
    static void RecordCards()
    {
        viewWidth=980; viewHeight=720; testScale=1;
        Call("ShowBoards",true); Layout();
        var split=(Grid)Field("chooser");
        var left=(Button)Field("blackCard"); var right=(Button)Field("silverCard");
        Check(left.IsTabStop && right.IsTabStop && left.Focusable && right.Focusable,"focus");
        Action<double> verify=ratio=>{
            Layout(); Safe();
            Check(Math.Abs(left.ActualWidth-viewWidth*ratio)<=1 && Math.Abs(left.ActualWidth+right.ActualWidth-viewWidth)<=1,"split "+left.ActualWidth);
            foreach(var panel in new[]{left,right})
            {
                var pic=Walk<Image>(panel).Single();
                Check(pic.ActualWidth>0 && pic.ActualWidth<=panel.ActualWidth && pic.ActualHeight<=panel.ActualHeight,"fit");
            }
        };
        verify(.5); Pic("center");
        Run(split,"Track",80.0,true);
        SettleTheme(); verify(.65); Pic("left");
        Run(split,"Track",left.ActualWidth+2,true);
        Check((double)Get(split,"target")==.65,"boundary");
        Run(split,"Track",900.0,true);
        SettleTheme(); verify(.35); Pic("right");
        split.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0)
            {RoutedEvent=System.Windows.Input.Mouse.MouseLeaveEvent});
        SettleTheme(); verify(.5);
        // Sample the program's own transition clock at a fixed video frame rate.
        int index=0;
        foreach(double next in new[]{.65,.35,.5,.35})
        {
            Run(split,"Expand",next,true);
            var clock=(System.Windows.Media.Animation.AnimationClock)Get(split,"transition");
            clock.Controller.Pause();
            for(int n=0;n<=14;n++)
            {
                clock.Controller.SeekAlignedToLastTick(TimeSpan.FromSeconds(n/60.0),System.Windows.Media.Animation.TimeSeekOrigin.BeginTime);
                Layout();
                Frame("slide",index++);
            }
            verify(next);
        }
        Check(Field("chooser")==split && !(bool)Get(Field("device"),"Connected"),"hover connection");
        Click(right);SettleTheme();Check(split.Parent==null && (bool)Field("daylight"),"selection");
        viewWidth=1152; viewHeight=768; testScale=1.25;
        Call("ShowBoards",false); Pic("cards-125"); Call("CloseBoards");
        Console.WriteLine("PASS center left right leave focus fit and click");
    }

    static void Boards()
    {
        object paint = Field("paint");
        Call("ApplyAppearance",Activator.CreateInstance(window.GetType().GetNestedType("Look",BindingFlags.NonPublic),true));
        viewWidth=980; viewHeight=720; testScale=1.5;
        Call("ShowBoards",true);
        Check(Walk<Button>((FrameworkElement)Field("chooser")).Any(b=>b.Content as string=="识别我的键盘并绑定"),"first launch binding");
        Pic("start");
        Click((Button)Field("silverCard"));
        Check((bool)Field("daylight") && (int)Get(Field("overview"),"CapStyle")==3 && Field("chooser")==null,"silver route");
        if (SystemParameters.ClientAreaAnimation)
            Check(root.HasAnimatedProperties,"no transition");
        SettleTheme();
        Check(root.Opacity==1 && ((TranslateTransform)root.RenderTransform).Y==0,"unfinished transition");
        Pic("day-small");
        viewWidth=1360; viewHeight=900; testScale=1;
        Pic("day");
        Click((Button)Field("modeButton"));
        Check(!(bool)Field("daylight") && (int)Get(Field("overview"),"CapStyle")==3,"mode changed keyboard");
        SettleTheme();
        Pic("silver-dark");
        Click((Button)Field("boardBadge"));
        Pic("switch");
        Click((Button)Field("blackCard"));
        SettleTheme();
        Check(!(bool)Field("daylight") && (int)Get(Field("overview"),"CapStyle")==0,"black route");
        Pic("night");
        Click((Button)Field("modeButton"));
        SettleTheme();
        Check(paint.Equals(Field("paint")),"hardware paint changed");
        foreach(string page in new []{"灯条设计","音乐与点阵","3D 试灯台","性能设置","设备与日志"})
        {
            Nav(page); Draw(); Pic("light-"+page);
        }
        for(int i=0;i<6;i++)Click((Button)Field("modeButton"));
        SettleTheme();
        Check((bool)Field("daylight") && paint.Equals(Field("paint")),"rapid changes");
    }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string which = args[2];
            app = Assembly.LoadFrom(args[0]);
            dir = args[1];
            Directory.CreateDirectory(Path.Combine(dir, "motion"));
            Directory.CreateDirectory(Path.Combine(dir, "shots"));
            var a = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            window = (Window)Activator.CreateInstance(app.GetType("AuroraLite.MainWindow", true));
            var start = (RoutedEventHandler)Delegate.CreateDelegate(typeof(RoutedEventHandler), window, window.GetType().GetMethod("StartStudio", M));
            // 禁用程序的加载入口，避免自动连接和读取个人配置。渲染前后由 Safe 核对状态。
            window.Loaded -= start;
            Set("restoringSession", true);
            ((DispatcherTimer)Field("timer")).Stop();
            silence = app.GetType("AuroraLite.AudioSnapshot").GetField("Silence", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            root = (FrameworkElement)window.Content;
            Layout();
            Safe();
            foreach (var p in which.Split(','))
            {
                if (p == "boards") Boards();
                if (p == "cards") RecordCards();
                if (p == "identity")
                    IdentityChecks();
                if (p == "connection")
                    Connections();
                if (p == "dots")
                    Dots();
                if (p == "layers")
                    Overview();
                if (p == "extra")
                    Extra();
                if (p == "keys")
                    Keys();
                if (p == "colors")
                    Colors();
                if (p == "reference")
                    Reference();
                if (p == "orbit")
                    Orbit();
                if (p == "spin")
                    Rotate();
                if (p == "music")
                    Music();
                if (p == "check")
                    TestKeys();
            }

            Safe();
            Console.WriteLine("PASS " + which + "; real assembly " + app.GetName().Version + "; offline checks passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
        finally
        {
            if (window != null)
                ((NotifyIcon)Field("tray")).Dispose();
        }
    }
}
