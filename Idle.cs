using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 展示资源的生命周期与硬件输出、音乐采样分开管理。
        bool parkedProduct;
        bool visualsParked = Program.StartInTray, wallParked;
        string parkedCameraPage;
        double parkedYaw, parkedPitch, parkedScale, parkedAt;
        DispatcherTimer visualCleanup;
        void ReleaseModel()
        {
            if (model == null)
                return;
            var parent = model.Parent as Grid;
            if (parent != null)
                parent.Children.Remove(model);
            model.Detach();
            model = null;
            Array.Clear(keyFlash, 0, keyFlash.Length);
            Array.Clear(depression, 0, depression.Length);
            pulseUntil = labNext = lastModelHash = 0;
            modelDirty = true;
        }

        void ParkVisuals()
        {
            if (visualsParked)
                return;
            visualsParked = true;
            if (pendingRead != null)
                pendingRead.Stop();
            TriggerVisibility();
            spectrum.Clear();
            parkedAt = clock.Elapsed.TotalSeconds;
            EndIntro();
            if (recentPopup != null)
                recentPopup.IsOpen = false;
            if (guide != null)
            {
                guide.IsOpen = false;
                guide = null;
            }

            if (demo)
                Demo(false);
            DiscardDemo();
            SuspendOverview();
            foreach (var page in pages.Values)
                if (page.HasAnimatedProperties)
                    page.BeginAnimation(OpacityProperty, null);
            feedbackBar.BeginAnimation(OpacityProperty, null);
            ((ScaleTransform)feedbackBar.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty, null);
            if (model != null)
            {
                parkedCameraPage = currentPage;
                parkedProduct = model.ProductView;
                parkedYaw = model.Angle;
                parkedPitch = model.Elevation;
                parkedScale = model.Magnification;
                ReleaseModel();
            }

            // 仅释放已保存的壁纸，外观页可能仍有未保存的草稿。
            if (!closing && lookOverlay == null && appearance.Image != null && File.Exists(LookPath))
            {
                ((Grid)Content).Background = PageFill;
                wallShade.Opacity = 0;
                appearance.Image = null;
                appearance.Bytes = null;
                wallParked = true;
            }

            SyncBackgroundTimer();
            if (closing || quitting)
                return;
            // 持续隐藏后只回收一次，留出时间让 WPF 释放合成资源。
            // 避免主动裁剪工作集或同步等待终结器，防止恢复窗口时阻塞。
            if (visualCleanup == null)
            {
                visualCleanup = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
                {
                    Interval = TimeSpan.FromMilliseconds(900)
                };
                visualCleanup.Tick += (s, e) =>
                {
                    visualCleanup.Stop();
                    if (visualsParked && !closing && !quitting)
                        GC.Collect(2, GCCollectionMode.Forced, false);
                };
            }

            visualCleanup.Stop();
            visualCleanup.Start();
        }

        void WakeVisuals()
        {
            if (!visualsParked || closing || quitting || WindowState == WindowState.Minimized)
                return;
            visualsParked = false;
            if (visualCleanup != null)
                visualCleanup.Stop();
            if (wallParked)
            {
                wallParked = false;
                LoadAppearance();
            }

            if (currentPage == OverviewPage)
                ResumeOverview();
            else
            {
                double start = startTour, paused = pausedTour;
                PreviewPage();
                if (model != null && parkedCameraPage == currentPage)
                {
                    if (parkedProduct)
                        model.Product(overview.CapStyle, parkedScale);
                    else
                        model.View(parkedYaw, parkedPitch, parkedScale);
                    if (currentPage == GuidePage)
                    {
                        startTour = start + clock.Elapsed.TotalSeconds - parkedAt;
                        pausedTour = paused;
                    }
                }
            }

            parkedCameraPage = null;
            SyncBackgroundTimer();
            QueueRead();
        }

        // 仅供 --ui-test 验证调度逻辑，不访问设备、音频或磁盘配置。
        void TestParkedVisuals()
        {
            if (started || live || device.Connected || device.Areas.Count != 0)
                throw new InvalidOperationException("Offline only");
            string before = currentPage;
            foreach (var page in new[]
            {
                OverviewPage,
                Lab,
                GuidePage,
                "灯光工作室"
            })
            {
                Navigate(page);
                if (model != null)
                    model.View(31, 41, 1.14);
                ParkVisuals();
                ParkVisuals();
                if (!visualsParked || model != null || timer.IsEnabled || stage3D.Children.Count + miniStage.Children.Count + tourStage.Children.Count != 0)
                    throw new Exception("park stage " + page);
                WakeVisuals();
                WakeVisuals();
                if (visualsParked || !timer.IsEnabled || (visualCleanup != null && visualCleanup.IsEnabled))
                    throw new Exception("wake stage " + page);
                if (page == OverviewPage ? model != null : model == null || model.Angle != 31 || model.Elevation != 41 || model.Magnification != 1.14)
                    throw new Exception("restore camera " + page);
            }

            Navigate(before);
            var strip = stripMode.SelectedItem;
            int front = panelArt.Motion, rear = lineArt.Motion, hash = lastHash;
            double sent = lastSend;
            bool confirmed = outputConfirmed;
            try
            {
                activeMatrix = new LightingArea(1, 1, 4, 98);
                device.Areas.Add(activeMatrix);
                device.Areas.Add(new LightingArea(2, 1, 1, 12));
                foreach (var a in device.Areas)
                {
                    areaBackups[a.Index] = new byte[0];
                    areaSentAt[a.Index] = 1;
                    areaHashes[a.Index] = 11;
                }

                stripMode.SelectedItem = ArtMode;
                panelArt.Motion = lineArt.Motion = 0;
                lastHash = 17;
                lastSend = 1;
                outputConfirmed = true;
                if (!StaticStripOutput() || StaticDelay(1.2) != 250 || StaticDelay(1.46) != 0)
                    throw new Exception("static refresh");
                areaSentAt[2] = .8;
                if (StaticDelay(1.2) != 50)
                    throw new Exception("earliest deadline");
                areaSentAt[2] = .7;
                if (StaticDelay(1.2) != 0 || UntilArea(2, 1.2) > 0 || UntilArea(1, 1.2) <= 0)
                    throw new Exception("rear refresh");
                lineArt.Motion = 1;
                if (StaticStripOutput())
                    throw new Exception("rear animation");
                lineArt.Motion = 0;
                panelArt.Motion = 6;
                if (StaticStripOutput())
                    throw new Exception("front clock");
            }
            finally
            {
                areaBackups.Clear();
                areaHashes.Clear();
                areaSentAt.Clear();
                device.Areas.Clear();
                activeMatrix = null;
                panelArt.Motion = front;
                lineArt.Motion = rear;
                stripMode.SelectedItem = strip;
                lastHash = hash;
                lastSend = sent;
                outputConfirmed = confirmed;
            }
        }

        bool StaticStripOutput()
        {
            if (activeMatrix == null || stripMode.SelectedIndex == 0)
                return true;
            var mode = stripMode.SelectedItem as string;
            if (mode != ArtMode)
                return mode == "静态";
            // 滚动文字、动画和时钟仍需要正常帧率。
            foreach (var area in device.Areas)
            {
                if (!areaBackups.ContainsKey(area.Index))
                    continue;
                var art = FindArt(area.Rows, area.Cols);
                if (art == null || art.Motion != 0)
                    return false;
            }

            return true;
        }

        const double RefreshSeconds = .45;
        double UntilArea(byte index, double now)
        {
            double sent;
            return areaHashes.ContainsKey(index) && areaSentAt.TryGetValue(index, out sent) ? sent + RefreshSeconds - now : 0;
        }

        // 使用最早到期的灯区安排下一次唤醒。按键和两条灯带各自保持 450 ms 的刷新间隔。
        int StaticDelay(double now)
        {
            if (!outputConfirmed || musicSyncActive || lastHash == 0)
                return 0;
            double due = lastSend + RefreshSeconds - now;
            if (activeMatrix != null)
                foreach (var index in areaBackups.Keys)
                    due = Math.Min(due, UntilArea(index, now));
            return (int)Math.Round(1000 * Math.Max(0, due));
        }
    }
}
