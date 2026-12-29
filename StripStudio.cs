using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        const string ArtMode = "灯条设计";
        StripArt panelArt = new StripArt(StripZones.FrontRows, StripZones.FrontCols)
        {
            Bold = true
        }, lineArt = new StripArt(1, StripZones.RearCols);
        readonly StripGrid pixelGrid = new StripGrid
        {
            Cursor = Cursors.Cross
        };
        readonly MatrixView artPreview = new MatrixView
        {
            Height = 82
        };
        ComboBox artMotion;
        Slider artSpeed;
        TextBox caption;
        TextBlock artHint, artState, artRate;
        FrameworkElement textTools, drawingTools;
        Button artOutput, stamp;
        StripArt CurrentArt
        {
            get
            {
                return zone == Zone.Rear ? lineArt : panelArt;
            }
        }

        StripArt FindArt(int rows, int cols)
        {
            if (rows == panelArt.Rows && cols == panelArt.Cols) return panelArt;
            if (rows == lineArt.Rows && cols == lineArt.Cols) return lineArt;
            return null;
        }

        LightingArea TargetArt()
        {
            // 单独编辑前/后灯条时，缺少匹配区域就保留离线预览，绝不改投另一条。
            var target = StripZones.Resolve(device.Areas, CurrentArt);
            if (zone == Zone.Main && target == null)
                return StripZones.Resolve(device.Areas, lineArt);
            return target;
        }

        bool refreshingArt;
        ComboBox weightMode;
        Button pauseArt;
        DockPanel typing;
        TextBlock canvasNote, playSummary;
        void RefreshArt()
        {
            refreshingArt = true;
            var a = CurrentArt;
            lastPoint = -1;
            pixelGrid.Art = a;
            brushOnly.IsChecked = a.BrushOnly;
            pixelGrid.InvalidateVisual();
            for (int i = 3; i <= 6; i++)
                ((ComboBoxItem)artMotion.Items[i]).IsEnabled = a.Rows == 4;
            artMotion.SelectedIndex = a.Motion;
            artSpeed.Value = a.Rate;
            caption.Text = a.Caption;
            pixelGrid.Ink = a.Ink;
            weightMode.SelectedIndex = a.Bold ? 1 : 0;
            refreshingArt = false;
            UpdateMotion();
            artPreview.Rows = a.Rows;
            artPreview.Cols = a.Cols;
            ResizeGrid();
            ViewArt();
            ShowZones();
            ValidateCaption();
            UpdateArtState();
            PreviewArt();
        }

        void PreviewArt()
        {
            artPreview.Frame = CurrentArt.Render(stripBrightness.Value / 100, stripReverse.IsChecked == true, stripFlip.IsChecked == true, artPreview.Frame);
        }

        void UpdateArtState()
        {
            if (artOutput == null || artState == null)
                return;
            var target = TargetArt();
            bool active = live && target != null && areaBackups.ContainsKey(target.Index) && (string)stripMode.SelectedItem == ArtMode;
            artOutput.Content = live ? "停止并恢复灯效" : "同步键盘与两条灯带";
            artOutput.IsEnabled = !busy && !closing && (live || device.Connected && mapped >= 60 && target != null);
            bool both = StripZones.Resolve(device.Areas, panelArt) != null
                && StripZones.Resolve(device.Areas, lineArt) != null;
            if (!live && !both && target != null)
                artOutput.Content = target.Rows == 1 ? "同步键盘与背后灯条" : "同步键盘与下灯条";
            if (active)
                artState.Text = both && areaBackups.Count >= 2 ? "三处正在同步。点 × 可保留灯效并缩到托盘。" : "仅同步已启用的灯区。";
            else if (live)
                artState.Text = "当前灯区未同步，请先停止，再同步分区配色。";
            else if (!device.Connected)
                artState.Text = "离线预览 · 连接键盘后可输出。";
            else if (target == null)
                artState.Text = "没有唯一匹配的灯区，已禁止同步。请重新连接并检查灯区尺寸。";
            else
                artState.Text = mapped < 60 ? "键位映射不足，已锁定输出。" : "同步后可点 × 缩到托盘，灯效会继续运行。";
        }

        void OutputArt()
        {
            if (live)
            {
                Run(StopAndRestore);
                return;
            }

            var target = TargetArt();
            if (target == null)
                return;
            matrixAreas.SelectedItem = target;
            stripEnabled.IsChecked = true;
            allAreas.IsChecked = true;
            stripMode.SelectedItem = ArtMode;
            Run(ToggleLive);
        }

        void UpdateMotion()
        {
            var a = CurrentArt;
            if (drawingTools != null)
                drawingTools.Visibility = a.IsText ? Visibility.Collapsed : Visibility.Visible;
            textTools.Visibility = a.IsText ? Visibility.Visible : Visibility.Collapsed;
            bool moving = a.Motion != 0 && a.Motion != 6;
            pauseArt.IsEnabled = artSpeed.IsEnabled = moving;
            pauseArt.Content = a.Paused ? "继续" : "暂停";
            artRate.Text = "速度  " + (a.Motion == 5 ? (32.0 / a.Rate).ToString("0.0") + " 秒 / 页" : a.Motion == 7 ? (32.0 / a.Rate).ToString("0.0") + " 秒 / 次" : moving ? a.Rate + " 列 / 秒" : "固定");
            string info = a.Motion == 6 ? "电脑本地时间" : a.Motion == 5 ? a.Script.Split('|').Length + " 段   /   自动轮播" : (a.Motion == 3 || a.Motion == 4) ? a.Script.Length + " 字符   /   循环播放" : a.Rows == 1 ? "12 个控制点" : "98 列   /   4 排";
            typing.Visibility = artHint.Visibility = a.Motion == 6 ? Visibility.Collapsed : Visibility.Visible;
            playSummary.Text = a.Paused ? "已暂停" : info;
            canvasNote.Text = a.IsText ? "画布已保留，点击「手绘」可继续编辑" : "左键绘制，右键擦除";
            pixelGrid.IsEnabled = !a.IsText;
            pixelGrid.Opacity = a.IsText ? .45 : 1;
            ShowDrawingSurface();
        }

        void ChangeMotion(int mode)
        {
            var a = CurrentArt;
            if (mode < 0 || refreshingArt)
                return;
            if ((mode >= 3 && mode <= 6) && a.Rows != 4)
                return;
            if (mode >= 3 && mode <= 5)
            {
                var issue = StripArt.Validate(caption.Text, mode == 5, a.Bold);
                if (issue != null)
                {
                    refreshingArt = true;
                    artMotion.SelectedIndex = a.Motion;
                    refreshingArt = false;
                    artHint.Text = issue;
                    artHint.Foreground = B(AccentColor);
                    return;
                }

                a.Script = caption.Text;
            }

            if (mode >= 3 && mode <= 6 && pixelGrid.Ink == Colors.Black)
                pixelGrid.Ink = a.Ink;
            pixelGrid.CancelStroke();
            a.Motion = mode;
            a.Phase = 0;
            a.Paused = false;
            if (artMotion.SelectedIndex != mode)
            {
                refreshingArt = true;
                artMotion.SelectedIndex = mode;
                refreshingArt = false;
            }

            UpdateMotion();
            ValidateCaption();
            ShowZones();
            PreviewArt();
        }

        void ChangeWeight()
        {
            if (refreshingArt || weightMode.SelectedIndex < 0)
                return;
            var a = CurrentArt;
            bool bold = weightMode.SelectedIndex == 1;
            if (a.Rows != 4 || a.Bold == bold)
                return;
            // Keep the current page intact if its new width cannot be displayed.
            if (a.Motion == 5)
            {
                var issue = StripArt.Validate(caption.Text, true, bold);
                if (issue != null)
                {
                    refreshingArt = true;
                    weightMode.SelectedIndex = a.Bold ? 1 : 0;
                    refreshingArt = false;
                    artHint.Text = "字重未变。" + issue;
                    artHint.Foreground = B(AccentColor);
                    return;
                }
            }

            a.Bold = bold;
            a.Phase = 0;
            ValidateCaption();
            PreviewArt();
        }

        void ValidateCaption()
        {
            var a = CurrentArt;
            if (a.Rows != 4 || refreshingArt)
                return;
            var error = StripArt.Validate(caption.Text, a.Motion == 5, a.Bold);
            var limit = a.Typeset(caption.Text, pixelGrid.Ink, false);
            stamp.IsEnabled = limit == null;
            if (error == null && a.Motion >= 3 && a.Motion <= 5 && a.Script != caption.Text)
            {
                a.Script = caption.Text;
                a.Phase = 0;
                UpdateMotion();
            }

            artHint.Text = error ?? (a.Motion == 6 ? "时钟跟随电脑时间。选择循环字幕或分段轮播即可显示输入内容。" : limit != null ? (caption.Text.Contains("|") ? "每段单独播放。刻到画布时请只保留一段。" : "可继续滚动。刻到画布时" + limit) : "输入英文、数字或 ♥，用 | 分段。刻到画布后可以逐点修改。");
            artHint.Foreground = B(error == null ? SubColor : AccentColor);
        }

        void Stamp()
        {
            if (CurrentArt.Typeset(caption.Text, CurrentArt.Ink, true) == null)
            {
                ChangeMotion(0);
                pixelGrid.InvalidateVisual();
            }
        }

        void Pattern(string kind)
        {
            var a = CurrentArt;
            if (pixelGrid.Ink == Colors.Black)
                pixelGrid.Ink = a.Ink;
            a.Remember();
            for (int i = 0; i < a.Pixels.Length; i++)
            {
                int x = i % a.Cols, y = i / a.Cols;
                bool on = a.Rows == 1 ? (kind == "心跳" ? x % 4 < 2 : kind == "箭头" ? x % 3 != 0 : true) : kind == "心跳" ? (("0123456789ABCDEF".IndexOf("0004461F82444000"[x % 16]) & (1 << y)) != 0) : kind == "箭头" ? (x % 8 == 1 + Math.Min(y, 3 - y) || x % 8 == 4 + Math.Min(y, 3 - y)) : Math.Abs(Math.Round(1.5 + 1.5 * Math.Sin(x * .36)) - y) < .5;
                a.Pixels[i] = on ? (kind == "光波" ? ColorMath.Hsv(x * 330.0 / a.Cols, .84, 1) : pixelGrid.Ink) : Colors.Black;
            }

            ChangeMotion(kind == "心跳" ? 7 : kind == "箭头" ? 2 : 1);
            pixelGrid.InvalidateVisual();
        }

        void TestArt()
        {
            var saved = Presets();
            Navigate(ArtMode);
            caption.Text = "Mantello  ♥  65";
            Stamp();
            var pixels = panelArt.Pixels.ToArray();
            if (!pixels.Any(c => c == pixelGrid.Ink) || pixels.Length != 392)
                throw new Exception("text frame");
            caption.Text = "中文";
            Stamp();
            if (stamp.IsEnabled || !panelArt.Pixels.SequenceEqual(pixels))
                throw new Exception("invalid caption");
            caption.Text = new string ('W', 30);
            Stamp();
            if (stamp.IsEnabled || !panelArt.Pixels.SequenceEqual(pixels))
                throw new Exception("caption overflow");
            caption.Text = "AB";
            Stamp();
            panelArt.Undo();
            if (!panelArt.Pixels.SequenceEqual(pixels))
                throw new Exception("art undo");
            caption.Text = "MANTELLO  ♥  65";
            artMotion.SelectedIndex = 1;
            artSpeed.Value = 13;
            panelArt.Phase = 1;
            var shifted = panelArt.Render(1, false, false);
            for (int i = 0; i < 392; i++)
                if (shifted[i] != pixels[(i / 98) * 98 + (i + 1) % 98])
                    throw new Exception("left wrap");
            SelectZone(Zone.Rear);
            artMotion.SelectedIndex = 2;
            artSpeed.Value = 6;
            lineArt.Phase = 1;
            lineArt.Pixels[11] = Colors.Lime;
            if (lineArt.Render(1, false, false)[0] != Colors.Lime || lineArt.Render(1, true, false)[11] != Colors.Lime || lineArt.Render(0, false, false).Any(c => c != Colors.Black))
                throw new Exception("line transforms");
            stripMode.SelectedItem = ArtMode;
            string[] sample = Presets();
            SelectZone(Zone.Front);
            caption.Text = "X";
            Stamp();
            lineArt.Pixels[11] = Colors.Red;
            ApplyPreset(sample);
            if (!Presets().SequenceEqual(sample) || CurrentArt != lineArt || lineArt.Rate != 6 || panelArt.Rate != 13 || !panelArt.Pixels.SequenceEqual(pixels) || lineArt.Pixels[11] != Colors.Lime)
                throw new Exception("art preset");
            var legacy = sample.Take(sample.Length - 3).ToArray();
            legacy[0] = "AURORA-LITE-4";
            legacy[13] = string.Join(",", legacy[13].Split(',').Take(4));
            legacy[14] = string.Join(",", legacy[14].Split(',').Take(4));
            ApplyPreset(legacy);
            if (!panelArt.Pixels.SequenceEqual(pixels) || lineArt.Pixels[11] != Colors.Lime)
                throw new Exception("legacy v4 canvas");
            SelectZone(Zone.Front);
            TestPlayback();
            var old = saved.Take(13).Concat(saved.Skip(17).Take(keyboard.Keys.Count)).ToArray();
            old[0] = "AURORA-LITE-3";
            ApplyPreset(old);
            if ((string)stripMode.SelectedItem == ArtMode)
                throw new Exception("legacy mode");
            var broken = sample.ToArray();
            broken[13] = sample[14];
            try
            {
                ApplyPreset(broken);
                throw new Exception("bad dimensions");
            }
            catch (FormatException)
            {
            }

            ApplyPreset(saved);
            Navigate("灯光工作室");
        }

        void TestPlayback()
        {
            var a = panelArt;
            var canvas = a.Pixels.ToArray();
            caption.Text = "O";
            ChangeMotion(5);
            weightMode.SelectedIndex = 0;
            var regular = a.Render(1, false, false);
            if (StripArt.Unpack(a.Pack(), 4, 98).Bold)
                throw new Exception("legacy weight");
            weightMode.SelectedIndex = 1;
            var bold = a.Render(1, false, false);
            if (!a.Bold || bold.Count(c => c != Colors.Black) != 12 || regular.Count(c => c != Colors.Black) != 8 || bold[98 + 48] != Colors.Black || bold[98 + 49] != Colors.Black)
                throw new Exception("bold counter");
            Stamp();
            if (!a.Pixels.SequenceEqual(bold))
                throw new Exception("bold stamp");
            a.Undo();
            weightMode.SelectedIndex = 0;
            caption.Text = new string ('A', 19);
            ChangeMotion(5);
            weightMode.SelectedIndex = 1;
            if (a.Bold || weightMode.SelectedIndex != 0 || !stamp.IsEnabled)
                throw new Exception("width guard");
            ChangeMotion(3);
            weightMode.SelectedIndex = 1;
            if (!a.Bold || stamp.IsEnabled || a.Period <= 98)
                throw new Exception("bold scroll");
            ChangeMotion(6);
            var instant = new DateTime(2026, 12, 26, 12, 34, 56);
            var clock = a.RenderAt(1, false, false, instant);
            weightMode.SelectedIndex = 0;
            if (clock.SequenceEqual(a.RenderAt(1, false, false, instant)))
                throw new Exception("clock weight");
            weightMode.SelectedIndex = 1;
            caption.Text = new string ('W', 179) + "Z";
            ChangeMotion(3);
            if (a.Period <= 98 || stamp.IsEnabled || a.Script.Length != 180)
                throw new Exception("virtual strip");
            foreach (int mode in new[]
            {
                3,
                4
            })
            {
                ChangeMotion(mode);
                a.Tint = 0;
                var first = a.Render(1, false, false);
                a.Phase = 1;
                var next = a.Render(1, false, false);
                for (int y = 0; y < 4; y++)
                    for (int x = 1; x < 97; x++)
                        if (next[y * 98 + x] != first[y * 98 + x + (mode == 3 ? 1 : -1)])
                            throw new Exception("scroll direction");
                a.Phase = a.Period - 1;
                a.Advance(1.0 / a.Rate);
                if (a.Phase != 0 || !first.SequenceEqual(a.Render(1, false, false)))
                    throw new Exception("wrap seam");
                a.Paused = true;
                a.Advance(1);
                if (a.Phase != 0)
                    throw new Exception("pause");
            }

            caption.Text = "HELLO | GG | ♥";
            ChangeMotion(5);
            var page = a.Render(1, false, false);
            a.Advance(32.0 / a.Rate);
            if (page.SequenceEqual(a.Render(1, false, false)))
                throw new Exception("message rotation");
            a.Advance(64.0 / a.Rate);
            if (!page.SequenceEqual(a.Render(1, false, false)))
                throw new Exception("page wrap");
            caption.Text = "中文";
            if (a.Script != "HELLO | GG | ♥")
                throw new Exception("keep valid input");
            var t = new DateTime(2026, 12, 26, 23, 59, 59);
            ChangeMotion(6);
            if (a.RenderAt(1, false, false, t).SequenceEqual(a.RenderAt(1, false, false, t.AddSeconds(1))))
                throw new Exception("clock change");
            if (!a.Pixels.SequenceEqual(canvas))
                throw new Exception("canvas protection");
            foreach (var motif in new[]
            {
                "心跳",
                "箭头",
                "光波"
            })
            {
                Pattern(motif);
                if (!a.Pixels.Any(c => c != Colors.Black))
                    throw new Exception("pattern");
                a.Undo();
                if (!canvas.SequenceEqual(a.Pixels))
                    throw new Exception("undo motif");
            }

            caption.Text = "A | B";
            ChangeMotion(5);
            a.Tint = 2; // Simulate a saved pre-0.33.2 preset.
            var saved = a.Pack();
            var restored = StripArt.Unpack(saved, 4, 98);
            if (restored.Pack() != saved || restored.Motion != 5 || restored.Tint != 2 || !restored.Bold)
                throw new Exception("playback persistence");
            SelectZone(Zone.Rear);
            ChangeMotion(6);
            if (lineArt.IsText || textTools.Visibility != Visibility.Collapsed)
                throw new Exception("1D mode");
        }

        void ResizeGrid()
        {
            bool large = magnify.IsChecked == true && CurrentArt.Rows == 4;
            pixelGrid.MinWidth = large ? CurrentArt.Cols * 20 : 0;
            pixelGrid.Height = large ? 94 : 78;
        }

        ScrollViewer colorScroll;
        FrameworkElement BuildStripStudio()
        {
            var body = Stack();
            body.Children.Add(BuildZoneColors());
            var section = Stack();
            stripControls = section;
            body.Children.Add(section);
            var display = Stack();
            BuildDrawingSurface(display);
            var animation = new WrapPanel();
            artMotion = new ComboBox
            {
                Width = 132,
                Margin = new Thickness(0, 0, 8, 0)
            };
            foreach (var m in new[]
            {
                "手绘 · 静止",
                "手绘 · 向左",
                "手绘 · 向右",
                "字幕 · 向左",
                "字幕 · 向右",
                "分段轮播",
                "数字时钟",
                "手绘 · 呼吸",
                "手绘 · 扫光"
            })
                artMotion.Items.Add(new ComboBoxItem { Content = m });
            artMotion.SelectionChanged += (s, e) => ChangeMotion(artMotion.SelectedIndex);
            animation.Children.Add(artMotion);
            pauseArt = Button("暂停", () =>
            {
                CurrentArt.Paused = !CurrentArt.Paused;
                UpdateMotion();
            });
            pauseArt.Margin = new Thickness(0, 0, 16, 0);
            animation.Children.Add(pauseArt);
            artRate = Text("8 列 / 秒");
            artRate.Width = 110;
            animation.Children.Add(artRate);
            artSpeed = Slider(1, 24, 8);
            artSpeed.Width = 118;
            artSpeed.TickFrequency = 1;
            artSpeed.IsSnapToTickEnabled = true;
            artSpeed.ValueChanged += (s, e) =>
            {
                CurrentArt.Rate = (int)Math.Round(e.NewValue);
                if (!refreshingArt)
                    UpdateMotion();
            };
            animation.Children.Add(artSpeed);
            animation.Children.Add(HelpDot("字幕怎么调得更好读？", "字走得太快或看起来跳格？把速度调到每秒 6–10 列。\n\n分段轮播时，往左调能让每段停留更久。静止画面和时钟无需调整速度。"));
            var power = Slider(0, 100, stripBrightness.Value);
            power.Width = 112;
            power.SetBinding(System.Windows.Controls.Slider.ValueProperty, new System.Windows.Data.Binding("Value") { Source = stripBrightness, Mode = System.Windows.Data.BindingMode.TwoWay });
            var label = Text("亮度 100%");
            label.Margin = new Thickness(18, 0, 0, 0);
            label.Width = 80;
            power.ValueChanged += (s, e) => label.Text = "亮度 " + (int)e.NewValue + "%";
            var brightnessRow = Row();
            brightnessRow.Children.Add(label);
            brightnessRow.Children.Add(power);
            animation.Children.Add(brightnessRow);
            display.Children.Add(animation);
            section.Children.Add(Glass(display, true));
            var editor = Stack();
            var tools = Stack();
            textTools = tools;
            var modes = new WrapPanel();
            modes.Children.Add(Sub("4 排点阵  ·  单色亮字，背景熄灭"));
            var weightLabel = Sub("字重");
            weightLabel.Margin = new Thickness(22, 0, 0, 7);
            modes.Children.Add(weightLabel);
            weightMode = new ComboBox
            {
                Width = 104,
                Margin = new Thickness(8, 0, 0, 7),
                ToolTip = "加粗会加宽笔画，占用更多灯珠。已刻到画布的图案保持原样。"
            };
            weightMode.Items.Add("标准");
            weightMode.Items.Add("加粗");
            weightMode.SelectionChanged += (s, e) => ChangeWeight();
            modes.Children.Add(weightMode);
            tools.Children.Add(modes);
            typing = new DockPanel();
            caption = Input("", 270);
            caption.Width = double.NaN;
            caption.MaxLength = 180;
            caption.CharacterCasing = CharacterCasing.Upper;
            caption.FontFamily = new FontFamily("Consolas, Microsoft YaHei UI");
            caption.FontSize = 16;
            caption.Height = 38;
            var heart = Button("♥", () =>
            {
                int pos = caption.SelectionStart;
                if (caption.Text.Length - caption.SelectionLength < 180)
                {
                    caption.SelectedText = "♥";
                    caption.CaretIndex = pos + 1;
                }

                caption.Focus();
            });
            heart.Foreground = B(AccentColor);
            heart.ToolTip = "插入像素爱心";
            stamp = Button("刻到画布", Stamp);
            stamp.ToolTip = "替换当前手绘图案，可以撤销";
            var examples = Button("示例", () =>
            {
                caption.Text = "MANTELLO | GG | ♥";
                ChangeMotion(5);
            });
            foreach (var btn in new[]
            {
                stamp,
                examples,
                heart
            })
            {
                DockPanel.SetDock(btn, Dock.Right);
                btn.Margin = new Thickness(0, 5, 8, 7);
                typing.Children.Add(btn);
            }

            typing.Children.Add(caption);
            tools.Children.Add(typing);
            artHint = Sub("");
            Add(tools, artHint, 0);
            editor.Children.Add(tools);
            caption.TextChanged += (s, e) =>
            {
                if (!refreshingArt)
                {
                    CurrentArt.Caption = caption.Text;
                    ValidateCaption();
                }
            };
            caption.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    ChangeMotion(CurrentArt.Motion == 5 ? 5 : CurrentArt.Motion == 4 ? 4 : 3);
                    e.Handled = true;
                }
            };
            var textCard = Card(editor);
            textCard.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = textTools });
            section.Children.Add(textCard);
            editor = Stack();
            var title = new DockPanel();
            canvasNote = Sub("");
            DockPanel.SetDock(canvasNote, Dock.Right);
            title.Children.Add(canvasNote);
            title.Children.Add(Section("绘制工具"));
            editor.Children.Add(title);
            var palette = new WrapPanel
            {
                Margin = new Thickness(0, 5, 0, 0)
            };
            palette.Children.Add(Button("画笔", UseDrawingInk));
            palette.Children.Add(Button("填满灯条", () =>
            {
                var a = CurrentArt;
                a.Remember();
                pixelGrid.Ink = a.Ink;
                for (int i = 0; i < a.Pixels.Length; i++)
                    a.Pixels[i] = a.Ink;
                pixelGrid.InvalidateVisual();
                RefreshDrawing();
            }));
            palette.Children.Add(Button("橡皮擦", () =>
            {
                brushOnly.IsChecked = true;
                CurrentArt.BrushOnly = true;
                pixelGrid.Ink = Colors.Black;
                ShowZones();
                canvasNote.Text = "橡皮擦已开启，选颜色切回画笔";
            }));
            editor.Children.Add(palette);
            editor.Children.Add(movingCanvas);
            var tips = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (string motif in new[]
            {
                "心跳",
                "箭头",
                "光波"
            })
            {
                var m = motif;
                var btn = Button(m, () => Pattern(m));
                btn.ToolTip = "替换画布并播放，可撤销";
                tips.Children.Add(btn);
            }

            editor.Children.Add(tips);
            drawingTools = Card(editor);
            section.Children.Add(drawingTools);
            var output = new DockPanel();
            var buttons = new WrapPanel();
            artOutput = Button("同步键盘与两条灯带", OutputArt, true);
            buttons.Children.Add(artOutput);
            buttons.Children.Add(Button("保存方案", SavePreset));
            buttons.Children.Add(Button("加载方案", LoadPreset));
            foreach (Button b in buttons.Children)
                b.Margin = new Thickness(0, 0, 8, 0);
            output.Children.Add(buttons);
            artState = Sub("");
            artState.Margin = new Thickness(5, 0, 0, 0);
            output.Children.Add(artState);
            var footer = Card(output);
            footer.Padding = new Thickness(15, 10, 15, 10);
            footer.Margin = new Thickness(0, 6, 0, 4);
            var page = new DockPanel();
            DockPanel.SetDock(footer, Dock.Bottom);
            page.Children.Add(footer);
            colorScroll = Scroll(body);
            colorScroll.SizeChanged += (s, e) => SizeColorPicker();
            page.Children.Add(colorScroll);
            pixelGrid.Ink = panelArt.Ink;
            panelArt.Caption = "MANTELLO";
            panelArt.Script = panelArt.Caption;
            panelArt.Motion = 0;
            panelArt.Tint = 0;
            panelArt.Solid(panelArt.Ink);
            lineArt.Ink = Colors.DeepSkyBlue;
            for (int i = 0; i < lineArt.Pixels.Length; i++)
                lineArt.Pixels[i] = lineArt.Ink;
            RefreshArt();
            return page;
        }
    }
}
