using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AuroraLite
{
    // 音乐联动的控件与试听操作。播放设备采集和频谱分析在 Audio.cs。
    internal sealed partial class MainWindow
    {
        FrameworkElement BuildAudio()
        {
            depthSlider = Slider(0, 100, 72);
            releaseSlider = Slider(65, 350, 140);
            var body = Stack();
            body.Children.Add(BuildMusicPresets());
            var top = Columns(1, 1);
            var audioPanel = Stack();
            audioPanel.Children.Add(Section("系统音频"));
            Add(audioPanel, Sub("系统所有声音 · 不区分歌曲类型"), 12);
            endpoints = new ComboBox
            {
                MinWidth = 220,
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(6)
            };
            endpoints.Items.Add(new LoopbackAudio.AudioEndpoint { Id = AudioCaptureHub.All, Label = "全部播放设备（推荐）" });
            endpoints.Items.Add(new LoopbackAudio.AudioEndpoint { Label = "系统默认播放设备" });
            endpoints.SelectedIndex = 0;
            audioPanel.Children.Add(endpoints);
            audioPanel.Children.Add(Button("刷新播放设备", RefreshEndpoints));
            level = Text("00%", 32, true, AccentColor);
            audioPanel.Children.Add(level);
            var meters = Columns(1, 1);
            var left = Stack();
            left.Children.Add(Sub("低音（同一首歌）"));
            lows = new ProgressBar
            {
                Minimum = 0,
                Maximum = 1,
                Height = 7,
                Margin = new Thickness(0, 3, 10, 6),
                Foreground = B(AccentColor)
            };
            left.Children.Add(lows);
            left.Children.Add(Sub("中音（同一首歌）"));
            mids = new ProgressBar
            {
                Minimum = 0,
                Maximum = 1,
                Height = 7,
                Margin = new Thickness(0, 3, 10, 6),
                Foreground = B(Color.FromRgb(180, 101, 234))
            };
            left.Children.Add(mids);
            meters.Children.Add(left);
            var right = Stack();
            right.Children.Add(Sub("高音（同一首歌）"));
            highs = new ProgressBar
            {
                Minimum = 0,
                Maximum = 1,
                Height = 7,
                Margin = new Thickness(0, 3, 0, 6),
                Foreground = B(secondary)
            };
            right.Children.Add(highs);
            Grid.SetColumn(right, 1);
            meters.Children.Add(right);
            audioPanel.Children.Add(meters);
            reactAll = new CheckBox
            {
                Content = "让所有普通灯效也随音乐强弱变化",
                Foreground = B(TextColor),
                IsChecked = true,
                Margin = new Thickness(0, 4, 0, 9)
            };
            audioPanel.Children.Add(reactAll);
            var ac = Card(audioPanel);
            ac.Margin = new Thickness(0, 0, 10, 10);
            top.Children.Add(ac);
            var controls = Stack();
            controls.Children.Add(Section("装饰灯 / 灯条"));
            matrixAreas = new ComboBox
            {
                MinWidth = 220,
                Margin = new Thickness(0, 10, 0, 8),
                Padding = new Thickness(6)
            };
            matrixAreas.Items.Add("未识别物理区域 · 软件预览");
            matrixAreas.SelectedIndex = 0;
            matrixAreas.SelectionChanged += (o, a) =>
            {
                var area = matrixAreas.SelectedItem as LightingArea;
                matrix.Rows = area == null ? 4 : area.Rows;
                matrix.Cols = area == null ? 98 : area.Cols;
                matrix.Height = matrix.Rows <= 4 ? 82 : 245;
                matrix.Frame = null;
                matrix.InvalidateVisual();
                if (wireOrder != null)
                {
                    loadingWire = true;
                    int setting = 0;
                    if (area != null)
                        wireMappings.TryGetValue(area.Index, out setting);
                    wireOrder.SelectedIndex = setting;
                    loadingWire = false;
                }
            };
            controls.Children.Add(matrixAreas);
            matrixStatus = Sub("连接后自动读取真实装饰灯区域。");
            controls.Children.Add(matrixStatus);
            stripEnabled = new CheckBox
            {
                Content = "同步所选装饰灯",
                IsChecked = true,
                Foreground = B(TextColor),
                Margin = new Thickness(0, 8, 0, 8)
            };
            controls.Children.Add(stripEnabled);
            allAreas = new CheckBox
            {
                Content = "同时同步所有识别到的装饰区",
                IsChecked = true,
                Foreground = B(TextColor),
                Margin = new Thickness(0, 0, 0, 8)
            };
            controls.Children.Add(allAreas);
            stripMode = new ComboBox
            {
                Padding = new Thickness(6),
                Margin = new Thickness(0, 5, 0, 8)
            };
            foreach (var item in new[]
            {
                "跟随主键盘",
                "频谱",
                "鼓点",
                "渐变",
                "波浪",
                "呼吸",
                "彩虹",
                "流光",
                "扫描",
                "静态",
                "音乐渐变",
                "低音波纹",
                "三频共振",
                "高音星芒",
                "低音推流",
                "中高频频谱",
                "环形声场",
                "位置校验",
                "全频律动"
            }.Concat(EffectEngine.MusicPresets))
                stripMode.Items.Add(item);
            stripMode.SelectedIndex = 0;
            stripMode.SelectionChanged += (o, e) =>
            {
                if (EffectEngine.IsAudio(stripMode.SelectedItem as string))
                    StartCapture();
            };
            stripMode.Items.Add(ArtMode);
            controls.Children.Add(stripMode);
            controls.Children.Add(Button("文字与手绘  →", () =>
            {
                SelectZone(matrix.Rows == 1 && matrix.Cols == 12 ? Zone.Rear : Zone.Front);
                Navigate(ArtMode);
            }));
            wireOrder = new ComboBox
            {
                Padding = new Thickness(5),
                Margin = new Thickness(0, 0, 0, 8)
            };
            foreach (var w in new[]
            {
                "行优先（官方协议默认）",
                "行蛇形（仅校验后选）",
                "列优先（仅校验后选）",
                "列蛇形（仅校验后选）"
            })
                wireOrder.Items.Add(w);
            wireOrder.SelectedIndex = 0;
            wireOrder.SelectionChanged += (o, e) =>
            {
                if (loadingWire)
                    return;
                var area = matrixAreas.SelectedItem as LightingArea;
                if (area != null && wireOrder.SelectedIndex >= 0)
                {
                    wireMappings[area.Index] = wireOrder.SelectedIndex;
                    areaHashes.Remove(area.Index);
                }
            };
            controls.Children.Add(wireOrder);
            var switches = new WrapPanel();
            stripReverse = new CheckBox
            {
                Content = "左右反向",
                Foreground = B(TextColor),
                Margin = new Thickness(0, 0, 18, 7)
            };
            stripFlip = new CheckBox
            {
                Content = "上下反向",
                Foreground = B(TextColor),
                Margin = new Thickness(0, 0, 10, 7)
            };
            switches.Children.Add(stripReverse);
            switches.Children.Add(stripFlip);
            controls.Children.Add(switches);
            controls.Children.Add(Sub("跟随主键盘时使用相同音乐灯效。所有播放声音均可参与；频谱只是一种可选表现方式。位置校验：左上红、右上绿、左下蓝、右下黄，中央白；一维灯带两端红绿。"));
            var sc = Card(controls);
            Grid.SetColumn(sc, 1);
            top.Children.Add(sc);
            var display = Stack();
            display.Children.Add(WithGuide(Section("点阵实时预览"), "灯条只有一排亮？", "先将灵敏度提高到 1.4×，再看是否有更多行亮起。若预览正常但实物方向不对，展开高级设置，选择对应灯区检查反向和排列。"));
            pixelOutput = Sub("RGB 输出峰值 0% · 非黑像素 0");
            display.Children.Add(pixelOutput);
            matrix.Height = 82;
            matrix.Margin = new Thickness(0, 8, 0, 8);
            display.Children.Add(matrix);
            body.Children.Add(Card(display));
            body.Children.Add(Fold("高级设置  ·  音源、频段和灯区映射", top));
            return Scroll(body);
        }

        MusicMeter spectrum;
        ComboBox musicPicker;
        bool settingMusic;
        void UseMusicPicker()
        {
            if (musicPicker.SelectedIndex < 0)
                return;
            stripMode.SelectedIndex = 0;
            ChooseEffect((string)musicPicker.SelectedItem);
        }

        FrameworkElement BuildMusicPresets()
        {
            var panel = Stack();
            var bar = new WrapPanel();
            // The dropdown binds ItemsSource. Include every audio mode up front.
            var modes = new[]
            {
                "全频律动",
                "频谱",
                "鼓点"
            }.Concat(EffectEngine.MusicPresets).Concat(EffectEngine.Names.Where(EffectEngine.IsAudio)).Distinct().ToArray();
            musicPicker = Dropdown(modes, Array.IndexOf(modes, "五频跃动"), 147);
            musicPicker.SelectionChanged += (s, e) =>
            {
                if (!settingMusic && musicPicker.SelectedIndex >= 0)
                {
                    stripMode.SelectedIndex = 0;
                    ChooseEffect((string)musicPicker.SelectedItem);
                }
            };
            bar.Children.Add(musicPicker);
            audioBtn = Button("试听灯效", () =>
            {
                if (!audio.Running && !audio.Starting)
                    UseMusicPicker();
                ToggleAudio();
            });
            audioLiveBtn = Button("同步到键盘", () => Run(MusicSync), true);
            audioBtn.Padding = audioLiveBtn.Padding = new Thickness(10, 8, 10, 8);
            bar.Children.Add(audioBtn);
            bar.Children.Add(audioLiveBtn);
            var musicHelp = HelpDot("怎样跟随音乐？", "先播放任意音乐，再点试听灯效，在上方看节奏。满意后点同步到键盘。\n\n不够顺滑就延长回落时间，没什么反应就提高灵敏度。灯总是亮满时降低灵敏度。");
            var top = Columns(1.42, 1);
            var source = Stack();
            var musicTitle = Row();
            musicTitle.Children.Add(Section("跟随系统声音"));
            musicTitle.Children.Add(musicHelp);
            Add(source, musicTitle, 8);
            source.Children.Add(bar);
            musicChoice = Sub("播放音乐后，点击试听灯效。");
            source.Children.Add(musicChoice);
            statusAudio = Sub("音频采集已关闭");
            Add(source, statusAudio, 12);
            top.Children.Add(source);
            spectrum = new MusicMeter(ActionFill);
            var meter = new Border
            {
                Background = B(Tone("9D07080B")),
                BorderBrush = GlassEdge,
                BorderThickness = T(1),
                Child = spectrum,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 11, 12, 9),
                Margin = new Thickness(14, 0, 0, 10)
            };
            Grid.SetColumn(meter, 1);
            top.Children.Add(meter);
            panel.Children.Add(top);
            var grid = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3,
                Margin = new Thickness(0, 8, 0, 0)
            };
            string[] descriptions =
            {
                "多层彩流跟随鼓点",
                "高频驱动星点闪烁",
                "低音带动波纹",
                "旋转彩色追光",
                "节拍双向扩散",
                "五段频带联动"
            };
            var paletteA = new[]
            {
                Colors.DeepPink,
                Colors.MediumPurple,
                Colors.DeepSkyBlue,
                Colors.OrangeRed,
                Colors.Crimson,
                Colors.MediumSpringGreen
            };
            var paletteB = new[]
            {
                Colors.Gold,
                Colors.Cyan,
                Colors.MediumSpringGreen,
                Colors.Violet,
                Colors.HotPink,
                Colors.RoyalBlue
            };
            // Static sample thumbnails are generated from the same original effect renderer, no assets copied.
            var demo = new AudioSnapshot(Enumerable.Range(0, 28).Select(i => .35 + .28 * Math.Sin(i * .4)).ToArray(), .58, .72, true, .3);
            for (int i = 0; i < EffectEngine.MusicPresets.Length; i++)
            {
                string name = EffectEngine.MusicPresets[i];
                var content = Columns(1.15, 1);
                content.IsHitTestVisible = false;
                var thumb = new MatrixView
                {
                    Rows = 4,
                    Cols = 28,
                    Height = 52,
                    Frame = MatrixView.BuildFrame(4, 28, demo, paletteA[i], paletteB[i], 1, 1, .7, .65, name, 0, false, false)
                };
                var words = Stack();
                words.VerticalAlignment = VerticalAlignment.Center;
                words.Children.Add(Text(name, 15, true));
                words.Children.Add(Sub(descriptions[i]));
                content.Children.Add(words);
                Grid.SetColumn(thumb, 1);
                content.Children.Add(thumb);
                var card = Button(name, () => SelectMusicPreset(name));
                card.Content = content;
                card.ToolTip = descriptions[i];
                card.Padding = new Thickness(8, 5, 8, 8);
                card.Margin = new Thickness(0, 0, 8, 8);
                card.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                musicCards.Add(name, card);
                grid.Children.Add(card);
            }

            var colorPair = new Grid
            {
                Margin = new Thickness(0, 4, 8, 0)
            };
            colorPair.ColumnDefinitions.Add(new ColumnDefinition());
            colorPair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            colorPair.ColumnDefinitions.Add(new ColumnDefinition());
            var left = BuildPaletteSide(false);
            var right = BuildPaletteSide(true);
            Grid.SetColumn(right, 2);
            colorPair.Children.Add(left);
            colorPair.Children.Add(right);
            var swap = Button("⇄", () => SwapPair(false));
            swap.FontSize = 22;
            swap.Padding = T(0);
            swap.Width = 42;
            swap.Height = 38;
            swap.Margin = new Thickness(0, 34, 0, 0);
            swap.HorizontalAlignment = HorizontalAlignment.Center;
            swap.VerticalAlignment = VerticalAlignment.Center;
            swap.ToolTip = "交换主色和副色";
            System.Windows.Automation.AutomationProperties.SetName(swap, "交换主色和副色");
            Grid.SetColumn(swap, 1);
            colorPair.Children.Add(swap);
            blendBar = new Border
            {
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Margin = new Thickness(0, 9, 8, 0),
                ToolTip = "主色到副色的渐变预览"
            };
            RefreshPalette();
            var knobs = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3,
                Margin = new Thickness(0, 4, 0, 12)
            };
            gain = Slider(.2, 3, 1);
            var gainLabel = Text("音乐灵敏度 1.0×", 12, true);
            gain.ValueChanged += (o, e) => gainLabel.Text = "音乐灵敏度 " + e.NewValue.ToString("0.0") + "×";
            stripBrightness = Slider(0, 100, 100);
            var stripLabel = Text("装饰灯亮度 100%", 12, true);
            stripBrightness.ValueChanged += (o, e) => stripLabel.Text = "装饰灯亮度 " + (int)e.NewValue + "%";
            ledFloorLabel = Text("灯珠阈值 35%", 12, true);
            ledFloor = Slider(0, 50, 35);
            ledFloor.ToolTip = "仅补偿音乐亮区，暗区保持熄灭。设为 0% 关闭补偿。";
            ledFloor.ValueChanged += (o, e) =>
            {
                ledFloorLabel.Text = "灯珠阈值 " + (int)e.NewValue + "%";
                areaHashes.Clear();
                lastHash = 0;
            };
            knobs.Children.Add(LabKnob("灵敏度", gain, x => x.ToString("0.0") + "×"));
            knobs.Children.Add(LabKnob("回落时间", releaseSlider, x => Math.Round(x) + " ms"));
            knobs.Children.Add(LabKnob("亮度", stripBrightness, x => Math.Round(x) + "%"));
            panel.Children.Add(knobs);
            var more = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3,
                Margin = new Thickness(0, 6, 0, 10)
            };
            more.Children.Add(LabKnob("速度", speed, x => Math.Round(x) + "%"));
            more.Children.Add(LabKnob("起伏强度", depthSlider, x => Math.Round(x) + "%"));
            more.Children.Add(LabKnob("灯珠阈值", ledFloor, x => Math.Round(x) + "%"));
            var tune = Stack();
            tune.Children.Add(more);
            tune.Children.Add(grid);
            var palette = Stack();
            palette.Children.Add(colorPair);
            palette.Children.Add(blendBar);
            var options = new WrapPanel();
            foreach (var item in new[]
            {
                palette,
                tune
            })
            {
                var section = item;
                Button expand = null;
                string title = item == palette ? "调整音乐配色" : "更多调节与效果示例";
                section.Visibility = Visibility.Collapsed;
                expand = Button("＋  " + title, () =>
                {
                    bool show = section.Visibility != Visibility.Visible;
                    section.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                    expand.Content = (show ? "－  " : "＋  ") + title;
                });
                options.Children.Add(expand);
            }

            panel.Children.Add(options);
            panel.Children.Add(palette);
            panel.Children.Add(tune);
            return Glass(panel, true);
        }

        static Color MusicHex(string input)
        {
            var v = input.Trim().TrimStart('#');
            if (v.Length != 6)
                throw new FormatException();
            return Color.FromRgb(byte.Parse(v.Substring(0, 2), NumberStyles.HexNumber), byte.Parse(v.Substring(2, 2), NumberStyles.HexNumber), byte.Parse(v.Substring(4, 2), NumberStyles.HexNumber));
        }

        FrameworkElement BuildPaletteSide(bool second)
        {
            var stack = Stack();
            var header = new DockPanel
            {
                Margin = new Thickness(0, 0, 0, 5)
            };
            var chip = new Border
            {
                Width = 34,
                Height = 28,
                CornerRadius = new CornerRadius(5),
                BorderThickness = T(1),
                BorderBrush = B(LineColor),
                Margin = new Thickness(0, 0, 8, 0)
            };
            header.Children.Add(chip);
            var name = second ? "副色" : "主色";
            var label = Text(name, 14, true);
            label.Margin = new Thickness(0, 0, 9, 0);
            header.Children.Add(label);
            var box = Input("", 88);
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Margin = new Thickness(0, 0, 8, 0);
            box.MaxLength = 7;
            box.ToolTip = "输入六位 HEX 色值，按回车确认";
            System.Windows.Automation.AutomationProperties.SetName(box, name + " HEX");
            header.Children.Add(box);
            if (second)
            {
                musicSecondary = box;
                chipB = chip;
            }
            else
            {
                musicPrimary = box;
                chipA = chip;
            }

            box.LostKeyboardFocus += (o, e) => CommitMusicHex(second);
            box.KeyDown += (o, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    CommitMusicHex(second);
                    box.SelectAll();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    RefreshPalette();
                    e.Handled = true;
                }
            };
            var chips = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            foreach (var color in new[]
            {
                Colors.Red,
                Colors.Orange,
                Colors.Gold,
                Colors.Lime,
                Colors.Cyan,
                Colors.Blue,
                Colors.BlueViolet,
                Colors.DeepPink,
                Colors.White,
                Colors.Black
            })
            {
                var value = color;
                var button = Button("", () => SetMusicColor(second, value, null));
                button.Width = 19;
                button.Height = 19;
                button.Padding = T(0);
                button.Margin = new Thickness(2, 1, 0, 1);
                button.Background = B(value);
                button.ToolTip = ColorMath.Hex(value);
                System.Windows.Automation.AutomationProperties.SetName(button, name + " " + ColorMath.Hex(value));
                chips.Children.Add(button);
            }

            header.Children.Add(chips);
            stack.Children.Add(header);
            var board = second ? musicB : musicA;
            board.Height = 117;
            board.Cursor = Cursors.Cross;
            board.Changed += c => SetMusicColor(second, c, board);
            stack.Children.Add(board);
            return stack;
        }

        void RefreshPalette(ColorBoard source = null)
        {
            if (blendBar == null)
                return;
            if (source != musicA)
                musicA.SetColor(paint);
            if (source != musicB)
                musicB.SetColor(secondary);
            musicPrimary.Text = ColorMath.Hex(paint);
            musicSecondary.Text = ColorMath.Hex(secondary);
            chipA.Background = B(paint);
            chipB.Background = B(secondary);
            blendBar.Background = new LinearGradientBrush(paint, secondary, 0);
        }

        void CommitMusicHex(bool second)
        {
            var box = second ? musicSecondary : musicPrimary;
            Color value;
            try
            {
                value = MusicHex(box.Text);
            }
            catch (FormatException)
            {
                box.Text = ColorMath.Hex(second ? secondary : paint);
                return;
            }

            if (value != (second ? secondary : paint))
                SetMusicColor(second, value, null);
            else
                box.Text = ColorMath.Hex(value);
        }

        void SetMusicColor(bool second, Color value, ColorBoard source)
        {
            if (second)
                ChangeSecondary(value);
            else
                SetPaint(value, true, false);
            RefreshPalette(source);
            lastHash = 0;
            areaHashes.Clear();
        }

        void ChangeSecondary(Color value, bool updateBoard = true)
        {
            secondary = value;
            UpdateRail();
            secondaryChip.Background = B(value);
            matrix.Secondary = value;
            if (editSecond)
                RefreshEditor(updateBoard);
        }

        void SwapPair(bool applyToKeys)
        {
            var old = paint;
            SetPaint(secondary, true, applyToKeys);
            ChangeSecondary(old);
            RefreshPalette();
            areaHashes.Clear();
            lastHash = 0;
        }

        void SelectMusicPreset(string name)
        {
            if (stripMode != null)
                stripMode.SelectedIndex = 0;
            StartAudioEffect(name);
        }

        void RefreshEndpoints()
        {
            try
            {
                var old = endpoints.SelectedItem as LoopbackAudio.AudioEndpoint;
                endpoints.Items.Clear();
                var all = new LoopbackAudio.AudioEndpoint
                {
                    Id = AudioCaptureHub.All,
                    Label = "全部播放设备（推荐）"
                };
                endpoints.Items.Add(all);
                if (old != null && old.Id == all.Id)
                    endpoints.SelectedItem = all;
                foreach (var item in LoopbackAudio.ListEndpoints())
                {
                    endpoints.Items.Add(item);
                    if (old != null && old.Id == item.Id)
                        endpoints.SelectedItem = item;
                }

                if (endpoints.SelectedIndex < 0)
                    endpoints.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                endpoints.Items.Clear();
                endpoints.Items.Add(new LoopbackAudio.AudioEndpoint { Label = "系统默认播放设备" });
                endpoints.SelectedIndex = 0;
                Log("读取播放设备失败：" + ex.Message);
            }
        }

        void StartAudioEffect(string mode)
        {
            ChooseEffect(mode);
            StartCapture();
        }

        void StartCapture()
        {
            if (restoringSession)
                return;
            if (!audio.Running && !audio.Starting)
            {
                var endpoint = endpoints.SelectedItem as LoopbackAudio.AudioEndpoint;
                audio.Start(endpoint == null ? AudioCaptureHub.All : endpoint.Id);
                audioBtn.Content = "停止系统音频";
                Log("开始捕获所选播放设备。");
            }
        }

        async Task MusicSync()
        {
            if (live && musicSyncActive)
            {
                await StopAndRestore();
                await audio.StopAsync();
                return;
            }

            if (currentPage == "音乐与点阵")
                UseMusicPicker();
            StartCapture();
            for (int i = 0; i < 40 && !closing && !audio.Running && audio.Error == null; i++)
                await Task.Delay(75);
            if (closing)
                return;
            if (!audio.Running)
                throw new InvalidOperationException("无法启动系统音频：" + (audio.Error ?? "播放设备未就绪"));
            if (!live)
                await ToggleLive();
            else
                await PrepareArea();
            musicSyncActive = live;
            outputStatus.Text = activeMatrix == null ? "正在同步主键盘。" : "主键盘与实体点阵同步已启动。";
        }

        void ToggleAudio()
        {
            if (audio.Running || audio.Starting)
            {
                audio.StopAsync();
                audioBtn.Content = "开启系统音频";
                statusAudio.Text = "音频采集已关闭";
                if (live && (musicSyncActive || EffectEngine.IsAudio(effect) || activeMatrix != null && EffectEngine.IsAudio(stripMode.SelectedIndex == 0 ? effect : stripMode.SelectedItem as string)))
                    Run(StopAndRestore);
            }
            else
                StartCapture();
        }
    }
}
