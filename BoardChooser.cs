using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 选择外观不参与设备授权。仅在前台加载缩略图，托盘启动不创建选择页。
        Grid chooser;
        Button boardBadge, modeButton, blackCard, silverCard;
        bool daylight, launchPending;
        static string ModePath { get { return Path.Combine(Path.GetDirectoryName(LookPath), "ui-mode.dat"); } }

        static Image KeyboardPicture(int style, int width)
        {
            var img = new BitmapImage();
            using (var f = typeof(MainWindow).Assembly.GetManifestResourceStream("hero" + style + ".png"))
            {
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelWidth = width * 2;
                img.StreamSource = f;
                img.EndInit();
                img.Freeze();
            }
            return new Image { Source = img, Width = width, Stretch = Stretch.Uniform };
        }

        void RefreshBadge()
        {
            if (boardBadge == null || overview == null || unopenedLogin) return;
            int style = overview.CapStyle;
            var strip = Row();
            strip.Children.Add(KeyboardPicture(style, 60));
            strip.Children.Add(new TextBlock { Text = style == 3 ? "银翼" : "墨霜", FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7,0,0,0) });
            boardBadge.Content = strip;
            boardBadge.ToolTip = "极光 65 V2 · 点击重新选择键盘外观";
        }

        void AddBoardControls(StackPanel actions)
        {
            boardBadge = Button("", () => ShowBoards(false));
            boardBadge.Padding = new Thickness(8,2,8,2);
            boardBadge.Height = 34;
            actions.Children.Add(boardBadge);
            modeButton = Button("", () => {
                SetDaylight(!daylight);
                SaveMode();
                Reveal();
            });
            modeButton.Height = modeButton.Width = 34;
            modeButton.Padding = T(6);
            ModeIcon();
            actions.Children.Add(modeButton);
        }

        void ModeIcon()
        {
            modeButton.Content = new System.Windows.Shapes.Path {
                Data = Geometry.Parse(daylight ?
                    "M17,15 A8,8 0 0 1 9,3 A8.5,8.5 0 1 0 17,15 Z" :
                    "M14,10 A4,4 0 1 1 6,10 A4,4 0 1 1 14,10 M10,1 V3 M10,17 V19 M1,10 H3 M17,10 H19 M3.6,3.6 L5,5 M15,15 L16.4,16.4 M3.6,16.4 L5,15 M15,5 L16.4,3.6"),
                StrokeThickness = 1.6, Stroke = daylight ? Brushes.MidnightBlue : Brushes.Gold,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Width = 18, Height = 18, Stretch = Stretch.Uniform
            };
            modeButton.ToolTip = daylight ? "切换深色界面" : "切换浅色界面";
            System.Windows.Automation.AutomationProperties.SetName(modeButton, (string)modeButton.ToolTip);
        }

        static TextBlock Caption(string s, int size, string ink, bool bold = false)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = B(Tone(ink)),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center };
        }

        Button BoardCard(bool silver)
        {
            string name = silver ? "银翼" : "墨霜";
            var b = Button("", () => SelectBoard(silver));
            b.Width = 412;
            b.Height = 330;
            b.Padding = T(0);
            b.Margin = new Thickness(9,0,9,0);
            b.Background = silver ? Wash(74,"FFFFFF","E7ECF4","D2DBEA") : Wash(74,"35373D","212228","131419");
            b.BorderBrush = B(Tone(silver ? "F8FAFF" : "45474F"));
            var panel = Stack();
            panel.Children.Add(Caption("IPI    /    AURORA 65 V2",12,silver?"50617A":"BCC1CE",true));
            var image = KeyboardPicture(silver ? 3 : 0, 366);
            image.Margin = new Thickness(0,13,0,13);
            panel.Children.Add(image);
            panel.Children.Add(Caption(name,26,silver?"152038":"FFFFFF",true));
            var note = Caption(silver ? "银色机身  ·  白色侧刻  →" : "黑色机身  ·  烟黑透光  →",14,silver?"354763":"FFD0D5");
            note.Margin = new Thickness(0,8,0,0);
            panel.Children.Add(note);
            b.Content = panel;
            System.Windows.Automation.AutomationProperties.SetName(b,"选择"+name);
            var lift = new TranslateTransform();
            b.RenderTransform = lift;
            b.MouseEnter += (s,e) => { if (overview.AllowMotion) lift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-6,TimeSpan.FromMilliseconds(150))); };
            b.MouseLeave += (s,e) => { if (overview.AllowMotion) lift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(160))); };
            return b;
        }

        void ShowBoards(bool launch)
        {
            if (chooser != null || closing || testing) return;
            EndIntro();
            launchPending = launch;
            var root = (Grid)Content;
            chooser = new Grid { Background = Wash(60,"15161B","090B10","1F2631"), Focusable = true };
            Grid.SetColumnSpan(chooser,2);
            Panel.SetZIndex(chooser,900);
            KeyboardNavigation.SetTabNavigation(chooser,KeyboardNavigationMode.Cycle);
            var content = Stack();
            content.VerticalAlignment = VerticalAlignment.Center;
            var word = new System.Windows.Shapes.Path { Data=Brand.Wordmark,Width=142,Height=16,Stretch=Stretch.Uniform,Fill=Brushes.White };
            content.Children.Add(word);
            var head = Caption("选择你的键盘",31,"F4F6FF",true);
            head.Margin = new Thickness(0,28,0,27);
            content.Children.Add(head);
            var cards = Row();
            cards.HorizontalAlignment = HorizontalAlignment.Center;
            cards.Children.Add(blackCard=BoardCard(false));
            cards.Children.Add(silverCard=BoardCard(true));
            content.Children.Add(cards);
            var hint = Caption("选择后自动识别 USB 设备。点击顶部键盘可重新选择，日月按钮可独立切换明暗。",14,"B6C1D2");
            hint.Margin = new Thickness(0,26,0,0);
            content.Children.Add(hint);
            if (launch)
            {
                var bind = Button("识别我的键盘并绑定", ShowIdentity, true);
                bind.HorizontalAlignment = HorizontalAlignment.Center;
                bind.Margin = new Thickness(0,12,0,0);
                content.Children.Add(bind);
            }
            if (!launch)
            {
                var cancel = Button("返回",CloseBoards);
                cancel.HorizontalAlignment = HorizontalAlignment.Center;
                cancel.Margin = new Thickness(0,16,0,0);
                content.Children.Add(cancel);
                chooser.KeyDown += (s,e) => { if(e.Key==Key.Escape) { e.Handled=true; CloseBoards(); } };
            }
            chooser.Children.Add(content);
            root.Children.Add(chooser);
            foreach (UIElement item in root.Children)
                if (item != chooser) item.SetCurrentValue(UIElement.IsEnabledProperty,false);
            chooser.Focus();
        }

        void CloseBoards()
        {
            if (chooser == null) return;
            ((Grid)Content).Children.Remove(chooser);
            foreach (UIElement item in ((Grid)Content).Children)
                item.ClearValue(UIElement.IsEnabledProperty);
            chooser = null;
            blackCard = silverCard = null;
        }

        void SelectBoard(bool silver)
        {
            bool launch = launchPending;
            launchPending = false;
            CloseBoards();
            int next = silver ? 3 : 0;
            if (overview.CapStyle == next) OnFinishChanged(next);
            else overview.ChooseFinish(next);
            SetDaylight(silver);
            SaveMode();
            Navigate(OverviewPage);
            Reveal();
            if (launch && started && !device.Connected) Run(ConnectOnOpen);
        }

        void Reveal()
        {
            if (!overview.AllowMotion) return;
            var layer = (Grid)Content;
            var ease = new CubicEase { EasingMode=EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(390);
            var slide = new TranslateTransform();
            layer.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(18,0,duration){ EasingFunction=ease,FillBehavior=FillBehavior.Stop });
            layer.BeginAnimation(OpacityProperty,new DoubleAnimation(.32,1,duration){ EasingFunction=ease,FillBehavior=FillBehavior.Stop });
        }

        void SaveMode()
        {
            if (!started || loadingFinish) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ModePath));
                File.WriteAllBytes(ModePath,new byte[]{(byte)(daylight ? 1 : 0)});
            }
            catch (IOException) { Log("无法保存界面明暗偏好。"); }
            catch (UnauthorizedAccessException) { Log("无法保存界面明暗偏好。"); }
        }

        bool RestoreMode()
        {
            RefreshBadge();
            try
            {
                if (!File.Exists(ModePath)) return false;
                var data = File.ReadAllBytes(ModePath);
                if (data.Length!=1 || data[0]>1) return false;
                SetDaylight(data[0]==1);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
