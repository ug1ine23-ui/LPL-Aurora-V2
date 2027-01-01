using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AuroraLite
{
    // 硬件灯区与软件方案分开保存。拖动设备页的滑杆只编辑草稿。
    internal sealed partial class MainWindow
    {
        const string DevicePage = "设备与日志";
        readonly Dictionary<byte, byte[]> lampReadings = new Dictionary<byte, byte[]>();

        // WPF 清空列表时会立即触发 SelectionChanged。让界面项自带硬件编号，
        // 避免在重连过程中用旧索引查询已经重建的第二份列表。
        sealed class LampChoice
        {
            public readonly byte Id;
            readonly string name;

            public LampChoice(byte id, string name)
            {
                Id = id;
                this.name = name;
            }

            public override string ToString()
            {
                return name;
            }
        }

        void AddLamp(byte id, string name)
        {
            lampPicker.Items.Add(new LampChoice(id, name));
        }

        ComboBox lampPicker;
        Slider lampBrightness, lampSpeed;
        TextBlock lampBrightnessText, lampSpeedText, lampStatus;
        Button lampRead, copyDesign, copyHardware;
        DispatcherTimer pendingRead;

        FrameworkElement BuildDevice()
        {
            var body = Stack();
            var summary = new DockPanel();
            var copy = deviceDiagnosis = DiagnosisButton();
            copy.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(copy, Dock.Right);
            summary.Children.Add(copy);
            var identify = Button("识别我的键盘并绑定", ShowIdentity);
            DockPanel.SetDock(identify, Dock.Right);
            summary.Children.Add(identify);
            connectionHint = Sub("验证通过即可使用。连接失败时可复制脱敏诊断。");
            connectionHint.Margin = new Thickness(0, 0, 15, 6);
            summary.Children.Add(connectionHint);
            Add(body, summary, 9);
            body.Children.Add(LampPanel());
            var l = Stack();
            l.Children.Add(Text("通信记录", 18, true));
            log = Sub("等待连接。");
            log.FontFamily = new FontFamily("Consolas");
            log.VerticalAlignment = VerticalAlignment.Top;
            log.TextWrapping = TextWrapping.Wrap;
            l.Children.Add(new ScrollViewer { Content = log, Height = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0) });
            l.Children.Add(Button("复制记录", () =>
            {
                try
                {
                    Clipboard.SetText(log.Text);
                }
                catch
                {
                }
            }));
            body.Children.Add(Card(l));
            return Scroll(body);
        }

        bool manualUnbind;
        void ShowIdentity()
        {
            if (busy || testing || closing || live || sending)
            {
                MessageBox.Show(this,"请先停止同步或按键测试，并等待连接结束。");
                return;
            }
            var identify = new IdentifyWindow(Brand.Version) {
                Owner = this, Icon = Brand.Small, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            if (device.Connected)
                identify.CurrentConnection = "已连接 · " + device.Pid + " · 协议 " + device.Protocol + " · 固件 " + device.Firmware;
            identify.forget.Visibility = (device.Bound || System.IO.File.Exists(device.BindingPath)) ? Visibility.Visible : Visibility.Collapsed;
            bool waiting = waitingForUsb;
            StopWaiting();
            identify.ShowDialog();
            if (identify.ForgetRequested && !busy && !live && !testing && !sending)
            {
                Run(async () => {
                    manualUnbind = true;
                    if (device.Connected) await ConnectFromWindow();
                    device.SaveBinding(false);
                    ClearConnectionNotice();
                    connectionHint.Text = "已解绑。请重新识别并绑定目标键盘。";
                    Log(connectionHint.Text);
                });
                return;
            }
            if (!identify.CheckRequested) waitingForUsb = waiting || waitingForUsb;
            if (!identify.CheckRequested || busy || closing || testing || live || sending) return;
            if (device.Connected)
            {
                device.Dispose();
                device.Areas.Clear();
                mapped = 0;
                RefreshMatrixAreas();
                UpdateButtons();
            }
            if (chooser != null)
            {
                launchPending = false;
                CloseBoards();
                SaveMode();
            }
            Navigate(DevicePage);
            CheckAndConnect(identify.CheckId);
        }

        void CheckAndConnect(string id)
        {
            if (device.Connected || testing || busy || closing || (id != "1CA6:1A11" && id != "1CA6:1A14")) return;
            Run(async () => {
                StopWaiting();
                resumeLights = resumeMusic = false;
                resumeArea = null;
                device.RequestedProduct = (ushort)(id == "1CA6:1A11" ? 0x1A11 : 0x1A14);
                try
                {
                    await OpenFromWindow(false);
                    if (device.Connected)
                        connectionHint.Text = "绑定成功 · "+device.Pid+" · "+mapped+" 键 · "+device.Areas.Count+" 个灯区。可调整灯光与按键。";
                    if (device.Connected)
                        Log("兼容检查通过 · " + device.Pid + " · 协议 " + device.Protocol + " · " + mapped + " 键");
                }
                finally { device.RequestedProduct = 0; }
            });
        }

        void OfficialUpdate()
        {
            if (MessageBox.Show("允许打开 IPI 官方在线驱动，检测键盘型号与官方固件？\n\n将在默认浏览器打开官方页面；下载和升级由官方页面确认，不会自动刷写。", "官方固件更新", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
            try
            {
                Process.Start(new ProcessStartInfo("https://dc.ipigame.cn/connect") { UseShellExecute = true });
                Log("已打开官方固件检测入口。");
            }
            catch (Exception ex)
            {
                Log("无法打开官方入口：" + ex.Message);
            }
        }

        // 连续选键只读最后一次。到期时重新检查前台、输出和测试状态，托盘中不轮询。
        void QueueRead()
        {
            if (pendingRead != null)
                pendingRead.Stop();
            if (!started || visualsParked || closing || !device.Connected || live || testing)
                return;
            if (currentPage != DevicePage && (currentPage != "性能设置" || keySnapshot != null || mapped < 60))
                return;
            if (pendingRead == null)
            {
                pendingRead = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(190)
                };
                pendingRead.Tick += (s, e) =>
                {
                    pendingRead.Stop();
                    if (!started || busy || closing || visualsParked || !device.Connected || live || testing)
                        return;
                    if (currentPage == DevicePage)
                        Run(ReadLamps);
                    else if (currentPage == "性能设置" && keySnapshot == null && mapped >= 60)
                        KeyAction(ReadKeys);
                };
            }

            pendingRead.Start();
        }

        FrameworkElement LampPanel()
        {
            var panel = Stack();
            var row = new WrapPanel();
            lampPicker = new ComboBox
            {
                Width = 148,
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            lampPicker.SelectionChanged += (s, e) => ShowLamp();
            lampRead = Button("重新读取", () => Run(ReadLamps));
            Add(panel, Section("键盘当前参数"), 8);
            deviceLightLabel = Sub("");
            deviceLightLabel.TextWrapping = TextWrapping.Wrap;
            Add(panel, deviceLightLabel, 9);
            row.Children.Add(lampPicker);
            row.Children.Add(lampRead);
            copyHardware = Button("用设备值预览", UseLamp);
            copyDesign = Button("带入方案值", () =>
            {
                lampBrightness.Value = LampId == 0 ? brightness.Value : stripBrightness.Value;
                if (LampId == 0)
                    lampSpeed.Value = speed.Value;
            });
            row.Children.Add(copyHardware);
            row.Children.Add(copyDesign);
            Add(panel, row, 8);
            var fields = new System.Windows.Controls.Primitives.UniformGrid
            {
                Columns = 2
            };
            lampBrightness = Slider(0, 100, 0);
            lampSpeed = Slider(0, 100, 0);
            lampBrightnessText = Sub("");
            lampSpeedText = Sub("");
            foreach (var slider in new[]
            {
                lampBrightness,
                lampSpeed
            })
            {
                var cell = Stack();
                cell.Margin = new Thickness(0, 0, 20, 0);
                cell.Children.Add(slider == lampBrightness ? lampBrightnessText : lampSpeedText);
                slider.IsSnapToTickEnabled = true;
                slider.TickFrequency = 1;
                slider.ValueChanged += (s, e) => LampControls();
                cell.Children.Add(slider);
                fields.Children.Add(cell);
            }

            panel.Children.Add(fields);
            lampStatus = Sub("");
            lampStatus.TextWrapping = TextWrapping.Wrap;
            Add(panel, lampStatus, 6);
            baseBtn = Button("应用到所选灯区", () => Run(WriteBase), true);
            baseBtn.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(baseBtn);
            ResetLamps();
            return Card(panel);
        }

        byte LampId
        {
            get
            {
                var choice = lampPicker.SelectedItem as LampChoice;
                return choice == null ? (byte)0 : choice.Id;
            }
        }

        // 按固件报告的行列匹配，界面顺序与硬件区域编号可能相反。未知规格不提供写入。
        static string LampName(LightingArea a)
        {
            return a.Index == 0 ? "主键盘" : a.Rows == StripZones.FrontRows && a.Cols == StripZones.FrontCols ? "下灯条" : a.Rows == 1 && a.Cols == StripZones.RearCols ? "背后灯条" : "";
        }

        void ResetLamps()
        {
            if (lampPicker == null)
                return;
            if (pendingRead != null)
                pendingRead.Stop();
            lampReadings.Clear();
            lampPicker.Items.Clear();
            AddLamp(0, "主键盘");
            if (device.Connected)
            {
                if (device.OriginalLighting != null)
                    lampReadings[0] = device.OriginalLighting;
                foreach (var a in device.Areas.Where(a => a.Index > 0 && LampName(a) != "").OrderByDescending(a => a.Size))
                {
                    AddLamp(a.Index, LampName(a));
                }
            }

            lampPicker.SelectedIndex = 0;
            ShowLamp();
        }

        static bool EditableLamp(byte[] v)
        {
            return v != null && v.Length == 6 && v[2] <= 100 && v[3] <= 100;
        }

        void ShowLamp()
        {
            if (baseBtn == null)
                return;
            var rows = new List<string>();
            foreach (LampChoice choice in lampPicker.Items)
            {
                byte[] value;
                string status = "未读取";
                if (lampReadings.TryGetValue(choice.Id, out value) && value.Length == 6)
                {
                    status = (value[0] == 0 ? "关闭" : "开启")
                        + "    亮度 " + value[2] + "%    速度 " + value[3]
                        + "    模式 " + value[1] + "    方向 " + value[4] + "    色号 " + value[5];
                }
                rows.Add(choice + "    " + status);
            }

            deviceLightLabel.Text = String.Join("\n", rows);
            byte[] data;
            if (lampReadings.TryGetValue(LampId, out data) && EditableLamp(data))
            {
                lampBrightness.Value = data[2];
                lampSpeed.Value = data[3];
            }

            LampControls();
        }

        void LampControls()
        {
            if (baseBtn == null)
                return;
            byte[] data;
            bool read = lampReadings.TryGetValue(LampId, out data) && EditableLamp(data) && device.SafeBase(LampId, data);
            bool ready = lampPicker.SelectedItem != null && device.Connected && !busy && !closing && !live && !testing;
            lampRead.IsEnabled = ready;
            lampPicker.IsEnabled = !busy && lampPicker.Items.Count > 1;
            lampBrightness.Visibility = lampSpeed.Visibility = read ? Visibility.Visible : Visibility.Hidden;
            lampBrightness.IsEnabled = lampSpeed.IsEnabled = copyDesign.IsEnabled = copyHardware.IsEnabled = ready && read;
            bool edited = read && (lampBrightness.Value != data[2] || lampSpeed.Value != data[3]);
            baseBtn.IsEnabled = ready && edited;
            lampBrightnessText.Text = "设备亮度    " + (read ? lampBrightness.Value + "%" : "—");
            lampSpeedText.Text = "设备速度    " + (read ? lampSpeed.Value.ToString() : "—");
            if (!device.Connected)
                lampStatus.Text = "连接后读取可用灯区。调色和音乐页使用独立的软件方案。";
            else if (live || testing)
                lampStatus.Text = "实时输出或按键测试中。停止后可以重新读取。";
            else if (!read)
                lampStatus.Text = "请读取参数或用键盘切换到已知灯效。未确认预设不可写回。";
            else if (edited)
                lampStatus.Text = "待确认。只会改变选中灯区的亮度和速度。";
            else
                lampStatus.Text = LampId == 0
                    ? "调整后需要确认。模式、方向、色号保持不变。"
                    : "设备值分区读取。两条灯带在软件方案中共用预览亮度。";
        }

        void UseLamp()
        {
            byte[] data;
            if (!lampReadings.TryGetValue(LampId, out data) || !EditableLamp(data))
                return;
            if (LampId == 0)
            {
                brightness.Value = data[2];
                speed.Value = data[3];
            }
            else
                stripBrightness.Value = data[2];
            Log(LampId == 0 ? "已采用主键盘亮度和速度预览。" : "已用选中灯区的亮度预览两条灯带。");
            OpenRailColor(LampId == 0 ? 0 : device.Areas.First(a => a.Index == LampId).Rows == 4 ? 2 : 3);
        }

        async Task ReadLamps()
        {
            if (pendingRead != null)
                pendingRead.Stop();
            if (!device.Connected || live || testing)
                return;
            lampReadings.Clear();
            ShowLamp();
            lampStatus.Text = "正在读取各灯区…";
            try
            {
                foreach (byte id in lampPicker.Items.Cast<LampChoice>().Select(x => x.Id).ToArray())
                {
                    var v = await device.ReadLighting(id);
                    if (closing || !device.Connected)
                        return;
                    lampReadings[id] = v;
                    if (id == 0)
                        device.OriginalLighting = v;
                }
            }
            finally
            {
                ShowLamp();
            }
        }

        // 6 字节依次为开关、模式、亮度、效果速度、方向、色号。速度不代表 USB 回报率。
        // 复制后再改两个字段，保留原快照供写入前比对。
        static byte[] EditLamp(byte[] baseline, int level, int speed)
        {
            if (!EditableLamp(baseline) || level < 0 || speed < 0 || level > 100 || speed > 100)
                throw new InvalidDataException("灯区参数超出支持范围。");
            var next = (byte[])baseline.Clone();
            next[2] = (byte)level;
            next[3] = (byte)speed;
            return next;
        }

        async Task WriteBase()
        {
            byte id = LampId;
            byte[] before;
            if (pendingRead != null)
                pendingRead.Stop();
            if (lampPicker.SelectedItem == null || !device.Connected || live || testing || !lampReadings.TryGetValue(id, out before))
                return;
            var next = EditLamp(before, (int)lampBrightness.Value, (int)lampSpeed.Value);
            if (next.SequenceEqual(before))
                return;
            string summary = lampPicker.SelectedItem + "\n亮度   " + before[2] + "% → " + next[2] + "%\n速度   " + before[3] + " → " + next[3];
            if (MessageBox.Show(this, summary, "确认灯区设置", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            if (closing || !device.Connected || live || testing)
                return;
            lampReadings.Remove(id);
            try
            {
                // 用户可能在确认框打开时用 Fn 改了灯效。旧快照一旦过期就放弃写入。
                var fresh = await device.ReadLighting(id);
                if (!fresh.SequenceEqual(before))
                {
                    lampReadings[id] = fresh;
                    if (id == 0)
                        device.OriginalLighting = fresh;
                    Log("设备参数已变化，已重新读取，本次没有写入。");
                    return;
                }

                if (closing || !device.Connected)
                    return;
                bool matched = await device.WriteLighting(id, next);
                var actual = await device.ReadLighting(id);
                lampReadings[id] = actual;
                if (id == 0)
                    device.OriginalLighting = actual;
                Log(matched && actual.SequenceEqual(next) ? "灯区设置已回读核对。" : "灯区回读不一致，请检查设备。");
            }
            finally
            {
                ShowLamp();
            }
        }
    }
}
