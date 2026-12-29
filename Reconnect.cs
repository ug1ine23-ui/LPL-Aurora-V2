using System;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        Border reconnectNotice;
        Button retryConnection;
        TextBlock noticeTitle, noticeText;
        bool lostConnection, resumeLights, resumeMusic;
        LightingArea resumeArea;
        void BuildReconnectNotice()
        {
            var body = Stack();
            noticeTitle = Text("", 19, true);
            noticeText = Text("", 13);
            noticeText.Margin = new Thickness(0, 6, 0, 16);
            body.Children.Add(noticeTitle);
            body.Children.Add(noticeText);
            var row = Row();
            retryConnection = Button("重新连接", () => Run(ConnectFromWindow), true);
            var later = Button("稍后再说", () => reconnectNotice.Visibility = Visibility.Collapsed);
            row.Children.Add(retryConnection);
            row.Children.Add(later);
            body.Children.Add(row);
            reconnectNotice = Card(body);
            reconnectNotice.Background = B(BackgroundColor);
            reconnectNotice.BorderBrush = B(AccentColor);
            reconnectNotice.Width = 408;
            reconnectNotice.Padding = T(20);
            reconnectNotice.Margin = new Thickness(0, 86, 24, 0);
            reconnectNotice.HorizontalAlignment = HorizontalAlignment.Right;
            reconnectNotice.VerticalAlignment = VerticalAlignment.Top;
            reconnectNotice.Visibility = Visibility.Collapsed;
            Grid.SetColumnSpan(reconnectNotice, 2);
            Panel.SetZIndex(reconnectNotice, 90);
            ((Grid)Content).Children.Add(reconnectNotice);
        }

        void ShowConnectionNotice(bool initial, bool retrying = false)
        {
            if (closing || quitting)
                return;
            bool first = !lostConnection;
            lostConnection = true;
            noticeTitle.Text = initial ? "未能连接键盘" : "键盘已断开";
            noticeText.Text = retrying ? "请插好极光 65 V2。程序会在后台重试，也可以打开窗口手动连接。" : initial ? "请检查 USB 连接，关闭可能占用键盘的其他驱动，再点击「重新连接」。" : "请重新插好极光 65 V2，再点击「重新连接」。" + (resumeLights ? "连接后将继续同步当前灯效。" : "");
            reconnectNotice.Visibility = Visibility.Visible;
            tray.Text = "MANTELLO · " + noticeTitle.Text;
            if (first && tray.Visible)
                tray.ShowBalloonTip(5000, noticeTitle.Text, "请插好键盘，点击此通知打开 MANTELLO 重新连接。", Forms.ToolTipIcon.Warning);
        }

        void ClearConnectionNotice()
        {
            lostConnection = false;
            resumeLights = resumeMusic = false;
            resumeArea = null;
            reconnectNotice.Visibility = Visibility.Collapsed;
            tray.Text = tray.Visible ? "MANTELLO · 后台运行" : "MANTELLO";
        }

        void ConnectionLost(string reason)
        {
            if (closing || quitting)
                return;
            if (live)
            {
                resumeLights = !demo && !testing && (string)stripMode.SelectedItem != "位置校验";
                resumeMusic = musicSyncActive;
                resumeArea = activeMatrix;
            }

            live = false;
            musicSyncActive = false;
            outputConfirmed = false;
            mapped = 0;
            activeMatrix = null;
            areaBackups.Clear();
            areaHashes.Clear();
            areaSentAt.Clear();
            device.Dispose();
            device.Areas.Clear();
            RefreshMatrixAreas();
            detail.Text = "AURORA65-V2 · 连接已中断";
            deviceLightLabel.Text = "未连接设备";
            outputStatus.Text = "键盘已断开，实时输出已停止。";
            rateStatus.Text = "未连接键盘";
            Log("键盘连接中断：" + reason);
            ShowConnectionNotice(false, LoginPending);
            UpdateButtons();
            if (LoginPending)
                RetryFirstFrame();
        }

        // 只重试读取握手，断线后不重放灯效和按键写入，也不撤销主动断开。
        async Task OpenWithRetry()
        {
            for (int attempt = 0; !closing && !quitting; attempt++)
            {
                int delay = attempt == 0 ? 450 : 1100;
                try
                {
                    await Connect();
                    if (attempt > 0)
                        Log("键盘已自动连接。");
                    return;
                }
                catch (IOException ex)
                {
                    if (attempt >= 2 || closing || quitting)
                        throw;
                    device.Dispose();
                    device.Areas.Clear();
                    mapped = 0;
                    Log("键盘暂未就绪，" + delay + " ms 后重试。" + ex.Message);
                    status.Text = "●  正在重试";
                }

                await Task.Delay(delay);
            }
        }

        Task ConnectOnOpen()
        {
            return OpenFromWindow(true);
        }

        async Task ConnectFromWindow()
        {
            if (device.Connected)
            {
                TargetChanged();
                await StopAndRestore();
                device.Dispose();
                device.Areas.Clear();
                RefreshMatrixAreas();
                mapped = 0;
                TargetChanged();
                Log("已断开键盘。");
                detail.Text = "AURORA65-V2 · 本地工作室";
                deviceLightLabel.Text = "未连接设备";
                ClearConnectionNotice();
                return;
            }

            await OpenFromWindow(false);
        }

        async Task OpenFromWindow(bool startup)
        {
            if (startup)
                reconnectNotice.Visibility = Visibility.Collapsed;
            if (lostConnection)
                noticeText.Text = "正在检查键盘连接…";
            try
            {
                if (startup)
                    await OpenWithRetry();
                else
                    await Connect();
                if (closing || quitting)
                    return;
                if (!device.Connected)
                    throw new System.IO.IOException("未能识别键盘。");
                if (resumeLights && mapped >= 60)
                {
                    if (resumeArea != null && stripEnabled.IsChecked == true)
                    {
                        var target = device.Areas.FirstOrDefault(a => a.Index == resumeArea.Index && a.Rows == resumeArea.Rows && a.Cols == resumeArea.Cols);
                        if (target == null)
                            throw new System.IO.IOException("原灯区尚未就绪，请稍后重试。");
                        matrixAreas.SelectedItem = target;
                    }

                    await ToggleLive();
                    musicSyncActive = live && resumeMusic && audio.Running;
                }

                ClearConnectionNotice();
            }
            catch
            {
                device.Dispose();
                device.Areas.Clear();
                mapped = 0;
                RefreshMatrixAreas();
                ShowConnectionNotice(true);
                throw;
            }
        }

        // 通过系统通知处理设备拔出，隐藏时无需轮询。
        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceFilter
        {
            public int Size, Type, Reserved;
            public Guid ClassId;
            public short Name;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr RegisterDeviceNotification(IntPtr window, ref InterfaceFilter filter, int flags);
        [DllImport("user32.dll")]
        static extern bool UnregisterDeviceNotification(IntPtr registration);
        void WatchKeyboard()
        {
            var handle = new WindowInteropHelper(this).EnsureHandle();
            var source = HwndSource.FromHwnd(handle);
            var filter = new InterfaceFilter
            {
                Size = Marshal.SizeOf(typeof(InterfaceFilter)),
                Type = 5,
                ClassId = AuroraDevice.HidClass
            };
            var registration = RegisterDeviceNotification(handle, ref filter, 0);
            if (registration == IntPtr.Zero)
            {
                Log("无法注册 USB 拔出通知，将在设备通信时检测断连。");
                return;
            }

            source.AddHook(OnDeviceChange);
            Closed += (s, e) => UnregisterDeviceNotification(registration);
        }

        IntPtr OnDeviceChange(IntPtr h, int msg, IntPtr action, IntPtr data, ref bool handled)
        {
            // WM_DEVICECHANGE / DBT_DEVICEREMOVECOMPLETE / DBT_DEVTYP_DEVICEINTERFACE
            if (msg == 0x219 && action.ToInt64() == 0x8004 && data != IntPtr.Zero && device.Connected && Marshal.ReadInt32(data, 4) == 5)
            {
                int size = Marshal.ReadInt32(data);
                if (size < 30 || size > 32768)
                    return IntPtr.Zero;
                string path = Marshal.PtrToStringUni(IntPtr.Add(data, 28), (size - 28) / 2);
                int end = path.IndexOf((char)0);
                if (end >= 0)
                    path = path.Substring(0, end);
                if (!String.IsNullOrEmpty(path) && String.Equals(path, device.InterfacePath, StringComparison.OrdinalIgnoreCase))
                {
                    var current = device.InterfacePath;
                    Dispatcher.BeginInvoke(new Action(() => HandleRemoval(current)));
                }
            }

            return IntPtr.Zero;
        }

        async void HandleRemoval(string current)
        {
            if (!Object.ReferenceEquals(current, device.InterfacePath))
                return;
            if (testing && hardwareTest)
                StopCheck();
            while ((busy || sending) && !closing && !quitting && device.Connected)
                await Task.Delay(50);
            if (device.Connected && Object.ReferenceEquals(current, device.InterfacePath))
                ConnectionLost("USB 设备已移除。");
        }
    }
}
