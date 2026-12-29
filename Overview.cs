using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        const string OverviewPage = "结构总览";
        OverviewCanvas overview;
        FrameworkElement BuildOverview()
        {
            overview = new OverviewCanvas
            {
                Tint = FollowKeyboardColor,
                Apply = ApplyOverviewColor,
                Route = OpenFromOverview
            };
            var stage = new Viewbox
            {
                Stretch = Stretch.Uniform,
                Child = overview
            };
            return new Border
            {
                Background = B(Tone("9B101216")),
                BorderBrush = GlassEdge,
                BorderThickness = T(1),
                CornerRadius = new CornerRadius(11),
                ClipToBounds = true,
                Child = stage
            };
        }

        void SuspendOverview()
        {
            if (overview == null)
                return;
            overview.Suspend();
            if (!visualsParked)
                FollowKeyboardColor(paint);
        }

        StripArt previewPanel, previewLine;
        Color DisplayTint
        {
            get
            {
                return currentPage == OverviewPage && overview != null && overview.Ready ? overview.MainTint : paint;
            }
        }

        void ResumeOverview()
        {
            if (visualsParked || currentPage != OverviewPage || overview == null)
                return;
            bool art = (string)stripMode.SelectedItem == ArtMode;
            double light = brightness.Value / 100;
            overview.Resume(paint, art || (!live && previewPanel == panelArt) ? panelArt.Ink : paint, art || (!live && previewLine == lineArt) ? lineArt.Ink : paint, light, stripBrightness.Value / 100);
            FollowKeyboardColor(paint);
            if (appliedAccent.HasValue)
                overview.Accent(appliedAccent.Value);
        }

        bool transferringSelection;
        void SelectOverviewKeys(int[] selectedKeys)
        {
            if (selectedKeys.Length == 0)
                return;
            transferringSelection = true;
            try
            {
                keyboard.Select(k => Array.IndexOf(selectedKeys, keyboard.Keys.IndexOf(k)) >= 0);
            }
            finally
            {
                transferringSelection = false;
            }
        }

        void OpenFromOverview(int route)
        {
            switch (route)
            {
                case 0:
                    overview.TransferSelection(SelectOverviewKeys);
                    Navigate("灯光工作室");
                    break;
                case 1:
                    Navigate(CheckPage);
                    break;
                case 2:
                    Navigate("性能设置");
                    break;
                case 3:
                    SelectZone(Zone.Front);
                    Navigate(ArtMode);
                    break;
            }
        }

        // Swatches are local until the user explicitly applies a color.
        // Use the same editors and live state as every other page. No new hardware commands.
        void ApplyOverviewColor(int region, Color color, int[] selectedKeys, bool solid = false)
        {
            if (closing || busy || testing || keyWriting)
                return;
            if (region == 0)
            {
                if (selectedKeys.Length == 0)
                    keyboard.Select(k => true);
                else
                    SelectOverviewKeys(selectedKeys);
                if (effect != "静态")
                    ChooseEffect("静态");
                EditChannel(false);
                SetPaint(color, true);
                RefreshPalette();
                Navigate("灯光工作室");
            }
            else
            {
                SelectZone(region == 1 ? Zone.Front : Zone.Rear);
                if (region == 1)
                    previewPanel = panelArt;
                else
                    previewLine = lineArt;
                if (solid)
                {
                    CurrentArt.Solid(color);
                    RefreshArt();
                }
                else
                    SetZoneColor(color);
                Navigate(ArtMode);
            }
        }

        void PrepareOverviewPreview(string name)
        {
            if (name == "overviewblue")
                SetPaint(Tone("66D9FF"), true);
            ResumeOverview();
            overview.Example(name);
        }

        void TestOverview()
        {
            Navigate(OverviewPage);
            var state = Presets();
            if (model != null || miniPanel.Visibility != Visibility.Collapsed)
                throw new Exception("R2 stage");
            overview.Check();
            if (!state.SequenceEqual(Presets()))
                throw new Exception("R2 preview isolation");
            // An ordinary transfer must not change an active effect or the global color.
            int a = keyboard.Keys.ToList().FindIndex(k => k.Label == "A");
            if (a < 0)
                throw new Exception("A missing");
            ChooseEffect("渐变");
            SetPaint(Colors.SkyBlue, true, false);
            SelectOverviewKeys(new[] { a });
            if (paint != Colors.SkyBlue || effect != "渐变" || keyboard.Keys.Count(k => k.Selected) != 1)
                throw new Exception("R2 transfer");
            var previous = keyboard.Keys.Select(k => k.Paint).ToArray();
            ApplyOverviewColor(0, Colors.Gold, new[] { a });
            if (currentPage != "灯光工作室" || effect != "静态" || keyboard.Keys[a].Paint != Colors.Gold || keyboard.Keys.Where((k, i) => i != a && k.Paint != previous[i]).Any())
                throw new Exception("R2 single key");
            if (!overview.Empty)
                throw new Exception("R2 cached artwork");
            Navigate(OverviewPage);
            var rear = lineArt.Pack();
            ApplyOverviewColor(1, Colors.Teal, new int[0]);
            if (currentPage != ArtMode || panelArt.Ink != Colors.Teal || rear != lineArt.Pack())
                throw new Exception("R2 front");
            Navigate(OverviewPage);
            var front = panelArt.Pack();
            ApplyOverviewColor(2, Colors.Coral, new int[0]);
            if (currentPage != ArtMode || lineArt.Ink != Colors.Coral || front != panelArt.Pack())
                throw new Exception("R2 rear");
            var rearAfter = lineArt.Pack();
            Navigate(OverviewPage);
            ApplyOverviewColor(1, Colors.Red, new int[0], true);
            var pixels = panelArt.Render(1, true, true);
            if (pixels.Length != 392 || pixels.Any(c => c != Colors.Red) || lineArt.Pack() != rearAfter || panelArt.Motion != 0)
                throw new Exception("R2 solid strip");
            panelArt.Undo();
            RefreshArt();
            if (front != panelArt.Pack())
                throw new Exception("R2 undo strip");
            Navigate(OverviewPage);
            keyboard.Select(k => true);
            ApplyPreset(state);
            Navigate("灯光工作室");
            if (!overview.Empty)
                throw new Exception("R2 retained resources");
            if (pages.Count != 9 || nav.Count != 8 || !nav.ContainsKey(ArtMode) || !nav.ContainsKey("音乐与点阵"))
                throw new Exception("navigation pages");
        }
    }
}
