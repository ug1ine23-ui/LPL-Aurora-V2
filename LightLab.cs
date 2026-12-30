using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Globalization;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        const string Lab = "3D 试灯台";
        Keyboard3D model;
        // Shared by the guide and the 3D stage on the UI thread. Never used for HID writes.
        readonly Color[] stageKeys = new Color[67], stageFront = new Color[4 * 98], stageRear = new Color[12];
        Grid stage3D;
        readonly LightTrace trace = new LightTrace();
        string labMessage;
        double messageUntil;
        Button demoButton, listenButton, syncButton;
        TextBlock labInfo, labOutput, labReadout;
        Slider depthSlider, releaseSlider;
        MatrixView enlarged;
        readonly Dictionary<string, Button> labModes = new Dictionary<string, Button>();
        readonly AudioEnvelope demoEnv = new AudioEnvelope();
        // Calculate the fixed ten-second signal once. The controls still shape it live.
        sealed class DemoClip
        {
            internal readonly AudioSnapshot[] Frames = new AudioSnapshot[500];
            internal volatile int Ready;
            internal volatile bool Cancelled;
            internal void Prepare()
            {
                var generator = new BeatSource();
                for (int i = 0; i < Frames.Length && !Cancelled; i++)
                {
                    Frames[i] = generator.Next();
                    Ready = i + 1;
                }
            }
        }

        DemoClip demoClip;
        bool demo;
        void DiscardDemo()
        {
            if (demoClip == null)
                return;
            demoClip.Cancelled = true;
            demoClip = null;
        }

        string sampleMode = "五频跃动";
        double nextLabReadout, labNext, demoPulse, demoTime, accum;
        int demoSteps;
        AudioSnapshot demoSnapshot = AudioSnapshot.Silence;
        void EnsureModel()
        {
            if (model != null || visualsParked || currentPage == OverviewPage || closing)
                return;
            model = new Keyboard3D(keyboard.Keys);
            stage3D.Children.Add(model);
            model.PickRegion = region =>
            {
                if (currentPage == ArtMode && !busy)
                    OpenRailColor(region == 1 ? 2 : 3);
            };
            model.Pick = i =>
            {
                if (currentPage == CheckPage)
                    return;
                if (currentPage == "性能设置")
                {
                    SelectTriggerKey(i);
                    return;
                }

                if (currentPage == ArtMode)
                {
                    SelectPaintKey(i);
                    return;
                }

                if (currentPage == Lab || currentPage == "音乐与点阵")
                {
                    model.ToggleMark(i);
                    return;
                }

                if (currentPage != "灯光工作室")
                    return;
                var selectedKey = keyboard.Keys[i];
                bool multi = (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0;
                keyboard.Select(k => k == selectedKey ? (!multi || !k.Selected) : multi && k.Selected);
            };
        }

        void Demo(bool enabled)
        {
            trace.Reset();
            demo = enabled;
            nextLabReadout = 0;
            if (!enabled && demoClip != null && demoClip.Ready < demoClip.Frames.Length)
                DiscardDemo();
            if (enabled && demoClip == null)
            {
                demoClip = new DemoClip();
                if (IsLoaded)
                    System.Threading.Tasks.Task.Run((Action)demoClip.Prepare);
                else
                    demoClip.Prepare();
            }

            demoPulse = demoTime = accum = 0;
            demoSteps = 0;
            labNext = 0;
            demoEnv.Reset();
            demoSnapshot = AudioSnapshot.Silence;
            if (enabled && labModes.ContainsKey(effect))
                sampleMode = effect;
            LabControls();
        }

        void LabControls()
        {
            if (demoButton == null)
                return;
            UpdateRail();
            demoButton.Content = demo ? "结束模拟" : "模拟鼓点";
            demoButton.IsEnabled = !live && !busy;
            listenButton.Content = !demo && (audio.Running || audio.Starting) ? "停止采集" : "系统音频";
            listenButton.IsEnabled = !busy && !live;
            syncButton.Content = live ? "停止并恢复" : "同步到键盘";
            syncButton.IsEnabled = !busy && !closing && (live || device.Connected && mapped >= 60);
            foreach (var kv in labModes)
            {
                bool active = kv.Key == (demo ? sampleMode : effect);
                kv.Value.Background = active ? ActionFill : GlassFill;
                kv.Value.Foreground = active ? B(BackgroundColor) : inkMain;
                kv.Value.BorderBrush = active ? B(AccentColor) : GlassEdge;
            }

            labInfo.Text = demo ? "模拟 · 120 BPM  /  仅预览，不发声" : live ? "实时输出 · " + effect : audio.Running ? "系统音频 · " + effect : "当前灯效 · " + effect;
        }

        void LabEffect(string name)
        {
            if (demo)
                sampleMode = name;
            else
            {
                stripMode.SelectedIndex = 0;
                ChooseEffect(name);
            }

            trace.Reset();
            LabControls();
        }

        void StartLabSound(bool output)
        {
            if (live)
            {
                if (output)
                    Run(StopAndRestore);
                return;
            }

            bool fromDemo = demo;
            if (demo)
                Demo(false);
            if (!output && (audio.Running || audio.Starting) && !fromDemo)
            {
                ToggleAudio();
                LabControls();
                return;
            }

            if (fromDemo || !EffectEngine.IsAudio(effect))
                LabEffect(sampleMode);
            if (output)
                Run(MusicSync);
            else
                StartCapture();
            LabControls();
        }

        StackPanel LabKnob(string name, Slider source, Func<double, string> format)
        {
            var box = Stack();
            box.Margin = new Thickness(0, 0, 13, 0);
            var title = Text(name, 12, true, SubColor);
            var number = Text(format(source.Value), 14, true);
            number.Margin = new Thickness(0, 0, 0, 2);
            number.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
            var line = new DockPanel
            {
                LastChildFill = false
            };
            var note = HelpDot(name, Advice(name));
            note.Margin = new Thickness(5, 0, 3, 0);
            DockPanel.SetDock(number, Dock.Right);
            line.Children.Add(number);
            line.Children.Add(title);
            line.Children.Add(note);
            var slider = Slider(source.Minimum, source.Maximum, source.Value);
            slider.SetBinding(System.Windows.Controls.Slider.ValueProperty, new Binding("Value") { Source = source, Mode = BindingMode.TwoWay });
            slider.ValueChanged += (s, e) => number.Text = format(e.NewValue);
            box.Children.Add(line);
            box.Children.Add(slider);
            return box;
        }

        void ResetResponse()
        {
            depthSlider.Value = 72;
            releaseSlider.Value = 140;
            gain.Value = 1;
            ledFloor.Value = 35;
        }

        FrameworkElement BuildLab()
        {
            var page = Stack();
            var hero = Stack();
            var head = new DockPanel();
            var views = Row();
            DockPanel.SetDock(views, Dock.Right);
            head.Children.Add(views);
            views.Children.Add(FinishButton());
            views.Children.Add(Button("俯视", () => model.View(0, 83, 1)));
            views.Children.Add(Button("前沿", () => model.View(0, 10, 1)));
            views.Children.Add(Button("背面", () => model.View(180, 17, 1)));
            views.Children.Add(Button("恢复视角", ShowProduct));
            labInfo = Text("当前灯效", 15, true);
            head.Children.Add(labInfo);
            hero.Children.Add(head);
            stage3D = new Grid
            {
                Height = 320,
                ClipToBounds = true
            };
            // The scrollable page changes width when its own scrollbar appears.
            // Size the preview from the outer host to avoid a layout feedback loop.
            pageHost.SizeChanged += (sender, args) =>
            {
                if (args.WidthChanged)
                    stage3D.Height = Math.Max(206, Math.Min(343, args.NewSize.Width * .30));
            };
            var field = new RadialGradientBrush(Tone("22242B"), Tone("0D0F12"))
            {
                RadiusX = .64,
                RadiusY = .67
            };
            var deck = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = field,
                Child = stage3D,
                BorderThickness = T(1),
                BorderBrush = GlassEdge
            };
            hero.Children.Add(deck);
            var readout = new DockPanel
            {
                Margin = new Thickness(0, 8, 0, 6)
            };
            labReadout = Text("", 12, true, Tone("FF9AAE"));
            DockPanel.SetDock(labReadout, Dock.Right);
            readout.Children.Add(labReadout);
            readout.Children.Add(Sub("单击选键   /   拖动旋转   /   滚轮缩放"));
            hero.Children.Add(readout);
            enlarged = new MatrixView
            {
                Rows = 4,
                Cols = 98,
                Height = 60,
                ToolTip = "前沿点阵 · 4 × 98 像素"
            };
            hero.Children.Add(enlarged);
            var timeline = new DockPanel
            {
                Margin = new Thickness(0, 4, 0, 0)
            };
            var legend = Sub("点阵亮度   /   近 3 秒");
            legend.Margin = new Thickness(0, 0, 16, 0);
            timeline.Children.Add(legend);
            timeline.Children.Add(trace);
            hero.Children.Add(timeline);
            page.Children.Add(Glass(hero, true));
            var tune = Stack();
            var source = new WrapPanel();
            demoButton = Button("模拟鼓点", () => Demo(!demo));
            listenButton = Button("系统音频", () => StartLabSound(false));
            syncButton = Button("同步到键盘", () => StartLabSound(true), true);
            source.Children.Add(demoButton);
            source.Children.Add(listenButton);
            source.Children.Add(syncButton);
            source.Children.Add(Button("音乐配色", () => Navigate("音乐与点阵")));
            source.Children.Add(Button("恢复默认", ResetResponse));
            source.Children.Add(Button("保存方案", SavePreset));
            source.Children.Add(Button("加载方案", LoadPreset));
            tune.Children.Add(source);
            var presets = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 6,
                Margin = new Thickness(0, 4, 0, 7)
            };
            foreach (string name in EffectEngine.MusicPresets)
            {
                var m = name;
                var btn = Button(m, () => LabEffect(m));
                btn.Padding = new Thickness(4, 8, 4, 8);
                labModes.Add(m, btn);
                presets.Children.Add(btn);
            }

            tune.Children.Add(Fold("更多律动效果", presets));
            var knobs = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 4
            };
            depthSlider.ValueChanged += (s, e) => envelope.Depth = demoEnv.Depth = e.NewValue / 100;
            releaseSlider.ValueChanged += (s, e) => envelope.Release = demoEnv.Release = e.NewValue / 1000;
            knobs.Children.Add(LabKnob("灵敏度", gain, x => x.ToString("0.0") + "×"));
            knobs.Children.Add(LabKnob("起伏强度", depthSlider, x => Math.Round(x) + "%"));
            knobs.Children.Add(LabKnob("回落时间", releaseSlider, x => Math.Round(x) + " ms"));
            knobs.Children.Add(LabKnob("灯珠阈值", ledFloor, x => Math.Round(x) + "%"));
            tune.Children.Add(knobs);
            labOutput = Sub("模拟鼓点按弱音、节奏、强音和静音循环。");
            tune.Children.Add(labOutput);
            page.Children.Add(Card(tune));
            return Scroll(page);
        }

        static Color KeyFrame(KeyDef k, string name, Color primary, Color second, double time, AudioSnapshot a, double gain, double pulse, int dir, double power, bool react, double floor)
        {
            var c = ColorMath.Multiply(EffectEngine.AtPoint(name, k.Paint, primary, second, (k.X + k.W * .5) / 16, (k.Y + .5) / 5, time, a, gain, pulse, dir), power);
            bool music = EffectEngine.IsAudio(name);
            if (react && !music)
                c = EffectEngine.MusicModulation(c, a, gain, pulse);
            return music || react ? ColorMath.VisibleLed(c, floor) : c;
        }

        void StepDemo()
        {
            if (demoSteps >= 500)
            {
                demoSteps = 0;
                demoEnv.Reset();
                demoPulse = 0;
            }

            if (demoClip == null || demoSteps >= demoClip.Ready)
                return;
            var raw = demoClip.Frames[demoSteps++];
            demoSnapshot = demoEnv.Advance(raw, .02);
            demoPulse = raw.Beat ? 1 : demoPulse * Math.Exp(-.14);
            demoTime += .02 * (.13 + speed.Value / 50) * (.65 + .85 * ColorMath.Clamp(demoSnapshot.Level * .5 + demoSnapshot.Bass * .35 + demoSnapshot.Treble * .15));
        }

        void DrawLab(double now, double dt, AudioSnapshot input, string mode, bool react)
        {
            bool full = currentPage == Lab;
            if (visualsParked || model == null || currentPage == OverviewPage || WindowState == WindowState.Minimized)
                return;
            if (currentPage == GuidePage)
            {
                if (IsLoaded && (!IsActive || intro != null))
                    return;
                TourFrame(now);
                return;
            }

            if (!full && stageHidden && currentPage != CheckPage)
                return;
            if (demo)
            {
                accum += Math.Min(dt, .1);
                while (accum >= .02)
                {
                    StepDemo();
                    accum -= .02;
                }
            }

            if (now < labNext)
                return;
            labNext = now + (full || testing ? .033 : .04);
            var a = demo ? demoSnapshot : input;
            var g = gain.Value;
            var floor = ledFloor.Value / 100;
            var dir = direction.SelectedIndex;
            var keyColors = stageKeys;
            double power = brightness.Value / 100;
            for (int i = 0; i < keyColors.Length; i++)
            {
                var key = keyboard.Keys[i];
                keyColors[i] = demo ? KeyFrame(key, sampleMode, paint, secondary, demoTime, a, g, demoPulse, dir, power, false, floor) : key.Preview;
            }

            Func<int, int, Color[], Color[]> area = (rows, cols, buffer) =>
            {
                if (!demo)
                {
                    var art = FindArt(rows, cols);
                    if (currentPage == ArtMode && art != null)
                    {
                        if (art == CurrentArt && artPreview.Frame != null)
                            return artPreview.Frame;
                        return art.Render(stripBrightness.Value / 100, stripReverse.IsChecked == true, stripFlip.IsChecked == true, buffer);
                    }

                    if (live && (!device.Areas.Any(zone => zone.Rows == rows && zone.Cols == cols && areaBackups.ContainsKey(zone.Index))))
                    {
                        Array.Clear(buffer, 0, buffer.Length);
                        return buffer;
                    }

                    if (mode == ArtMode && art != null)
                        return art.Render(stripBrightness.Value / 100, stripReverse.IsChecked == true, stripFlip.IsChecked == true, buffer);
                    if ((currentPage == "音乐与点阵" || activeMatrix != null) && matrix.Rows == rows && matrix.Cols == cols && matrix.Frame != null && matrix.Frame.Length == rows * cols)
                        return matrix.Frame;
                }

                return MatrixView.BuildFrame(rows, cols, a, paint, secondary, g, stripBrightness.Value / 100, demo ? demoTime : effectTime, demo ? demoPulse : beatPulse, demo ? sampleMode : mode == ArtMode ? effect : mode, dir, stripReverse.IsChecked == true, stripFlip.IsChecked == true, !demo && react, floor, buffer);
            };
            var pixels = area(4, 98, stageFront);
            var strip = area(1, 12, stageRear);
            Present3D(keyColors, pixels, strip, now);
            if (!full)
                return;
            enlarged.Frame = pixels;
            trace.Push(now, pixels.Average(c => ColorMath.Peak(c) / 255.0));
            if (now < nextLabReadout)
                return;
            nextLabReadout = now + .12;
            labReadout.Text = "亮键  " + keyColors.Count(c => ColorMath.Peak(c) > 0) + " / 67     点阵  " + pixels.Count(c => ColorMath.Peak(c) > 0) + " / 392     均值  " + pixels.Average(c => ColorMath.Peak(c) / 255.0).ToString("P0");
            labOutput.Text = demo ? "测试循环    " + (demoSteps < 75 ? "弱音" : demoSteps < 275 ? "稳定节拍" : demoSteps < 400 ? "强音" : "静音") + "   /   " + sampleMode + "    ·    切换到系统音频后沿用当前调节。" : audio.Error != null ? "音频异常   " + audio.Error : audio.Running ? "系统音频    低频 " + a.Bass.ToString("P0") + "    中频 " + a.Mid.ToString("P0") + "    高频 " + a.Treble.ToString("P0") + "    ·    预览显示发送前的色值" : audio.Starting ? "正在连接播放设备…" : "点「模拟鼓点」离线试灯，或点「系统音频」跟随电脑正在播放的声音。";
            if (now < messageUntil)
                labOutput.Text = labMessage;
            if (!demo && ((audio.Running || audio.Starting) != (listenButton.Content.ToString() == "停止采集")))
                LabControls();
        }

        // Deterministic screen captures of the actual preview, without loading the window.
        public void LabClip(string folder)
        {
            timer.Stop();
            try
            {
                System.IO.Directory.CreateDirectory(folder);
                Navigate(Lab);
                Demo(true);
                LabEffect("五频跃动");
                var root = (FrameworkElement)Content;
                const int w = 1200, h = 850;
                root.Measure(new Size(w, h));
                root.Arrange(new Rect(0, 0, w, h));
                root.UpdateLayout();
                var metrics = new List<string>
                {
                    "step,lit,mean,renderMs"
                };
                for (int i = 0; i < 500; i++)
                {
                    StepDemo();
                    if (i == 250)
                        LabEffect("对称心跳");
                    if (i % 2 == 0)
                        continue;
                    DrawLab(i * .02, 0, AudioSnapshot.Silence, "静态", false);
                    root.UpdateLayout();
                    if (i < 150)
                        continue;
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    bmp.Render(root);
                    watch.Stop();
                    metrics.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:F5},{3:F1}", i, enlarged.Frame.Count(c => ColorMath.Peak(c) > 0), enlarged.Frame.Average(c => ColorMath.Peak(c) / 255.0), watch.Elapsed.TotalMilliseconds));
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using (var f = System.IO.File.Create(System.IO.Path.Combine(folder, (i / 2 - 75).ToString("D4") + ".png")))
                        png.Save(f);
                }

                System.IO.File.WriteAllLines(System.IO.Path.Combine(folder, "metrics.csv"), metrics);
            }
            finally
            {
                tray.Dispose();
            }
        }

        void TestLab()
        {
            var saved = Presets();
            var original = keyboard.Keys.Select(k => k.Preview).ToArray();
            Navigate(Lab);
            Demo(true);
            model.View(25, 40, 1.15);
            model.View(180, 17, 1);
            if (model.Angle != 180)
                throw new Exception("rear wing view");
            model.View(385, 40, 1.15);
            if (model.KeyCount != 67 || model.Angle != 25)
                throw new Exception("3D camera");
            LabEffect("五频跃动");
            for (int i = 0; i < 106; i++)
                StepDemo();
            DrawLab(2.12, 0, AudioSnapshot.Silence, "静态", false);
            if (!enlarged.Frame.Any(c => c != Colors.Black) || enlarged.Frame.All(c => c != Colors.Black))
                throw new Exception("demo pulse");
            for (int i = 106; i < 490; i++)
                StepDemo();
            DrawLab(9.8, 0, AudioSnapshot.Silence, "静态", false);
            if (enlarged.Frame.Any(c => c != Colors.Black) || !original.SequenceEqual(keyboard.Keys.Select(k => k.Preview)) || live || audio.Running)
                throw new Exception("simulation isolation");
            Navigate("灯光工作室");
            if (demo)
                throw new Exception("demo leaked");
            depthSlider.Value = 35;
            releaseSlider.Value = 221;
            ledFloor.Value = 30;
            var tuned = Presets();
            ResetResponse();
            ApplyPreset(tuned);
            if (!Presets().SequenceEqual(tuned) || Math.Abs(envelope.Depth - .35) > .001 || Math.Abs(envelope.Release - .221) > .001)
                throw new Exception("dynamics persistence");
            var v5 = tuned.Take(tuned.Length - 3).ToArray();
            v5[0] = "AURORA-LITE-5";
            ApplyPreset(v5);
            if (depthSlider.Value != 72 || releaseSlider.Value != 140 || ledFloor.Value != 35)
                throw new Exception("legacy dynamics");
            ApplyPreset(saved);
        }
    }

    internal sealed class LightTrace : FrameworkElement
    {
        readonly Queue<Point> samples = new Queue<Point>();
        static readonly Pen grid = new Pen(new SolidColorBrush(Color.FromArgb(65, 135, 143, 177)), 1);
        static readonly Pen line = new Pen(new SolidColorBrush(Color.FromRgb(255, 112, 147)), 1.7);
        public LightTrace()
        {
            Height = 38;
            ClipToBounds = true;
        }

        public void Reset()
        {
            samples.Clear();
            InvalidateVisual();
        }

        public void Push(double time, double value)
        {
            samples.Enqueue(new Point(time, value));
            while (samples.Count > 0 && samples.Peek().X < time - 3)
                samples.Dequeue();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext d)
        {
            var w = ActualWidth;
            var h = ActualHeight - 2;
            for (int i = 0; i < 4; i++)
                d.DrawLine(grid, new Point(w * i / 3, 1), new Point(w * i / 3, h));
            d.DrawLine(grid, new Point(0, h), new Point(w, h));
            if (samples.Count < 2)
                return;
            var end = samples.Last().X;
            var data = new StreamGeometry();
            bool first = true;
            using (var sink = data.Open())
            {
                foreach (var p in samples)
                {
                    Point pt = new Point(w * (1 - (end - p.X) / 3), h * (1 - Math.Min(1, p.Y * 1.6)) + 1);
                    if (first)
                    {
                        sink.BeginFigure(pt, false, false);
                        first = false;
                    }
                    else
                        sink.LineTo(pt, true, false);
                }
            }

            data.Freeze();
            d.DrawGeometry(null, line, data);
        }
    }
}
