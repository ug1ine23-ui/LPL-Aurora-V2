using System;
using System.IO;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace AuroraLite
{
    internal static partial class Program
    {
        // 再次启动时唤醒已有窗口，避免两个进程争用同一设备。
        internal static bool StartInTray { get; private set; }

        static void RunStudio(Application app, bool background)
        {
            bool first;
            using (var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AuroraLite.ShowStudio", out first))
            {
                if (!first)
                {
                    if (!background)
                        open.Set();
                    return;
                }

                // 先设置后台启动标记，防止构造窗口时提前解码展示素材。
                StartInTray = background;
                MainWindow win;
                try
                {
                    win = new MainWindow();
                }
                finally
                {
                    StartInTray = false;
                }

                // 在处理首次前台激活请求之前排好登录任务。
                if (background)
                {
                    app.MainWindow = win;
                    app.Dispatcher.BeginInvoke(new Action(win.BeginBackground));
                }

                var wait = ThreadPool.RegisterWaitForSingleObject(open, (state, timeout) =>
                {
                    if (!win.Dispatcher.HasShutdownStarted)
                        win.Dispatcher.BeginInvoke(new Action(win.ShowWindow));
                }, null, Timeout.Infinite, false);
                try
                {
                    if (background)
                        app.Run();
                    else
                        app.Run(win);
                }
                finally
                {
                    wait.Unregister(null);
                }
            }
        }
    }

    internal sealed partial class MainWindow
    {
        bool quitting, restoringSession, notified, started;
        static string SessionFile
        {
            get
            {
                return Path.Combine(Path.GetDirectoryName(LookPath), "last-lighting.aurora");
            }
        }

        void SaveDesign(string path, string[] lines = null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temp, lines ?? Presets());
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        bool SaveSession()
        {
            if (!started)
                return true;
            try
            {
                if (zoneHex.IsKeyboardFocused && zoneHex.Text != ColorMath.Hex(ZoneColor))
                    CommitZoneHex();
                RememberOutput();
                if (!unopenedLogin)
                    SaveDesign(SessionFile);
                return true;
            }
            catch (Exception ex)
            {
                Log("自动保存失败：" + ex.Message);
                return false;
            }
        }

        void LoadDesign(string path)
        {
            // 这里只恢复方案草稿，不自动恢复上一轮的设备访问和音频采集。
            restoringSession = true;
            try
            {
                if (new FileInfo(path).Length > 65536)
                    throw new InvalidDataException("方案过大");
                ApplyPreset(File.ReadAllLines(path));
            }
            finally
            {
                restoringSession = false;
            }
        }

        void StartSession()
        {
            started = true;
            WatchKeyboard();
            ReadHistory();
            try
            {
                loginToggle.IsChecked = LoginShortcut.Enabled();
                LoginStatus();
            }
            catch (Exception ex)
            {
                Log("无法读取开机自启设置：" + ex.Message);
            }

            if (File.Exists(SessionFile))
            {
                try
                {
                    LoadDesign(SessionFile);
                    lastSession = new Saved
                    {
                        Name = "上次退出时",
                        Data = Presets()
                    };
                    RefreshHistory();
                    Log("已恢复上次配色和灯条设计。点击同步后输出到键盘。");
                }
                catch (Exception ex)
                {
                    Log("未能恢复上次配色：" + ex.Message);
                }
            }

            Application.Current.SessionEnding += (s, e) =>
            {
                quitting = true;
                SaveSession();
            };
        }

        void SetupTray()
        {
            tray = new Forms.NotifyIcon
            {
                Icon = Brand.TrayIcon,
                Text = "MANTELLO",
                Visible = false
            };
            var ctx = new Forms.ContextMenuStrip();
            ctx.Items.Add("打开 MANTELLO", null, (s, e) => Dispatcher.BeginInvoke(new Action(ShowWindow)));
            ctx.Items.Add("退出并恢复原灯效", null, (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (keyWriting)
                {
                    ShowWindow();
                    keyState.Text = "写入校验中，请稍后再退出。";
                    return;
                }

                quitting = true;
                Close();
            })));
            tray.ContextMenuStrip = ctx;
            tray.BalloonTipClicked += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (lostConnection)
                    ShowWindow();
            }));
            tray.DoubleClick += (s, e) => Dispatcher.BeginInvoke(new Action(ShowWindow));
            StateChanged += (s, e) =>
            {
                if (started && !closing && !quitting && WindowState == WindowState.Minimized)
                    ParkStudio();
                else
                    SyncBackgroundTimer();
            };
            IsVisibleChanged += (s, e) =>
            {
                if (!started || closing || quitting)
                    return;
                if (!IsVisible)
                    ParkVisuals();
                else if (WindowState != WindowState.Minimized)
                    WakeVisuals();
                SyncBackgroundTimer();
            };
        }

        void ParkStudio()
        {
            if (testing)
                StopCheck();
            ParkVisuals();
            bool saved = SaveSession();
            tray.Visible = true;
            tray.Text = lostConnection ? "MANTELLO · 等待重新连接" : "MANTELLO · 后台运行";
            Hide();
            SyncBackgroundTimer();
            if (!notified || !saved)
            {
                tray.ShowBalloonTip(3200, "MANTELLO · 已缩到托盘", (saved ? "设计已保存。" : "自动保存失败，请手动保存方案。") + (live ? "灯效继续运行。" : "当前未开启实时输出。") + "双击图标打开，右键可退出。", saved ? Forms.ToolTipIcon.Info : Forms.ToolTipIcon.Warning);
                notified = true;
            }
        }

        internal void ShowWindow()
        {
            if (closing || quitting)
                return;
            bool firstOpen = unopenedLogin;
            if (unopenedLogin)
                LoadAppearance();
            // 后台登录等待期间打开窗口，交给前台执行一次连接。
            bool takeOver = LoginPending && !busy && !device.Connected;
            backgroundLogin = false;
            unopenedLogin = false;
            WindowState = WindowState.Normal;
            Show();
            WakeVisuals();
            SyncBackgroundTimer();
            Activate();
            tray.Visible = false;
            if (firstOpen && !RestoreMode()) ShowBoards(!device.Connected && !busy);
            else if (takeOver)
                Run(ConnectOnOpen);
        }
    }
}
