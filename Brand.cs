using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Reflection;

[assembly: AssemblyTitle("LPL极光V2驱动")]
[assembly: AssemblyProduct("LPL极光V2驱动")]
[assembly: AssemblyVersion("0.30.2.0")]
[assembly: AssemblyFileVersion("0.30.2.0")]
[assembly: AssemblyInformationalVersion("0.30.2")]

namespace AuroraLite {
    // 同一个图标资源用于侧栏、窗口和托盘 / One asset for every display scale.
    internal static class Brand {
        public const string Version = "0.30.2";
        public static readonly BitmapSource Cape;
        public static readonly BitmapSource Small;
        public static readonly Geometry Wordmark;
        public static readonly System.Drawing.Icon TrayIcon;
        static Brand() {
            using (var stream=typeof(Brand).Assembly.GetManifestResourceStream("AuroraLite.Cape")) {
                var frames=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames;
                Cape=frames.OrderByDescending(f=>f.PixelWidth).First();
                Small=frames.First(f=>f.PixelWidth==64);
                Cape.Freeze(); Small.Freeze();
                stream.Position=0;
                using(var icon=new System.Drawing.Icon(stream,32,32))
                    TrayIcon=(System.Drawing.Icon)icon.Clone();
            }
            // Letterforms in a 216 x 26 grid. The two open A's echo the cape's silhouette.
            Wordmark=Geometry.Parse(
                "M0,26 L13,0 H18 L31,26 H25 L15.5,6.5 L6,26 Z "+
                "M38,0 H43 V14 C43,24 59,24 59,14 V0 H64 V14 C64,30.5 38,30.5 38,14 Z "+
                "M76,26 V0 H92 C104,0 105,13 96,16 L104,26 H97.5 L87,12.5 H92 C97.8,12.5 97.8,4.5 92,4.5 H81 V26 Z "+
                "M126,0 A14,13 0 1 1 126,26 A14,13 0 1 1 126,0 Z "+
                "M126,4.5 A8.8,8.5 0 1 0 126,21.5 A8.8,8.5 0 1 0 126,4.5 Z "+
                "M152,26 V0 H168 C180,0 181,13 172,16 L180,26 H173.5 L163,12.5 H168 C173.8,12.5 173.8,4.5 168,4.5 H157 V26 Z "+
                "M185,26 L198,0 H203 L216,26 H210 L200.5,6.5 L191,26 Z");
            Wordmark.Freeze();
        }
    }

    internal sealed partial class MainWindow {
        Image railCape;
        CapeIntro intro;

        FrameworkElement BrandHeader() {
            var header=Row();
            header.Background=Brushes.Transparent;
            header.Margin=new Thickness(19,20,10,20);
            header.Cursor=Cursors.Hand;
            header.ToolTip="重播开场动画";
            railCape=new Image{Source=Brand.Small,Width=44,Height=44,Margin=new Thickness(0,0,12,0)};
            RenderOptions.SetBitmapScalingMode(railCape,BitmapScalingMode.HighQuality);
            header.Children.Add(railCape);
            var label=Stack(); label.VerticalAlignment=VerticalAlignment.Center;
            label.Children.Add(new System.Windows.Shapes.Path{Data=Brand.Wordmark,Fill=B(TextColor),Stretch=Stretch.Uniform,Width=111,Height=14});
            var version=Row(); version.Margin=new Thickness(0,5,0,0);
            version.Children.Add(Text("L I T E",10,true,AccentColor));
            version.Children.Add(Text("   /   "+Brand.Version,10,false,SubColor));
            label.Children.Add(version);
            header.Children.Add(label);
            header.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;PlayIntro();};
            return header;
        }

        readonly System.Collections.Generic.Dictionary<string,Border> navMarkers=new System.Collections.Generic.Dictionary<string,Border>();
        void AddNavigation(StackPanel menu,string name,string path) {
            var b=Button(name,()=>Navigate(name));
            var row=Row();
            var marker=new Border{Background=ActionFill,Width=3,Height=18,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,13,0)};
            navMarkers[name]=marker;row.Children.Add(marker);
            var icon=new System.Windows.Shapes.Path{
                Data=Geometry.Parse(path),StrokeThickness=1.55,StrokeLineJoin=PenLineJoin.Round,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                Width=18,Height=18,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,13,0)};
            icon.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){Source=b});
            row.Children.Add(icon);
            row.Children.Add(new TextBlock{Text=name,VerticalAlignment=VerticalAlignment.Center,FontSize=14});
            b.Content=row;
            System.Windows.Automation.AutomationProperties.SetName(b,name);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;
            b.Padding=new Thickness(0,6,6,6);b.Margin=new Thickness(0,0,0,4);
            b.MinHeight=42; b.HorizontalAlignment=HorizontalAlignment.Stretch;
            nav[name]=b; menu.Children.Add(b);
        }

        void StartStudio(object sender,RoutedEventArgs e) {
            Loaded-=StartStudio;LoadAppearance();StartSession();
            if(SystemParameters.ClientAreaAnimation) PlayIntro();
            Run(ConnectFromWindow);
        }

        void PlayIntro(bool animate=true) {
            if(intro!=null || closing)return;
            var root=(Grid)Content;
            intro=new CapeIntro(railCape);
            Grid.SetColumnSpan(intro,2);
            root.Children.Add(intro);
            railCape.Opacity=0;
            intro.MouseDown+=(s,e)=>{e.Handled=true;EndIntro();};
            PreviewKeyDown+=SkipIntro;
            if(animate)intro.Play(EndIntro);
        }
        void SkipIntro(object sender,KeyEventArgs e) {
            if(e.Key==Key.System)return;
            e.Handled=true;
            EndIntro();
        }
        void EndIntro() {
            if(intro==null)return;
            PreviewKeyDown-=SkipIntro;
            intro.BeginAnimation(CapeIntro.TimeProperty,null);
            ((Grid)Content).Children.Remove(intro);
            railCape.Opacity=1;
            intro=null;
        }

        // Exercise the real WPF clock without showing the window or connecting to HID.
        void TestIntro() {
            var root=(Grid)Content;
            int count=root.Children.Count;
            PlayIntro();
            PlayIntro();
            if(root.Children.Count!=count+1 || railCape.Opacity!=0)throw new Exception("Duplicate intro");
            EndIntro();
            if(root.Children.Count!=count || railCape.Opacity!=1)throw new Exception("Intro skip");
            PlayIntro();
            root.Measure(new Size(980,720));
            root.Arrange(new Rect(0,0,980,720));
            var frame=new System.Windows.Threading.DispatcherFrame();
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var tick=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
            bool advanced=false;
            tick.Tick+=(s,e)=>{
                if(intro==null || watch.ElapsedMilliseconds>4500){frame.Continue=false;return;}
                double t=(double)intro.GetValue(CapeIntro.TimeProperty);
                if(t>0 && t<CapeIntro.DurationMs)advanced=true;
            };
            tick.Start();
            try{System.Windows.Threading.Dispatcher.PushFrame(frame);}finally{tick.Stop();}
            if(!advanced || intro!=null || root.Children.Count!=count || railCape.Opacity!=1)
                throw new Exception("Intro playback or cleanup");
        }
    }
}
