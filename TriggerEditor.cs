using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        TravelDial travelDial;
        readonly Border[] travelCards = new Border[6];
        static readonly string[] travelNames =
        {
            "普通触发",
            "首次触发",
            "再次按下",
            "抬起重置",
            "起始死区",
            "触底死区"
        };
        int travelFocus = 2;
        static readonly string[] draftValues =
        {
            "1.500",
            "1.500",
            "0.300",
            "0.300",
            "0.100",
            "0.100"
        };
        void NewTarget()
        {
            // 切换按键后不沿用前一个键的读数。
            if (!device.Connected && keyMode == 8 && travelType != null && values.Count == 6)
            {
                keySnapshot = undoSource = undoTarget = null;
                loadingTravel = true;
                try
                {
                    for (int i = 0; i < values.Count; i++)
                        values[i].Text = draftValues[i];
                }
                finally { loadingTravel = false; }
            }

            TargetChanged();
        }

        TextBlock draftLabel, travelHelp, travelLegend;
        readonly FrameworkElement[] rangeLines = new FrameworkElement[6];
        readonly Border[] rangeFill = new Border[6];
        readonly TextBlock[] rangeLabels = new TextBlock[6];
        static readonly string[] travelTips =
        {
            "从键帽静止的位置按到这里，就会触发按键。",
            "第一次按到这个深度时触发，再次按下由 RT 控制。",
            "抬起重置后，再向下按这段距离就会重新触发。",
            "从当前按下位置抬起这段距离，按键就会重置。",
            "键帽顶部忽略这段行程，减少指尖轻碰带来的误触。",
            "接近触底时忽略这段行程，减少压到底时的抖动。"
        };
        // 这里画的是相对行程对比，不是实时轴心位置。
        FrameworkElement BuildTravelGuide()
        {
            var list = Stack();
            travelLegend = Text("", 12, true);
            travelLegend.Margin = new Thickness(0, 0, 0, 10);
            list.Children.Add(travelLegend);
            for (int i = 0; i < 6; i++)
            {
                var line = new DockPanel
                {
                    Height = 32
                };
                var name = rangeLabels[i] = Sub(travelNames[i]);
                name.Width = 73;
                name.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(name, Dock.Left);
                line.Children.Add(name);
                var bar = rangeFill[i] = new Border
                {
                    CornerRadius = new CornerRadius(2),
                    RenderTransform = new ScaleTransform()
                };
                line.Children.Add(new Border { Height = 5, Child = bar, Background = B(Color.FromArgb(42, 204, 211, 224)), CornerRadius = new CornerRadius(2) });
                rangeLines[i] = line;
                list.Children.Add(line);
            }

            travelHelp = Sub("");
            travelHelp.TextWrapping = TextWrapping.Wrap;
            travelHelp.Margin = new Thickness(0, 14, 0, 0);
            list.Children.Add(travelHelp);
            return new Border
            {
                Child = list,
                Padding = new Thickness(24, 2, 10, 4),
                BorderThickness = new Thickness(1, 0, 0, 0),
                BorderBrush = buttonEdge,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
        }

        void UpdateTravelGuide(bool rt, int max)
        {
            travelLegend.Text = "行程对比    /    0 – " + (max / 1000m).ToString("0.000", CultureInfo.InvariantCulture) + " mm";
            travelHelp.Text = travelTips[travelFocus];
            for (int i = 0; i < 6; i++)
            {
                bool show = rt ? (travelFocus >= 4 ? i >= 4 : i >= 1 && i <= 3) : i == 0 || i >= 4;
                if (GroupTravel && i >= 4)
                    show = false;
                rangeLines[i].Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (!show)
                    continue;
                int n = Math.Max(0, DraftTravel(values[i]));
                rangeLabels[i].Foreground = rangeFill[i].Background = i == travelFocus ? ThemeLight : Brushes.Silver;
                ((ScaleTransform)rangeFill[i].RenderTransform).ScaleX = Math.Min(1, n / (double)max);
                rangeLines[i].ToolTip = travelTips[i];
            }
        }

        FrameworkElement otherModes;
        Button expandModes;
        void ModeList(bool open)
        {
            otherModes.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            expandModes.Content = open ? "收起高级绑定  −" : "高级绑定  ＋";
        }

        FrameworkElement CreateModePanel()
        {
            var root = Stack();
            var top = new DockPanel();
            var more = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 4
            };
            string[] titles =
            {
                "SOCD 急停",
                "RS 深度优先",
                "按键触发",
                "DKS 动态键程",
                "MPT 多段",
                "MT 双效",
                "TGL 锁定",
                "END 松开"
            };
            otherModes = more;
            expandModes = Button("", () => ModeList(more.Visibility != Visibility.Visible));
            expandModes.Margin = new Thickness(4, 0, 0, 3);
            DockPanel.SetDock(expandModes, Dock.Right);
            top.Children.Add(expandModes);
            for (int i = 0; i < modes.Length; i++)
            {
                int mode = modes[i];
                var tab = Button(titles[i], () =>
                {
                    if (keyMode != mode)
                        ShowKeyMode(mode);
                });
                modeTabs.Add(tab);
                tab.Padding = new Thickness(12, 7, 12, 7);
                if (mode == 8)
                {
                    DockPanel.SetDock(tab, Dock.Left);
                    top.Children.Add(tab);
                }
                else
                    more.Children.Add(tab);
            }

            keyHint = Text("", 12, false, SubColor);
            keyHint.Margin = new Thickness(9, 0, 14, 5);
            top.Children.Add(keyHint);
            root.Children.Add(top);
            root.Children.Add(more);
            ModeList(false);
            return root;
        }

        FrameworkElement TravelEditor(FrameworkElement keyLine)
        {
            var outer = new Grid();
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            outer.ColumnDefinitions.Add(new ColumnDefinition());
            outer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var guide = BuildTravelGuide();
            Grid.SetColumn(guide, 2);
            outer.Children.Add(guide);
            var left = Stack();
            left.Margin = new Thickness(0, 0, 26, 0);
            travelDial = new TravelDial
            {
                Width = 222,
                Height = 222,
                Accent = ActionFill
            };
            travelDial.Edit = n =>
            {
                if (keyMode != 8 || values.Count != 6 || !values[travelFocus].IsEnabled || values[travelFocus].IsReadOnly)
                    return;
                values[travelFocus].Text = (n / 1000m).ToString("0.000", CultureInfo.InvariantCulture);
            };
            left.Children.Add(travelDial);
            outer.Children.Add(left);
            var side = Stack();
            Grid.SetColumn(side, 1);
            outer.Children.Add(side);
            draftLabel = Text("", 12, true);
            draftLabel.Foreground = ThemeLight;
            side.Children.Add(keyLine);
            var mainRow = new WrapPanel();
            var deadRow = new WrapPanel();
            for (int i = 0; i < 6; i++)
            {
                int n = i;
                var field = Input(device.Connected ? "" : draftValues[i], 87);
                values.Add(field);
                field.FontSize = 15;
                field.FontWeight = FontWeights.SemiBold;
                field.Margin = new Thickness(0, 3, 0, 0);
                field.TextAlignment = TextAlignment.Center;
                field.ToolTip = "行程单位为 mm，可直接输入最多三位小数";
                System.Windows.Automation.AutomationProperties.SetName(field, travelNames[i] + " 毫米");
                var tile = Stack();
                var label = Text(travelNames[i] + "  mm", 12, true);
                label.HorizontalAlignment = HorizontalAlignment.Center;
                tile.Children.Add(label);
                tile.Children.Add(field);
                var frame = new Border
                {
                    Child = tile,
                    Padding = new Thickness(9, 7, 9, 8),
                    Background = buttonGlass,
                    BorderThickness = T(1),
                    BorderBrush = buttonEdge,
                    CornerRadius = new CornerRadius(10),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Margin = new Thickness(0, 2, 8, 5),
                    ToolTip = "点选后拖动旋钮，或直接输入数值"
                };
                travelCards[i] = frame;
                frame.PreviewMouseLeftButtonDown += (s, e) => FocusTravel(n);
                label.ToolTip = travelTips[i];
                field.GotKeyboardFocus += (s, e) => FocusTravel(n);
                field.TextChanged += (s, e) =>
                {
                    if (!loadingTravel)
                    {
                        suggestion = null;
                        RefreshTravel();
                    }
                };
                (i < 4 ? mainRow : deadRow).Children.Add(frame);
            }

            travelFocus = 2;
            side.Children.Add(mainRow);
            side.Children.Add(draftLabel);
            deadFields = deadRow;
            Button dead = null;
            deadToggle = dead = Button("起始与触底死区  ＋", () =>
            {
                bool show = deadRow.Visibility != Visibility.Visible;
                if (!show && travelFocus >= 4)
                    FocusTravel(travelType.SelectedIndex == 1 ? 2 : 0);
                deadRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                dead.Content = show ? "收起死区设置  −" : "起始与触底死区  ＋";
            });
            dead.HorizontalAlignment = HorizontalAlignment.Left;
            dead.Margin = new Thickness(0, 9, 0, 0);
            dead.Padding = new Thickness(9, 5, 9, 5);
            deadRow.Visibility = Visibility.Collapsed;
            side.Children.Add(dead);
            side.Children.Add(deadRow);
            outer.SizeChanged += (s, e) =>
            {
                if (keyMode != 8 || travelDial == null)
                    return;
                guide.Visibility = e.NewSize.Width >= 925 ? Visibility.Visible : Visibility.Collapsed;
                guide.Width = Math.Min(385, e.NewSize.Width * .33);
                double size = e.NewSize.Width < 755 ? 175 : Math.Min(252, e.NewSize.Width * .242);
                if (Math.Abs(travelDial.Width - size) > .5)
                    travelDial.Height = travelDial.Width = size;
            };
            travelType.SelectionChanged += (s, e) =>
            {
                if (!loadingTravel)
                    suggestion = null;
                travelFocus = travelType.SelectedIndex == 1 ? 2 : 0;
                KeyExample();
            };
            return outer;
        }

        void FocusTravel(int index)
        {
            if (travelType == null || values.Count != 6 || !values[index].IsEnabled)
                return;
            travelFocus = index;
            RefreshTravel();
        }

        static string Mm(int n)
        {
            return (n / 1000m).ToString("0.000", CultureInfo.InvariantCulture);
        }

        void RefreshTravel()
        {
            if (loadingTravel || travelDial == null || keyMode != 8 || values.Count != 6)
                return;
            bool rt = travelType.SelectedIndex == 1;
            if (GroupTravel && travelFocus >= 4)
                travelFocus = rt ? 1 : 0;
            MarkProfile();
            if (travelFocus < 4 && (rt == (travelFocus == 0)))
                travelFocus = rt ? 2 : 0;
            for (int i = 0; i < 6; i++)
            {
                bool enabled = i >= 4 || (i == 0 ? !rt : rt);
                travelCards[i].Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
                travelCards[i].Background = i == travelFocus ? ActiveFill : buttonGlass;
                travelCards[i].BorderBrush = i == travelFocus ? ThemeLight : buttonEdge;
            }

            byte[] report = keySnapshot == null ? null : keySnapshot[0];
            int max = KeyProtocol.TravelLimit(report);
            int start = Math.Max(0, DraftTravel(values[4]));
            int end = Math.Max(0, DraftTravel(values[5]));
            int lower = travelFocus < 2 ? Math.Max(1, start) : travelFocus < 4 ? 1 : 0;
            int upper = travelFocus < 2 ? max - end : travelFocus < 4 ? max - start - end : Math.Min(1000, max - 1 - (travelFocus == 4 ? end : start));
            if (GroupTravel && report != null)
            {
                max = keySnapshot.Min(p => KeyProtocol.TravelLimit(p));
                lower = travelFocus < 2 ? Math.Max(1, keySnapshot.Max(p => (int)AuroraDevice.U16(p, 15))) : 1;
                upper = keySnapshot.Min(p => KeyProtocol.TravelLimit(p) - AuroraDevice.U16(p, 17) -
                    (travelFocus < 2 ? 0 : AuroraDevice.U16(p, 15)));
            }
            travelDial.Minimum = lower;
            travelDial.Maximum = Math.Max(lower, upper);
            UpdateTravelGuide(rt, max);
            travelDial.Label = travelNames[travelFocus];
            travelDial.Value = DraftTravel(values[travelFocus]);
            if (report != null)
            {
                string warning = TravelWarning();
                int offset = travelOffsets[travelFocus];
                int low = keySnapshot.Min(p => (int)AuroraDevice.U16(p, offset));
                int high = keySnapshot.Max(p => (int)AuroraDevice.U16(p, offset));
                string old = Mm(low) + (low == high ? "" : "–" + Mm(high));
                draftLabel.Text = "读取值 " + old + " mm   /   " + (warning ?? ("可调 " + Mm(lower) + " – " + Mm(upper) + " mm"));
                if (keySnapshot.Any(p => KeyProtocol.ReportedLimit(p) == 0))
                    travelLegend.Text = "行程对比   /   未报告上限";
                applyKeys.IsEnabled = warning == null && !busy && !closing && !live && !testing && device.Connected && mapped >= 60;
            }
            else
            {
                draftLabel.Text = live ? "仅预览   /   停止同步后读取行程" :
                    device.Connected ? "读取后按实际行程校验" : "离线草稿   /   连接后按实际行程校验";
                travelLegend.Text = "行程示意    /    未读取";
            }
            travelDial.InvalidateVisual();
        }

        void TriggerVisibility()
        {
            if (travelDial == null)
                return;
            if (currentPage == "性能设置" && !visualsParked && !closing && keyMode == 8)
                travelDial.Load();
            else
                travelDial.Release();
        }
    }
}
