using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        static string MenuName(string key)
        {
            switch (key)
            {
                case OverviewPage:
                    return "键盘总览";
                case GuidePage:
                    return "新手教程";
                case "灯光工作室":
                    return "单键与灯效";
                case Lab:
                    return "3D 试灯";
                case "音乐与点阵":
                    return "音乐联动";
                case ArtMode:
                    return "调整颜色";
                case "性能设置":
                    return "按键设置";
                case CheckPage:
                    return "测试按键";
                case "设备与日志":
                    return "设备与连接";
                default:
                    return key;
            }
        }

        static readonly string[, ] pairs =
        {
            {
                "烈焰",
                "FF2234",
                "FF8E47"
            },
            {
                "冰川",
                "66D9FF",
                "4163FF"
            },
            {
                "霓虹",
                "B088FF",
                "FF5497"
            },
            {
                "薄荷",
                "40E8B7",
                "86E7FF"
            },
            {
                "日落",
                "FFAC4C",
                "FF4380"
            },
            {
                "月光",
                "F1F6FF",
                "8799BA"
            }
        };
        static readonly string[] railNames =
        {
            "主色",
            "副色",
            "下灯条",
            "背后灯条"
        };
        readonly Border[] colorChips = new Border[4];
        readonly Button[] colorButtons = new Button[4];
        readonly TextBlock[] colorCodes = new TextBlock[4];
        readonly Button[] swatches = new Button[pairs.GetLength(0)];
        TextBlock modeLabel, recentLabel;
        Border recentColors;
        Popup recentPopup;
        Button historyButton;
        static Border Samples(Color main, Color second, double w, double h)
        {
            return new Border
            {
                Width = w,
                Height = h,
                CornerRadius = new CornerRadius(4),
                Background = new LinearGradientBrush(new GradientStopCollection { new GradientStop(main, 0), new GradientStop(main, .5), new GradientStop(second, .5), new GradientStop(second, 1) }, 22),
                BorderBrush = B(Tone("42FFFFFF")),
                BorderThickness = T(1),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        static Button Small(string label, Action act)
        {
            var b = Button(label, act);
            b.Margin = T(0);
            b.Padding = new Thickness(3, 1, 3, 1);
            b.FontSize = 12;
            b.Background = Brushes.Transparent;
            b.BorderBrush = Brushes.Transparent;
            return b;
        }

        void PickPair(int index)
        {
            if (closing || testing || busy || keyWriting)
                return;
            Color main = Tone(pairs[index, 1]), second = Tone(pairs[index, 2]);
            if (currentPage == ArtMode && PaintingKey)
            {
                SetSingle(main, false);
                return;
            }

            SetPaint(main, true);
            ChangeSecondary(second);
            RefreshPalette();
            areaHashes.Clear();
            lastHash = 0;
            modelDirty = true;
            labNext = 0;
            if (currentPage == ArtMode)
            {
                ShowZones();
                PreviewArt();
            }

            UpdateRail();
        }

        void OpenRailColor(int channel)
        {
            SelectZone(channel < 2 ? Zone.Main : channel == 2 ? Zone.Front : Zone.Rear, channel == 1);
            Navigate(ArtMode);
            colorScroll.ScrollToTop();
        }

        FrameworkElement ColorStrip()
        {
            var stack = Stack();
            var title = new DockPanel();
            modeLabel = Text("", 12, true);
            modeLabel.Foreground = ThemeLight;
            modeLabel.TextWrapping = TextWrapping.NoWrap;
            modeLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            modeLabel.HorizontalAlignment = HorizontalAlignment.Right;
            title.Children.Add(Text("当前配色", 13, true));
            title.Children.Add(modeLabel);
            stack.Children.Add(title);
            var tiles = new UniformGrid
            {
                Columns = 2,
                Rows = 2,
                Margin = new Thickness(-1, 4, -1, 6)
            };
            for (int i = 0; i < railNames.Length; i++)
            {
                int channel = i;
                string name = railNames[i];
                var btn = Small(name, () => OpenRailColor(channel));
                colorButtons[i] = btn;
                btn.Padding = new Thickness(2, 2, 1, 2);
                btn.ToolTip = i < 2 ? "编辑按键" + name : "编辑" + name + "的配色和图案，色值表示当前设定色";
                var row = Row();
                var txt = Stack();
                colorChips[i] = new Border
                {
                    Width = 22,
                    Height = 27,
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = T(1),
                    BorderBrush = B(Tone("55FFFFFF")),
                    Margin = new Thickness(0, 0, 6, 0)
                };
                row.Children.Add(colorChips[i]);
                txt.Children.Add(Text(name, 11, false, SubColor));
                colorCodes[i] = Text("", 12, true);
                colorCodes[i].FontFamily = new FontFamily("Consolas");
                colorCodes[i].TextWrapping = TextWrapping.NoWrap;
                txt.Children.Add(colorCodes[i]);
                row.Children.Add(txt);
                btn.Content = row;
                tiles.Children.Add(btn);
                btn.HorizontalContentAlignment = HorizontalAlignment.Left;
            }

            stack.Children.Add(tiles);
            var presets = new DockPanel
            {
                Margin = new Thickness(0, 0, 0, 5)
            };
            presets.Children.Add(Text("预设", 11, false, SubColor));
            var group = new UniformGrid
            {
                Rows = 1,
                Columns = swatches.Length,
                Margin = new Thickness(4, 0, 0, 0)
            };
            for (int i = 0; i < swatches.Length; i++)
            {
                int k = i;
                var btn = Small(pairs[i, 0], () => PickPair(k));
                btn.Padding = T(1);
                btn.Height = 24;
                btn.Content = Samples(Tone(pairs[i, 1]), Tone(pairs[i, 2]), 20, 15);
                btn.ToolTip = pairs[i, 0] + "   #" + pairs[i, 1] + "  /  #" + pairs[i, 2] + "\n单键调色时只取预设主色，其他情况应用到选键和副色。实时输出时会同步。";
                System.Windows.Automation.AutomationProperties.SetName(btn, pairs[i, 0] + "配色");
                swatches[i] = btn;
                group.Children.Add(btn);
            }

            presets.Children.Add(group);
            stack.Children.Add(presets);
            var saved = new DockPanel();
            var save = Small("保存", SavePreset);
            save.Foreground = ThemeLight;
            save.ToolTip = "将当前灯效、按键配色和灯条保存为方案";
            DockPanel.SetDock(save, Dock.Right);
            saved.Children.Add(save);
            historyButton = Small("已存方案", ShowHistory);
            var link = new DockPanel();
            recentColors = new Border
            {
                Margin = new Thickness(0, 0, 6, 0)
            };
            link.Children.Add(recentColors);
            var arrow = Text("⌄", 13, true, SubColor);
            DockPanel.SetDock(arrow, Dock.Right);
            link.Children.Add(arrow);
            recentLabel = Text("", 12);
            recentLabel.TextWrapping = TextWrapping.NoWrap;
            recentLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            link.Children.Add(recentLabel);
            historyButton.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            historyButton.Content = link;
            historyButton.Background = B(Tone("13000000"));
            historyButton.BorderBrush = GlassEdge;
            historyButton.Height = 26;
            historyButton.Margin = new Thickness(0, 0, 5, 0);
            saved.Children.Add(historyButton);
            stack.Children.Add(saved);
            RefreshHistory();
            UpdateRail();
            return new Border
            {
                Background = Wash(90, "2A0B0D10", "58090C10"),
                BorderBrush = GlassEdge,
                BorderThickness = T(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 6, 8, 7),
                Margin = new Thickness(0, 0, 0, 8),
                Child = stack
            };
        }

        void UpdateRail()
        {
            if (modeLabel == null || swatches[0] == null)
                return;
            modeLabel.Text = demo ? "模拟 · " + sampleMode : effect;
            for (int i = 0; i < railNames.Length; i++)
            {
                var c = i == 0 ? paint : i == 1 ? secondary : i == 2 ? panelArt.Ink : lineArt.Ink;
                string code = ColorMath.Hex(c);
                if (code == colorCodes[i].Text)
                    continue;
                colorChips[i].Background = B(c);
                colorCodes[i].Text = code;
                System.Windows.Automation.AutomationProperties.SetName(colorButtons[i], "编辑" + railNames[i] + " " + code);
            }

            for (int j = 0; j < swatches.Length; j++)
                swatches[j].BorderBrush = colorCodes[0].Text == "#" + pairs[j, 1] && colorCodes[1].Text == "#" + pairs[j, 2] ? ThemeLight : Brushes.Transparent;
        }

        sealed class Saved
        {
            public string Name;
            public string[] Data;
            public string Mode
            {
                get
                {
                    return Data[1];
                }
            }

            public Color Main
            {
                get
                {
                    return MusicHex(Data[4]);
                }
            }

            public Color Second
            {
                get
                {
                    return MusicHex(Data[5]);
                }
            }

            public string Encode()
            {
                return Convert.ToBase64String(Encoding.UTF8.GetBytes(Name + "\n" + String.Join("\n", Data)));
            }

            public static Saved Decode(string line)
            {
                var a = Encoding.UTF8.GetString(Convert.FromBase64String(line)).Split('\n');
                if (a.Length != 88 || a[1] != "AURORA-LITE-6" || a[0].Length > 260)
                    throw new FormatException();
                MusicHex(a[5]);
                MusicHex(a[6]);
                return new Saved
                {
                    Name = a[0],
                    Data = a.Skip(1).ToArray()
                };
            }
        }

        readonly List<Saved> history = new List<Saved>();
        Saved lastSession;
        static string HistoryPath
        {
            get
            {
                return Path.Combine(Path.GetDirectoryName(LookPath), "recent-lighting.dat");
            }
        }

        void ReadHistory()
        {
            try
            {
                if (File.Exists(HistoryPath) && new FileInfo(HistoryPath).Length < 600000)
                    foreach (string line in File.ReadLines(HistoryPath).Take(6))
                        history.Add(Saved.Decode(line));
            }
            catch (Exception)
            {
                Log("部分最近方案无法读取，仍可打开原文件。");
            }

            RefreshHistory();
        }

        void RememberPreset(string path, string[] data)
        {
            if (!started)
                return;
            try
            {
                var saved = new Saved
                {
                    Name = Path.GetFileNameWithoutExtension(path),
                    Data = data
                };
                history.RemoveAll(s => s.Name == saved.Name && s.Data.SequenceEqual(data));
                history.Insert(0, saved);
                if (history.Count > 6)
                    history.RemoveAt(6);
                RefreshHistory();
                SaveDesign(HistoryPath, history.Select(s => s.Encode()).ToArray());
            }
            catch (Exception)
            {
                Log("最近列表未保存。请保留原方案文件。");
            }
        }

        void RefreshHistory(Saved chosen = null)
        {
            if (historyButton == null)
                return;
            var top = chosen ?? history.FirstOrDefault() ?? lastSession;
            recentLabel.Text = top == null ? "打开已存方案" : top.Name;
            recentColors.Child = top == null ? null : Samples(top.Main, top.Second, 21, 13);
            historyButton.ToolTip = top == null ? "可直接打开旧版 .aurora 文件" : "最近方案 · " + top.Name + " / " + top.Mode + "\n点击查看全部";
        }

        void ShowHistory()
        {
            if (recentPopup != null && recentPopup.IsOpen)
            {
                recentPopup.IsOpen = false;
                return;
            }

            var popup = new Popup
            {
                PlacementTarget = historyButton,
                Placement = PlacementMode.Right,
                StaysOpen = false,
                AllowsTransparency = true,
                HorizontalOffset = 12
            };
            recentPopup = popup;
            popup.Child = BuildRecent(() => popup.IsOpen = false);
            popup.Closed += (s, e) =>
            {
                if (recentPopup == popup)
                    recentPopup = null;
            };
            popup.IsOpen = true;
        }

        Border BuildRecent(Action close)
        {
            var wrap = Stack();
            var header = new DockPanel();
            var open = Small("打开文件 ↗", () =>
            {
                close();
                LoadPreset();
            });
            open.Foreground = ThemeLight;
            DockPanel.SetDock(open, Dock.Right);
            header.Children.Add(open);
            open.IsEnabled = !busy && !testing && !keyWriting && !live;
            header.Children.Add(Text("最近方案", 15, true));
            header.Margin = new Thickness(3, 0, 0, 8);
            wrap.Children.Add(header);
            var items = new List<Saved>(history);
            if (lastSession != null)
                items.Add(lastSession);
            foreach (var entry in items)
            {
                var btn = Small("", () =>
                {
                    close();
                    RestorePreset(entry);
                });
                var line = new DockPanel();
                var pair = Samples(entry.Main, entry.Second, 34, 25);
                pair.Margin = new Thickness(0, 0, 10, 0);
                line.Children.Add(pair);
                var info = Stack();
                var name = Text(entry.Name, 13, true);
                name.TextWrapping = TextWrapping.NoWrap;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                info.Children.Add(name);
                info.Children.Add(Text(entry.Mode + "   " + entry.Data[4] + "   " + entry.Data[5], 11, false, SubColor));
                line.Children.Add(info);
                btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                btn.Content = line;
                btn.Padding = T(5);
                btn.ToolTip = "加载 " + entry.Name;
                btn.IsEnabled = !busy && !testing && !keyWriting && !live;
                wrap.Children.Add(btn);
            }

            wrap.Children.Add(Sub(live ? "请先停止输出，再切换方案。" : items.Count == 0 ? "可打开已有的 .aurora 文件。保存或打开后，这里会显示最近六份方案。" : "点击恢复整套配色、灯效和灯条。更早的方案可从文件打开。"));
            return new Border
            {
                Background = B(Tone("1A1D23")),
                BorderBrush = GlassEdge,
                BorderThickness = T(1),
                Padding = T(13),
                Width = 284,
                CornerRadius = new CornerRadius(12),
                Child = wrap
            };
        }

        void RestorePreset(Saved item)
        {
            if (live || busy || testing || keyWriting || closing)
                return;
            try
            {
                LoadColors((string[])item.Data.Clone());
                RefreshHistory(item);
                PresetMessage("已加载 " + item.Name);
            }
            catch (Exception ex)
            {
                PresetMessage("加载失败：" + ex.Message);
                MessageBox.Show("方案无法加载，请检查原文件。", "MANTELLO");
            }
        }

        // Offline screenshot only. No access to personal files, devices or capture.
        void ShowExampleHistory()
        {
            var before = Presets();
            foreach (int i in new[]
            {
                1,
                2,
                3
            })
            {
                PickPair(i);
                ChooseEffect(i == 1 ? "渐变" : i == 2 ? "五频跃动" : "静态");
                history.Add(new Saved { Name = pairs[i, 0] + "  ·  示例", Data = Presets() });
            }

            LoadColors(before);
            lastSession = new Saved
            {
                Name = "上次退出时  ·  示例",
                Data = before
            };
            RefreshHistory();
            var box = BuildRecent(() =>
            {
            });
            box.HorizontalAlignment = HorizontalAlignment.Left;
            box.VerticalAlignment = VerticalAlignment.Bottom;
            box.Margin = new Thickness(1, 0, 0, 230);
            Grid.SetColumn(box, 1);
            Panel.SetZIndex(box, 50);
            ((Grid)Content).Children.Add(box);
        }

        void TestColorRail()
        {
            var root = (FrameworkElement)Content;
            var before = Presets();
            var snap = Saved.Decode(new Saved { Name = "墨霜", Data = before }.Encode());
            if (!snap.Data.SequenceEqual(before) || snap.Main != paint || snap.Second != secondary)
                throw new Exception("recent colors");
            foreach (string page in new[]
            {
                Lab,
                "音乐与点阵",
                ArtMode,
                "灯光工作室"
            })
            {
                Navigate(page);
                if (page == ArtMode)
                    SelectZone(Zone.Front);
                foreach (var size in new[]
                {
                    new Size(1360, 900),
                    new Size(964, 680)
                })
                {
                    root.Measure(size);
                    root.Arrange(new Rect(size));
                    root.UpdateLayout();
                    model.TestProduct();
                    if (historyButton.ActualWidth < 100 || colorChips.Any(chip => chip.ActualHeight < 22))
                        throw new Exception("rail size");
                    foreach (var entry in nav.Values)
                    {
                        var pt = entry.TranslatePoint(new Point(), root);
                        if (pt.Y < 0 || pt.Y + entry.ActualHeight > modeLabel.TranslatePoint(new Point(), root).Y)
                            throw new Exception("clipped menu");
                    }
                }

                model.View(140, 22, 1.13);
                ShowProduct();
                root.UpdateLayout();
                model.TestProduct();
            }

            for (int style = 1; style <= 2; style++)
            {
                model.Product(style);
                root.UpdateLayout();
                model.TestProduct();
                model.ShowFrame(keyboard.Keys.Select(k => k.Paint).ToArray(), stageFront, stageRear, .105);
            }

            ShowProduct();
            for (int channel = 0; channel < 4; channel++)
            {
                colorButtons[channel].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                if (channel < 2)
                {
                    if (currentPage != ArtMode || zone != Zone.Main || zoneSecond != (channel == 1))
                        throw new Exception("key color link");
                }
                else
                {
                    if (currentPage != ArtMode || zone != (channel == 2 ? Zone.Front : Zone.Rear))
                        throw new Exception("strip color link");
                    SetZoneColor(channel == 2 ? Colors.Gold : Colors.MediumPurple);
                }
            }

            if (colorCodes[2].Text != "#FFD700" || colorCodes[3].Text != "#9370DB" || paint != snap.Main || secondary != snap.Second)
                throw new Exception("independent rail colors");
            for (int i = 0; i < swatches.Length; i++)
            {
                PickPair(i);
                if (colorCodes[0].Text != "#" + pairs[i, 1] || colorCodes[1].Text != "#" + pairs[i, 2])
                    throw new Exception("preset color");
            }

            if (colorCodes[2].Text != "#FFD700" || colorCodes[3].Text != "#9370DB")
                throw new Exception("key preset changed strips");
            RestorePreset(snap);
            if (colorCodes[2].Text != ColorMath.Hex(panelArt.Ink) || colorCodes[3].Text != ColorMath.Hex(lineArt.Ink))
                throw new Exception("restored rail colors");
            if (!before.SequenceEqual(Presets()) || live || audio.Running)
                throw new Exception("recent restore");
        }

        void LoadColors(string[] data)
        {
            bool old = restoringSession;
            restoringSession = true;
            try
            {
                ApplyPreset(data);
                if (demo)
                    Demo(false);
                UpdateRail();
                modelDirty = true;
                labNext = 0;
            }
            finally
            {
                restoringSession = old;
            }
        }
    }
}
