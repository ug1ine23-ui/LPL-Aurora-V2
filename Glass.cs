using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // Static vector layers keep the translucent finish independent of desktop capture.
        static Color Tone(string s)
        {
            return (Color)ColorConverter.ConvertFromString("#" + s);
        }

        static LinearGradientBrush Wash(double angle, params string[] stops)
        {
            var g = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180))
            };
            for (int i = 0; i < stops.Length; i++)
                g.GradientStops.Add(new GradientStop(Tone(stops[i]), i / (double)(stops.Length - 1)));
            g.Freeze();
            return g;
        }

        static readonly Brush GlassFill = Wash(78, "EA28292C", "EF1B1C20", "F1121316").Clone();
        static readonly Brush GlassEdge = Wash(65, "57FFFFFF", "21B5BAC2", "3F5F6369");
        static readonly Brush RailFill = Wash(83, "F3343438", "F31A1B1F", "EC101114").Clone();
        static readonly Brush ActiveFill = Wash(0, "752F2731", "523E2B32", "11352730").Clone();
        static readonly Brush ActionFill = Wash(12, "FF8A96", "FF576D", "F34F60").Clone();
        static readonly Brush PageFill = Wash(76, "0E0F12", "07080A", "0C0D10");
        static Border Glass(UIElement child, bool hero)
        {
            var b = new Border
            {
                Background = hero ? Wash(76, "F02A2B30", "ED1A1B20", "F0121316") : GlassFill,
                BorderBrush = GlassEdge,
                BorderThickness = T(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(18, 15, 18, 15),
                Margin = new Thickness(0, 0, 0, 12),
                Child = child
            };
            return b;
        }

        static FrameworkElement Section(string label)
        {
            var row = Row();
            row.Margin = new Thickness(0, 0, 0, 1);
            row.Children.Add(new Border { Background = ActionFill, Width = 3, Height = 15, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 10, 0) });
            row.Children.Add(Text(label, 17, true));
            return row;
        }

        static void GroupLabel(StackPanel menu, string title)
        {
            var line = new DockPanel
            {
                Margin = new Thickness(15, 16, 12, 9)
            };
            var t = Text(title, 12, true, Tone("D0C1CADA"));
            t.Margin = new Thickness(0, 0, 12, 0);
            line.Children.Add(t);
            line.Children.Add(new Border { Height = 1, VerticalAlignment = VerticalAlignment.Center, Background = B(Tone("40B1BDD4")) });
            menu.Children.Add(line);
        }

        // 65 V2 600 v0.2.0.0 默认布局 / Static reference only. Never hook keys or change the keyboard.
        Border ShortcutCard()
        {
            var box = Stack();
            var heading = new DockPanel();
            heading.Children.Add(Text("Fn 快捷键", 13, true));
            var more = Button("更多  ↗", ShowShortcuts);
            more.Margin = T(0);
            more.Padding = new Thickness(5, 1, 5, 1);
            more.FontSize = 12;
            more.Background = Brushes.Transparent;
            more.BorderBrush = Brushes.Transparent;
            more.HorizontalAlignment = HorizontalAlignment.Right;
            more.Foreground = ThemeLight;
            more.ToolTip = "查看配置、系统和媒体组合键";
            heading.Children.Add(more);
            box.Children.Add(heading);
            var keys = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 2,
                Margin = new Thickness(0, 3, -6, 0)
            };
            string[, ] common =
            {
                {
                    "↑ ↓",
                    "亮度"
                },
                {
                    "← →",
                    "速度"
                },
                {
                    "R",
                    "灯效"
                },
                {
                    "Enter",
                    "换色"
                },
                {
                    "T",
                    "背灯"
                },
                {
                    "O / P",
                    "点阵"
                }
            };
            for (int i = 0; i < common.GetLength(0); i++)
            {
                var row = Row();
                row.Margin = new Thickness(0, 4, 0, 0);
                var key = Text(common[i, 0], 12, true);
                key.HorizontalAlignment = HorizontalAlignment.Center;
                row.Children.Add(new Border { Child = key, Width = 39, Height = 20, Background = B(Tone("15D6DFF9")), BorderBrush = B(Tone("35B4BFDE")), BorderThickness = T(1), CornerRadius = new CornerRadius(4) });
                var action = Text(common[i, 1], 12, false, Tone("DDE3EE"));
                action.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(action);
                keys.Children.Add(row);
            }

            box.Children.Add(keys);
            return new Border
            {
                Background = Wash(90, "25101418", "6C0A0C10"),
                BorderBrush = GlassEdge,
                BorderThickness = T(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 6, 8, 8),
                Child = box,
                ToolTip = "按住 Fn，再按其中一个键。默认键位随固件和改键设置而异。"
            };
        }

        static void AddShortcut(StackPanel box, string key, string action, string modifier = "Fn")
        {
            var row = new DockPanel
            {
                Margin = new Thickness(0, modifier == "Fn" ? 2 : 6, 0, 0)
            };
            var fn = Text(modifier, 12, true);
            fn.Foreground = ThemeLight;
            row.Children.Add(new Border { Child = fn, Background = ActiveFill, BorderBrush = ThemeEdge, BorderThickness = T(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 0, 4, 0) });
            var plus = Sub("+");
            plus.Margin = new Thickness(4, 0, 4, 0);
            row.Children.Add(plus);
            var cap = Text(key, 12, true);
            cap.HorizontalAlignment = HorizontalAlignment.Center;
            row.Children.Add(new Border { Child = cap, MinWidth = 38, Padding = new Thickness(2, 0, 2, 0), Background = B(Tone("16D6DFF9")), BorderBrush = B(Tone("3EB4BFDE")), BorderThickness = T(1), CornerRadius = new CornerRadius(4) });
            var label = Text(action, 12, false, Tone("DFE3E9"));
            label.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(label);
            box.Children.Add(row);
        }

        FrameworkElement ShortcutGuide(Action close)
        {
            var body = Stack();
            body.Margin = new Thickness(22, 18, 22, 14);
            var header = new DockPanel
            {
                Margin = new Thickness(0, 0, 0, 6)
            };
            header.Children.Add(Text("键盘快捷键", 22, true));
            var done = Button("关闭", close);
            done.HorizontalAlignment = HorizontalAlignment.Right;
            done.Margin = T(0);
            header.Children.Add(done);
            body.Children.Add(header);
            body.Children.Add(Sub("极光 65 V2  ·  600 版默认键位    /    斜线表示任选一个键，按顺序对应右侧功能。"));
            var columns = Columns(1, 1);
            columns.Margin = new Thickness(0, 16, 0, 0);
            body.Children.Add(columns);
            var left = Stack();
            var right = Stack();
            Grid.SetColumn(right, 1);
            left.Margin = new Thickness(0, 0, 6, 0);
            right.Margin = new Thickness(6, 0, 0, 0);
            columns.Children.Add(left);
            columns.Children.Add(right);
            var light = Stack();
            light.Children.Add(Section("板载灯光"));
            AddShortcut(light, "↑ / ↓", "主键盘调亮 / 调暗");
            AddShortcut(light, "← / →", "灯效减速 / 加速");
            AddShortcut(light, "R", "切换主键盘灯效");
            AddShortcut(light, "Enter", "切换主键盘颜色");
            AddShortcut(light, "T", "切换背后灯条效果");
            AddShortcut(light, "O", "切换下方点阵效果");
            AddShortcut(light, "P", "切换下方点阵颜色");
            left.Children.Add(Glass(light, false));
            var keys = Stack();
            keys.Children.Add(Section("功能键与系统"));
            AddShortcut(keys, "1–9 / 0", "F1–F9 / F10");
            AddShortcut(keys, "− / =", "F11 / F12");
            AddShortcut(keys, "Ins", "反引号  `");
            AddShortcut(keys, "Win", "锁定 / 解锁 Win 键");
            AddShortcut(keys, "Z / X / C / V", "切换配置 1 / 2 / 3 / 4");
            AddShortcut(keys, "A / S", "长按 3 秒切换 Win / Mac");
            AddShortcut(keys, "I", "网页驱动（部分版本）");
            left.Children.Add(Glass(keys, false));
            var media = Stack();
            media.Children.Add(Section("媒体与音量"));
            var note = Sub("先按住 Fn，再按住右 Alt，最后按对应键。");
            note.Margin = new Thickness(0, 7, 0, 3);
            media.Children.Add(note);
            const string alt = "Fn + 右 Alt";
            AddShortcut(media, "6", "停止播放", alt);
            AddShortcut(media, "7 / 9", "上一曲 / 下一曲", alt);
            AddShortcut(media, "8", "播放 / 暂停", alt);
            AddShortcut(media, "0", "静音 / 取消静音", alt);
            AddShortcut(media, "− / =", "音量减 / 加", alt);
            right.Children.Add(Glass(media, false));
            var apps = Stack();
            apps.Children.Add(Section("Windows 快速启动"));
            AddShortcut(apps, "1", "文件资源管理器", alt);
            AddShortcut(apps, "2", "浏览器主页", alt);
            AddShortcut(apps, "3", "邮件", alt);
            AddShortcut(apps, "4", "计算器", alt);
            AddShortcut(apps, "5", "媒体控制（视系统而定）", alt);
            var hint = Sub("启动结果取决于 Windows 的默认应用。");
            hint.Margin = new Thickness(0, 9, 0, 0);
            apps.Children.Add(hint);
            right.Children.Add(Glass(apps, false));
            var reset = Text("客服确认   ·   Fn + 右 Alt + Esc 长按 3 秒可还原。可能清除自定义设置，请谨慎操作。", 12, true, Tone("FFCA94"));
            reset.Margin = new Thickness(0, 0, 0, 6);
            body.Children.Add(reset);
            body.Children.Add(Sub("灯光按键控制键盘自带的灯效。若软件正在实时输出，请先停止同步再试。不同固件或自定义配置可能改变键位。"));
            return new Border
            {
                Background = B(BackgroundColor),
                Child = Scroll(body)
            };
        }

        void ShowShortcuts()
        {
            var w = new Window
            {
                Title = "MANTELLO · 默认快捷键",
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 746,
                Height = Math.Min(666, SystemParameters.WorkArea.Height - 20),
                ResizeMode = ResizeMode.NoResize,
                Background = B(BackgroundColor),
                FontFamily = FontFamily,
                FontSize = FontSize,
                ShowInTaskbar = false
            };
            w.Content = ShortcutGuide(w.Close);
            w.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Escape)
                {
                    e.Handled = true;
                    w.Close();
                }
            };
            w.ShowDialog();
        }

        static FrameworkElement KeyboardStage(FrameworkElement keys)
        {
            var stage = new Grid
            {
                Margin = new Thickness(0, 8, 0, 10),
                ClipToBounds = true
            };
            stage.Children.Add(new Border { Background = Wash(88, "A10B0D10", "66191D22", "A00F1014"), CornerRadius = new CornerRadius(11), BorderThickness = T(1), BorderBrush = B(Tone("483C4056")) });
            var dots = new DrawingGroup();
            using (var dc = dots.Open())
            {
                dc.DrawEllipse(B(Tone("36D5CFE9")), null, new Point(8, 8), .8, .8);
            }

            var texture = new DrawingBrush(dots)
            {
                Viewport = new Rect(0, 0, 16, 16),
                Viewbox = new Rect(0, 0, 16, 16),
                TileMode = TileMode.Tile,
                ViewportUnits = BrushMappingMode.Absolute,
                ViewboxUnits = BrushMappingMode.Absolute
            };
            texture.Freeze();
            stage.Children.Add(new Border { Background = texture, Margin = T(3), IsHitTestVisible = false });
            stage.Children.Add(keys);
            return stage;
        }
    }
}
