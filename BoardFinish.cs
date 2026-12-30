using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Controls;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 外观偏好独立于 USB 识别、键位、灯效方案与自启文件。
        readonly List<Button> finishButtons = new List<Button>();
        int blackFinish;
        bool loadingFinish;
        static string FinishPath
        {
            get { return Path.Combine(Path.GetDirectoryName(LookPath), "board-finish.dat"); }
        }

        Button FinishButton()
        {
            var b = Button("切换银白", () => overview.ChooseFinish(
                overview.CapStyle == OverviewCanvas.Silver ? blackFinish : OverviewCanvas.Silver));
            b.ToolTip = "切换预览机身与键帽，不改变灯光和设备连接";
            finishButtons.Add(b);
            return b;
        }

        void OnFinishChanged(int index)
        {
            RefreshBadge();
            bool silver = index == OverviewCanvas.Silver;
            if (!silver) blackFinish = index;
            foreach (var button in finishButtons)
                button.Content = silver ? "切换黑色" : "切换银白";
            if (model != null && !visualsParked && currentPage != OverviewPage)
                model.ChangeFinish(index);
            if (!started || loadingFinish) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FinishPath));
                File.WriteAllBytes(FinishPath, new byte[] { (byte)index, (byte)blackFinish });
            }
            catch (IOException) { Log("本次外观已切换，无法保存外观偏好。"); }
            catch (UnauthorizedAccessException) { Log("没有权限保存键盘外观。"); }
        }

        void LoadFinish()
        {
            if (overview == null || !File.Exists(FinishPath)) return;
            loadingFinish = true;
            try
            {
                using (var f = File.OpenRead(FinishPath))
                {
                    if (f.Length != 2) return;
                    int index = f.ReadByte(), black = f.ReadByte();
                    if (black >= 0 && black < OverviewCanvas.Silver)
                        blackFinish = black;
                    overview.ChooseFinish(index);
                }
            }
            catch (IOException) { Log("未能读取键盘外观。"); }
            catch (UnauthorizedAccessException) { Log("没有权限读取键盘外观。"); }
            finally { loadingFinish = false; }
        }
    }
}
