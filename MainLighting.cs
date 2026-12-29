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
    // 主键区的选键、效果列表和颜色编辑。实时输出在 LightingFrames.cs。
    internal sealed partial class MainWindow
    {
        FrameworkElement BuildLighting()
        {
            var body = Stack();
            var preview = Stack();
            var title = Row();
            title.Children.Add(WithGuide(Section("键盘画布"), "怎么调颜色？", "默认选中全部按键。单击上方 3D 键帽或画布选键，按住 Ctrl 多选，也可在画布上拖动框选。选择静态后拖动色板，在上方直接看结果。"));
            selected = Sub("全部选中");
            selected.Margin = new Thickness(14, 0, 0, 0);
            title.Children.Add(selected);
            preview.Children.Add(title);
            keyboard.Height = 180;
            keyboard.Margin = new Thickness(0, 3, 0, 3);
            preview.Children.Add(KeyboardStage(keyboard));
            var groups = new WrapPanel();
            groups.Children.Add(Button("←  返回调整颜色", () => OpenRailColor(0), true));
            groups.Children.Add(Button("全键", () => keyboard.Select(k => true)));
            groups.Children.Add(Button("WASD", () => keyboard.Select(k => new[] { "W", "A", "S", "D" }.Contains(k.Label))));
            groups.Children.Add(Button("字母区", () => keyboard.Select(k => k.Code >= 4 && k.Code <= 29)));
            groups.Children.Add(Button("方向键", () => keyboard.Select(k => k.Code >= 79 && k.Code <= 82)));
            groups.Children.Add(Button("清除选择", () => keyboard.Select(k => false)));
            groups.Children.Add(Button("保存配色", SavePreset));
            groups.Children.Add(Button("加载配色", LoadPreset));
            preview.Children.Add(groups);
            preview.Children.Add(Sub("单击选择 · Ctrl 多选 · 拖动框选区域"));
            body.Children.Add(Glass(preview, true));
            var lower = Columns(1, 1);
            var editor = Stack();
            var studioTitle = Row();
            studioTitle.Children.Add(Section("颜色"));
            editA = Button("主色", () => EditChannel(false));
            editA.Margin = new Thickness(14, 0, 6, 0);
            editB = Button("副色", () => EditChannel(true));
            editB.Margin = T(0);
            studioTitle.Children.Add(editA);
            studioTitle.Children.Add(editB);
            editor.Children.Add(studioTitle);
            colorBoard.Height = 144;
            colorBoard.Margin = new Thickness(0, 12, 0, 10);
            editor.Children.Add(colorBoard);
            var inputs = new WrapPanel();
            colorChip = new Border
            {
                Width = 37,
                Height = 32,
                CornerRadius = new CornerRadius(5),
                Background = B(paint),
                Margin = new Thickness(0, 5, 10, 5)
            };
            inputs.Children.Add(colorChip);
            hex = Input("#F5495D", 110);
            hex.LostFocus += (s, e) => ParseHex();
            hex.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter)
                    ParseHex();
            };
            inputs.Children.Add(hex);
            inputs.Children.Add(Sub("拖动取色或输入色值"));
            editor.Children.Add(inputs);
            var rgb = new WrapPanel();
            foreach (var channel in new[]
            {
                "R",
                "G",
                "B"
            })
            {
                var unit = Row();
                unit.Children.Add(Text(channel, 12, true));
                var box = Input("0", 62);
                box.Margin = new Thickness(6, 5, 12, 7);
                box.LostFocus += (s, e) => ParseRgb();
                box.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter)
                        ParseRgb();
                };
                unit.Children.Add(box);
                rgb.Children.Add(unit);
                if (channel == "R")
                    red = box;
                else if (channel == "G")
                    green = box;
                else
                    blue = box;
            }

            editor.Children.Add(rgb);
            var swatches = new WrapPanel();
            foreach (Color c in new[]
            {
                Colors.Red,
                Colors.Orange,
                Colors.Gold,
                Colors.Lime,
                Colors.Blue,
                Colors.DeepSkyBlue,
                Colors.BlueViolet,
                Colors.Magenta,
                Colors.White,
                Color.FromRgb(12, 12, 22)
            })
            {
                Color cp = c;
                var b = Button("", () => EditStudioColor(cp, true));
                b.Width = 30;
                b.Height = 30;
                b.Padding = T(0);
                b.Background = B(c);
                b.ToolTip = ColorMath.Hex(c);
                swatches.Children.Add(b);
            }

            editor.Children.Add(swatches);
            var secondaryRow = new WrapPanel();
            secondaryChip = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(6),
                Background = B(secondary),
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "当前副色",
                Cursor = Cursors.Hand
            };
            secondaryChip.MouseLeftButtonDown += (o, e) => EditChannel(true);
            secondaryRow.Children.Add(secondaryChip);
            secondaryRow.Children.Add(Button("主色复制到副色", () => ChangeSecondary(paint)));
            secondaryRow.Children.Add(Button("交换主副色", () => SwapPair(true)));
            editor.Children.Add(secondaryRow);
            EditChannel(false);
            var ecard = Card(editor);
            ecard.Margin = new Thickness(0, 0, 10, 12);
            lower.Children.Add(ecard);
            var fx = Stack();
            fx.Children.Add(WithGuide(Section("选择灯效"), "怎样更柔和？", "想要连续变色，可选柔和渐变分类里的渐变或极光，再把速度调低。音乐明暗变化太突然，请到「音乐联动」延长回落时间。"));
            var pickRow = new WrapPanel();
            category = new ComboBox
            {
                Width = 150,
                Padding = new Thickness(5),
                Margin = new Thickness(0, 8, 10, 8)
            };
            foreach (var name in new[]
            {
                "柔和渐变",
                "流动动画",
                "节奏与粒子",
                "音乐响应",
                "全部灯效"
            })
                category.Items.Add(name);
            category.SelectedIndex = 0;
            pickRow.Children.Add(category);
            direction = new ComboBox
            {
                Width = 122,
                Padding = new Thickness(5),
                Margin = new Thickness(0, 8, 0, 8)
            };
            foreach (var name in new[]
            {
                "向右",
                "向左",
                "向下",
                "向上"
            })
                direction.Items.Add(name);
            direction.SelectedIndex = 0;
            pickRow.Children.Add(direction);
            fx.Children.Add(pickRow);
            modePanel = new WrapPanel
            {
                Margin = new Thickness(0, 0, 0, 4)
            };
            foreach (string m in EffectEngine.Names)
            {
                string captured = m;
                var b = Button(m, () =>
                {
                    if (EffectEngine.IsAudio(captured))
                        StartAudioEffect(captured);
                    else
                        ChooseEffect(captured);
                });
                effects[m] = b;
                modePanel.Children.Add(b);
            }

            fx.Children.Add(modePanel);
            category.SelectionChanged += (o, e) => FilterEffects();
            FilterEffects();
            brightnessLabel = Sub("亮度  100%");
            fx.Children.Add(brightnessLabel);
            brightness = Slider(0, 100, 100);
            brightness.ValueChanged += (s, e) => brightnessLabel.Text = "亮度  " + (int)brightness.Value + "%";
            fx.Children.Add(brightness);
            speedLabel = Sub("速度  50%");
            fx.Children.Add(speedLabel);
            speed = Slider(0, 100, 50);
            speed.ValueChanged += (s, e) => speedLabel.Text = "速度  " + (int)speed.Value + "%";
            fx.Children.Add(speed);
            var control = new WrapPanel();
            liveBtn = Button("开启键盘实时输出", () => Run(ToggleLive), true);
            control.Children.Add(liveBtn);
            restoreBtn = Button("停止并恢复灯效", () => Run(StopAndRestore));
            control.Children.Add(restoreBtn);
            fx.Children.Add(control);
            outputStatus = Sub("预览模式：尚未向键盘输出。");
            fx.Children.Add(outputStatus);
            rateStatus = Sub("预览 · 实时帧率将在输出后显示");
            fx.Children.Add(rateStatus);
            var fcard = Card(fx);
            Grid.SetColumn(fcard, 1);
            lower.Children.Add(fcard);
            body.Children.Add(lower);
            ChooseEffect("静态");
            return Scroll(body);
        }

        void FilterEffects()
        {
            if (category == null)
                return;
            int index = category.SelectedIndex;
            for (int i = 0; i < EffectEngine.Names.Length; i++)
            {
                var n = EffectEngine.Names[i];
                Button b;
                if (!effects.TryGetValue(n, out b))
                    continue;
                bool show = index == 4 || index == 0 && i < 8 || index == 1 && i >= 8 && i < 17 || index == 2 && i >= 17 && i < 28 || index == 3 && i >= 28;
                b.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        void ChooseEffect(string m)
        {
            if (effect != m)
            {
                transitionFrom = keyboard.Keys.Select(k => k.Preview).ToArray();
                transitionAt = clock.Elapsed.TotalSeconds;
                effectTime = 0;
                lastHash = 0;
            }

            effect = m;
            UpdateRail();
            if (category != null && effects.ContainsKey(m) && effects[m].Visibility == Visibility.Collapsed)
            {
                int idx = Array.IndexOf(EffectEngine.Names, m);
                category.SelectedIndex = idx < 8 ? 0 : idx < 17 ? 1 : idx < 28 ? 2 : 3;
            }

            foreach (var item in effects)
            {
                item.Value.Background = item.Key == m ? ActionFill : buttonGlass;
                item.Value.Foreground = B(item.Key == m ? BackgroundColor : TextColor);
            }

            foreach (var item in musicCards)
            {
                item.Value.BorderBrush = item.Key == m ? ThemeLight : B(LineColor);
                item.Value.Background = item.Key == m ? ActiveFill : buttonGlass;
            }

            if (musicPicker != null)
            {
                settingMusic = true;
                try
                {
                    musicPicker.SelectedIndex = musicPicker.Items.Contains(m) ? musicPicker.Items.IndexOf(m) : musicPicker.Items.IndexOf("五频跃动");
                }
                finally
                {
                    settingMusic = false;
                }
            }

            if (musicChoice != null)
                musicChoice.Text = EffectEngine.IsAudio(m) ? "当前动画：" + m + " · 开启同步后输出到实体键盘" : "先播放音乐，再点击试听灯效。";
        }

        void SelectionInfo()
        {
            if (selected != null)
                selected.Text = "已选择 " + keyboard.Keys.Count(k => k.Selected) + " 键";
            var chosen = keyboard.Keys.Where(k => k.Selected).ToList();
            if (chosen.Count == 1 && currentPage == "灯光工作室")
                Flash(keyboard.Keys.IndexOf(chosen[0]));
            if (!transferringSelection && chosen.Count > 0 && chosen.All(k => k.Paint == chosen[0].Paint))
                SetPaint(chosen[0].Paint, true, false);
            UpdateButtons();
        }

        void EditChannel(bool second)
        {
            editSecond = second;
            editA.BorderBrush = !second ? ThemeEdge : buttonEdge;
            editB.BorderBrush = second ? ThemeEdge : buttonEdge;
            editA.Background = !second ? ActiveFill : buttonGlass;
            editB.Background = second ? ActiveFill : buttonGlass;
            RefreshEditor(true);
        }

        void RefreshEditor(bool updateBoard)
        {
            var c = EditingColor;
            editingColor = true;
            try
            {
                if (updateBoard)
                    colorBoard.SetColor(c);
                if (hex != null)
                    hex.Text = ColorMath.Hex(c);
                if (red != null)
                {
                    red.Text = c.R.ToString();
                    green.Text = c.G.ToString();
                    blue.Text = c.B.ToString();
                }

                if (colorChip != null)
                    colorChip.Background = B(c);
            }
            finally
            {
                editingColor = false;
            }
        }

        void EditStudioColor(Color c, bool updateBoard)
        {
            if (editSecond)
                ChangeSecondary(c, updateBoard);
            else
                SetPaint(c, updateBoard);
        }

        void SetPaint(Color c, bool updateBoard, bool apply = true)
        {
            paint = c;
            UpdateRail();
            matrix.Accent = c;
            FollowKeyboardColor(c);
            if (currentPage == OverviewPage && !visualsParked && overview != null)
                overview.SetMain(c);
            if (!editSecond)
                RefreshEditor(updateBoard);
            if (apply)
            {
                foreach (var k in keyboard.Keys.Where(k => k.Selected))
                {
                    k.Paint = c;
                    if (effect == "静态" && brightness != null)
                        k.Preview = ColorMath.Multiply(c, brightness.Value / 100);
                }

                lastHash = 0;
                labNext = 0;
                keyboard.RefreshLights();
            }
        }

        void ParseHex()
        {
            if (editingColor || hex == null)
                return;
            try
            {
                var c = MusicHex(hex.Text);
                if (c != EditingColor)
                    EditStudioColor(c, true);
                else
                    hex.Text = ColorMath.Hex(c);
            }
            catch (FormatException)
            {
                RefreshEditor(true);
            }
        }

        void ParseRgb()
        {
            if (editingColor || red == null || green == null || blue == null)
                return;
            byte r, g, b;
            if (byte.TryParse(red.Text, out r) && byte.TryParse(green.Text, out g) && byte.TryParse(blue.Text, out b))
            {
                var c = Color.FromRgb(r, g, b);
                if (c != EditingColor)
                    EditStudioColor(c, true);
            }
            else
                RefreshEditor(true);
        }
    }
}
