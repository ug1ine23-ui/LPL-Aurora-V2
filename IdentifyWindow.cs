using System;
using System.Linq;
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
        readonly ComboBox devices = new ComboBox { MinHeight=30, Margin=new Thickness(0,10,0,0) };
        bool populating;
        internal bool ForgetRequested;
        internal Button forget;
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
            Height = Math.Min(604, SystemParameters.WorkArea.Height - 8);
            ResizeMode = ResizeMode.CanMinimize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            Background = Ink("#111318");
            UseLayoutRounding = true;
            var col = new StackPanel { Margin = new Thickness(26,22,26,20) };
            Content = new ScrollViewer { Content = col, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            col.Children.Add(Label("M A N T E L L O     /     极光 65 V2     ·     设备识别与兼容性", 13, "#FF868A", true));
            col.Children.Add(devices);
            devices.DisplayMemberPath = "Heading";
            devices.SelectionChanged += (s,e) => {
                if (!populating) Display(devices.SelectedItem as BoardIdentity, false, false);
            };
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
            copy = MakeButton("复制诊断", Copy, false);
            reload = MakeButton("重新识别", () => Refresh(false), false);
            actions.Children.Add(copy);
            actions.Children.Add(reload);
            col.Children.Add(actions);
            feedback.LineHeight = 20;
            col.Children.Add(feedback);
            forget = MakeButton("解除本机绑定", () => { ForgetRequested=true; Close(); },false);
            forget.Visibility = Visibility.Collapsed;
            forget.HorizontalAlignment = HorizontalAlignment.Left;
            col.Children.Add(forget);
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
            populating = true;
            devices.ItemsSource = null;
            devices.ItemsSource = list;
            devices.SelectedIndex = list != null && list.Count == 1 ? 0 : -1;
            devices.Visibility = list != null && list.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            populating = false;
            Display(devices.SelectedItem as BoardIdentity,failed,list==null);
        }

        string scanFailure = "";
        void Display(BoardIdentity selected, bool failed, bool loading)
        {
            var list = devices.ItemsSource as List<BoardIdentity>;
            board = selected;
            reload.IsEnabled = failed || list != null;
            scanFailure = failed ? "设备列表读取失败" : list != null && list.Count == 0 ? "未发现匹配键盘" : "";
            copy.IsEnabled = board != null || scanFailure != "";
            inspect.Visibility = Standalone ?
                Visibility.Collapsed : Visibility.Visible;
            inspect.Content = CurrentConnection == null ? "只读检查并绑定" : "重新检查并绑定";
            bool duplicate = board != null && list.Count(b=>b.Id == board.Id)>1;
            inspect.IsEnabled = !duplicate && board != null && board.HasKeys && board.HasControl &&
                (board.Id == BoardIdentity.KnownId || (board.Id == "1CA6:1A11" && board.Revision == "0100"));
            copy.Visibility = Standalone || !inspect.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            foreach (var button in choices) button.IsEnabled = board != null;
            Choose(0);
            if (duplicate) feedback.Text = "相同编号无法安全区分，请只保留一把。";
            else if (board != null && !inspect.IsEnabled && !Standalone)
                feedback.Text = "型号、版本或接口未通过核对。未发送控制指令，请复制诊断。";
            if (failed)
            {
                title.Text = "无法读取设备列表";
                note.Text = "请确认 Windows 能识别这把键盘，然后点「重新识别」。";
            }
            else if (loading)
            {
                title.Text = "正在识别键盘…";
                note.Text = "请保持 USB 连接。";
            }
            else if (board == null)
            {
                title.Text = list.Count == 0 ? "未发现匹配的键盘" : "发现多台候选设备";
                note.Text = list.Count == 0 ? "请用 USB 数据线直连电脑。若键盘可以打字，请核对型号和官方驱动显示的名称。"
                    : "请从上方列表选择目标。相同编号请只连接一把。";
            }
            else
            {
                title.Text = duplicate ? "相同编号无法区分，请仅连接一把" : board.Heading;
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
            feedback.Text = Standalone ? "仅在本机读取设备信息。" : "检查通过即绑定，可直接使用。外观不决定兼容性。\n失败时可复制诊断，不含序列号、设备路径或按键记录。";
        }

        internal string Report()
        {
            if (board == null) return scanFailure == "" ? "" : "MANTELLO " + version +
                " · USB 识别\r\n结果  " + scanFailure + "\r\n未确认  VID/PID、接口、协议、固件、灯区、空格灯位、键位";
            return "MANTELLO " + version + " · USB 识别\r\n" + board.Report(labels[choice]) + "\r\n本次仅枚举 USB，未核验协议、固件、灯区、空格灯位和键位。" + (CurrentConnection == null || !CurrentConnection.Contains(board.Id.Substring(5)) ? "" : "\r\n" + CurrentConnection);
        }

        void Copy()
        {
            string text = Report();
            if (text == "") return;
            try
            {
                Clipboard.SetText(text);
                feedback.Text = "已复制，请将结果粘贴给开发者。";
            }
            catch (ExternalException) { feedback.Text = "剪贴板暂时不可用，请稍后再试。"; }
        }
    }
}
