using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AuroraLite
{
    internal sealed partial class MainWindow : Window
    {
        static readonly Color BackgroundColor = Color.FromRgb(9, 10, 12);
        static readonly Color SurfaceColor = Color.FromRgb(22, 27, 38);
        static readonly Color LineColor = Color.FromRgb(55, 56, 61);
        static readonly Color TextColor = Color.FromArgb(248, 248, 249, 255);
        static readonly Color SubColor = Color.FromArgb(220, 201, 203, 210);
        static readonly Color AccentColor = Color.FromRgb(255, 34, 52);
        readonly AuroraDevice device = new AuroraDevice();
        readonly AudioCaptureHub audio = new AudioCaptureHub();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly KeyboardView keyboard = new KeyboardView();
        readonly ColorBoard colorBoard = new ColorBoard();
        readonly MatrixView matrix = new MatrixView();
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly FrameCadence cadence = new FrameCadence();
        readonly AudioEnvelope envelope = new AudioEnvelope();
        TextBlock pageTitle, status, detail, selected, log, statusAudio, level, brightnessLabel, speedLabel, deviceLightLabel, outputStatus;
        TextBox hex, red, green, blue;
        ComboBox endpoints, matrixAreas, stripMode, direction, category, wireOrder;
        ProgressBar lows, mids, highs;
        readonly Dictionary<byte, int> wireMappings = new Dictionary<byte, int>();
        bool loadingWire;
        CheckBox stripEnabled, stripReverse, stripFlip, allAreas, reactAll;
        Slider stripBrightness;
        Border secondaryChip;
        TextBlock rateStatus;
        WrapPanel modePanel;
        TextBlock matrixStatus;
        LightingArea activeMatrix;
        bool musicSyncActive;
        readonly Dictionary<byte, byte[]> areaBackups = new Dictionary<byte, byte[]>();
        readonly Dictionary<byte, int> areaHashes = new Dictionary<byte, int>();
        readonly Dictionary<byte, double> areaSentAt = new Dictionary<byte, double>();
        int areaCursor;
        double lastMatrixSend;
        Slider brightness, speed, gain;
        Button connectBtn, liveBtn, restoreBtn, baseBtn, audioBtn, audioLiveBtn;
        Border colorChip, feedbackBar;
        Grid pageHost;
        readonly Dictionary<string, FrameworkElement> pages = new Dictionary<string, FrameworkElement>();
        readonly Dictionary<string, Button> nav = new Dictionary<string, Button>();
        readonly Dictionary<string, Button> effects = new Dictionary<string, Button>();
        readonly Dictionary<string, Button> musicCards = new Dictionary<string, Button>();
        TextBox musicPrimary, musicSecondary;
        readonly ColorBoard musicA = new ColorBoard(), musicB = new ColorBoard();
        Border chipA, chipB, blendBar;
        Button editA, editB;
        bool editSecond;
        Color EditingColor
        {
            get
            {
                if (editSecond)
                    return secondary;
                if (currentPage == "灯光工作室" && effect == "静态")
                {
                    var first = keyboard.Keys.FirstOrDefault(k => k.Selected);
                    if (first != null && keyboard.Keys.All(k => !k.Selected || k.Paint == first.Paint))
                        return first.Paint;
                }
                return paint;
            }
        }

        TextBlock musicChoice, pixelOutput, ledFloorLabel;
        Slider ledFloor;
        string effect = "静态", currentPage = "灯光工作室";
        Color paint = AccentColor;
        bool busy; // 正在执行连接、读取或显式设置操作。
        bool live; // 正在向键盘发送灯效，窗口隐藏后仍可为真。
        bool sending; // 异步发送未结束时不能复用该帧缓冲。
        bool closing, exitAfterRestore;
        int mapped;
        double beatPulse, effectTime, lastTick, lastSend, transitionAt = -1, rateStart;
        int lastHash, previewHash, rateMain, rateArea;
        Color[] transitionFrom;
        Color secondary = Colors.DeepSkyBlue;
        AudioSnapshot lastAudio;
        bool editingColor;
        Forms.NotifyIcon tray;
        readonly Queue<string> logs = new Queue<string>();
        public MainWindow()
        {
            Title = "MANTELLO  ·  " + Brand.Version;
            Icon = Brand.Small;
            Width = 1360;
            Height = 900;
            MinWidth = 980;
            MinHeight = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = paper;
            Foreground = inkMain;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            FontSize = 13;
            InstallTheme();
            BuildWindow();
            BuildReconnectNotice();
            device.Log += s => Dispatcher.BeginInvoke(new Action(() => Log(s)));
            keyboard.SelectionChanged += () =>
            {
                SelectionInfo();
            };
            colorBoard.Changed += c => EditStudioColor(c, false);
            keyboard.Select(k => true);
            SetPaint(AccentColor, true);
            Loaded += StartStudio;
            timer.Interval = TimeSpan.FromMilliseconds(16);
            timer.Tick += FrameTick;
            if (!visualsParked)
                timer.Start();
            SetupTray();
            Closing += OnClosing;
            UpdateButtons();
            Log("本地工作室已启动。未连接实机前仅预览。 ");
        }

        void BuildWindow()
        {
            var root = new Grid
            {
                Background = PageFill
            };
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Content = root;
            wallShade = new Border
            {
                IsHitTestVisible = false
            };
            Grid.SetColumnSpan(wallShade, 2);
            root.Children.Add(wallShade);
            var rail = new DockPanel
            {
                Background = RailFill
            };
            root.Children.Add(rail);
            InstallAcrylic(rail);
            var logo = BrandHeader();
            DockPanel.SetDock(logo, Dock.Top);
            rail.Children.Add(logo);
            // 固定在菜单滚动区外 / Keep the reference visible on every page.
            var foot = Stack();
            foot.Margin = new Thickness(14, 6, 14, 10);
            foot.Children.Add(ColorStrip());
            foot.Children.Add(BuildLoginOption());
            foot.Children.Add(ShortcutCard());
            DockPanel.SetDock(foot, Dock.Bottom);
            rail.Children.Add(foot);
            var menu = Stack();
            menu.Margin = new Thickness(13, 0, 13, 0);
            rail.Children.Add(Scroll(menu));
            AddNavigation(menu, OverviewPage, "M2,6 11,2 20,6 11,10 Z M2,11 11,15 20,11 M2,16 11,20 20,16");
            GroupLabel(menu, "灯光控制");
            AddNavigation(menu, ArtMode, "M11,2 C6,2 2,6 2,11 C2,16 6,20 11,20 C14,20 14,17 13,16 C12,14 13,12 16,12 C22,12 21,2 11,2 Z M6,11 h1 M9,7 h1 M14,7 h1", "键盘与前后灯条");
            AddNavigation(menu, "音乐与点阵", "M2,10 V14 M6.5,6 V17 M11,2 V20 M15.5,7 V16 M20,9 V13", "跟随音乐节奏");
            AddNavigation(menu, Lab, "M11,1 L20,6 V16 L11,21 L2,16 V6 Z M2,6 L11,11 20,6 M11,11 V21", "旋转查看灯效");
            GroupLabel(menu, "按键");
            AddNavigation(menu, "性能设置", "M3,6 H7 M12,6 H19 M3,16 H11 M16,16 H19 M12,6 A2.5,2.5 0 1 1 7,6 A2.5,2.5 0 1 1 12,6 M16,16 A2.5,2.5 0 1 1 11,16 A2.5,2.5 0 1 1 16,16");
            AddNavigation(menu, CheckPage, "M2,4 H20 V18 H2 Z M6,10 L10,14 16,8");
            GroupLabel(menu, "其他");
            AddNavigation(menu, GuidePage, "M11,2 L14,8 20,11 14,14 11,20 8,14 2,11 8,8 Z");
            AddNavigation(menu, "设备与日志", "M4,3 H18 V19 H4 Z M8,8 L11,11 8,14 M12,14 H15");
            rail.SizeChanged += (sender, args) =>
            {
                double h = args.NewSize.Height;
                bool tiny = h < 755, compact = h < 850;
                logo.Margin = new Thickness(19, tiny ? 3 : compact ? 6 : 12, 10, tiny ? 4 : compact ? 7 : 11);
                foreach (var item in nav.Values)
                {
                    item.Padding = new Thickness(0, 1, 4, 1);
                    bool lighting = item.Tag is TextBlock;
                    if (lighting)
                        ((TextBlock)item.Tag).Visibility = tiny ? Visibility.Collapsed : Visibility.Visible;
                    item.MinHeight = lighting ? (tiny ? 33 : compact ? 44 : 56) : tiny ? 25 : compact ? 29 : 34;
                    item.Margin = new Thickness(0, 0, 0, h >= 875 ? 2 : 0);
                }

                foreach (var group in menu.Children.OfType<DockPanel>())
                    group.Margin = new Thickness(9, tiny ? 4 : compact ? 7 : 13, 6, tiny ? 2 : compact ? 3 : 5);
                loginNote.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                foot.Margin = new Thickness(14, tiny ? 2 : 6, 14, tiny ? 5 : 12);
            };
            var content = new Grid
            {
                Margin = new Thickness(22, 18, 22, 12)
            };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(content, 1);
            root.Children.Add(content);
            var top = new Grid
            {
                Margin = new Thickness(0, 0, 0, 15)
            };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var heading = Stack();
            pageTitle = Text("灯光控制台", 24, true);
            heading.Children.Add(pageTitle);
            detail = Sub("AURORA65-V2    /    本地工作室");
            detail.TextWrapping = TextWrapping.NoWrap;
            detail.TextTrimming = TextTrimming.CharacterEllipsis;
            detail.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Text") { Source = detail });
            heading.Children.Add(detail);
            top.Children.Add(heading);
            var actions = Row();
            actions.VerticalAlignment = VerticalAlignment.Center;
            status = Text("●  未连接", 13, true, SubColor);
            status.Margin = new Thickness(0, 0, 15, 7);
            actions.Children.Add(status);
            AddBoardControls(actions);
            var fit = new Viewbox { Child = actions, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Right };
            top.SizeChanged += (s,e) => fit.MaxWidth = Math.Max(380, e.NewSize.Width - 148);
            actions.Children.Add(Button("外观", OpenAppearance));
            actions.Children.Add(Button("赞助开发 ♥", ShowSponsor));
            actions.Children.Add(Button("固件更新 ↗", OfficialUpdate));
            var warning = HelpDot("需要更新固件吗？", "如果键盘目前使用正常，我们强烈建议保留当前稳定版本，不要只为追新而频繁刷写固件。\n\n如果新版修复了你遇到的问题，或官方发布了重要安全更新，再核对键盘型号和更新说明，按官方指引操作。");
            warning.Content = "!";
            warning.ToolTip = "查看固件更新建议";
            warning.FontSize = 15;
            warning.Margin = new Thickness(0, 0, 12, 7);
            warning.Foreground = B(Tone("FFD083"));
            warning.BorderBrush = B(Tone("976835"));
            System.Windows.Automation.AutomationProperties.SetName(warning, "查看固件更新建议");
            actions.Children.Add(warning);
            connectBtn = Button("连接键盘", () => Run(ConnectFromWindow), true);
            actions.Children.Add(connectBtn);
            Grid.SetColumn(fit, 1);
            top.Children.Add(fit);
            feedbackBar = new Border
            {
                Height = 2,
                Background = ActionFill,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, -7),
                Opacity = 0,
                RenderTransformOrigin = new Point(0, .5),
                RenderTransform = new ScaleTransform(0, 1)
            };
            Grid.SetColumnSpan(feedbackBar, 2);
            top.Children.Add(feedbackBar);
            content.Children.Add(top);
            content.RowDefinitions.Insert(1, new RowDefinition { Height = GridLength.Auto });
            miniPanel = BuildMini();
            Grid.SetRow(miniPanel, 1);
            content.Children.Add(miniPanel);
            pageHost = new Grid();
            Grid.SetRow(pageHost, 2);
            content.Children.Add(pageHost);
            pages[OverviewPage] = BuildOverview();
            pages["灯光工作室"] = BuildLighting();
            pages["音乐与点阵"] = BuildAudio();
            pages[Lab] = BuildLab();
            pages["灯条设计"] = BuildStripStudio();
            pages["性能设置"] = BuildPerformance();
            pages[CheckPage] = BuildCheck();
            pages["设备与日志"] = BuildDevice();
            pages[GuidePage] = BuildTour();
            foreach (var p in pages.Values)
                pageHost.Children.Add(p);
            OpenRailColor(0);
        }

        void Feedback()
        {
            if (feedbackBar == null)
                return;
            var dur = TimeSpan.FromMilliseconds(155);
            var scale = (ScaleTransform)feedbackBar.RenderTransform;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, dur));
            feedbackBar.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(190)));
        }

        static string PageDescription(string name)
        {
            if (name == OverviewPage)
                return "适配 IPI 极光 65 V2   /   67 键   ·   外观预览";
            if (name == GuidePage)
                return "探索灯光、点阵与按键响应";
            if (name == CheckPage)
                return "逐键响应与实时行程";
            if (name == Lab)
                return "键盘、点阵与灯条模拟";
            if (name == ArtMode)
                return "主键盘与前后灯条可分别调色";
            if (name == "音乐与点阵")
                return "系统音频与灯光同步";
            if (name == "灯光工作室")
                return "键位配色与动态灯效";
            if (name == "性能设置")
                return "选场景或点键帽，确认后才写入";
            return "设备参数与连接记录";
        }

        void Navigate(string name)
        {
            if (demo && name != Lab)
                Demo(false);
            if (testing && name != CheckPage)
                StopCheck();
            if (currentPage == name && pages[name].Visibility == Visibility.Visible && ((name == OverviewPage && overview.Ready) || (model != null && miniStage.Children.Count > 0)))
                return;
            if (currentPage == OverviewPage && name != OverviewPage)
            {
                SuspendOverview();
                if (!visualsParked)
                    timer.Interval = TimeSpan.FromMilliseconds(16);
            }

            if (currentPage == ArtMode && name != ArtMode)
                soloPaint = -1;
            if (currentPage == "音乐与点阵" && name != currentPage)
                spectrum.Clear();
            currentPage = name;
            if (name == "灯光工作室")
                RefreshEditor(true);
            PreviewPage();
            QueueRead();
            if (name == OverviewPage)
                ResumeOverview();
            if (name == Lab)
            {
                EnsureModel();
                trace.Reset();
                LabControls();
                labNext = 0;
            }

            if (name == ArtMode)
            {
                ShowZones();
                UpdateArtState();
                PreviewArt();
            }

            if (name == "音乐与点阵")
                RefreshPalette();
            if (!device.Connected)
                detail.Text = PageDescription(name);
            if (pageTitle != null)
                pageTitle.Text = name == OverviewPage ? "键盘总览" : MenuName(name);
            foreach (var pair in pages)
            {
                pair.Value.Visibility = pair.Key == name ? Visibility.Visible : Visibility.Collapsed;
                if (pair.Key == name && IsLoaded && SystemParameters.ClientAreaAnimation)
                    pair.Value.BeginAnimation(OpacityProperty, new DoubleAnimation(.80, 1, TimeSpan.FromMilliseconds(95)) { FillBehavior = FillBehavior.Stop });
            }

            foreach (var item in nav)
            {
                bool active = item.Key == (name == "灯光工作室" ? ArtMode : name);
                item.Value.Foreground = active ? ThemeLight : inkNav;
                item.Value.Background = active ? ActiveFill : Brushes.Transparent;
                item.Value.BorderBrush = active && item.Value.Tag is TextBlock ? ThemeEdge : Brushes.Transparent;
                navMarkers[item.Key].Opacity = active ? 1 : 0;
                item.Value.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        void Log(string s)
        {
            logs.Enqueue(DateTime.Now.ToString("HH:mm:ss") + "  " + s);
            while (logs.Count > 50)
                logs.Dequeue();
            if (log != null)
                log.Text = String.Join("\n", logs);
        }

        // UI 命令共用入口，避免连接、按键设置和灯光操作相互抢占。报文串行化在 Device.cs。
        async void Run(Func<Task> action)
        {
            if (busy || closing)
                return;
            bool connected = device.Connected;
            busy = true;
            UpdateButtons();
            try
            {
                await action();
            }
            catch (Exception e)
            {
                Log(e.Message);
                if (outputStatus != null)
                    outputStatus.Text = e.Message;
            }
            finally
            {
                busy = false;
                if (connected && !device.Connected && action != ConnectFromWindow && !manualUnbind)
                    ConnectionLost("设备通信中断。");
                manualUnbind = false;
                UpdateButtons();
            }
        }

        void UpdateButtons()
        {
            UpdateCheckControls();
            UpdateArtState();
            if (currentPage == Lab)
                LabControls();
            bool ready = device.Connected;
            bool idle = !busy && !closing;
            if (connectBtn != null)
            {
                connectBtn.Content = ready ? "断开设备" : lostConnection ? "重新连接" : "连接键盘";
                retryConnection.IsEnabled = idle && !testing && !ready;
                connectBtn.IsEnabled = idle && !testing;
            }

            if (status != null)
            {
                status.Text = testing && hardwareTest ? "●  测试中" : busy ? "●  处理中" : ready ? "●  已连接" : "●  未连接";
                status.Foreground = ready ? B(daylight ? Tone("126D4D") : Color.FromRgb(98, 212, 155)) : inkSub;
            }

            if (liveBtn != null)
            {
                liveBtn.Content = live ? "停止实时输出" : "开启键盘实时输出";
                liveBtn.IsEnabled = idle && ready && mapped >= 60;
            }

            if (restoreBtn != null)
                restoreBtn.IsEnabled = idle && ready && live;
            if (endpoints != null)
                endpoints.IsEnabled = !audio.Running && !audio.Starting;
            if (matrixAreas != null)
                matrixAreas.IsEnabled = idle && !live;
            if (stripEnabled != null)
                stripEnabled.IsEnabled = idle && !live;
            if (allAreas != null)
                allAreas.IsEnabled = idle && !live;
            if (audioLiveBtn != null)
            {
                audioLiveBtn.Content = live && musicSyncActive ? "停止键盘同步" : "同步到键盘";
                audioLiveBtn.IsEnabled = idle && ready && mapped >= 60;
            }

            LampControls();
            KeyButtons();
        }

        async Task ShutdownCleanup()
        {
            var stopped = audio.StopAsync();
            while (busy)
                await Task.Delay(20);
            try
            {
                await StopAndRestore();
            }
            catch
            {
            }

            await stopped;
        }

        // 用户点关闭时先回到托盘。只有明确退出才走停止输出、恢复设备和释放资源的流程。
        async void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (exitAfterRestore)
                return;
            e.Cancel = true;
            if (keyWriting)
            {
                keyState.Text = "写入校验中，请稍后再关闭。";
                return;
            }

            if (closing)
                return;
            if (started && !quitting)
            {
                // Defer Hide until WPF has finished cancelling the Close request.
                await Dispatcher.InvokeAsync(new Action(() =>
                {
                    if (closing || quitting)
                        return;
                    if (WindowState == WindowState.Minimized)
                        ParkStudio();
                    else
                        WindowState = WindowState.Minimized;
                }));
                return;
            }

            closing = true;
            SaveSession();
            if (testing)
                StopCheck();
            EndIntro();
            timer.Stop();
            device.RequestFrameStop();
            ParkVisuals();
            Hide();
            tray.Visible = false;
            try
            {
                await Task.WhenAny(ShutdownCleanup(), Task.Delay(3000));
            }
            catch
            {
            }

            try
            {
                await Task.WhenAny(Task.Run(() => device.Dispose()), Task.Delay(250));
            }
            catch
            {
            }

            tray.Dispose();
            exitAfterRestore = true;
            Close();
        }
    }
}
