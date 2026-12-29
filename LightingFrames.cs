using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 隐藏后只保留输出和测试所需的时钟。恢复窗口时重置计时基准，避免动画跳帧。
        void SyncBackgroundTimer()
        {
            if (closing)
                return;
            if (visualsParked || WindowState == WindowState.Minimized)
            {
                if (!live && !testing)
                {
                    timer.Stop();
                    // 没有输出时停止纯预览的音频回环。
                    if (!busy && !backgroundLogin && (audio.Running || audio.Starting))
                        audio.StopAsync();
                }
                else if (!timer.IsEnabled)
                {
                    lastTick = clock.Elapsed.TotalSeconds;
                    timer.Interval = TimeSpan.FromMilliseconds(16);
                    timer.Start();
                }

                return;
            }

            lastTick = clock.Elapsed.TotalSeconds;
            labNext = nextMusicReadout = 0;
            modelDirty = true;
            timer.Interval = TimeSpan.FromMilliseconds(16);
            timer.Start();
        }

        // 异步发送确认结束后才能复用这些颜色缓冲区。
        readonly Color[] keyOutput = new Color[AuroraDevice.Slots];
        readonly bool[] mappedSlots = new bool[AuroraDevice.Slots];
        readonly Dictionary<int, Color[]> outputPixels = new Dictionary<int, Color[]>();
        Color[] OutputFrame(LightingArea zone, AudioSnapshot a, double g, double floor, string mode, int dir, bool react)
        {
            var art = mode == ArtMode ? FindArt(zone.Rows, zone.Cols) : null;
            if (mode == ArtMode && art == null)
                throw new InvalidOperationException("手绘画布尺寸与设备灯区不匹配。");
            double power = stripBrightness.Value / 100;
            bool flip = stripFlip.IsChecked == true, rev = stripReverse.IsChecked == true;
            Color[] buffer;
            if (!outputPixels.TryGetValue(zone.Size, out buffer))
            {
                if (zone.Size < 1 || zone.Size > 1500)
                    throw new ArgumentOutOfRangeException();
                buffer = new Color[zone.Size];
                outputPixels.Add(zone.Size, buffer);
            }

            if (art != null)
                return art.Render(power, rev, flip, buffer);
            return MatrixView.BuildFrame(zone.Rows, zone.Cols, a, paint, secondary, g, power, effectTime, beatPulse, mode == ArtMode ? effect : mode, dir, rev, flip, react, floor, buffer);
        }

        double nextMusicReadout;
        void UpdateMatrixPreview(double now, AudioSnapshot a, double g, double floor, string mode, int dir, bool react, bool listening)
        {
            matrix.Audio = a;
            matrix.Accent = paint;
            matrix.Secondary = secondary;
            matrix.Mode = mode;
            matrix.Gain = g;
            matrix.Power = stripBrightness.Value / 100;
            matrix.Time = effectTime;
            matrix.Pulse = beatPulse;
            matrix.Direction = dir;
            matrix.Reverse = stripReverse.IsChecked == true;
            matrix.Flip = stripFlip.IsChecked == true;
            var custom = mode == ArtMode ? FindArt(matrix.Rows, matrix.Cols) : null;
            // 即使已经停止输出，先前的异步写入也可能仍在读取缓冲。
            var buffer = sending ? null : matrix.Frame;
            matrix.Frame = custom != null
                ? custom.Render(matrix.Power, matrix.Reverse, matrix.Flip, buffer)
                : MatrixView.BuildFrame(matrix.Rows, matrix.Cols, a, paint, secondary, g, matrix.Power,
                    effectTime, beatPulse, mode == ArtMode ? effect : mode, dir,
                    matrix.Reverse, matrix.Flip, react, floor, buffer);
            if (currentPage != "音乐与点阵")
                return;
            spectrum.Update(now, a, g, listening);
            if (now < nextMusicReadout)
                return;
            nextMusicReadout = now + .12;
            int peak = 0, lit = 0;
            foreach (var c in matrix.Frame)
            {
                int value = ColorMath.Peak(c);
                peak = Math.Max(peak, value);
                if (value > 0)
                    lit++;
            }

            pixelOutput.Text = "RGB 帧峰值 " + (int)Math.Round(peak * 100.0 / 255) + "% · 非黑像素 " + lit + "/" + matrix.Frame.Length + "（软件输出）";
            bool starting = audio.Starting;
            var error = audio.Error;
            endpoints.IsEnabled = !listening && !starting;
            statusAudio.Text = error != null ? "音频异常：" + error : listening ? "● " + audio.EndpointLabel + " · 已采集 " + audio.SampleFrames.ToString("N0") + " 帧" + (a.Level < .005 ? " · 等待播放声音" : " · 有音频信号") : starting ? "正在连接播放设备…" : "音频采集已关闭";
            audioBtn.Content = listening || starting ? "停止试听" : "试听灯效";
            level.Text = (int)(a.Level * 100) + "%";
            lows.Value = a.Bass;
            mids.Value = a.Mid;
            highs.Value = Math.Max(a.Treble, a.Transient);
        }

        int UpdateKeyColors(double now, AudioSnapshot a, double g, int dir, bool react, double floor)
        {
            int hash = 17;
            double power = brightness.Value / 100;
            bool blend = effect != "静态" && transitionFrom != null && now - transitionAt < .23;
            double t = blend ? ColorMath.Clamp((now - transitionAt) / .23) : 0;
            double mix = t * t * (3 - 2 * t);
            for (int i = 0; i < keyboard.Keys.Count; i++)
            {
                var k = keyboard.Keys[i];
                var target = KeyFrame(k, effect, paint, secondary, effectTime, a, g, beatPulse, dir, power, react, floor);
                k.Preview = blend ? ColorMath.Lerp(transitionFrom[i], target, mix) : target;
                hash = ColorMath.MixRgb(hash, k.Preview);
            }

            return hash;
        }

        async void FrameTick(object sender, EventArgs e)
        {
            if (closing)
                return;
            bool hidden = visualsParked || WindowState == WindowState.Minimized;
            if (hidden && !live && !testing)
            {
                SyncBackgroundTimer();
                return;
            }

            bool listening = audio.Running;
            if ((intro != null || currentPage == OverviewPage && !audio.Starting) && !live && !testing && !listening)
            {
                lastTick = clock.Elapsed.TotalSeconds;
                if (timer.Interval.TotalMilliseconds != 100)
                    timer.Interval = TimeSpan.FromMilliseconds(100);
                return;
            }

            bool quiet = hidden && live && effect == "静态" && !listening && !audio.Starting && StaticStripOutput();
            bool idlePreview = !testing && clock.Elapsed.TotalSeconds > pulseUntil
                && !live && !listening && effect == "静态"
                && currentPage != Lab && currentPage != "音乐与点阵"
                && (currentPage != GuidePage || !tourPlaying || !IsActive)
                && (currentPage != ArtMode || CurrentArt.Motion == 0);
            double now = clock.Elapsed.TotalSeconds;
            int wait = quiet ? StaticDelay(now) : 0;
            var interval = TimeSpan.FromMilliseconds(quiet ? Math.Max(16, wait) : idlePreview ? 65 : 16);
            if (timer.Interval != interval)
                timer.Interval = interval;
            double dt = Math.Min(.1, Math.Max(0, now - lastTick));
            lastTick = now;
            if (quiet && (wait > 0 || sending))
                return;
            var raw = audio.Snapshot;
            var a = envelope.Advance(raw, dt);
            double g = gain.Value;
            double floor = ledFloor == null ? .35 : ledFloor.Value / 100;
            bool react = listening && reactAll != null && reactAll.IsChecked == true;
            bool rhythmic = listening && (EffectEngine.IsAudio(effect) || EffectEngine.IsAudio(stripMode.SelectedItem as string) || react);
            effectTime += dt * (.13 + speed.Value / 50) * (rhythmic ? (.65 + .85 * ColorMath.Clamp((a.Level * .5 + a.Bass * .35 + a.Treble * .15) * g)) : 1);
            if (!Object.ReferenceEquals(raw, lastAudio) && raw.Beat)
                beatPulse = 1;
            else
                beatPulse *= Math.Exp(-dt * 7);
            lastAudio = raw;
            int dir = direction.SelectedIndex;
            bool renderKeys = !hidden || (!sending && cadence.MainReady(now) && (!quiet || now - lastSend >= RefreshSeconds || lastHash == 0));
            int hash = renderKeys ? UpdateKeyColors(now, a, g, dir, react, floor) : 17;
            if (!hidden && currentPage == "灯光工作室" && hash != previewHash)
            {
                previewHash = hash;
                keyboard.RefreshLights();
            }

            string strip = stripMode.SelectedItem as string;
            string mode = strip == "跟随主键盘" || strip == null ? effect : strip;
            if ((!hidden && currentPage == ArtMode) || mode == ArtMode)
            {
                panelArt.Advance(dt);
                lineArt.Advance(dt);
                if (!hidden && currentPage == ArtMode)
                    PreviewArt();
            }

            if (!hidden && (currentPage == "音乐与点阵" || activeMatrix != null))
                UpdateMatrixPreview(now, a, g, floor, mode, dir, react, listening);
            if (!hidden && currentPage != OverviewPage)
                DrawLab(now, dt, a, mode, react);
            if (now - rateStart >= 1)
            {
                if (!hidden && rateStatus != null)
                    rateStatus.Text = live ? "传输实测 · 主键盘 " + rateMain + " 帧/秒 · 装饰区 " + rateArea + " 帧/秒" : "预览 · 未发送硬件数据";
                rateStart = now;
                rateMain = rateArea = 0;
            }

            if (live && !busy && (musicSyncActive || EffectEngine.IsAudio(effect) || activeMatrix != null && EffectEngine.IsAudio(mode)) && audio.Error != null)
            {
                Run(StopAndRestore);
                return;
            }

            if (testing || demo || !live || busy || sending || !device.Connected || mapped < 60)
                return;
            LightingArea sendArea = null;
            Color[] dots = null;
            int dotHash = 17;
            bool sendMain = renderKeys && cadence.MainReady(now) && (hash != lastHash || now - lastSend >= RefreshSeconds);
            if (activeMatrix != null && cadence.AreaReady(now) && (!quiet || areaBackups.Count > 1 || now - lastMatrixSend >= RefreshSeconds || areaSentAt.Count < areaBackups.Count))
            {
                var targets = device.Areas;
                for (int n = 0; n < targets.Count; n++)
                {
                    areaCursor %= targets.Count;
                    var candidate = targets[areaCursor++];
                    if (!areaBackups.ContainsKey(candidate.Index))
                        continue;
                    if (quiet && UntilArea(candidate.Index, now) > 0)
                        continue;
                    // 运行中也可能从其他灯效切到手绘。只向本次识别出的唯一同尺寸区域发送。
                    if (mode == ArtMode && StripZones.Resolve(targets, FindArt(candidate.Rows, candidate.Cols)) != candidate)
                        continue;
                    bool primary = candidate.Index == activeMatrix.Index;
                    bool usePreview = !hidden && primary && matrix.Rows == candidate.Rows && matrix.Cols == candidate.Cols;
                    var frame = usePreview ? matrix.Frame : OutputFrame(candidate, a, g, floor, mode, dir, react);
                    int order;
                    if (wireMappings.TryGetValue(candidate.Index, out order) && order != 0)
                        frame = PixelMapper.ToWire(frame, candidate.Rows, candidate.Cols, order);
                    int value = ColorMath.MixFrame(17, frame);
                    int old;
                    double sent;
                    if (areaHashes.TryGetValue(candidate.Index, out old) && value == old && areaSentAt.TryGetValue(candidate.Index, out sent) && now - sent < RefreshSeconds)
                        continue;
                    sendArea = candidate;
                    dots = frame;
                    dotHash = value;
                    break;
                }
            }

            if (sendArea == null && !sendMain)
                return;
            sending = true;
            try
            {
                if (sendMain)
                {
                    double begin = clock.Elapsed.TotalSeconds;
                    Array.Clear(keyOutput, 0, keyOutput.Length);
                    Array.Clear(mappedSlots, 0, mappedSlots.Length);
                    foreach (var k in keyboard.Keys)
                    {
                        if (k.Slot < 0)
                            continue;
                        keyOutput[k.Slot] = k.Preview;
                        mappedSlots[k.Slot] = true;
                    }

                    spaceLighting.Apply(keyOutput, mappedSlots);
                    await device.SendFrame(0, keyOutput, mappedSlots);
                    lastHash = hash;
                    lastSend = clock.Elapsed.TotalSeconds;
                    cadence.MainDone(lastSend, lastSend - begin);
                    rateMain++;
                }

                if (sendArea != null && activeMatrix != null && live)
                {
                    double begin = clock.Elapsed.TotalSeconds;
                    await device.SendFrame(sendArea.Index, dots);
                    areaHashes[sendArea.Index] = dotHash;
                    lastMatrixSend = clock.Elapsed.TotalSeconds;
                    areaSentAt[sendArea.Index] = lastMatrixSend;
                    cadence.AreaDone(lastMatrixSend, lastMatrixSend - begin);
                    rateArea++;
                }

                if (live && !outputConfirmed && lastSend > 0 && areaSentAt.Count == areaBackups.Count)
                {
                    outputConfirmed = true;
                    if (backgroundLogin)
                    {
                        backgroundLogin = false;
                        tray.Text = "MANTELLO · 已同步灯效";
                    }
                    else
                        RememberOutput();
                }
            }
            catch (Exception ex)
            {
                ConnectionLost(ex.Message);
            }
            finally
            {
                sending = false;
                if (quiet && live && visualsParked && !closing)
                    timer.Interval = TimeSpan.FromMilliseconds(Math.Max(16, StaticDelay(clock.Elapsed.TotalSeconds)));
            }
        }
    }
}
