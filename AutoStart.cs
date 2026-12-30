using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace AuroraLite
{
    // 只维护当前用户启动文件夹里的一个快捷方式。
    internal static class LoginShortcut
    {
        internal const string Argument = "--startup";
        static string FilePath
        {
            get
            {
                var dir = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (String.IsNullOrEmpty(dir))
                    throw new IOException("无法访问 Windows 启动文件夹。");
                return Path.Combine(dir, "Aurora Lite - 自动同步.lnk");
            }
        }

        static string Exe
        {
            get
            {
                return Assembly.GetEntryAssembly().Location;
            }
        }

        internal static bool Enabled()
        {
            if (!File.Exists(FilePath))
                return false;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            dynamic link = shell.CreateShortcut(FilePath);
            return link.Arguments == Argument && String.Equals((string)link.TargetPath, Exe, StringComparison.OrdinalIgnoreCase);
        }

        internal static void Set(bool enable)
        {
            string path = FilePath;
            if (!enable)
            {
                if (Enabled())
                    File.Delete(path);
                return;
            }

            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            dynamic link = shell.CreateShortcut(path);
            if (File.Exists(path) && (link.Arguments != Argument || (link.Description != "MANTELLO · 登录后同步灯效" && link.Description != "Aurora Lite · 登录后同步灯效")))
                throw new IOException("有其他同名快捷方式，未覆盖。");
            link.TargetPath = Exe;
            link.Arguments = Argument;
            link.WorkingDirectory = Path.GetDirectoryName(Exe);
            link.Description = "MANTELLO · 登录后同步灯效";
            link.Save();
            if (!Enabled())
                throw new IOException("快捷方式未通过核对。");
        }
    }

    internal sealed partial class MainWindow
    {
        CheckBox loginToggle;
        TextBlock loginNote;
        bool backgroundLogin, outputConfirmed, unopenedLogin;
        static string OutputFile
        {
            get
            {
                return Path.Combine(Path.GetDirectoryName(LookPath), "last-output.dat");
            }
        }

        FrameworkElement BuildLoginOption()
        {
            var block = Stack();
            block.Margin = new Thickness(7, 0, 0, 6);
            loginToggle = new CheckBox
            {
                Content = "开机自启并同步",
                Foreground = inkMain,
                FontWeight = FontWeights.SemiBold,
                ToolTip = "登录 Windows 后在托盘运行，自动同步上次成功输出的灯效。音乐灯效会使用上次的系统播放设备。请保留此程序的位置。"
            };
            loginNote = Sub("登录后在后台恢复灯效");
            loginNote.Margin = new Thickness(0, 5, 0, 0);
            loginToggle.Click += (s, e) =>
            {
                bool enable = loginToggle.IsChecked == true;
                try
                {
                    LoginShortcut.Set(enable);
                    if (!enable)
                        backgroundLogin = false;
                    if (enable && live)
                        RememberOutput();
                    LoginStatus();
                    Log(enable ? "开机自启已开启。请保留当前程序的位置。" : "开机自启已关闭。");
                }
                catch (Exception ex)
                {
                    loginToggle.IsChecked = !enable;
                    loginNote.Text = "设置失败，请查看设备与日志";
                    Log("开机自启设置失败：" + ex.Message);
                }
            };
            block.Children.Add(loginToggle);
            block.Children.Add(loginNote);
            return block;
        }

        void LoginStatus()
        {
            loginNote.Text = loginToggle.IsChecked != true ? "登录后在后台恢复灯效" : File.Exists(OutputFile) ? "已开启 · 登录后自动同步" : "已开启 · 请先同步一次灯效";
        }

        // 仅用成功输出的方案更新登录配置，未应用的草稿单独保存。
        void RememberOutput()
        {
            if (!started || !live || !outputConfirmed || demo || testing || restoringSession || unopenedLogin)
                return;
            if (activeMatrix != null && (string)stripMode.SelectedItem == "位置校验")
                return;
            try
            {
                var endpoint = endpoints.SelectedItem as LoopbackAudio.AudioEndpoint;
                bool needsMusic = EffectEngine.IsAudio(effect) || activeMatrix != null && EffectEngine.IsAudio(stripMode.SelectedItem as string);
                bool sound = musicSyncActive || (audio.Running || audio.Starting) && (needsMusic || reactAll.IsChecked == true);
                if (needsMusic && !sound)
                    return;
                var header = new[]
                {
                    "AURORA-OUTPUT-1",
                    activeMatrix == null ? "off" : allAreas.IsChecked == true ? "all" : "one",
                    reactAll.IsChecked == true ? "1" : "0",
                    sound ? "1" : "0",
                    sound && endpoint != null ? endpoint.Id ?? "" : "",
                    areaBackups.Count.ToString()
                };
                SaveDesign(OutputFile, header.Concat(Presets()).ToArray());
                LoginStatus();
            }
            catch (Exception ex)
            {
                loginNote.Text = "同步方案保存失败";
                Log("保存开机灯效失败：" + ex.Message);
            }
        }

        string[] ReadOutput()
        {
            if (!File.Exists(OutputFile))
                throw new InvalidDataException("请先打开 MANTELLO 并同步一次灯效。");
            if (new FileInfo(OutputFile).Length > 65536)
                throw new InvalidDataException("灯效文件过大。");
            var p = File.ReadAllLines(OutputFile);
            if (p.Length != keyboard.Keys.Count + 26 || p[0] != "AURORA-OUTPUT-1" || p[6] != "AURORA-LITE-6" || (p[1] != "off" && p[1] != "one" && p[1] != "all") || (p[2] != "0" && p[2] != "1") || (p[3] != "0" && p[3] != "1") || p[5].Length != 1 || p[5][0] < '0' || p[5][0] > '5')
                throw new InvalidDataException("上次同步记录无效，请重新同步。");
            return p;
        }

        void RestoreOutput(string[] p)
        {
            restoringSession = true;
            try
            {
                var preset = p.Skip(6).ToArray();
                var target = device.Areas.FirstOrDefault(a => a.Index > 0 && a.Rows + "x" + a.Cols == preset[16]);
                if (p[1] != "off" && target == null)
                    throw new IOException("正在等待上次的灯区。");
                ApplyPreset(preset);
                stripEnabled.IsChecked = p[1] != "off";
                allAreas.IsChecked = p[1] == "all";
                reactAll.IsChecked = p[2] == "1";
                if (stripEnabled.IsChecked == true)
                {
                    if ((string)stripMode.SelectedItem == "位置校验")
                        throw new InvalidDataException("位置校验不能自动播放。");
                    if (OutputTargets(target).Count != int.Parse(p[5]))
                        throw new IOException("等待所有灯区就绪。");
                }

                if (p[3] == "1")
                {
                    var id = p[4] == "" ? null : p[4];
                    if (id != null && id != AudioCaptureHub.All)
                        RefreshEndpoints();
                    var source = endpoints.Items.OfType<LoopbackAudio.AudioEndpoint>().FirstOrDefault(x => x.Id == id);
                    if (source == null)
                        throw new IOException("正在等待上次的播放设备。");
                    endpoints.SelectedItem = source;
                }
            }
            finally
            {
                restoringSession = false;
            }
        }

        internal void BeginBackground()
        {
            unopenedLogin = true;
            Loaded -= StartStudio;
            ParkVisuals();
            WindowState = WindowState.Minimized;
            notified = true;
            tray.Visible = true;
            tray.Text = "MANTELLO · 正在启动";
            StartSession();
            SyncBackgroundTimer();
            backgroundLogin = loginToggle.IsChecked == true;
            if (backgroundLogin)
                ResumeAtLogin();
            else
                tray.Text = "MANTELLO · 自动同步未启用";
        }

        bool LoginPending
        {
            get
            {
                return backgroundLogin && !closing && !quitting && !live && !testing;
            }
        }

        async void ResumeAtLogin()
        {
            string[] p;
            try
            {
                p = ReadOutput();
            }
            catch (Exception ex)
            {
                LoginFailed(ex.Message);
                return;
            }

            int pause = 2;
            while (LoginPending)
            {
                Task stopped = null;
                busy = true;
                UpdateButtons();
                try
                {
                    if (pause == 2)
                        await OpenWithRetry();
                    else
                        await Connect();
                    if (!LoginPending)
                    {
                        if (!closing && !quitting && device.Connected)
                            ClearConnectionNotice();
                        return;
                    }

                    if (!device.Connected || mapped < 60)
                        throw new IOException("等待键位识别。");
                    RestoreOutput(p);
                    if (p[3] == "1")
                    {
                        StartCapture();
                        for (int i = 0; i < 40 && LoginPending && !audio.Running && audio.Error == null; i++)
                            await Task.Delay(75);
                        if (!LoginPending)
                        {
                            await audio.StopAsync();
                            return;
                        }

                        if (!audio.Running)
                            throw new IOException("等待系统播放设备。");
                    }

                    await ToggleLive();
                    if (!live)
                        throw new IOException("同步尚未启动。");
                    musicSyncActive = p[3] == "1";
                    ClearConnectionNotice();
                    tray.Text = "MANTELLO · 正在同步";
                    Log("已自动加载上次同步的灯效。");
                    return;
                }
                catch (Exception ex)
                {
                    bool deviceMissing = !device.Connected;
                    stopped = audio.StopAsync();
                    device.Dispose();
                    device.Areas.Clear();
                    mapped = 0;
                    activeMatrix = null;
                    areaBackups.Clear();
                    RefreshMatrixAreas();
                    var issue = ConnectionIssue.Describe(ex);
                    // 同厂商其他外设可能先于键盘就绪，登录任务仍按原先的退避间隔等待。
                    if (!(ex is IOException) || ex is InvalidDataException || (!issue.Retry && !issue.WaitForArrival))
                    {
                        if (deviceMissing)
                            ShowConnectionNotice(issue);
                        LoginFailed(ex.Message);
                        return;
                    }

                    Log("等待设备，" + pause + " 秒后重试。" + ex.Message);
                    if (deviceMissing && (!lostConnection || lastIssue == null || issue.Code != lastIssue.Code || !LoginPending))
                        ShowConnectionNotice(issue, LoginPending);
                    tray.Text = "MANTELLO · 等待设备就绪";
                }
                finally
                {
                    busy = false;
                    UpdateButtons();
                    SyncBackgroundTimer();
                }

                if (stopped != null)
                    await stopped;
                await Task.Delay(pause * 1000);
                pause = Math.Min(60, pause * 2);
            }
        }

        async void RetryFirstFrame()
        {
            tray.Text = "MANTELLO · 等待键盘重新就绪";
            await audio.StopAsync();
            await Task.Delay(5000);
            if (LoginPending)
                ResumeAtLogin();
        }

        void LoginFailed(string reason)
        {
            backgroundLogin = false;
            Log("自动同步未启动：" + reason);
            tray.Text = "MANTELLO · 需要检查同步设置";
            loginNote.Text = "请重新同步一次灯效";
        }
    }
}
