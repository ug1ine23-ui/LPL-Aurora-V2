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
    // 方案文件以固定行号保存。新增字段应追加到末尾，并为旧版本保留缺省值。
    internal sealed partial class MainWindow
    {
        void SavePreset()
        {
            var dlg = new SaveFileDialog
            {
                Filter = "MANTELLO 配色|*.aurora",
                FileName = "配色.aurora"
            };
            if (dlg.ShowDialog() != true)
                return;
            try
            {
                var saved = Presets();
                if (currentPage == Lab && demo)
                {
                    saved[1] = sampleMode;
                    saved[7] = "0";
                }

                File.WriteAllLines(dlg.FileName, saved);
                RememberPreset(dlg.FileName, saved);
                PresetMessage("已保存完整灯效方案。");
            }
            catch (Exception e)
            {
                PresetMessage(e.Message);
            }
        }

        void PresetMessage(string message)
        {
            Log(message);
            if (currentPage == ArtMode)
                artState.Text = message;
            if (currentPage == Lab)
            {
                labMessage = message;
                messageUntil = clock.Elapsed.TotalSeconds + 3;
            }
        }

        string[] Presets()
        {
            return new[]
            {
                "AURORA-LITE-6",
                effect,
                brightness.Value.ToString(CultureInfo.InvariantCulture),
                speed.Value.ToString(CultureInfo.InvariantCulture),
                ColorMath.Hex(paint),
                ColorMath.Hex(secondary),
                direction.SelectedIndex.ToString(),
                stripMode.SelectedIndex.ToString(),
                stripBrightness.Value.ToString(CultureInfo.InvariantCulture),
                stripReverse.IsChecked == true ? "1" : "0",
                stripFlip.IsChecked == true ? "1" : "0",
                gain.Value.ToString(CultureInfo.InvariantCulture),
                String.Join(",", wireMappings.OrderBy(x => x.Key).Select(x => x.Key + ":" + x.Value)),
                panelArt.Pack(),
                lineArt.Pack(),
                (zone == Zone.Rear ? "1" : "0"),
                matrix.Rows + "x" + matrix.Cols
            }.Concat(keyboard.Keys.Select(k => ColorMath.Hex(k.Paint))).Concat(new[] { depthSlider.Value.ToString("R", CultureInfo.InvariantCulture), releaseSlider.Value.ToString("R", CultureInfo.InvariantCulture), ledFloor.Value.ToString("R", CultureInfo.InvariantCulture) }).ToArray();
        }

        static double ParseRange(string s, double min, double max)
        {
            double v = Double.Parse(s, CultureInfo.InvariantCulture);
            if (Double.IsNaN(v) || Double.IsInfinity(v) || v < min || v > max)
                throw new FormatException();
            return v;
        }

        void LoadPreset()
        {
            var dlg = new OpenFileDialog
            {
                Filter = "MANTELLO 配色|*.aurora"
            };
            if (dlg.ShowDialog() != true)
                return;
            try
            {
                if (new FileInfo(dlg.FileName).Length > 65536)
                    throw new FormatException("方案过大");
                LoadColors(File.ReadAllLines(dlg.FileName));
                RememberPreset(dlg.FileName, Presets());
                PresetMessage("已加载方案。");
            }
            catch (Exception e)
            {
                PresetMessage("加载失败：" + e.Message);
            }
        }

        void ApplyPreset(string[] p)
        {
            double depth = 72, release = 140, floor = 35;
            if (p.Length == keyboard.Keys.Count + 20 && p[0] == "AURORA-LITE-6")
            {
                depth = ParseRange(p[p.Length - 3], 0, 100);
                release = ParseRange(p[p.Length - 2], 65, 350);
                floor = ParseRange(p[p.Length - 1], 0, 50);
                p = p.Take(p.Length - 3).ToArray();
                p[0] = "AURORA-LITE-5";
            }

            bool v4 = p.Length == keyboard.Keys.Count + 17 && (p[0] == "AURORA-LITE-4" || p[0] == "AURORA-LITE-5");
            bool v3 = v4 || p.Length == keyboard.Keys.Count + 13 && p[0] == "AURORA-LITE-3";
            bool v2 = v3 || p.Length == keyboard.Keys.Count + 12 && p[0] == "AURORA-LITE-2";
            bool v1 = p.Length == keyboard.Keys.Count + 4 && p[0] == "AURORA-LITE-1";
            if ((!v2 && !v1) || !effects.ContainsKey(p[1]))
                throw new FormatException("文件格式不匹配。");
            var colors = p.Skip(v4 ? 17 : v3 ? 13 : v2 ? 12 : 4).Select(x => (Color)ColorConverter.ConvertFromString(x)).ToList();
            double b = ParseRange(p[2], 0, 100), speedValue = ParseRange(p[3], 0, 100);
            Color main = v2 ? (Color)ColorConverter.ConvertFromString(p[4]) : colors[0], second = v2 ? (Color)ColorConverter.ConvertFromString(p[5]) : secondary;
            int dir = v2 ? (int)ParseRange(p[6], 0, 3) : 0, strip = v2 ? (int)ParseRange(p[7], 0, stripMode.Items.Count - 1) : 0;
            double sb = v2 ? ParseRange(p[8], 0, 100) : 100, ag = v2 ? ParseRange(p[11], .2, 3) : 1;
            var loadedMappings = new Dictionary<byte, int>();
            if (v3 && !String.IsNullOrWhiteSpace(p[12]))
                foreach (var kv in p[12].Split(','))
                {
                    var parts = kv.Split(':');
                    byte id;
                    int order;
                    if (parts.Length != 2 || !byte.TryParse(parts[0], out id) || id < 1 || id > 5 || !int.TryParse(parts[1], out order) || order < 0 || order > 3 || loadedMappings.ContainsKey(id))
                        throw new FormatException("区域映射记录无效");
                    loadedMappings.Add(id, order);
                }

            if (v4)
            {
                var panel = StripArt.Unpack(p[13], 4, 98);
                var line = StripArt.Unpack(p[14], 1, 12);
                if (p[15] != "0" && p[15] != "1")
                    throw new FormatException("灯区无效");
                var target = matrixAreas.Items.OfType<LightingArea>().FirstOrDefault(x => x.Rows + "x" + x.Cols == p[16]);
                if ((string)stripMode.Items[strip] == ArtMode && device.Connected && (target == null || live && matrixAreas.SelectedItem != target))
                    throw new FormatException("灯区不匹配，请停止输出并检查连接");
                if (!live && target != null)
                    matrixAreas.SelectedItem = target;
                if (!live && (string)stripMode.Items[strip] == ArtMode)
                {
                    stripEnabled.IsChecked = true;
                    allAreas.IsChecked = true;
                }

                previewPanel = previewLine = null;
                panelArt = panel;
                lineArt = line;
                SelectZone(p[15] == "1" ? Zone.Rear : Zone.Front);
            }

            if (v3)
            {
                wireMappings.Clear();
                areaHashes.Clear();
                foreach (var item in loadedMappings)
                    wireMappings.Add(item.Key, item.Value);
                var area = matrixAreas.SelectedItem as LightingArea;
                int order = 0;
                if (area != null)
                    wireMappings.TryGetValue(area.Index, out order);
                loadingWire = true;
                wireOrder.SelectedIndex = order;
                loadingWire = false;
            }

            for (int i = 0; i < colors.Count; i++)
                keyboard.Keys[i].Paint = colors[i];
            SetPaint(main, true, false);
            ChangeSecondary(second);
            RefreshPalette();
            brightness.Value = b;
            speed.Value = speedValue;
            direction.SelectedIndex = dir;
            stripMode.SelectedIndex = strip;
            stripBrightness.Value = sb;
            stripReverse.IsChecked = v2 && p[9] == "1";
            stripFlip.IsChecked = v2 && p[10] == "1";
            gain.Value = ag;
            depthSlider.Value = depth;
            releaseSlider.Value = release;
            ledFloor.Value = floor;
            ChooseEffect(p[1]);
            ShowZones();
            UpdateArtState();
            if (currentPage == Lab)
                LabControls();
            ResumeOverview();
        }
    }
}
