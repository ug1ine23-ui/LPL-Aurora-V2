using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // The focus on the colour page is deliberately separate from both the multi-key
        // selection in the advanced editor and the target of a trigger write.
        int soloPaint = -1;
        Button leaveSingle;
        bool PaintingKey
        {
            get
            {
                return zone == Zone.Main && !zoneSecond && soloPaint >= 0;
            }
        }

        void UpdateFocusRings()
        {
            if (model == null)
                return;
            if (currentPage == "性能设置" && firstKey != null && firstKey.SelectedIndex >= 0)
            {
                if (GroupTravel)
                {
                    model.MarkKeys(TravelTargets().Select(k => keyboard.Keys.IndexOf(k)).ToArray());
                    return;
                }
                int x = keyboard.Keys.IndexOf(keyOptions[firstKey.SelectedIndex]);
                if (PairMode && secondKey != null && secondKey.SelectedIndex >= 0)
                    model.MarkKeys(new[] { x, keyboard.Keys.IndexOf(keyOptions[secondKey.SelectedIndex]) });
                else
                    model.MarkKeys(new[] { x });
            }
            else if (currentPage == "灯光工作室")
            {
                // 全选由计数标明，不给 67 个键都套白框。
                var marked = Enumerable.Range(0, keyboard.Keys.Count).Where(i => keyboard.Keys[i].Selected).ToArray();
                model.MarkKeys(marked.Length == keyboard.Keys.Count ? new int[0] : marked);
            }
            else if (currentPage == ArtMode && PaintingKey)
                model.MarkKeys(new[] { soloPaint });
            else
                model.MarkKeys(new int[0]);
        }

        void SelectPaintKey(int index)
        {
            if (busy || closing || index < 0 || index >= keyboard.Keys.Count)
                return;
            if (zone != Zone.Main)
                SelectZone(Zone.Main);
            soloPaint = soloPaint == index ? -1 : index;
            zoneSecond = false;
            boardDragging = false;
            ShowZones();
            UpdateFocusRings();
            colorScroll.ScrollToTop();
        }

        void EndSingle()
        {
            soloPaint = -1;
            zoneSecond = false;
            boardDragging = false;
            ShowZones();
            UpdateFocusRings();
        }

        void SetSingle(Color color, bool dragging)
        {
            if (effect != "静态")
                ChooseEffect("静态");
            var key = keyboard.Keys[soloPaint];
            key.Paint = color;
            key.Preview = ColorMath.Multiply(color, brightness.Value / 100);
            lastHash = 0;
            labNext = 0;
            modelDirty = true;
            keyboard.RefreshLights();
            ShowZones(!dragging);
        }

        void SelectTriggerKey(int index)
        {
            if (busy || closing || keyWriting || index < 0 || index >= keyboard.Keys.Count)
                return;
            int n = Array.IndexOf(keyOptions, keyboard.Keys[index]);
            if (n < 0)
            {
                keyState.Text = "该功能键由固件管理，请选择标准按键。";
                return;
            }

            if (GroupTravel)
            {
                loadingTravel = true;
                try { firstKey.SelectedIndex = n; }
                finally { loadingTravel = false; }
                suggestion = null;
                travelScope.SelectedIndex = 0;
                return;
            }
            bool second = PairMode && Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
            var target = second ? secondKey : firstKey;
            if (target != null)
                target.SelectedIndex = n;
            UpdateFocusRings();
        }
    }
}
