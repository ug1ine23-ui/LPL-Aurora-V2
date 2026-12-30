using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace AuroraLite
{
    // 同一窗口用于控制软件和独立识别工具。后者不链接任何设备控制、按键或自启代码。
    internal sealed class IdentifyWindow : Window
    {
        readonly TextBlock title = Label("", 18, "#F4F5F7", true);
        readonly TextBlock note = Label("", 13, "#BEC4D0", false);
        readonly TextBlock feedback = Label("", 12, "#BEC4D0", false);
        readonly Button copy, reload, inspect;
        internal bool CheckRequested;
        internal string CheckId;
        internal string CurrentConnection = null;
        internal bool Standalone = false;
        readonly Button[] choices = new Button[4];
        readonly string[] labels = { "未指定", "白色", "黑色", "银色" };
        readonly string version;
        BoardIdentity board;
        int choice, generation;
        bool closed;

        static SolidColorBrush Ink(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        static TextBlock Label(string s, double size, string color, bool bold)
        {
            return new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap, FontSize = size,
                Foreground = Ink(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        }

        // 按钮使用真实 WPF 焦点与键盘操作，避免深色背景上系统浅色悬停遮住文字。
        static Button MakeButton(string label, Action action, bool primary)
        {
            var b = new Button { Content = label, Padding = new Thickness(14, 8, 14, 8), MinWidth = 79,
                Margin = new Thickness(0,0,9,0), FontSize = 14, BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand };
            var box = new FrameworkElementFactory(typeof(Border));
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            box.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            box.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
            box.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(MarginProperty, new TemplateBindingExtension(PaddingProperty));
            presenter.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            box.AppendChild(presenter);
            b.Template = new ControlTemplate(typeof(Button)) { VisualTree = box };
            b.Background = Ink(primary ? "#FF7277" : "#25282F");
            b.BorderBrush = Ink(primary ? "#FF9498" : "#41454E");
            b.Foreground = Ink(primary ? "#15090C" : "#F5F5F6");
            b.MouseEnter += (s,e) => b.Opacity = .81;
            b.MouseLeave += (s,e) => b.Opacity = b.IsEnabled ? 1 : .4;
            b.IsEnabledChanged += (s,e) => b.Opacity = b.IsEnabled ? 1 : .4;
            b.Click += (s,e) => action();
            return b;
        }

        internal IdentifyWindow(string number)
        {
            version = number;
            Title = "MANTELLO   ·   键盘识别   " + number;
            Width = 565;
            Height = Math.Min(505, SystemParameters.WorkArea.Height - 8);
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            Background = Ink("#111318");
            UseLayoutRounding = true;
            var col = new StackPanel { Margin = new Thickness(26,22,26,20) };
            Content = new ScrollViewer { Content = col, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            col.Children.Add(Label("M A N T E L L O     /     极光 65 V2     ·     设备识别与兼容性", 13, "#FF868A", true));
            var detail = new StackPanel();
            detail.Children.Add(title);
            note.Margin = new Thickness(0,8,0,0);
            note.LineHeight = 22;
            detail.Children.Add(note);
            col.Children.Add(new Border { Background = Ink("#1D2027"), BorderBrush = Ink("#343842"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Child = detail,
                Padding = new Thickness(17,14,17,13), Margin = new Thickness(0,16,0,17), MinHeight = 130 });
            col.Children.Add(Label("确认键盘外壳颜色", 15, "#F4F5F7", true));
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,10,0,9) };
            for (int i = 0; i < labels.Length; i++)
            {
                int n = i;
                choices[i] = MakeButton(labels[i], () => Choose(n), false);
                row.Children.Add(choices[i]);
            }
            col.Children.Add(row);
            col.Children.Add(Label("外观仅供反馈。连接前请确认键盘为 IPI 极光 65 V2。", 12, "#A7ADBC", false));
            var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,20,0,11) };
            inspect = MakeButton("检查兼容性", () => {
                if (board == null || !inspect.IsEnabled) return;
                CheckId = board.Id;
                CheckRequested = true;
                Close();
            }, true);
            actions.Children.Add(inspect);
            copy = MakeButton("复制识别结果", Copy, false);
            reload = MakeButton("重新识别", () => Refresh(false), false);
            actions.Children.Add(copy);
            actions.Children.Add(reload);
            col.Children.Add(actions);
            feedback.LineHeight = 20;
            col.Children.Add(feedback);
            Present(null, false);
            SourceInitialized += (s,e) => ((HwndSource)PresentationSource.FromVisual(this)).AddHook(Changed);
            Loaded += (s,e) => Refresh(false);
            Closed += (s,e) => { closed = true; generation++; };
        }

        IntPtr Changed(IntPtr h, int msg, IntPtr action, IntPtr data, ref bool handled)
        {
            // Windows 发送设备树变更通知时合并重扫。无轮询，关闭后停止。
            if (msg == 0x219 && action.ToInt64() == 7 && !closed)
                Refresh(true);
            return IntPtr.Zero;
        }

        async void Refresh(bool settle)
        {
            int current = ++generation;
            Present(null, false);
            if (settle) await Task.Delay(550);
            if (current != generation || closed) return;
            try
            {
                var found = await Task.Run(() => BoardIdentity.Read());
                if (!closed && current == generation) Present(found, false);
            }
            catch (Exception)
            {
                if (!closed && current == generation) Present(null, true);
            }
        }

        internal void Present(List<BoardIdentity> list, bool failed)
        {
            board = list != null && list.Count == 1 ? list[0] : null;
            reload.IsEnabled = failed || list != null;
            copy.IsEnabled = board != null;
            inspect.Visibility = Standalone ?
                Visibility.Collapsed : Visibility.Visible;
            inspect.Content = CurrentConnection == null ? "检查兼容性" : "已连接";
            inspect.IsEnabled = CurrentConnection == null && board != null && board.HasKeys && board.HasControl &&
                (board.Id == BoardIdentity.KnownId || (board.Id == "1CA6:1A11" && board.Revision == "0100"));
            foreach (var button in choices) button.IsEnabled = board != null;
            Choose(0);
            if (failed)
            {
                title.Text = "无法读取设备列表";
                note.Text = "请确认 Windows 能识别这把键盘，然后点「重新识别」。";
            }
            else if (list == null)
            {
                title.Text = "正在识别键盘…";
                note.Text = "请保持 USB 连接。";
            }
            else if (board == null)
            {
                title.Text = list.Count == 0 ? "未发现匹配的键盘" : "发现多台候选设备";
                note.Text = list.Count == 0 ? "请用 USB 数据线直连电脑。若键盘可以打字，请核对型号和官方驱动显示的名称。"
                    : "请只保留本次要测试的键盘，拔掉其他候选设备后会自动重新识别。";
            }
            else
            {
                title.Text = board.Heading;
                note.Text = (CurrentConnection != null && CurrentConnection.Contains(board.Id.Substring(5)) ? CurrentConnection : board.Status) + "\n" + (board.HasKeys ? "键盘接口已发现" : "未发现键盘接口") + "    /    " +
                    (board.HasControl ? "控制接口 FFB0:0001" : "未发现 FFB0:0001") +
                    "\n" + (board.Finish == null ? "设备未标明颜色，请在下方确认。" : "设备名称标注为" + board.Finish + "，请核对实物。");
            }
        }

        void Choose(int index)
        {
            choice = index;
            for (int i = 0; i < choices.Length; i++)
            {
                bool selected = i == index && board != null;
                choices[i].BorderBrush = Ink(selected ? "#FF868A" : "#41454E");
                choices[i].Background = Ink(selected ? "#49272E" : "#25282F");
                choices[i].Content = (selected ? "✓  " : "") + labels[i];
            }
            feedback.Text = Standalone ? "仅在本机读取设备信息。" : "检查会发送协议查询。匹配已知方案后自动连接。\n复制内容不含序列号、设备路径或按键记录。";
        }

        internal string Report()
        {
            return board == null ? "" : "MANTELLO " + version + " · USB 识别\r\n" + board.Report(labels[choice]) + (CurrentConnection == null ? "" : "\r\n" + CurrentConnection);
        }

        void Copy()
        {
            if (board == null) return;
            try
            {
                Clipboard.SetText(Report());
                feedback.Text = "已复制，请将结果粘贴给开发者。";
            }
            catch (ExternalException) { feedback.Text = "剪贴板暂时不可用，请稍后再试。"; }
        }
    }
}
