using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // Only the editor focus changes when switching zones. The two canvases stay independent.
        enum Zone
        {
            Main,
            Front,
            Rear
        }

        Zone zone = Zone.Front;
        readonly Button[] zoneTabs = new Button[3];
        readonly Border[] zoneChips = new Border[3];
        readonly TextBlock[] zoneNotes = new TextBlock[3];
        readonly ColorBoard zoneBoard = new ColorBoard
        {
            Height = 134,
            Margin = new Thickness(0, 10, 0, 1),
            Cursor = Cursors.Cross,
            Visibility = Visibility.Collapsed
        };
        TextBox zoneHex;
        Button more, matchAll, detailButton;
        readonly System.Collections.Generic.List<Button> studioSwatches = new System.Collections.Generic.List<Button>();
        readonly Button[] keyColors = new Button[2];
        readonly Border[] keySwatches = new Border[2];
        bool zoneSecond;
        FrameworkElement channelControls, colorOptions;
        TextBlock zoneLabel, mainNote;
        CheckBox brushOnly, keepEffect, magnify;
        FrameworkElement stripControls, mainControls;
        Color ZoneColor
        {
            get
            {
                return PaintingKey ? keyboard.Keys[soloPaint].Paint : zone == Zone.Main ? (zoneSecond ? secondary : paint) : CurrentArt.Ink;
            }
        }

        void SelectZone(Zone next, bool second = false)
        {
            soloPaint = -1;
            zoneSecond = next == Zone.Main && second;
            if (zone == Zone.Main && next != Zone.Main)
                zoneBoard.Visibility = Visibility.Collapsed;
            if (next == Zone.Main)
                zoneBoard.Visibility = Visibility.Visible;
            boardDragging = false;
            zone = next;
            RefreshArt();
            UpdateFocusRings();
        }

        void SizeColorPicker()
        {
            if (colorScroll == null)
                return;
            bool small = colorScroll.ActualWidth < 820;
            foreach (var b in studioSwatches)
                b.Height = b.Width = small ? 25 : 31;
            colorOptions.Width = small ? 178 : 220;
            zoneBoard.Height = zone == Zone.Main ? Math.Max(105, Math.Min(235, colorScroll.ActualHeight - 201)) : 134;
        }

        void ShowZones(bool movePicker = true)
        {
            if (zoneHex == null)
                return;
            more.Content = zoneBoard.Visibility == Visibility.Visible ? "收起色板" : "自定义";
            var a = CurrentArt;
            bool main = zone == Zone.Main;
            bool drawing = !main && !a.IsText;
            more.Visibility = main ? Visibility.Collapsed : Visibility.Visible;
            zoneLabel.Visibility = more.Visibility;
            matchAll.Visibility = more.Visibility;
            channelControls.Visibility = main ? Visibility.Visible : Visibility.Collapsed;
            keepEffect.IsEnabled = !zoneSecond && !PaintingKey;
            leaveSingle.Visibility = PaintingKey ? Visibility.Visible : Visibility.Collapsed;
            if (PaintingKey)
                leaveSingle.Content = "全部按键";
            SizeColorPicker();
            for (int i = 0; i < 2; i++)
            {
                bool active = zoneSecond == (i == 1);
                keySwatches[i].Background = B(i == 0 ? (PaintingKey ? ZoneColor : paint) : secondary);
                keyColors[i].BorderBrush = active ? ThemeEdge : buttonEdge;
                keyColors[i].Background = active ? ActiveFill : buttonGlass;
            }

            stripControls.Visibility = main ? Visibility.Collapsed : Visibility.Visible;
            mainControls.Visibility = main ? Visibility.Visible : Visibility.Collapsed;
            brushOnly.Visibility = drawing ? Visibility.Visible : Visibility.Collapsed;
            zoneLabel.Text = main ? "键盘主色" : a.IsText ? (a.Motion == 6 ? "时钟颜色" : "文字颜色") : brushOnly.IsChecked == true ? "画笔颜色" : "整条换色";
            zoneNotes[0].Text = PaintingKey ? KLabel(keyboard.Keys[soloPaint]) : zoneSecond ? "副色" : effect == "静态" ? "全键主色" : effect;
            zoneNotes[1].Text = panelArt.Motion == 6 ? "数字时钟" : panelArt.IsText ? "文字 · 4 × 98" : "画布 · 4 × 98";
            zoneNotes[2].Text = "灯带 · 1 × 12";
            for (int i = 0; i < 3; i++)
            {
                bool on = i == (int)zone;
                zoneTabs[i].Background = on ? ActiveFill : buttonGlass;
                zoneTabs[i].BorderBrush = on ? ThemeEdge : buttonEdge;
                zoneNotes[i].Foreground = on ? ThemeLight : B(SubColor);
            }

            zoneChips[0].Background = B(PaintingKey ? ZoneColor : paint);
            zoneChips[1].Background = B(panelArt.Ink);
            zoneChips[2].Background = B(lineArt.Ink);
            UpdateRail();
            zoneHex.Text = ColorMath.Hex(ZoneColor);
            zoneHex.BorderBrush = B(LineColor);
            foreach (var swatch in studioSwatches)
                swatch.BorderBrush = zoneHex.Text == (string)swatch.ToolTip ? Brushes.White : Brushes.Transparent;
            if (movePicker)
                zoneBoard.SetColor(ZoneColor);
            mainNote.Text = PaintingKey ? "只改 " + KLabel(keyboard.Keys[soloPaint]) + " 键。换色将切到静态灯光。" : zoneSecond ? "副色用于渐变、双色呼吸等灯效。" : keepEffect.IsChecked == true && effect != "静态" ? "换主色时保留「" + effect + "」灯效。" : "换色将应用到全部 67 个按键。";
        }

        void SetZoneColor(Color c, bool all = false, bool fromBoard = false)
        {
            if (PaintingKey && !all)
            {
                SetSingle(c, fromBoard);
                return;
            }

            if (all && soloPaint >= 0)
            {
                soloPaint = -1;
                UpdateFocusRings();
            }

            bool brush = !all && zone != Zone.Main && !CurrentArt.IsText && brushOnly.IsChecked == true;
            if (zoneSecond && !all)
            {
                ChangeSecondary(c);
                RefreshPalette();
                areaHashes.Clear();
                lastHash = 0;
            }
            else if (all || zone == Zone.Main)
            {
                if (all)
                    zoneSecond = false;
                bool solid = all || effect == "静态" || keepEffect.IsChecked != true;
                if (solid)
                {
                    if (effect != "静态")
                        ChooseEffect("静态");
                    if (keyboard.Keys.Any(k => !k.Selected))
                        keyboard.Select(k => true);
                }

                SetPaint(c, true, solid);
                RefreshPalette();
            }

            foreach (var a in new[]
            {
                panelArt,
                lineArt
            })
            {
                if (!all && (zone == Zone.Main || a != CurrentArt))
                    continue;
                a.Ink = c;
                if (a.IsText)
                {
                    a.Tint = 0;
                }
                else if (!brush)
                {
                    a.Recolor(c, fromBoard && boardDragging);
                }

                if (a == CurrentArt)
                {
                    pixelGrid.Ink = c;
                    pixelGrid.InvalidateVisual();
                }
            }

            if (fromBoard)
                boardDragging = true;
            if (zone != Zone.Main && !CurrentArt.IsText)
                canvasNote.Text = pixelGrid.Ink == Colors.Black ? "橡皮擦已开启，选颜色切回画笔" : "左键绘制，右键擦除";
            ShowZones(!fromBoard);
            RefreshDrawing();
        }

        bool boardDragging;
        void CommitZoneHex()
        {
            try
            {
                Color c = MusicHex(zoneHex.Text);
                SetZoneColor(c);
            }
            catch (FormatException)
            {
                zoneHex.BorderBrush = B(AccentColor);
            }
        }

        void TestLightingMenu()
        {
            var initial = Presets();
            Action<Button> press = b => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            try
            {
                press(nav[ArtMode]);
                if (currentPage != ArtMode || zone != Zone.Main || zoneSecond)
                    throw new Exception("color home");
                var root = (FrameworkElement)Content;
                foreach (var size in new[]
                {
                    new Size(964, 680),
                    new Size(1360, 900)
                })
                {
                    root.Measure(size);
                    root.Arrange(new Rect(size));
                    root.UpdateLayout();
                    if (zoneBoard.TranslatePoint(new Point(0, zoneBoard.ActualHeight), colorScroll).Y > colorScroll.ActualHeight)
                        throw new Exception("color picker clipped");
                }

                press(zoneTabs[1]);
                if (zone != Zone.Front || stripControls.Visibility != Visibility.Visible)
                    throw new Exception("front tab");
                press(zoneTabs[2]);
                if (zone != Zone.Rear || CurrentArt != lineArt)
                    throw new Exception("rear tab");
                press(nav["音乐与点阵"]);
                if (currentPage != "音乐与点阵" || audio.Running || audio.Starting || live)
                    throw new Exception("music navigation");
                press(nav[ArtMode]);
                press(keyColors[1]);
                if (!zoneSecond || zone != Zone.Main || !initial.Where((_, i) => i != 15).SequenceEqual(Presets().Where((_, i) => i != 15)))
                    throw new Exception("navigation changed settings");
                zoneHex.Text = "#5C71D4";
                CommitZoneHex();
                if (ColorMath.Hex(secondary) != "#5C71D4" || ColorMath.Hex(paint) != initial[4] || panelArt.Pack() != initial[13] || lineArt.Pack() != initial[14])
                    throw new Exception("secondary isolation");
                press(detailButton);
                if (currentPage != "灯光工作室" || !editSecond || navMarkers[ArtMode].Opacity != 1)
                    throw new Exception("key editor");
                press(nav[ArtMode]);
                if (zoneSecond || zone != Zone.Main)
                    throw new Exception("color return");
            }
            finally
            {
                ApplyPreset(initial);
                EditChannel(false);
            }
        }

        void TestZoneColors()
        {
            var before = Presets();
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".aurora");
            try
            {
                Navigate(ArtMode);
                SelectZone(Zone.Front);
                caption.Text = "MANTELLO";
                ChangeMotion(3);
                panelArt.Tint = 2;
                var canvas = panelArt.Pixels.ToArray();
                var rear = lineArt.Pack();
                var primary = paint;
                zoneHex.Text = "#33AAFF";
                CommitZoneHex();
                var ink = MusicHex("#33AAFF");
                if (panelArt.Tint != 0 || panelArt.Ink != ink || !panelArt.Pixels.SequenceEqual(canvas) || !artPreview.Frame.Contains(ink) || artPreview.Frame.Any(c => c != Colors.Black && c != ink) || lineArt.Pack() != rear || primary != paint)
                    throw new Exception("independent text colour");
                SelectZone(Zone.Rear);
                lineArt.Pixels[0] = Colors.Black;
                SetZoneColor(Colors.Gold);
                if (panelArt.Ink != ink || lineArt.Pixels[0] != Colors.Black || lineArt.Pixels.Skip(1).Any(c => c != Colors.Gold))
                    throw new Exception("rear pattern mask");
                SetZoneColor(Colors.Black, false, true);
                SetZoneColor(Colors.Gold, false, true);
                boardDragging = false;
                if (lineArt.Pixels[0] != Colors.Black || lineArt.Pixels[1] != Colors.Gold)
                    throw new Exception("drag mask");
                brushOnly.IsChecked = true;
                SetZoneColor(Colors.Magenta);
                if (pixelGrid.Ink != Colors.Magenta || lineArt.Pixels[1] != Colors.Gold)
                    throw new Exception("brush isolation");
                SelectZone(Zone.Main);
                keyboard.Select(k => k.Label == "A");
                SetZoneColor(Colors.Lime);
                if (keyboard.Keys.Any(k => k.Paint != Colors.Lime) || lineArt.Pixels[1] != Colors.Gold || panelArt.Ink != ink)
                    throw new Exception("main colour selection");
                SelectZone(Zone.Front);
                stripMode.SelectedItem = ArtMode;
                var saved = Presets();
                SaveDesign(path);
                SaveDesign(path);
                SetZoneColor(Colors.White, true);
                if (keyboard.Keys.Any(k => k.Paint != Colors.White) || lineArt.Pixels[1] != Colors.White || panelArt.Tint != 0 || panelArt.Ink != Colors.White)
                    throw new Exception("match all colours");
                LoadDesign(path);
                if (!Presets().SequenceEqual(saved) || live || audio.Running || audio.Starting)
                    throw new Exception("session round trip");
                foreach (var area in new[]
                {
                    new LightingArea(1, 1, 1, 12),
                    new LightingArea(2, 1, 4, 98)
                })
                {
                    var frame = OutputFrame(area, AudioSnapshot.Silence, 1, 0, ArtMode, 0, false);
                    if (!frame.SequenceEqual(FindArt(area.Rows, area.Cols).Render(1, false, false)))
                        throw new Exception("zone output");
                }
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
                ApplyPreset(before);
                Navigate("灯光工作室");
            }
        }

        FrameworkElement BuildZoneColors()
        {
            var panel = Stack();
            var tabs = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 3,
                Margin = new Thickness(0, 0, -8, 10)
            };
            string[] names =
            {
                "主键盘",
                "下灯条",
                "背后灯条"
            };
            for (int i = 0; i < 3; i++)
            {
                var target = (Zone)i;
                var tab = Button(names[i], () => SelectZone(target));
                tab.Padding = new Thickness(12, 8, 12, 8);
                tab.Margin = new Thickness(0, 0, 8, 0);
                tab.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                var row = new DockPanel();
                zoneChips[i] = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(7),
                    Margin = new Thickness(0, 0, 10, 0),
                    BorderThickness = T(1),
                    BorderBrush = B(Tone("55FFFFFF"))
                };
                row.Children.Add(zoneChips[i]);
                row.Children.Add(Text(names[i], 15, true));
                zoneNotes[i] = Sub("");
                zoneNotes[i].HorizontalAlignment = HorizontalAlignment.Right;
                row.Children.Add(zoneNotes[i]);
                tab.Content = row;
                System.Windows.Automation.AutomationProperties.SetName(tab, names[i] + "配色");
                tabs.Children.Add(tab);
                zoneTabs[i] = tab;
            }

            panel.Children.Add(tabs);
            var layout = new Grid
            {
                Margin = new Thickness(0, 8, 0, 0)
            };
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            panel.Children.Add(layout);
            var picker = Stack();
            layout.Children.Add(picker);
            var channels = Row();
            channels.Margin = new Thickness(0, 0, 0, 9);
            channelControls = channels;
            picker.Children.Add(channels);
            for (int i = 0; i < 2; i++)
            {
                bool second = i == 1;
                string label = second ? "副色" : "主色";
                var btn = Button(label, () =>
                {
                    soloPaint = -1;
                    zoneSecond = second;
                    boardDragging = false;
                    ShowZones();
                    UpdateFocusRings();
                });
                var row = Row();
                keySwatches[i] = new Border
                {
                    Width = 15,
                    Height = 15,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 8, 0),
                    BorderThickness = T(1),
                    BorderBrush = GlassEdge
                };
                row.Children.Add(keySwatches[i]);
                row.Children.Add(Text(label, 13, true));
                btn.Content = row;
                btn.Padding = new Thickness(14, 7, 14, 7);
                btn.Margin = new Thickness(0, 0, 8, 0);
                System.Windows.Automation.AutomationProperties.SetName(btn, "编辑键盘" + label);
                channels.Children.Add(btn);
                keyColors[i] = btn;
            }

            leaveSingle = Button("全部按键", EndSingle);
            leaveSingle.ToolTip = "退出单键选择，恢复全键调色";
            leaveSingle.Margin = new Thickness(0, 0, 8, 0);
            leaveSingle.Padding = new Thickness(9, 6, 9, 6);
            channels.Children.Add(leaveSingle);
            var match = Button("三处同色", () => SetZoneColor(ZoneColor, true));
            match.ToolTip = "将所选颜色同时应用到按键、下灯条和背后灯条";
            match.Margin = T(0);
            match.Padding = new Thickness(13, 7, 13, 7);
            channels.Children.Add(match);
            var colors = new WrapPanel
            {
                Margin = new Thickness(0, 0, 0, 2)
            };
            zoneLabel = Text("", 14, true);
            zoneLabel.Width = 76;
            zoneLabel.Height = 36;
            colors.Children.Add(zoneLabel);
            var circle = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
                  <Grid Background='Transparent'><Ellipse x:Name='Ring' Stroke='{TemplateBinding BorderBrush}' StrokeThickness='1.5'/>
                  <Ellipse Margin='3.5' Fill='{TemplateBinding Background}' Stroke='#25FFFFFF' StrokeThickness='1'/></Grid>
                  <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Ring' Property='Stroke' Value='#CCFFFFFF'/></Trigger>
                  <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Ring' Property='Stroke' Value='White'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
            foreach (string code in new[]
            {
                "#FF2234",
                "#FF4164",
                "#FF8533",
                "#FFDA49",
                "#41E783",
                "#16E1E8",
                "#32BBFF",
                "#855CFF",
                "#FC53BE",
                "#FFFFFF",
                "#FF0000",
                "#40A0FF"
            })
            {
                var value = MusicHex(code);
                var b = Button("", () => SetZoneColor(value));
                b.Width = 31;
                b.Height = 31;
                b.Padding = T(0);
                b.Template = circle;
                studioSwatches.Add(b);
                b.Background = B(value);
                b.ToolTip = code;
                b.Margin = new Thickness(0, 2, 2, 2);
                System.Windows.Automation.AutomationProperties.SetName(b, code);
                colors.Children.Add(b);
            }

            zoneHex = Input("", 87);
            zoneHex.MaxLength = 7;
            zoneHex.ToolTip = "输入 6 位 HEX 色值，按回车换色";
            zoneHex.Margin = new Thickness(4, 0, 8, 0);
            zoneHex.Height = 35;
            zoneHex.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    CommitZoneHex();
                    zoneHex.SelectAll();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    ShowZones();
                    e.Handled = true;
                }
            };
            zoneHex.LostKeyboardFocus += (s, e) =>
            {
                if (zoneHex.Text != ColorMath.Hex(ZoneColor))
                    CommitZoneHex();
            };
            colors.Children.Add(zoneHex);
            more = Button("自定义", () =>
            {
                bool open = zoneBoard.Visibility != Visibility.Visible;
                zoneBoard.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                more.Content = open ? "收起色板" : "自定义";
            });
            more.Margin = new Thickness(0, 0, 8, 0);
            colors.Children.Add(more);
            var same = matchAll = Button("三处同色", () => SetZoneColor(ZoneColor, true));
            same.ToolTip = "全键改为静态纯色，文字和两条灯带的亮点同步采用当前颜色，保留图案空隙。";
            same.Margin = T(0);
            colors.Children.Add(same);
            brushOnly = new CheckBox
            {
                Content = "仅改画笔",
                Foreground = B(TextColor),
                Margin = new Thickness(12, 6, 0, 4)
            };
            brushOnly.Click += (s, e) =>
            {
                CurrentArt.BrushOnly = brushOnly.IsChecked == true;
                pixelGrid.Ink = CurrentArt.Ink;
                ShowZones();
            };
            colors.Children.Add(brushOnly);
            picker.Children.Add(colors);
            zoneBoard.PreviewMouseLeftButtonDown += (s, e) => boardDragging = false;
            zoneBoard.Changed += c => SetZoneColor(c, false, true);
            picker.Children.Add(zoneBoard);
            var controls = Stack();
            colorOptions = controls;
            controls.Width = 220;
            controls.Children.Add(Section("按键灯光"));
            var dimmer = Slider(0, 100, brightness.Value);
            dimmer.SetBinding(System.Windows.Controls.Slider.ValueProperty, new System.Windows.Data.Binding("Value") { Source = brightness, Mode = System.Windows.Data.BindingMode.TwoWay });
            var level = new DockPanel
            {
                Margin = new Thickness(0, 15, 0, 0)
            };
            level.Children.Add(Text("亮度", 13, false, SubColor));
            var levelText = Text("", 14, true);
            levelText.HorizontalAlignment = HorizontalAlignment.Right;
            level.Children.Add(levelText);
            Action updateLevel = () => levelText.Text = (int)dimmer.Value + "%";
            dimmer.ValueChanged += (s, e) => updateLevel();
            updateLevel();
            controls.Children.Add(level);
            controls.Children.Add(dimmer);
            keepEffect = new CheckBox
            {
                Content = "保留动态灯效",
                Foreground = B(TextColor),
                Margin = new Thickness(0, 6, 0, 8)
            };
            keepEffect.Click += (s, e) => ShowZones();
            controls.Children.Add(keepEffect);
            mainNote = Sub("");
            mainNote.MinHeight = 36;
            controls.Children.Add(mainNote);
            detailButton = Button("单键与灯效   →", () =>
            {
                if (PaintingKey)
                    SelectOverviewKeys(new[] { soloPaint });
                Navigate("灯光工作室");
                EditChannel(zoneSecond);
            });
            detailButton.Margin = new Thickness(0, 12, 0, 0);
            detailButton.ToolTip = "点选按键或按区域配色，调整灯效、速度和方向";
            controls.Children.Add(detailButton);
            mainControls = new Border
            {
                Child = controls,
                BorderBrush = GlassEdge,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Margin = new Thickness(20, 0, 0, 0),
                Padding = new Thickness(20, 0, 0, 0)
            };
            Grid.SetColumn(mainControls, 1);
            layout.Children.Add(mainControls);
            var frame = Glass(panel, true);
            frame.Padding = new Thickness(15, 12, 15, 12);
            return frame;
        }
    }
}
