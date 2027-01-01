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

        // 单一分隔线同时控制布局和命中区域。仅在目标改变时启动短动画。
        sealed class SplitView : Grid
        {
            internal static readonly DependencyProperty RatioProperty = DependencyProperty.Register(
                "Ratio",typeof(double),typeof(SplitView),new PropertyMetadata(.5,(o,e)=>{
                    var g=(SplitView)o;
                    double x=(double)e.NewValue;
                    g.ColumnDefinitions[0].Width=new GridLength(x,GridUnitType.Star);
                    g.ColumnDefinitions[1].Width=new GridLength(1-x,GridUnitType.Star);
                }));
            internal double Ratio { get { return (double)GetValue(RatioProperty); } }
            double target=.5;
            AnimationClock transition;
            internal void Expand(double next,bool motion)
            {
                if(target==next) return;
                target=next;
                double start=Ratio;
                SetValue(RatioProperty,next);
                transition=motion ? new DoubleAnimation(start,next,TimeSpan.FromMilliseconds(225)){
                    EasingFunction=new CubicEase { EasingMode=EasingMode.EaseInOut }, FillBehavior=FillBehavior.Stop
                }.CreateClock() : null;
                ApplyAnimationClock(RatioProperty,transition);
            }
            internal void Track(double x,bool motion)
            {
                double delta=x-ActualWidth*Ratio;
                if(Math.Abs(delta)>4) Expand(delta<0?.65:.35,motion);
            }
        }

        Button BoardCard(bool silver)
        {
            string name=silver?"银翼":"墨霜";
            var surface=new Grid { Background=silver ? Wash(75,"FFFFFF","F3F5F8","DFE4EB") : Wash(75,"202126","101115","07080B") };
            var image=KeyboardPicture(silver?3:0,820);
            image.Width=Double.NaN;
            image.Margin=new Thickness(22,92,22,142);
            image.Stretch=Stretch.Uniform;
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.LowQuality);
            surface.Children.Add(image);
            var title=Caption(name,29,silver?"171B24":"F6F7FA",true);
            title.VerticalAlignment=VerticalAlignment.Bottom;
            title.Margin=new Thickness(0,0,0,106);
            surface.Children.Add(title);
            var b=new Button { Content=surface,Template=new ControlTemplate(typeof(Button)){
                VisualTree=new FrameworkElementFactory(typeof(ContentPresenter)) },
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
                FocusVisualStyle=null,Margin=T(0),Padding=T(0),BorderThickness=T(0),Focusable=true,IsTabStop=true };
            System.Windows.Automation.AutomationProperties.SetName(b,"选择"+name);
            b.Click+=(sender,e)=>SelectBoard(silver);
            b.GotKeyboardFocus+=(sender,e)=>{
                title.TextDecorations=TextDecorations.Underline;
                var split=chooser as SplitView;
                if(split!=null && !b.IsMouseOver) split.Expand(silver?.35:.65,overview.AllowMotion);
            };
            b.LostKeyboardFocus+=(sender,e)=>title.TextDecorations=null;
            b.PreviewKeyDown+=(sender,e)=>{
                if(e.Key==Key.Left || e.Key==Key.Right)
                {
                    var right=e.Key==Key.Right;
                    (right?silverCard:blackCard).Focus();
                    ((SplitView)chooser).Expand(right?.35:.65,overview.AllowMotion);
                    e.Handled=true;
                }
            };
            return b;
        }

        void ShowBoards(bool launch)
        {
            if(chooser!=null || closing || testing) return;
            EndIntro();
            launchPending=launch;
            var root=(Grid)Content;
            var split=new SplitView { Focusable=true, UseLayoutRounding=true, Background=Brushes.Black };
            chooser=split;
            split.ColumnDefinitions.Add(new ColumnDefinition());
            split.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumnSpan(split,2);
            Panel.SetZIndex(split,900);
            KeyboardNavigation.SetTabNavigation(split,KeyboardNavigationMode.Cycle);
            split.Children.Add(blackCard=BoardCard(false));
            split.Children.Add(silverCard=BoardCard(true));
            Grid.SetColumn(silverCard,1);
            split.MouseMove+=(sender,e)=>{
                if(e.LeftButton==MouseButtonState.Released) split.Track(e.GetPosition(split).X,overview.AllowMotion);
            };
            split.MouseLeave+=(sender,e)=>split.Expand(.5,overview.AllowMotion);
            var word=new System.Windows.Shapes.Path {Data=Brand.Wordmark,Width=132,Height=16,Stretch=Stretch.Uniform,
                Fill=Brushes.White,Margin=new Thickness(32,32,0,0),VerticalAlignment=VerticalAlignment.Top,
                HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false};
            split.Children.Add(word);
            var help=Caption("选择键盘外观",14,"495363");
            help.HorizontalAlignment=HorizontalAlignment.Right;
            help.VerticalAlignment=VerticalAlignment.Top;
            help.Margin=new Thickness(0,30,32,0);
            help.IsHitTestVisible=false;
            Grid.SetColumn(help,1);split.Children.Add(help);
            if(launch || (!busy && !testing && !live && !sending))
            {
                var bind=Button("识别我的键盘并绑定",ShowIdentity);
                bind.VerticalAlignment=VerticalAlignment.Bottom;
                bind.HorizontalAlignment=HorizontalAlignment.Left;
                bind.Margin=new Thickness(25,0,0,24);
                split.Children.Add(bind);
            }
            if(!launch)
            {
                var cancel=Button("返回",CloseBoards);
                cancel.VerticalAlignment=VerticalAlignment.Bottom;
                cancel.HorizontalAlignment=HorizontalAlignment.Right;
                cancel.Margin=new Thickness(0,0,25,24);
                Grid.SetColumn(cancel,1);split.Children.Add(cancel);
                split.KeyDown+=(sender,e)=>{if(e.Key==Key.Escape){e.Handled=true;CloseBoards();}};
            }
            root.Children.Add(split);
            foreach(UIElement item in root.Children)
                if(item!=split)item.SetCurrentValue(UIElement.IsEnabledProperty,false);
            split.Focus();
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
            // 退场图层不收输入，识别和页面切换无需等动画结束。
            var outgoing = chooser;
            var selected = silver ? silverCard : blackCard;
            var other = silver ? blackCard : silverCard;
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
            if (outgoing != null && overview.AllowMotion)
            {
                var root = (Grid)Content;
                outgoing.IsHitTestVisible = false;
                outgoing.Focusable = false;
                KeyboardNavigation.SetTabNavigation(outgoing,KeyboardNavigationMode.None);
                foreach (var card in new[]{selected,other}) card.Focusable=false;
                root.Children.Add(outgoing);
                other.BeginAnimation(OpacityProperty,new DoubleAnimation(1,.18,TimeSpan.FromMilliseconds(155)));
                var fade = new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(180)){BeginTime=TimeSpan.FromMilliseconds(40)};
                fade.Completed += (s,e) => root.Children.Remove(outgoing);
                outgoing.BeginAnimation(OpacityProperty,fade);
            }
            if (launch && started && !device.Connected) Run(ConnectOnOpen);
        }

        void Reveal()
        {
            if (!overview.AllowMotion) return;
            var layer = (Grid)Content;
            var ease = new CubicEase { EasingMode=EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(220);
            var slide = new TranslateTransform();
            layer.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(8,0,duration){ EasingFunction=ease,FillBehavior=FillBehavior.Stop });
            layer.BeginAnimation(OpacityProperty,new DoubleAnimation(.84,1,duration){ EasingFunction=ease,FillBehavior=FillBehavior.Stop });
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
