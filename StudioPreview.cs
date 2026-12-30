using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        Grid miniStage;
        FrameworkElement miniPanel;
        Button miniToggle;
        TextBlock miniLabel;
        bool stageHidden;
        readonly double[] keyFlash = new double[67];
        readonly double[] depression = new double[67];
        int lastModelHash;
        double pulseUntil;
        // 只响应实体按键，鼠标选键不触发白光或按压反馈。
        void Flash(int i)
        {
            pulseUntil = keyFlash[i] = clock.Elapsed.TotalSeconds + .23;
            labNext = 0;
        }

        bool modelDirty = true;
        Popup guide;
        Button HelpDot(string title, string body)
        {
            Button b = null;
            b = Button("?", () =>
            {
                if (guide != null)
                    guide.IsOpen = false;
                var panel = Stack();
                var bar = new DockPanel();
                var close = Button("×", () => guide.IsOpen = false);
                close.Width = 26;
                close.Height = 25;
                close.Padding = T(0);
                close.Margin = T(0);
                DockPanel.SetDock(close, Dock.Right);
                bar.Children.Add(close);
                bar.Children.Add(Text(title, 15, true, AccentColor));
                Add(panel, bar, 10);
                var tips = Text(body, 13);
                tips.LineHeight = 22;
                Add(panel, tips);
                guide = new Popup
                {
                    PlacementTarget = b,
                    Placement = PlacementMode.Bottom,
                    VerticalOffset = 6,
                    StaysOpen = false,
                    AllowsTransparency = true,
                    Child = new Border
                    {
                        Width = 322,
                        Background = B(Color.FromRgb(27, 30, 44)),
                        BorderBrush = GlassEdge,
                        BorderThickness = T(1),
                        CornerRadius = new CornerRadius(12),
                        Padding = T(16),
                        Child = panel
                    }
                };
                guide.IsOpen = true;
            });
            b.Width = b.Height = 22;
            b.Padding = T(0);
            b.Margin = new Thickness(7, 0, 6, 2);
            b.Foreground = ThemeLight;
            b.FontWeight = FontWeights.SemiBold;
            b.ToolTip = "查看说明 · " + title;
            System.Windows.Automation.AutomationProperties.SetName(b, title + " 使用帮助");
            return b;
        }

        FrameworkElement WithGuide(FrameworkElement title, string name, string note)
        {
            var row = Row();
            row.Children.Add(title);
            row.Children.Add(HelpDot(name, note));
            return row;
        }

        FrameworkElement Fold(string name, FrameworkElement child, bool open = false)
        {
            var box = Stack();
            Button toggle = null;
            Action<bool> set = show =>
            {
                child.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                toggle.Content = (show ? "－  " : "＋  ") + name;
            };
            toggle = Button(name, () => set(child.Visibility != Visibility.Visible));
            toggle.HorizontalAlignment = HorizontalAlignment.Left;
            box.Children.Add(toggle);
            box.Children.Add(child);
            set(open);
            return box;
        }

        static string Advice(string title)
        {
            if (title.Contains("回落"))
                return "音乐灯光一跳一跳、不够柔和？把回落时间往右调到 200–260 ms。\n\n鼓点连成一片？往左调到 90–140 ms，让每一拍更分明。";
            if (title.Contains("起伏"))
                return "强拍和弱拍看起来差不多？把起伏强度往右加。\n\n明暗变化太猛？往左调，再适当延长回落时间。";
            if (title.Contains("灵敏"))
                return "小音量没反应？往右提高灵敏度。\n\n经常整片亮满？往左降低。它只改变灯光响应，不会改变电脑音量。";
            if (title.Contains("亮度"))
                return "调整点阵与尾翼灯带的整体亮度。若只有很强的鼓点才亮，可在高级设置里提高灯珠阈值。";
            if (title.Contains("速度"))
                return "波浪或流光太快？往左调慢。音乐亮度衰减太突然时，调长回落时间。";
            return "暗部在实体键盘上看不清时，试着把灯珠阈值调到 30–35%。只抬高音乐亮区的最低亮度，黑色仍然熄灭。";
        }

        void ShowProduct()
        {
            if (model == null || visualsParked)
                return;
            model.Product(overview.CapStyle);
            labNext = 0;
            modelDirty = true;
        }

        void DefaultView()
        {
            if (currentPage == ArtMode)
                ViewArt();
            else if (currentPage == CheckPage)
                model.View(0, 83, 1);
            else if (currentPage == "音乐与点阵" || currentPage == Lab || currentPage == "灯光工作室" || currentPage == "性能设置")
                ShowProduct();
            else
                model.View(-4, 32, 1);
        }

        FrameworkElement BuildMini()
        {
            miniStage = new Grid
            {
                Height = 196,
                ClipToBounds = true,
                Background = stageLight
            };
            stageLight.Center = stageLight.GradientOrigin = new Point(.5, .74);
            stageLight.RadiusX = .52;
            stageLight.RadiusY = .56;
            var frame = new Grid
            {
                Margin = new Thickness(0, 0, 0, 11)
            };
            frame.Children.Add(new Border { CornerRadius = new CornerRadius(13), Background = new RadialGradientBrush(Tone("27272C"), Tone("08090C")), BorderBrush = GlassEdge, BorderThickness = T(1), Child = miniStage });
            miniLabel = Text("3D 预览", 12, true, SubColor);
            miniLabel.HorizontalAlignment = HorizontalAlignment.Left;
            miniLabel.VerticalAlignment = VerticalAlignment.Top;
            miniLabel.Margin = new Thickness(13, 11, 0, 0);
            miniLabel.IsHitTestVisible = false;
            frame.Children.Add(miniLabel);
            var buttons = Row();
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.VerticalAlignment = VerticalAlignment.Top;
            buttons.Margin = new Thickness(0, 6, 1, 0);
            var reset = Button("复位", DefaultView);
            miniToggle = Button("收起", () =>
            {
                stageHidden = !stageHidden;
                SizeMini();
            });
            foreach (var b in new[]
            {
                FinishButton(),
                reset,
                miniToggle
            })
            {
                b.Padding = new Thickness(9, 4, 9, 4);
                b.FontSize = 12;
                b.Margin = new Thickness(0, 0, 6, 0);
                buttons.Children.Add(b);
            }

            frame.Children.Add(buttons);
            ((FrameworkElement)Content).SizeChanged += (s, e) =>
            {
                if (e.HeightChanged || e.WidthChanged)
                    SizeMini();
            };
            PreviewKeyDown += ObserveKey;
            Deactivated += (s, e) =>
            {
                if (testing)
                    StopCheck();
            };
            return frame;
        }

        void SizeMini()
        {
            if (miniStage == null)
                return;
            bool fold = stageHidden && currentPage != CheckPage;
            miniToggle.Visibility = currentPage == CheckPage ? Visibility.Collapsed : Visibility.Visible;
            miniToggle.Content = fold ? "展开" : "收起";
            double h = ((FrameworkElement)Content).ActualHeight;
            if (h <= 0)
                h = Height;
            double width = ((FrameworkElement)Content).ActualWidth;
            bool compact = width > 0 && (width < 1180 || width / h < 1.39);
            miniLabel.Visibility = compact && !fold ? Visibility.Collapsed : Visibility.Visible;
            miniStage.Margin = compact && !fold ? new Thickness(0, 23, 0, 0) : T(0);
            miniStage.Height = fold ? 38 : currentPage == CheckPage ? Math.Min(320, h * .37) : (currentPage == ArtMode || currentPage == "音乐与点阵" || currentPage == "灯光工作室") ? Math.Max(161, Math.Min(318, h * (currentPage == ArtMode ? .316 : .286) - (compact ? 35 : 0))) : Math.Max(144, Math.Min(276, h * .282 - (compact ? 24 : 0)));
            miniStage.Opacity = fold ? 0 : 1;
            miniStage.IsHitTestVisible = !fold;
            modelDirty = true;
        }

        void PreviewPage()
        {
            TriggerVisibility();
            if (guide != null)
                guide.IsOpen = false;
            if (currentPage == OverviewPage)
            {
                miniPanel.Visibility = Visibility.Collapsed;
                ReleaseModel();
                return;
            }

            if (visualsParked || closing)
                return;
            EnsureModel();
            bool lab = currentPage == Lab;
            bool tour = currentPage == GuidePage;
            model.OrbitStage = lab;
            model.SetFinish(overview.CapStyle);
            var host = lab ? stage3D : tour ? tourStage : miniStage;
            if (model.Parent != host)
            {
                var old = model.Parent as Grid;
                if (old != null)
                    old.Children.Remove(model);
                host.Children.Add(model);
            }

            miniPanel.Visibility = lab || tour ? Visibility.Collapsed : Visibility.Visible;
            miniLabel.Text = currentPage == ArtMode ? "点选键帽，再选颜色" : currentPage == "性能设置" ? "点键帽选择按键" : currentPage == CheckPage ? "按键反馈" : currentPage == "灯光工作室" ? "点选按键" : "拖动旋转";
            if (tour)
                ChooseTour(chapter);
            else
                DefaultView();
            SizeMini();
            UpdateFocusRings();
            labNext = 0;
            modelDirty = true;
        }

        void ViewArt()
        {
            if (model == null || currentPage != ArtMode)
                return;
            if (zone == Zone.Rear)
                model.View(180, 17, 1);
            else
                ShowProduct();
        }

        void Present3D(Color[] keys, Color[] front, Color[] rear, double now)
        {
            if (visualsParked || model == null)
                return;
            bool check = checkResult && currentPage == CheckPage;
            int hash = check ? 19 : 17;
            bool motion = false;
            for (int i = 0; i < keys.Length; i++)
            {
                double pulse = Math.Max(0, Math.Min(1, (keyFlash[i] - now) / .19));
                double travel = testing && hardwareTest ? Math.Min(1, measured[i] / 3400.0) : pulse;
                if (check)
                {
                    keys[i] = checkedKeys[i] ? Colors.Red : hardwareTest && keyboard.Keys[i].Slot < 0 ? Colors.DimGray : Colors.Lime;
                }
                else if (pulse > 0)
                    keys[i] = ColorMath.Lerp(keys[i], Colors.White, .82 * pulse);
                if (Math.Abs(depression[i] - travel) > .006 || travel == 0 && depression[i] != 0)
                {
                    depression[i] = travel;
                    motion = true;
                }
            }

            if (motion)
                model.Press(depression);
            hash = ColorMath.MixFrame(hash, keys);
            hash = ColorMath.MixFrame(hash, front);
            hash = ColorMath.MixFrame(hash, rear);
            if (modelDirty || hash != lastModelHash)
            {
                model.ShowFrame(keys, front, rear, check || currentPage == GuidePage && chapter == 5 ? .58 : currentPage == GuidePage ? .23 : 0);
                lastModelHash = hash;
                modelDirty = false;
            }
        }
    }
}
