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
        const string GuidePage = "功能导览";
        readonly string[] chapters =
        {
            "分区调色",
            "流动灯效",
            "音乐律动",
            "点阵字幕",
            "双键急停",
            "按键测试"
        };
        readonly string[] targets =
        {
            "灯光工作室",
            Lab,
            "音乐与点阵",
            ArtMode,
            "性能设置",
            CheckPage
        };
        readonly string[] guideTitles =
        {
            "让 WASD 一眼就能找到",
            "让光从键盘一端流向另一端",
            "让灯条跟上电脑里的音乐",
            "把一句话放上前置点阵",
            "让 A 和 D 按你的规则切换",
            "一眼看出哪些键还没响应"
        };
        readonly string[] guideText =
        {
            "选「静态」，点击「WASD」再拖动色板，只改变四个移动键。也可以直接点 3D 键帽，按住 Ctrl 多选。",
            "在「3D 试灯」拖动键盘查看正面和背面。想让灯光走得慢一些，到「调整颜色」里的「单键与灯效」选「波浪」，把「速度」往左拉。",
            "播放音乐后点「试听灯效」。太跳就延长「回落时间」，不够亮就调高「亮度」。满意后点「同步到键盘」。",
            "在「调整颜色」里选「下灯条」和「字幕 · 向左」，输入英文、数字或 ♥。调低速度更好读。想自己画图，就选手绘模式。",
            "在「性能设置」选 SOCD 和 A/D，再读取配置。选后按优先时，按住 A 再按 D，方向会切到 D。此处只演示，不写入设置。",
            "点「开始实体测试」，松开全部按键。绿键待测，收到触发信号后变红。行程是按下的距离，峰值是本轮采到的最大距离。"
        };
        readonly Button[] steps = new Button[6];
        readonly StripArt tourStrip = new StripArt(4, 98)
        {
            Caption = "MANTELLO",
            Motion = 3,
            Tint = 1
        };
        bool tourPlaying = SystemParameters.ClientAreaAnimation;
        Grid tourStage;
        Button goTour, tourMotion;
        TextBlock tourTitle, tourCopy, tourIndex;
        int chapter;
        double startTour, pausedTour = .74;
        FrameworkElement BuildTour()
        {
            var grid = new Grid();
            foreach (var h in new[]
            {
                GridLength.Auto,
                new GridLength(1, GridUnitType.Star),
                GridLength.Auto,
                GridLength.Auto
            })
                grid.RowDefinitions.Add(new RowDefinition { Height = h });
            var switcher = new UniformGrid
            {
                Columns = 6,
                Rows = 1
            };
            for (int i = 0; i < 6; i++)
            {
                int n = i;
                var b = Button(chapters[n], () => ChooseTour(n));
                steps[n] = b;
                b.Padding = new Thickness(2, 11, 2, 11);
                b.Margin = new Thickness(i == 0 ? 0 : 4, 0, i == 5 ? 0 : 4, 0);
                switcher.Children.Add(b);
            }

            grid.Children.Add(switcher);
            tourStage = new Grid
            {
                Margin = new Thickness(0, 20, 0, 10),
                ClipToBounds = true
            };
            Grid.SetRow(tourStage, 1);
            grid.Children.Add(tourStage);
            var controls = new DockPanel
            {
                Margin = new Thickness(0, 2, 0, 10)
            };
            var reset = Button("复位", () => ChooseTour(chapter));
            DockPanel.SetDock(reset, Dock.Right);
            controls.Children.Add(reset);
            tourMotion = Button(tourPlaying ? "暂停演示" : "播放演示", () =>
            {
                double now = clock.Elapsed.TotalSeconds;
                if (tourPlaying)
                    pausedTour = now - startTour;
                else
                    startTour = now - pausedTour;
                tourPlaying = !tourPlaying;
                tourMotion.Content = tourPlaying ? "暂停演示" : "播放演示";
                modelDirty = true;
                labNext = 0;
            });
            DockPanel.SetDock(tourMotion, Dock.Right);
            controls.Children.Add(tourMotion);
            controls.Children.Add(Sub("演示画面   /   拖动旋转，滚轮缩放，按键查看反馈   ·   不改变设备设置"));
            Grid.SetRow(controls, 2);
            grid.Children.Add(controls);
            var text = Stack();
            tourIndex = Text("", 12, true, Tone("FF859F"));
            tourIndex.Foreground = ThemeLight;
            Add(text, tourIndex, 7);
            tourTitle = Text("", 23, true);
            Add(text, tourTitle, 7);
            tourCopy = Text("", 14, false, Tone("CDD0E0"));
            tourCopy.LineHeight = 24;
            text.Children.Add(tourCopy);
            var card = new DockPanel();
            goTour = Button("", () =>
            {
                if (targets[chapter] == ArtMode)
                    OpenRailColor(2);
                else
                    Navigate(targets[chapter]);
            }, true);
            goTour.VerticalAlignment = VerticalAlignment.Center;
            goTour.Margin = new Thickness(18, 0, 2, 0);
            DockPanel.SetDock(goTour, Dock.Right);
            card.Children.Add(goTour);
            card.Children.Add(text);
            var panel = Glass(card, true);
            Grid.SetRow(panel, 3);
            grid.Children.Add(panel);
            return grid;
        }

        void ChooseTour(int i)
        {
            chapter = i;
            pausedTour = .74;
            startTour = clock.Elapsed.TotalSeconds;
            labNext = 0;
            modelDirty = true;
            double yaw = i == 3 ? 0 : i == 5 ? 0 : -8, tilt = i == 3 ? 10 : i == 2 ? 18 : i == 5 ? 78 : i == 4 ? 60 : 34;
            model.View(yaw, tilt, .93);
            tourTitle.Text = guideTitles[i];
            tourCopy.Text = guideText[i];
            goTour.Content = MenuName(targets[i]) + "  →";
            tourIndex.Text = "0" + (i + 1) + "   /   06      " + chapters[i];
            for (int j = 0; j < steps.Length; j++)
            {
                steps[j].Background = j == i ? ActiveFill : GlassFill;
                steps[j].Foreground = j == i ? ThemeLight : B(TextColor);
                steps[j].BorderBrush = j == i ? ThemeEdge : GlassEdge;
            }
        }

        static readonly Color rose = Tone("FF2553"), ice = Tone("40DFFF");
        void TourFrame(double now)
        {
            if (now < labNext || (!tourPlaying && !modelDirty && now > pulseUntil && depression.All(x => x == 0)))
                return;
            labNext = now + (tourPlaying ? .033 : .065);
            double t = tourPlaying ? Math.Max(0, now - startTour) : pausedTour;
            var keys = stageKeys;
            var bands = new double[28];
            double pulse = Math.Exp(-5 * (t * 1.9 % 1));
            for (int j = 0; j < 28; j++)
                bands[j] = .05 + .32 * Math.Pow(.5 + .5 * Math.Sin(5 * t + j * .46), 3);
            var a = new AudioSnapshot(bands, .12 + .35 * pulse, .6 * pulse, pulse > .8);
            string mode = chapter == 2 ? "五频跃动" : "波浪";
            for (int i = 0; i < keys.Length; i++)
            {
                var k = keyboard.Keys[i];
                string name = k.Label;
                switch (chapter)
                {
                    case 0:
                        keys[i] = "WASD".Contains(name) ? ColorMath.Lerp(ice, Colors.White, .18 * (1 + Math.Sin(t * 3))) : ColorMath.Lerp(rose, ToneDark, k.X / 18);
                        break;
                    case 3:
                        keys[i] = ToneDark;
                        break;
                    case 4:
                        keys[i] = name == (t % 2 < 1 ? "A" : "D") ? ice : ToneDark;
                        break;
                    case 5:
                        keys[i] = i < (int)(t * 7) % 68 ? Colors.Red : Colors.Lime;
                        break;
                    default:
                        keys[i] = KeyFrame(k, mode, rose, ice, t, a, 1, pulse, 0, .92, false, .35);
                        break;
                }
            }

            if (chapter == 3 || chapter == 0)
            {
                tourStrip.Phase = chapter == 3 ? t * 8 % tourStrip.Period : 0;
                tourStrip.Render(1, false, false, stageFront);
            }
            else
                MatrixView.BuildFrame(4, 98, a, rose, ice, 1, 1, t, pulse, mode, 0, false, false, false, .35, stageFront);
            MatrixView.BuildFrame(1, 12, a, rose, ice, 1, 1, t, pulse, mode, 0, false, false, false, .35, stageRear);
            Present3D(keys, stageFront, stageRear, now);
        }

        static readonly Color ToneDark = Tone("461027");
    }
}
