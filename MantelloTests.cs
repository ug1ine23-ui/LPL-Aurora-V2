using System;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 历史样本按主键区、前灯条、背灯条排列。用不同亮度检查显示顺序及离线禁写。
        void TestLampFields()
        {
            try
            {
                AddLamp(2, "下灯条");
                AddLamp(1, "背后灯条");
                lampReadings[0] = new byte[] { 1, 14, 25, 50, 0, 1 };
                lampReadings[1] = new byte[] { 1, 5, 30, 100, 0, 1 };
                lampReadings[2] = new byte[] { 1, 1, 13, 50, 0, 1 };
                for (int i = 0; i < 3; i++)
                {
                    lampPicker.SelectedIndex = i;
                    ShowLamp();
                    if (lampBrightness.Value != new[]
                    {
                        25,
                        13,
                        30
                    }[i] || lampSpeed.Value != new[]
                    {
                        50,
                        50,
                        100
                    }[i] || baseBtn.IsEnabled)
                        throw new Exception("lamp selection " + i);
                }

                lampPicker.SelectedIndex = -1;
                if (baseBtn.IsEnabled || lampBrightness.IsEnabled)
                    throw new Exception("no selected area");
                lampPicker.SelectedIndex = 2;
                var sample = lampReadings[1];
                var result = EditLamp(sample, 81, 36);
                if (!result.SequenceEqual(new byte[] { 1, 5, 81, 36, 0, 1 }) || sample[2] != 30 || sample[3] != 100)
                    throw new Exception("changed unrelated lamp fields");
                if (EditableLamp(null) || EditableLamp(new byte[5]) || EditableLamp(new byte[] { 1, 4, 255, 60, 0, 1 }))
                    throw new Exception("unsafe lamp registers");
            }
            finally
            {
                ResetLamps();
            }

            if (lampBrightness.IsEnabled || lampSpeed.IsEnabled || lampReadings.Count != 0)
                throw new Exception("stale lamp data");
        }

        // Invoked only by --ui-test. Do not open USB, audio endpoints or user's presets.
        void TestMantello()
        {
            if (started || live || device.Connected || audio.Running || audio.Starting)
                throw new InvalidOperationException("Offline test only");
            TestLampFields();
            var saved = Presets();
            string previous = currentPage;
            var root = (FrameworkElement)Content;
            try
            {
                OpenRailColor(0);
                root.Measure(new Size(1360, 900));
                root.Arrange(new Rect(0, 0, 1360, 900));
                root.UpdateLayout();
                model.TestProduct();
                if (model.HasMesh)
                    throw new Exception("Front view built unused 3D scene");
                int enter = keyboard.Keys.ToList().FindIndex(k => k.Label == "ENTER");
                var before = keyboard.Keys.Select(k => k.Paint).ToArray();
                model.Pick(enter);
                SetZoneColor(Tone("50C7FF"));
                if (!PaintingKey || keyboard.Keys[enter].Paint != Tone("50C7FF") || keyboard.Keys.Where((k, i) => i != enter && k.Paint != before[i]).Any())
                    throw new Exception("Single key isolation");
                EndSingle();
                model.PickRegion(1);
                if (zone != Zone.Front || PaintingKey || panelArt.Pixels.Length != 98 * 4)
                    throw new Exception("Front matrix");
                model.PickRegion(2);
                if (zone != Zone.Rear || lineArt.Pixels.Length != 12 || !model.HasMesh)
                    throw new Exception("Rear strip");
                OpenRailColor(0);
                Navigate("性能设置");
                ShowKeyMode(8);
                model.Pick(enter);
                root.UpdateLayout();
                if (keyOptions[firstKey.SelectedIndex] != keyboard.Keys[enter] || !travelDial.LoadedFace || travelDial.ActualWidth < 100)
                    throw new Exception("Target selection");
                travelType.SelectedIndex = 1;
                travelDial.FromPoint(new Point(travelDial.ActualWidth / 2, 8));
                if (travelDial.Maximum != 3200 || TravelValue(values[2]) != 1600)
                    throw new Exception("RT dial pointer");
                values[2].Text = "0.0005";
                if (travelDial.Value >= 0)
                    throw new Exception("Invalid precision");
                values[2].Text = "0.275";
                FocusTravel(2);
                if (travelDial.Value != 275)
                    throw new Exception("RT typed value");
                travelDial.Step(1, true);
                if (TravelValue(values[2]) != 276)
                    throw new Exception("RT fine adjustment");
                FocusTravel(3);
                travelDial.Step(1, true);
                if (TravelValue(values[3]) != 301 || TravelValue(values[2]) != 276)
                    throw new Exception("RT independent fields");
                FocusTravel(4);
                if (travelDial.Maximum != 1000 || rangeLines[4].Visibility != Visibility.Visible)
                    throw new Exception("Dead zone display");
                travelDial.Step(-1, true);
                if (TravelValue(values[4]) != 99 || TravelValue(values[5]) != 100)
                    throw new Exception("Dead zone independence");
                travelType.SelectedIndex = 0;
                if (travelFocus != 0 || travelDial.Value != 1500)
                    throw new Exception("Standard travel");
                travelType.SelectedIndex = 1;
                keySnapshot = new[]
                {
                    KeyProtocol.Travel(KeyProtocol.Header(43, 4, 8), true, 0, 700, 40, 25, 10, 20)
                };
                // 合成回包仅用于测试各键上限、死区与表单的联动。测试进程从不打开 HID。
                AuroraDevice.SetU16(keySnapshot[0], 23, 2750);
                DisplaySetting(keySnapshot);
                FocusTravel(2);
                if (travelDial.Maximum != 2720 || travelDial.Value != 40 || !draftLabel.Text.Contains("0.040"))
                    throw new Exception("RT limits from selected key");
                FocusTravel(1);
                if (travelDial.Minimum != 10 || travelDial.Maximum != 2730)
                    throw new Exception("initial travel range");
                model.Pick(0);
                if (keyOptions[firstKey.SelectedIndex].Code != 41 || keySnapshot != null || TravelValue(values[2]) != 300 || applyKeys.IsEnabled)
                    throw new Exception("Switch to Esc and discard stale draft");
                model.Pick(15);
                if (keyOptions[firstKey.SelectedIndex].Code != 43)
                    throw new Exception("Switch to Tab");
                ParkVisuals();
                if (travelDial.LoadedFace || timer.IsEnabled || model != null)
                    throw new Exception("RT idle resources");
                WakeVisuals();
                root.UpdateLayout();
                if (!travelDial.LoadedFace || model == null)
                    throw new Exception("RT restore");
                Navigate("音乐与点阵");
                if (travelDial.LoadedFace || audio.Running || audio.Starting || live)
                    throw new Exception("Passive music page");
                spectrum.Clear();
                for (int i = 0; i < 5; i++)
                {
                    var bands = new double[28];
                    for (int j = i * 28 / 5; j < (i + 1) * 28 / 5; j++)
                        bands[j] = .64;
                    spectrum.Update(i + 1, new AudioSnapshot(bands, .4, .4, false), 1, true);
                    for (int b = 0; b < 5; b++)
                        if ((spectrum.Band(b) > 0) != (i == b))
                            throw new Exception("Band " + b);
                }

                Navigate(ArtMode);
                for (int b = 0; b < 5; b++)
                    if (spectrum.Band(b) != 0)
                        throw new Exception("Stale spectrum");
            }
            finally
            {
                ShowKeyMode(8);
                firstKey.SelectedIndex = Array.FindIndex(keyOptions, k => k.Code == 4);
                EndSingle();
                LoadColors(saved);
                Navigate(previous);
            }
        }

        void TestPalette()
        {
            var before = keyboard.Keys.Select(k => k.Paint).ToArray();
            foreach (int w in new[]
            {
                298,
                492
            })
            {
                musicA.Measure(new Size(w, 117));
                musicA.Arrange(new Rect(0, 0, w, 117));
                musicA.PickAt(new Point(w - 10, 2));
                if (paint != Colors.Red || musicPrimary.Text != "#FF0000")
                    throw new Exception("hue strip red");
                musicA.PickAt(new Point(2, 2));
                if (paint != Colors.White)
                    throw new Exception("white corner");
                musicA.PickAt(new Point(w - 35, 115));
                if (paint != Colors.Black)
                    throw new Exception("black corner");
                musicA.PickAt(new Point(w - 35, 2));
                if (paint != Colors.Red)
                    throw new Exception("red corner");
            }

            musicSecondary.Text = "0000ff";
            CommitMusicHex(true);
            musicSecondary.Text = "invalid";
            CommitMusicHex(true);
            if (secondary != Colors.Blue || musicSecondary.Text != "#0000FF")
                throw new Exception("hex rollback");
            SwapPair(false);
            var stops = ((LinearGradientBrush)blendBar.Background).GradientStops;
            if (paint != Colors.Blue || secondary != Colors.Red || stops[0].Color != paint || stops[1].Color != secondary)
                throw new Exception("gradient swap");
            EditChannel(true);
            EditStudioColor(Colors.BlueViolet, true);
            if (EditingColor != Colors.BlueViolet || paint != Colors.Blue || !before.SequenceEqual(keyboard.Keys.Select(k => k.Paint)))
                throw new Exception("per-key colors changed");
            EditChannel(false);
            EditStudioColor(Colors.Gold, true);
            if (keyboard.Keys.First(k => k.Label == "A").Paint != Colors.Gold || keyboard.Keys.Any(k => k.Label != "A" && k.Paint == Colors.Gold))
                throw new Exception("primary selection");
        }

        void TestBackground()
        {
            WindowState = WindowState.Minimized;
            SyncBackgroundTimer();
            if (timer.IsEnabled)
                throw new Exception("idle timer");
            live = true;
            SyncBackgroundTimer();
            if (!timer.IsEnabled)
                throw new Exception("live timer restart");
            live = false;
            SyncBackgroundTimer();
            WindowState = WindowState.Normal;
            SyncBackgroundTimer();
            if (!timer.IsEnabled)
                throw new Exception("restore timer");
            var sample = new AudioSnapshot(Enumerable.Repeat(.05, 28).ToArray(), .12, .1, false);
            foreach (var zone in new[]
            {
                new LightingArea(1, 1, 4, 98),
                new LightingArea(2, 1, 1, 12)
            })
            {
                foreach (var mode in new[]
                {
                    "静态",
                    "波浪",
                    "五频跃动",
                    ArtMode
                })
                {
                    var actual = OutputFrame(zone, sample, 1, .35, mode, 0, false);
                    var expected = mode == ArtMode ? FindArt(zone.Rows, zone.Cols).Render(stripBrightness.Value / 100, stripReverse.IsChecked == true, stripFlip.IsChecked == true) : MatrixView.BuildFrame(zone.Rows, zone.Cols, sample, paint, secondary, 1, stripBrightness.Value / 100, effectTime, beatPulse, mode, 0, stripReverse.IsChecked == true, stripFlip.IsChecked == true, false, .35);
                    if (!actual.SequenceEqual(expected))
                        throw new Exception("background mismatch " + mode);
                }
            }

            outputPixels.Clear();
        }

        public void OfflineUiTest()
        {
            try
            {
                TestBackground();
                TestMantello();
                TestParkedVisuals();
                TestAppearance();
                TestOverview();
                TestColorRail();
                Navigate(GuidePage);
                var saved = Presets();
                for (int i = 0; i < 6; i++)
                {
                    ChooseTour(i);
                    TourFrame(2);
                    if (!pages.ContainsKey(targets[i]) || !saved.SequenceEqual(Presets()))
                        throw new Exception("guide isolation");
                }

                var layoutRoot = (FrameworkElement)Content;
                layoutRoot.Measure(new Size(964, 680));
                layoutRoot.Arrange(new Rect(0, 0, 964, 680));
                layoutRoot.UpdateLayout();
                Navigate(Lab);
                foreach (int h in new[]
                {
                    754,
                    760,
                    766,
                    760
                })
                {
                    layoutRoot.Measure(new Size(1060, h));
                    layoutRoot.Arrange(new Rect(0, 0, 1060, h));
                    layoutRoot.UpdateLayout();
                    if (Math.Abs(stage3D.Height - Math.Max(206, Math.Min(343, pageHost.ActualWidth * .30))) > .01)
                        throw new Exception("3D viewport must not depend on scrollbars");
                }

                Navigate("灯光工作室");
                layoutRoot.UpdateLayout();
                model.View(0, 83, 1);
                int picked = model.HitKey(new Point(model.ActualWidth / 2, model.ActualHeight / 2));
                if (picked < 0 || keyboard.Keys[picked].Y != 2)
                    throw new Exception("3d hit " + picked + " at " + model.RenderSize + " child " + ((FrameworkElement)model.Children[0]).RenderSize);
                model.Pick(picked);
                if (!keyboard.Keys[picked].Selected || keyboard.Keys.Count(k => k.Selected) != 1)
                    throw new Exception("3d selection");
                var beforeMode = effect;
                foreach (string mode in EffectEngine.Names.Where(EffectEngine.IsAudio))
                {
                    ChooseEffect(mode);
                    if ((string)musicPicker.SelectedItem != mode || musicPicker.Items.Cast<string>().Count(x => x == mode) != 1)
                        throw new Exception("music selection: " + mode);
                }

                ChooseEffect(beforeMode);
                TestCheck();
                TestKeyUI();
                TestIntro();
                TestArt();
                TestLightingMenu();
                TestZoneColors();
                TestLab();
                var craft = LoadSponsorImage("AuroraLite.DARKMAMIA");
                if (craft.PixelWidth != 1449 || craft.PixelHeight != 506)
                    throw new Exception("DARKMAMIA dimensions");
                var sponsor = LoadSponsorImage();
                if (sponsor.PixelWidth != 1182 || sponsor.PixelHeight != 1772)
                    throw new Exception("Sponsor image dimensions");
                keyboard.Select(k => k.Label == "A");
                SetPaint(Colors.Lime, true);
                if (keyboard.Keys.First(k => k.Label == "A").Paint != Colors.Lime || keyboard.Keys.Where(k => k.Label != "A").Any(k => k.Paint == Colors.Lime))
                    throw new Exception("single key edit");
                ChooseEffect("渐变");
                SetPaint(Colors.Blue, true);
                if (effect != "渐变")
                    throw new Exception("effect edit");
                Navigate("音乐与点阵");
                TestPalette();
                stripMode.SelectedIndex = 3;
                matrix.Rows = 1;
                matrix.Cols = 96;
                matrix.Frame = MatrixView.BuildFrame(1, 96, AudioSnapshot.Silence, paint, secondary, 1, 1, 1, 0, "渐变", 0, false, false);
                if (matrix.Frame.Length != 96)
                    throw new Exception("strip UI");
                foreach (var n in pages.Keys.ToArray())
                {
                    Navigate(n);
                    if ((n == OverviewPage ? model != null : model == null || model.Parent != (n == Lab ? stage3D : n == GuidePage ? tourStage : miniStage)) || pages.Count(p => p.Value.Visibility == Visibility.Visible) != 1)
                        throw new Exception("navigation");
                }

                if (EffectEngine.Names.Length != effects.Count || musicCards.Count != EffectEngine.MusicPresets.Length)
                    throw new Exception("effect buttons");
                foreach (var name in EffectEngine.MusicPresets)
                {
                    ChooseEffect(name);
                    if (effect != name || !stripMode.Items.Contains(name) || musicCards[name].BorderBrush != ThemeLight)
                        throw new Exception("music preset UI " + name);
                }
            }
            finally
            {
                timer.Stop();
                tray.Dispose();
            }
        }

        public void RenderPreview(string path, string page = null)
        {
            int dpi = 96;
            if (page != null && (page.EndsWith("@125") || page.EndsWith("@150")))
            {
                dpi = page.EndsWith("@125") ? 120 : 144;
                page = page.Substring(0, page.Length - 4);
            }

            if (page != null && page.StartsWith("overview"))
            {
                Navigate(OverviewPage);
                PrepareOverviewPreview(page);
                if (page == "overviewhistory")
                    ShowExampleHistory();
            }
            else if (page != null && page.StartsWith("tour"))
            {
                Navigate(GuidePage);
                ChooseTour(page == "tourstrip" ? 3 : page == "tourkeys" ? 5 : 0);
                startTour = 0;
                tourPlaying = true;
            }
            else
                Navigate("灯光工作室");
            if (page != null && page.StartsWith("lab"))
            {
                Navigate(Lab);
                Demo(true);
                if (page == "labheart")
                    LabEffect("对称心跳");
                if (page == "labice")
                    PickPair(1);
                if (page == "labfront")
                    model.View(0, 10, 1);
                if (page == "labrear")
                    model.View(180, 17, 1);
                if (page == "labtop")
                    model.View(0, 83, 1);
                int steps = page == "labtail" ? 123 : page == "labsilent" ? 490 : 106;
                for (int j = 0; j < steps; j++)
                {
                    StepDemo();
                    if (j % 3 == 0 || j == steps - 1)
                        DrawLab(j * .02, 0, AudioSnapshot.Silence, "静态", false);
                }
            }
            else if (page == "art" || page == "artsolid" || page == "artmain" || page == "artsmall" || page == "artline" || page == "clock" || page == "pages")
            {
                Navigate(ArtMode);
                if (page == "artsolid")
                {
                    SelectZone(Zone.Front);
                    panelArt.Solid(paint);
                    RefreshArt();
                }

                if (page == "clock")
                    ChangeMotion(6);
                if (page == "pages")
                {
                    caption.Text = "MANTELLO | GG | ♥";
                    ChangeMotion(5);
                }

                if (page == "artline")
                {
                    OpenRailColor(3);
                    SetZoneColor(MusicHex("#855CFF"));
                }

                if (page == "artmain")
                    OpenRailColor(0);
            }
            else if (page == "performance" || page == "perfsmall" || page == "dks" || page == "rt")
            {
                Navigate("性能设置");
                ShowKeyMode(page == "dks" ? 1 : page == "performance" ? 6 : 8);
                if (page == "rt")
                {
                    travelType.SelectedIndex = 1;
                    SelectTriggerKey(keyboard.Keys.ToList().FindIndex(k => k.Label == "ENTER"));
                }
            }
            else if (page == "device")
                Navigate("设备与日志");
            else if (page == "audio" || page == "compact")
            {
                Navigate("音乐与点阵");
                matrix.Rows = 4;
                matrix.Cols = 98;
                matrix.Height = 82;
                ChooseEffect("五频跃动");
                matrix.Mode = "五频跃动";
                var sample = new AudioSnapshot(Enumerable.Range(0, 28).Select(i => new[] { .55, .13, .75, .34, .09 }[Math.Min(4, ((i + 1) * 5 - 1) / 28)]).ToArray(), .49, .55, false, .1, .22);
                spectrum.Update(1, sample, 1, true);
                statusAudio.Text = "离线频谱示例 · 未采集音频";
                matrix.Frame = MatrixView.BuildFrame(4, 98, sample, paint, secondary, 1, 1, 2, 0, "五频跃动", 0, false, false, false, .35);
                pixelOutput.Text = "离线示例 · 四排点阵";
            }

            if (page == "check" || page == "checksmall")
            {
                Navigate(CheckPage);
                for (int i = 0; i < 67; i++)
                    keyboard.Keys[i].Slot = i;
                BeginCheck(true);
                for (int i = 0; i < 67; i++)
                    if ("WASD".Contains(keyboard.Keys[i].Label))
                    {
                        ObserveSample(i, 625, 1);
                        ObserveSample(i, 1275, 1);
                        if (keyboard.Keys[i].Label != "D")
                            ObserveSample(i, 0, 0);
                    }

                RefreshCheck();
                checkText.Text = "离线演示    /    示例数据，不代表实机读数";
            }

            if (page == "ice")
            {
                OpenRailColor(0);
                SetZoneColor(Tone("32BBFF"));
                SetZoneColor(ZoneColor, true);
            }

            if (page == "single")
            {
                OpenRailColor(0);
                SelectPaintKey(keyboard.Keys.ToList().FindIndex(k => k.Label == "ENTER"));
                SetZoneColor(Tone("50C7FF"));
            }

            if (page == "colors" || page == "colorsmall")
                nav[ArtMode].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (page != null && page.StartsWith("intro-"))
            {
                PlayIntro(false);
                intro.SetValue(CapeIntro.TimeProperty, double.Parse(page.Substring(6), CultureInfo.InvariantCulture));
            }

            bool sponsor = page == "sponsor", shortcuts = page == "shortcuts";
            var root = shortcuts ? ShortcutGuide(() =>
            {
            }) : sponsor ? SponsorPanel(() =>
            {
            }) : (FrameworkElement)Content;
            if (sponsor || shortcuts)
            {
                System.Windows.Documents.TextElement.SetFontFamily(root, FontFamily);
                System.Windows.Documents.TextElement.SetFontSize(root, FontSize);
            }

            if (page == "tourlook" || page == "tourlooksmall")
            {
                ApplyAppearance(new Look { Theme = 1 });
                OpenAppearance();
            }

            if (!sponsor && currentPage != Lab && currentPage != OverviewPage)
            {
                if (currentPage == ArtMode)
                    PreviewArt();
                DrawLab(1, 0, AudioSnapshot.Silence, stripMode.SelectedIndex == 0 ? effect : (string)stripMode.SelectedItem, false);
            }

            bool compact = page == "colorsmall" || page == "overviewsmall" || page == "tourlooksmall" || page == "toursmall" || page == "checksmall" || page == "perfsmall" || page == "labsmall" || page == "artsmall" || page == "compact" || page == "compactstudio";
            int width = shortcuts ? 720 : sponsor ? 632 : compact ? 964 : 1360, height = shortcuts ? 575 : sponsor ? 866 : compact ? 680 : 900;
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((width * dpi + 95) / 96, (height * dpi + 95) / 96, dpi, dpi, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var file = File.Create(path))
                png.Save(file);
            timer.Stop();
            tray.Dispose();
        }

        public void OfflineCloseTest(string path)
        {
            // A hidden window plus simulated in-flight work, no HID, no visible desktop interaction.
            var frame = new DispatcherFrame();
            var sw = Stopwatch.StartNew();
            bool done = false;
            Closed += (sender, args) =>
            {
                done = true;
                frame.Continue = false;
            };
            busy = true;
            var release = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(800)
            };
            release.Tick += (sender, args) =>
            {
                busy = false;
                release.Stop();
            };
            release.Start();
            var timeout = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(5)
            };
            timeout.Tick += (sender, args) =>
            {
                frame.Continue = false;
                timeout.Stop();
            };
            timeout.Start();
            quitting = true;
            OnClosing(this, new System.ComponentModel.CancelEventArgs());
            long immediate = sw.ElapsedMilliseconds;
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            release.Stop();
            if (!done || immediate > 150)
                throw new Exception("close regression: " + immediate);
            File.WriteAllLines(path, new[] { "Close handler synchronous time: " + immediate + " ms", "Cleanup finished: " + sw.ElapsedMilliseconds + " ms", "Simulated pending work: 800 ms", "Hidden window: passed" });
        }
    }
}
