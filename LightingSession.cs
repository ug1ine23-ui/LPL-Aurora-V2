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
    // 连接后建立按键映射。实时输出按灯区保存原值，停止时按本次会话恢复。
    internal sealed partial class MainWindow
    {
        // 重连只做握手和读取，用户主动断开的操作由连接按钮单独处理。
        readonly SpaceLighting spaceLighting = new SpaceLighting();
        int spaceLampReport;
        bool skipLampQuery, receivedFirstLighting;
        async Task Connect()
        {
            if (device.Connected)
                return;
            TargetChanged();
            await device.Connect();
            Log(AuroraDevice.DescribeLighting(0, device.OriginalLighting));
            if (device.StrictProfile)
                spaceLampReport = device.VerifiedLamps;
            else
            {
                await device.ReadLayout();
                try
                {
                    device.ConnectionStage = "读取灯区";
                    await device.ReadAreas();
                }
                catch (Exception ex)
                {
                    Log("装饰区域识别失败：" + ex.Message);
                    device.Areas.Clear();
                }

                if (!device.Connected)
                {
                    await device.Connect();
                    await device.ReadLayout();
                }

                spaceLampReport = 0;
                if (!skipLampQuery)
                {
                    try
                    {
                        device.ConnectionStage = "读取空格灯位";
                        spaceLampReport = await device.ReadSpaceLamps();
                    }
                    catch (Exception ex)
                    {
                        skipLampQuery = true;
                        Log("未读到空格灯位，暂按单灯输出。" + ex.Message);
                    }

                    if (!device.Connected)
                    {
                        await device.Connect();
                        await device.ReadLayout();
                    }
                }

                if (device.StrictProfile)
                    throw new ConnectionIssue("CHANGED", "设备已更换", "请重新识别键盘。");
            }

            LoadVerifiedControls();
        }

        void LoadVerifiedControls()
        {
            device.ConnectionStage = "匹配物理键位";
            mapped = KeyboardModel.Map(keyboard.Keys, device.KeyCodes, device.Styles);
            spaceLighting.Configure(keyboard.Keys, device.KeyCodes, device.Styles, spaceLampReport);
            Log("空格灯位 · 设备报告 " + (spaceLampReport == 0 ? "未知" : spaceLampReport.ToString()) + " · 映射 " + spaceLighting.Count + " 个灯位" + (spaceLampReport > spaceLighting.Count ? "（位置未通过校验）" : ""));
            RefreshMatrixAreas();
            if (!receivedFirstLighting && !unopenedLogin && !backgroundLogin && !resumeLights && lastSession == null && brightness.Value == 100 && speed.Value == 50 && EditableLamp(device.OriginalLighting))
            {
                brightness.Value = device.OriginalLighting[2];
                speed.Value = device.OriginalLighting[3];
            }

            device.ConnectionStage = "已匹配 " + mapped + " / " + keyboard.Keys.Count + " 个键位";
            detail.Text = "AURORA65-V2 · VID 1CA6 / PID " + device.Pid + " · 固件 " + device.Firmware + " · 协议 " + device.Protocol;
            if (device.RequestedProduct != 0 || device.AutoBindSeven) device.SaveBinding(true);
            if (device.SilverSeven()) detail.Text += " · 银翼七模式";
            if (device.Bound) detail.Text += " · 已绑定";
            receivedFirstLighting = true;
            if (!device.StrictProfile) SaveLightingDiagnostics();
            TargetChanged();
            QueueRead();
            Log("已匹配 " + mapped + " / " + keyboard.Keys.Count + " 个物理键位。");
            outputStatus.Text = mapped >= 60 ? "已连接，等待开启实时输出。" : "映射不足，实时输出已锁定。";
        }

        async Task ToggleLive()
        {
            if (live)
            {
                await StopAndRestore();
                return;
            }

            if (!device.Connected || mapped < 60)
            {
                Log("真实键位映射不足，不能启动输出。");
                return;
            }

            // 实时预览结束时，要恢复的是启动预览前的设备值。连接后用户可能已经用快捷键换过灯效。
            var current = await device.ReadLighting(0);
            if (closing || !device.Connected)
                return;
            lampReadings[0] = device.OriginalLighting = current;
            await PrepareArea();
            if (closing)
                return;
            device.ResumeFrames();
            outputConfirmed = false;
            live = true;
            SyncBackgroundTimer();
            cadence.Reset();
            lastHash = 0;
            lastSend = 0;
            lastMatrixSend = 0;
            outputStatus.Text = activeMatrix == null ? "正在输出主键盘 RGB 帧。" : "正在输出主键盘与装饰区域。";
            Log("实时输出启动 · 自适应刷新，不写固件。");
        }

        List<LightingArea> OutputTargets(LightingArea chosen)
        {
            bool all = allAreas.IsChecked == true;
            string mode = stripMode.SelectedItem as string;
            if (mode == ArtMode)
            {
                var front = StripZones.Resolve(device.Areas, panelArt);
                var rear = StripZones.Resolve(device.Areas, lineArt);
                if (chosen == null || (chosen != front && chosen != rear))
                    throw new InvalidOperationException("所选灯条尺寸或编号无法确认，已中止手绘输出。");
                if (all && front != null && rear != null)
                    return new List<LightingArea> { front, rear };
            }
            else if (all && mode != "位置校验")
                return device.Areas.Where(area => area.Index > 0).ToList();

            return new List<LightingArea> { chosen };
        }

        async Task PrepareArea()
        {
            var chosen = matrixAreas.SelectedItem as LightingArea;
            if (activeMatrix != null || chosen == null || stripEnabled.IsChecked != true)
                return;
            var targets = OutputTargets(chosen);
            areaBackups.Clear();
            areaHashes.Clear();
            areaSentAt.Clear();
            areaCursor = 0;
            foreach (var area in targets)
            {
                var original = await device.ReadLighting(area.Index);
                areaBackups.Add(area.Index, original);
                lampReadings[area.Index] = original;
                Log(AuroraDevice.DescribeLighting(area.Index, original));
            }

            if (!device.StrictProfile) SaveLightingDiagnostics();
            activeMatrix = chosen;
            lastMatrixSend = 0;
            matrixStatus.Text = "实体装饰区域：" + String.Join(" / ", targets.Select(x => x.Index + " · " + x.Cols + "×" + x.Rows));
        }

        // 本地诊断仅记录灯光参数，不记录按键或音频。
        void SaveLightingDiagnostics()
        {
            if (device.OriginalLighting == null)
                return;
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AuroraLite");
                Directory.CreateDirectory(dir);
                var lines = new List<string>
                {
                    "AURORA65-V2 Firmware " + device.Firmware + " Protocol " + device.Protocol,
                    AuroraDevice.DescribeLighting(0, device.OriginalLighting)
                };
                lines.Add("Space lamps reported " + spaceLampReport + " mapped " + spaceLighting.Count);
                foreach (var area in device.Areas)
                {
                    lines.Add("Area " + area.Index + " count " + area.Count + " " + area.Rows + "x" + area.Cols);
                    byte[] data;
                    if (areaBackups.TryGetValue(area.Index, out data))
                        lines.Add(AuroraDevice.DescribeLighting(area.Index, data));
                }

                File.WriteAllLines(Path.Combine(dir, "device-lighting.txt"), lines);
            }
            catch (Exception ex)
            {
                Log("本地参数记录未保存：" + ex.Message);
            }
        }

        void RefreshMatrixAreas()
        {
            ResetLamps();
            matrixAreas.Items.Clear();
            foreach (var area in device.Areas.Where(a => a.Index > 0).OrderByDescending(a => a.Rows == 4 && a.Cols == 98).ThenByDescending(a => a.Size))
                matrixAreas.Items.Add(area);
            if (matrixAreas.Items.Count == 0)
                matrixAreas.Items.Add("未识别物理区域 · 软件预览");
            matrixAreas.SelectedIndex = 0;
            matrixStatus.Text = matrixAreas.SelectedItem is LightingArea ? "已识别：" + String.Join(" / ", device.Areas.Select(x => x.Kind + " " + x.Rows + "×" + x.Cols)) + "。选择后开启同步。" : "没有识别有效装饰区域，保留软件预览。";
        }

        async Task StopAndRestore()
        {
            if (!closing)
                RememberOutput();
            outputConfirmed = false;
            bool was = live;
            live = false;
            musicSyncActive = false;
            device.RequestFrameStop();
            while (sending)
                await Task.Delay(30);
            outputPixels.Clear();
            var backups = areaBackups.ToArray();
            activeMatrix = null;
            areaBackups.Clear();
            areaHashes.Clear();
            areaSentAt.Clear();
            if (was && device.Connected && device.OriginalLighting != null)
            {
                try
                {
                    foreach (var item in backups)
                    {
                        if (!device.SafeBase(item.Key, item.Value))
                        {
                            Log("灯区 " + item.Key + " 未写回未知预设，请用键盘快捷键切换灯效。");
                            continue;
                        }
                        bool okMatrix = await device.WriteLighting(item.Key, item.Value);
                        Log(okMatrix ? "装饰灯 " + item.Key + " 原设置已恢复。" : "装饰灯恢复未确认。");
                    }

                    bool ok = await device.WriteLighting(0, device.OriginalLighting);
                    Log(ok ? "原始灯光已恢复，回读一致。" : "原始灯光恢复回读不一致。");
                }
                catch (Exception e)
                {
                    Log("恢复未确认：" + e.Message + "；可用官方设置重新选择灯效。");
                }
            }

            if (outputStatus != null)
                outputStatus.Text = "实时输出已停止。";
            if (matrixStatus != null)
                matrixStatus.Text = "实体点阵输出已停止。";
        }
    }
}
