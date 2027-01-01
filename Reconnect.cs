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
        ushort lostProduct;
        Button retryConnection, deviceDiagnosis;
        TextBlock noticeTitle, noticeText;
        bool lostConnection, resumeLights, resumeMusic;
        LightingArea resumeArea;
        ConnectionIssue lastIssue;
        TextBlock noticeCode, connectionHint;
        bool waitingForUsb;
        int arrivalSequence;
        bool usbEvents;
        readonly System.Collections.Generic.HashSet<string> arrivals =
            new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string ConnectionText()
        {
            return device.ConnectionSummary(lastIssue);
        }

        void CopyDiagnosis()
        {
            string message;
            if (busy)
                message = "连接处理中，请稍后再复制。";
            else
            {
                try
                {
                    Clipboard.SetText(ConnectionText());
                    message = "诊断已复制，可粘贴给开发者。";
                }
                catch (ExternalException)
                {
                    message = "剪贴板正在使用，请稍后再试。";
                }
            }
            if (reconnectNotice.Visibility == Visibility.Visible && lastIssue != null)
                noticeCode.Text = lastIssue.DisplayCode + "   /   " + message;
            connectionHint.Text = lastIssue == null ? message :
                lastIssue.Title + "   ·   " + lastIssue.DisplayCode + "\n" + message;
            Log(message);
        }

        void StopWaiting()
        {
            waitingForUsb = false;
            arrivals.Clear();
            arrivalSequence++;
        }

        void DismissNotice()
        {
            StopWaiting();
            reconnectNotice.Visibility = Visibility.Collapsed;
        }

        void BuildReconnectNotice()
        {
            var body = Stack();
            noticeTitle = Text("", 19, true);
            noticeText = Text("", 13);
            noticeText.Margin = new Thickness(0, 7, 0, 8);
            noticeCode = Sub("");
            noticeCode.Margin = new Thickness(0, 0, 0, 15);
            body.Children.Add(noticeTitle);
            body.Children.Add(noticeText);
            body.Children.Add(noticeCode);
            var row = new WrapPanel();
            retryConnection = Button("重新连接", () => {
                if (lastIssue != null && (lastIssue.Code == "CHECK" || lastIssue.Code == "BIND")) ShowIdentity();
                else Run(ConnectFromWindow);
            }, true);
            var later = Button("稍后再说", DismissNotice);
            row.Children.Add(retryConnection);
            row.Children.Add(DiagnosisButton());
            row.Children.Add(Button("识别我的键盘并绑定", ShowIdentity));
            row.Children.Add(later);
            body.Children.Add(row);
            reconnectNotice = Card(body);
            reconnectNotice.Background = paper;
            reconnectNotice.BorderBrush = B(AccentColor);
            reconnectNotice.Width = 540;
            reconnectNotice.Padding = T(20);
            reconnectNotice.Margin = new Thickness(0, 86, 24, 0);
            reconnectNotice.HorizontalAlignment = HorizontalAlignment.Right;
            reconnectNotice.VerticalAlignment = VerticalAlignment.Top;
            reconnectNotice.Visibility = Visibility.Collapsed;
            Grid.SetColumnSpan(reconnectNotice, 2);
            Panel.SetZIndex(reconnectNotice, 90);
            ((Grid)Content).Children.Add(reconnectNotice);
        }

        Button DiagnosisButton()
        {
            var b = Button("复制诊断", CopyDiagnosis);
            b.ToolTip = "包含识别结果、控制接口、协议、固件、灯区和错误代码，不含序列号或按键记录。";
            return b;
        }

        void ShowConnectionNotice(ConnectionIssue issue, bool retrying = false)
        {
            if (closing || quitting)
                return;
            bool first = !lostConnection;
            lostConnection = true;
            lastIssue = issue;
            deviceDiagnosis.Visibility = Visibility.Visible;
            retryConnection.Content = (issue.Code == "CHECK" || issue.Code == "BIND") ? "选择设备" : "重新连接";
            string code = issue.DisplayCode;
            noticeTitle.Text = issue.Title;
            noticeText.Text = issue.Advice + (retrying ? " 程序将在后台重试。" :
                waitingForUsb ? " 插入适配键盘后会自动识别。" : "");
            noticeCode.Text = device.ConnectionStage + "   /   " + code;
            connectionHint.Text = issue.Title + "   ·   " + code + "\n" + issue.Advice;
            detail.Text = "未连接   /   " + code;
            reconnectNotice.Visibility = Visibility.Visible;
            tray.Text = "MANTELLO · " + issue.Title;
            if (first && tray.Visible)
                tray.ShowBalloonTip(5000, issue.Title, issue.Advice, Forms.ToolTipIcon.Warning);
        }

        void ClearConnectionNotice()
        {
            StopWaiting();
            lastIssue = null;
            deviceDiagnosis.Visibility = Visibility.Collapsed;
            connectionHint.Text = device.Connected ?
                (device.Bound ? "已验证并绑定，可直接使用" : "已连接") + "   ·   " + mapped + " / " + keyboard.Keys.Count + " 键   ·   固件 " + device.Firmware :
                "已主动断开。点击窗口右上角的「连接键盘」可重新连接。";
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
                lostProduct = device.ProductId;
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
            StopWaiting();
            if (device.Bound)
            {
                // 自动复核连接，但不自动重放断线前的写入。
                resumeLights = resumeMusic = false;
                resumeArea = null;
                waitingForUsb = usbEvents;
            }
            device.ConnectionStage = "运行中断开";
            var issue = new ConnectionIssue("LOST", "键盘已断开",
                (waitingForUsb ? "插回已绑定的键盘后自动复核，请手动开启灯效。" : "请重新插好极光 65 V2，再点击「重新连接」。") + (resumeLights ? "重连后将继续同步原灯效。" : ""));
            ShowConnectionNotice(issue, LoginPending);
            UpdateButtons();
            if (LoginPending)
                RetryFirstFrame();
        }

        // 只重试读取握手，断线后不重放灯效和按键写入，也不撤销主动断开。
        async Task OpenWithRetry()
        {
            for (int attempt = 0; !closing && !quitting; attempt++)
            {
                int delay;
                try
                {
                    await Connect();
                    if (attempt > 0)
                        Log("键盘已自动连接。");
                    return;
                }
                catch (Exception ex)
                {
                    delay = ConnectionIssue.RetryDelay(attempt, ex);
                    if (device.RequestedProduct != 0 || delay == 0 || closing || quitting)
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
            StopWaiting();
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
            StopWaiting();
            if (startup)
                reconnectNotice.Visibility = Visibility.Collapsed;
            if (lostConnection)
            {
                noticeTitle.Text = device.RequestedProduct == 0 ? "正在检查键盘连接…" : "正在核对协议、键位和灯区…";
                noticeText.Text = "请保持 USB 连接。";
                noticeCode.Text = "";
            }
            try
            {
                await OpenWithRetry();
                if (closing || quitting)
                {
                    device.Dispose();
                    return;
                }
                if (!device.Connected)
                    throw new System.IO.IOException("未能识别键盘。");
                if (resumeLights && lostProduct != device.ProductId)
                {
                    resumeLights = resumeMusic = false;
                    resumeArea = null;
                    Log("设备编号已变化，原灯效未自动恢复。");
                }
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
            catch (Exception ex)
            {
                device.Dispose();
                device.Areas.Clear();
                mapped = 0;
                RefreshMatrixAreas();
                if (closing || quitting)
                    return;
                var issue = ConnectionIssue.Describe(ex);
                // 只对首次未就绪的设备等候插入。已有同步的断线必须由用户手动恢复。
                waitingForUsb = usbEvents && !resumeLights && issue.WaitForArrival;
                ShowConnectionNotice(issue);
                Log(device.ConnectionSummary(issue).Replace("\r\n", "   /   "));
                throw;
            }
        }

        // 合并同一把键盘多个接口的到达通知。只有刚插入的目标控制接口才能触发重连。
        bool CanDetectUsb()
        {
            return waitingForUsb && !busy && !sending && !live && !closing && !quitting &&
                !backgroundLogin && !testing && !resumeLights && !device.Connected;
        }

        internal static bool MatchesArrival(AuroraDevice.Scan scan, string[] batch)
        {
            return scan.Paths.Intersect(batch, StringComparer.OrdinalIgnoreCase).Any();
        }

        async void DetectArrival(string path)
        {
            if (!CanDetectUsb())
                return;
            arrivals.Add(path);
            int seq = ++arrivalSequence;
            await Task.Delay(320);
            if (seq != arrivalSequence)
                return;
            if (!CanDetectUsb())
            {
                arrivals.Clear();
                return;
            }
            try
            {
                // 扫描过程中如果又有接口到达，留给最后一批一起判断，避免丢掉控制接口。
                var scan = await Task.Run(() => AuroraDevice.ScanHid(device.BoundProduct));
                if (seq != arrivalSequence)
                    return;
                bool match = MatchesArrival(scan, arrivals.ToArray());
                arrivals.Clear();
                if (CanDetectUsb() && match)
                    Run(ConnectOnOpen);
            }
            catch (Exception)
            {
                if (seq == arrivalSequence)
                {
                    arrivals.Clear();
                    if (CanDetectUsb())
                        Log("插入检测失败，请点击重新连接。");
                }
            }
        }

        // 通过系统通知处理插拔，无需轮询。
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
                Log("未能注册 USB 插拔通知，请在插入后手动连接。");
                return;
            }

            source.AddHook(OnDeviceChange);
            usbEvents = true;
            Closed += (s, e) => UnregisterDeviceNotification(registration);
        }

        IntPtr OnDeviceChange(IntPtr h, int msg, IntPtr action, IntPtr data, ref bool handled)
        {
            // WM_DEVICECHANGE / DBT_DEVICEARRIVAL / DBT_DEVICEREMOVECOMPLETE
            bool arrived = action.ToInt64() == 0x8000;
            if (msg == 0x219 && data != IntPtr.Zero && ((arrived && CanDetectUsb()) ||
                (action.ToInt64() == 0x8004 && device.Connected)) && Marshal.ReadInt32(data, 4) == 5)
            {
                int size = Marshal.ReadInt32(data);
                if (size < 30 || size > 32768)
                    return IntPtr.Zero;
                string path = Marshal.PtrToStringUni(IntPtr.Add(data, 28), (size - 28) / 2);
                int end = path.IndexOf((char)0);
                if (end >= 0)
                    path = path.Substring(0, end);
                if (arrived && !String.IsNullOrEmpty(path))
                    DetectArrival(path);
                else if (!String.IsNullOrEmpty(path) && String.Equals(path, device.InterfacePath, StringComparison.OrdinalIgnoreCase))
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
