using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 建议值以协议的 0.001 mm 为单位。设备快照、校准与两端死区始终单独保存。
        sealed class TravelProfile
        {
            internal readonly string Name, Help, Icon;
            internal readonly int Depth, Reset;
            internal TravelProfile(string name, string help, int depth, int reset, string icon)
            {
                Name = name; Help = help; Depth = depth; Reset = reset; Icon = icon;
            }
        }

        static readonly TravelProfile[] profiles =
        {
            new TravelProfile("日常", "当前范围 · 标准触发", 1500, 0, "M3,4 H21 V17 H3 Z M12,17 V21 M7,21 H17"),
            new TravelProfile("打字", "字母区 · 减少误触", 2000, 0, "M1,5 H23 V19 H1 Z M4,9 H6 M9,9 H11 M14,9 H16 M19,9 H20 M4,12 H6 M9,12 H11 M14,12 H16 M19,12 H20 M7,15.5 H17"),
            new TravelProfile("FPS", "WASD · 轻抬重置", 700, 500, "M12,3 A9,9 0 1 1 11.99,3 M12,0 V7 M12,17 V24 M0,12 H7 M17,12 H24 M11,12 H13")
        };
        readonly Button[] profileButtons = new Button[profiles.Length];
        ComboBox travelScope;
        FrameworkElement singleField, useCanvasKey;
        Button deadToggle;
        WrapPanel deadFields;
        TravelProfile suggestion;
        bool loadingTravel;
        bool GroupTravel { get { return keyMode == 8 && travelScope != null && travelScope.SelectedIndex > 0; } }

        FrameworkElement ProfileChoices()
        {
            var row = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -8, 6) };
            for (int i = 0; i < profiles.Length; i++)
            {
                var preset = profiles[i];
                var b = profileButtons[i] = Button(preset.Name, () => PickProfile(preset));
                b.Padding = new Thickness(13, 9, 12, 10);
                b.Margin = new Thickness(0, 0, 8, 0);
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                var content = new DockPanel();
                var icon = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(preset.Icon), Stroke = ThemeLight, StrokeThickness = 1.7,
                    Width = 23, Height = 23, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = VerticalAlignment.Center, StrokeLineJoin = PenLineJoin.Round
                };
                content.Children.Add(icon);
                var body = Stack();
                var top = new DockPanel();
                var distance = Text((preset.Depth / 1000m).ToString("0.0", CultureInfo.InvariantCulture) + " mm", 15, true);
                distance.Foreground = ThemeLight;
                DockPanel.SetDock(distance, Dock.Right);
                top.Children.Add(distance);
                top.Children.Add(Text(preset.Name, 16, true));
                body.Children.Add(top);
                var help = Sub(preset.Help);
                help.Margin = new Thickness(0, 3, 0, 0);
                body.Children.Add(help);
                content.Children.Add(body);
                b.Content = content;
                b.ToolTip = (i == 0 ? "使用当前范围" : i == 1 ? "默认选择 26 个字母键" : "默认选择 W、A、S、D") +
                    "。可更换范围，确认后才会写入。";
                System.Windows.Automation.AutomationProperties.SetName(b, preset.Name + "建议 " + distance.Text);
                row.Children.Add(b);
            }
            return row;
        }

        void AddScope(WrapPanel line)
        {
            travelScope = Dropdown(new[] { "单个按键", "WASD · 4 键", "字母区 · 26 键", "方向键 · 4 键" }, 0, 143);
            Field(line, "应用范围", travelScope);
            travelScope.SelectionChanged += (s, e) =>
            {
                if (!loadingTravel)
                    ChangeTravelScope();
            };
        }

        KeyDef[] TravelTargets()
        {
            switch (travelScope.SelectedIndex)
            {
                case 1: return "WASD".Select(letter => keyOptions.Single(k => k.Label == letter.ToString())).ToArray();
                case 2: return keyOptions.Where(k => k.Code >= 4 && k.Code <= 29).ToArray();
                case 3: return keyOptions.Where(k => k.Code >= 79 && k.Code <= 82).ToArray();
                default: return new[] { keyOptions[firstKey.SelectedIndex] };
            }
        }

        void PickProfile(TravelProfile p)
        {
            if (busy || closing || keyMode != 8)
                return;
            suggestion = p;
            int scope = p == profiles[2] ? 1 : p == profiles[1] ? 2 : travelScope.SelectedIndex;
            if (scope != travelScope.SelectedIndex)
                travelScope.SelectedIndex = scope;
            else if (device.Connected && keySnapshot == null && !live)
                TargetChanged();
            else
                LoadProfile();
        }

        void ChangeTravelScope()
        {
            bool group = GroupTravel;
            singleField.Visibility = useCanvasKey.Visibility = deadToggle.Visibility =
                group ? Visibility.Collapsed : Visibility.Visible;
            if (group)
            {
                deadFields.Visibility = Visibility.Collapsed;
                deadToggle.Content = "起始与触底死区  ＋";
            }
            NewTarget();
        }

        void LoadProfile()
        {
            if (suggestion == null || keyMode != 8)
                return;
            var p = suggestion;
            bool rt = p.Reset != 0;
            loadingTravel = true;
            try
            {
                if (!GroupTravel && keySnapshot != null)
                {
                    values[4].Text = Mm(AuroraDevice.U16(keySnapshot[0], 15));
                    values[5].Text = Mm(AuroraDevice.U16(keySnapshot[0], 17));
                }
                travelType.SelectedIndex = rt ? 1 : 0;
                values[rt ? 1 : 0].Text = Mm(p.Depth);
                if (rt)
                    values[2].Text = values[3].Text = Mm(p.Reset);
                travelFocus = rt ? 1 : 0;
            }
            finally { loadingTravel = false; }
            KeyExample();
        }

        void MarkProfile()
        {
            bool rt = travelType.SelectedIndex == 1;
            for (int i = 0; i < profiles.Length; i++)
            {
                var p = profiles[i];
                bool active = p == suggestion && rt == (p.Reset != 0) && DraftTravel(values[rt ? 1 : 0]) == p.Depth &&
                    (!rt || DraftTravel(values[2]) == p.Reset && DraftTravel(values[3]) == p.Reset);
                var b = profileButtons[i];
                b.BorderBrush = active ? ThemeLight : buttonEdge;
                b.Background = active ? ActiveFill : buttonGlass;
            }
        }

        string ScopeLabel()
        {
            if (!GroupTravel)
                return KLabel(keyOptions[firstKey.SelectedIndex]);
            return (string)travelScope.SelectedItem;
        }

        static string TriggerDescription(byte[] p)
        {
            if (p[4] == 0)
                return "标准 " + Mm(AuroraDevice.U16(p, 5)) + " mm";
            return "RT 首触 " + Mm(AuroraDevice.U16(p, 9)) + "，下压 " + Mm(AuroraDevice.U16(p, 11)) +
                "，抬起 " + Mm(AuroraDevice.U16(p, 13)) + " mm";
        }

        static string TravelSummary(KeyDef[] keys, byte[][] before, byte[][] after)
        {
            var changes = Enumerable.Range(0, keys.Length).Where(i => !before[i].SequenceEqual(after[i])).ToArray();
            var lines = changes.GroupBy(i => TriggerDescription(before[i]) + "  →  " + TriggerDescription(after[i]))
                .Select(g => String.Join(" ", g.Select(i => KLabel(keys[i]))) + "    " + g.Key).ToArray();
            if (keys.Length == 1)
                return "\n" + lines[0] + "\n起始 / 触底死区    " + Mm(AuroraDevice.U16(after[0], 15)) +
                    " / " + Mm(AuroraDevice.U16(after[0], 17)) + " mm";
            string detail = String.Join("\n", lines.Take(5));
            if (lines.Length > 5)
                detail += "\n另有 " + (lines.Length - 5) + " 组不同读数";
            return "\n" + detail + "\n修改 " + changes.Length + " 键，保留每颗键的死区和校准。";
        }

        string TravelWarning()
        {
            if (keyMode != 8 || keySnapshot == null || values.Count != 6)
                return null;
            if ((GroupTravel || suggestion != null) && keySnapshot.Any(p => KeyProtocol.ReportedLimit(p) == 0))
                return "行程上限未知，无法应用当前设置";
            bool rt = travelType.SelectedIndex == 1;
            int depth = DraftTravel(values[rt ? 1 : 0]);
            int down = DraftTravel(values[2]), up = DraftTravel(values[3]);
            if (GroupTravel && (depth < 0 || rt && (down < 0 || up < 0)))
                return "请选手感或填全数值";
            foreach (var p in keySnapshot)
            {
                int start = GroupTravel ? AuroraDevice.U16(p, 15) : DraftTravel(values[4]);
                int end = GroupTravel ? AuroraDevice.U16(p, 17) : DraftTravel(values[5]);
                string problem = KeyProtocol.TravelProblem(p, rt, depth, down, up, start, end);
                if (problem != null)
                    return problem;
            }
            return null;
        }
    }
}
