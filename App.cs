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
using Forms=System.Windows.Forms;

namespace AuroraLite {
    internal static partial class Program {
        [STAThread] static void Main(string[] args){if(args.Length==2&&args[0]=="--bench"){LightBench.Run(args[1]);return;}if(args.Length>0&&args[0]=="--self-test"){SelfTest();return;}if(args.Length==2&&args[0]=="--probe"){Probe(args[1]);return;}if(args.Length==2&&args[0]=="--audio-probe"){AudioProbe(args[1]);return;}var app=new Application();app.ShutdownMode=ShutdownMode.OnMainWindowClose;if(args.Length==2&&args[0]=="--lab-clip"){var win=new MainWindow();win.LabClip(args[1]);return;}if(args.Length==2&&args[0]=="--close-test"){var win=new MainWindow();win.OfflineCloseTest(args[1]);return;}if(args.Length>0&&args[0]=="--ui-test"){try{var win=new MainWindow();win.OfflineUiTest();}catch(Exception err){if(args.Length>1)File.WriteAllText(args[1],err.ToString());Environment.ExitCode=1;}return;}if(args.Length>=2&&args[0]=="--preview"){var win=new MainWindow();win.RenderPreview(args[1],args.Length>2?args[2]:null);return;}RunStudio(app,args.Length==1&&args[0]==LoginShortcut.Argument);}
                static void AudioProbe(string path){var lines=new List<string>();try{var endpoints=LoopbackAudio.ListEndpoints();lines.Add("Playback endpoints: "+(endpoints.Count-1));using(var capture=new AudioCaptureHub()){capture.Start(AudioCaptureHub.All);System.Threading.Thread.Sleep(1700);lines.Add("Running: "+capture.Running+" Frames: "+capture.SampleFrames+" "+capture.EndpointLabel+" Error: "+(capture.Error??"none"));capture.StopAsync().GetAwaiter().GetResult();}}catch(Exception e){lines.Add("Audio probe: "+e.Message);}File.WriteAllLines(path,lines);}
        static void Probe(string path){var d=new AuroraDevice();var lines=new List<string>();d.Log+=x=>lines.Add(x);try{d.Connect().GetAwaiter().GetResult();lines.Add("Firmware "+d.Firmware+" / Protocol "+d.Protocol);lines.Add(AuroraDevice.DescribeLighting(0,d.OriginalLighting));d.ReadAreas().GetAwaiter().GetResult();foreach(var a in d.Areas){lines.Add("Area "+a.Index+" count "+a.Count+" rows "+a.Rows+" cols "+a.Cols);if(a.Index!=0)lines.Add(AuroraDevice.DescribeLighting(a.Index,d.ReadLighting(a.Index).GetAwaiter().GetResult()));}foreach(var id in d.Areas.Select(a=>a.Index).Concat(new byte[]{0}).Distinct()){var v=d.ReadColorCorrection(id).GetAwaiter().GetResult();lines.Add("Color correction "+id+" R/G/B "+BitConverter.ToString(v));}}catch(Exception ex){lines.Add("Probe: "+ex.Message);}finally{d.Dispose();File.WriteAllLines(path,lines);}}
        static void SelfTest(){Regression.Run();var keys=KeyboardModel.Build();if(keys.Count!=67)throw new Exception("layout count "+keys.Count);var colors=Enumerable.Repeat(Colors.Red,AuroraDevice.Slots).ToArray();var active=Enumerable.Repeat(true,AuroraDevice.Slots).ToArray();var p=AuroraDevice.FramePacket(0,0,colors,active,0);if(p.Length!=64||p[0]!=5||p[1]!=5||p[4]!=0||p[5]!=0||p[6]!=255||p[7]!=255)throw new Exception("RGB packet");var analyzer=new SpectrumAnalyzer(48000);AudioSnapshot sig=null;for(int i=0;i<12000;i++){var s=analyzer.Push(.5*Math.Sin(2*Math.PI*100*i/48000));if(s!=null)sig=s;}if(sig==null||sig.Level<.2||sig.Bass<.1)throw new Exception("audio analysis");double h,sat,v;ColorMath.ToHsv(Colors.Red,out h,out sat,out v);if(ColorMath.Hsv(h,sat,v)!=Colors.Red||ColorBoard.SampleSv(0,1,0)!=Colors.Red||ColorBoard.SampleSv(120,1,0)!=Colors.Lime||ColorBoard.SampleSv(240,1,0)!=Colors.Blue||ColorBoard.SampleSv(180,0,0)!=Colors.White||ColorBoard.SampleSv(180,1,1)!=Colors.Black)throw new Exception("HSV");var areas=AuroraDevice.ParseAreas(new byte[]{2,8,0,2,0,0,6,21,1,0,14,28});if(areas.Count!=2||areas[1].Size!=392)throw new Exception("area parser");var dots=MatrixView.CreateFrame(14,28,sig,Colors.Red,1,1);if(dots.Length!=392||!dots.Any(c=>c.R>0))throw new Exception("matrix spectrum");var dotPacket=AuroraDevice.FramePacket(1,0,Enumerable.Repeat(Colors.Lime,392).ToArray(),Enumerable.Repeat(true,392).ToArray(),0);if(dotPacket[2]!=1||dotPacket[4]!=0||dotPacket[5]!=255||dotPacket[6]!=0)throw new Exception("area packet");foreach(var mode in EffectEngine.Names){foreach(var key in keys){var result=EffectEngine.At(mode,key,Colors.Red,1.25,sig,1,.5);if(result.A!=255)throw new Exception("effect "+mode);}}}
    }
    internal sealed partial class MainWindow : Window {
        static readonly Color BackgroundColor=Color.FromRgb(13,16,23),SurfaceColor=Color.FromRgb(22,27,38),LineColor=Color.FromRgb(47,55,70),TextColor=Color.FromArgb(248,248,249,255),SubColor=Color.FromArgb(184,223,230,247),AccentColor=Color.FromRgb(255,80,110);
        readonly AuroraDevice device=new AuroraDevice();readonly AudioCaptureHub audio=new AudioCaptureHub();readonly Stopwatch clock=Stopwatch.StartNew();readonly KeyboardView keyboard=new KeyboardView();readonly ColorBoard colorBoard=new ColorBoard();readonly MatrixView matrix=new MatrixView();readonly DispatcherTimer timer=new DispatcherTimer();readonly FrameCadence cadence=new FrameCadence();readonly AudioEnvelope envelope=new AudioEnvelope();
        TextBlock pageTitle,status,detail,selected,log,statusAudio,level,brightnessLabel,speedLabel,deviceLightLabel,outputStatus;TextBox hex,red,green,blue;ComboBox endpoints,matrixAreas,stripMode,direction,category,wireOrder;ProgressBar lows,mids,highs;readonly Dictionary<byte,int> wireMappings=new Dictionary<byte,int>();bool loadingWire;CheckBox stripEnabled,stripReverse,stripFlip,allAreas,reactAll;Slider stripBrightness;Border secondaryChip;TextBlock rateStatus;WrapPanel modePanel;TextBlock matrixStatus;LightingArea activeMatrix;bool musicSyncActive;readonly Dictionary<byte,byte[]> areaBackups=new Dictionary<byte,byte[]>();readonly Dictionary<byte,int> areaHashes=new Dictionary<byte,int>();readonly Dictionary<byte,double> areaSentAt=new Dictionary<byte,double>();int areaCursor;double lastMatrixSend;Slider brightness,speed,gain;Button connectBtn,liveBtn,restoreBtn,baseBtn,audioBtn,audioLiveBtn;Border colorChip,feedbackBar;Grid pageHost;readonly Dictionary<string,FrameworkElement> pages=new Dictionary<string,FrameworkElement>();readonly Dictionary<string,Button> nav=new Dictionary<string,Button>();readonly Dictionary<string,Button> effects=new Dictionary<string,Button>();readonly Dictionary<string,Button> musicCards=new Dictionary<string,Button>();TextBox musicPrimary,musicSecondary;
        readonly ColorBoard musicA=new ColorBoard(),musicB=new ColorBoard();
        Border chipA,chipB,blendBar;
        Button editA,editB;
        bool editSecond;
        Color EditingColor{get{return editSecond?secondary:paint;}}
        TextBlock musicChoice,pixelOutput,ledFloorLabel;Slider ledFloor;
        string effect="静态",currentPage="灯光工作室";Color paint=AccentColor;bool busy,live,sending,closing,exitAfterRestore;int mapped;double beatPulse,effectTime,lastTick,lastSend,transitionAt=-1,rateStart;int lastHash,previewHash,rateMain,rateArea;Color[] transitionFrom;Color secondary=Colors.DeepSkyBlue;AudioSnapshot lastAudio;bool editingColor;Forms.NotifyIcon tray;readonly Queue<string> logs=new Queue<string>();
        public MainWindow(){Title="LPL极光V2驱动  |  Aurora Lite "+Brand.Version;Icon=Brand.Small;Width=1360;Height=900;MinWidth=980;MinHeight=720;WindowStartupLocation=WindowStartupLocation.CenterScreen;Background=B(BackgroundColor);Foreground=B(TextColor);FontFamily=new FontFamily("Microsoft YaHei UI, Segoe UI");FontSize=13;InstallTheme();BuildWindow();BuildReconnectNotice();device.Log+=s=>Dispatcher.BeginInvoke(new Action(()=>Log(s)));keyboard.SelectionChanged+=()=>{SelectionInfo();};colorBoard.Changed+=c=>EditStudioColor(c,false);keyboard.Select(k=>true);SetPaint(AccentColor,true);Loaded+=StartStudio;timer.Interval=TimeSpan.FromMilliseconds(16);timer.Tick+=FrameTick;timer.Start();SetupTray();Closing+=OnClosing;UpdateButtons();Log("本地工作室已启动。未连接实机前仅预览。 ");}
        void InstallTheme(){
            Resources["AuroraAccent"]=ActionFill.Clone();
            buttonSkin=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
<Grid SnapsToDevicePixels='True'>
 <Border x:Name='Chrome' CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'/>
 <Border x:Name='State' CornerRadius='8' Background='Transparent' IsHitTestVisible='False'/>
 <ContentPresenter x:Name='Caption' Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='False'/>
</Grid>
<ControlTemplate.Triggers>
 <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='State' Property='Background' Value='#12FFFFFF'/><Setter TargetName='Chrome' Property='BorderBrush' Value='#50D3D9EB'/></Trigger>
 <Trigger Property='IsPressed' Value='True'><Setter TargetName='State' Property='Background' Value='#32060A13'/></Trigger>
 <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Chrome' Property='BorderBrush' Value='#CAFFFFFF'/></Trigger>
 <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Chrome' Property='Background' Value='#302D364B'/><Setter TargetName='Chrome' Property='BorderBrush' Value='#304F576D'/><Setter TargetName='Caption' Property='TextElement.Foreground' Value='#C8A1AAC1'/><Setter Property='Opacity' Value='0.86'/></Trigger>
</ControlTemplate.Triggers></ControlTemplate>");
            const string style=@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='#E8EAF0'/><Setter Property='Padding' Value='10,7'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Border x:Name='Item' Background='Transparent' Padding='{TemplateBinding Padding}' CornerRadius='4'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Item' Property='Background' Value='#354052'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='Item' Property='Background' Value='#4D303C'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBox'><Setter Property='Foreground' Value='#E8EAF0'/><Setter Property='Background' Value='#202732'/><Setter Property='BorderBrush' Value='#394554'/><Setter Property='MinHeight' Value='34'/><Setter Property='Template'><Setter.Value>
<ControlTemplate TargetType='ComboBox'><Grid><Border x:Name='Outline' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6'/>
<ToggleButton Focusable='False' Background='Transparent' BorderThickness='0' IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'><Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0' Data='M 0 0 L 4 4 L 8 0' Stroke='#A5B0C2' StrokeThickness='1.5'/></Border></ControlTemplate></ToggleButton.Template></ToggleButton>
<ContentPresenter IsHitTestVisible='False' Margin='10,6,30,6' VerticalAlignment='Center' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}'/>
<Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Placement='Bottom' Focusable='False' PopupAnimation='Fade'><Border Background='#1B222D' BorderBrush='#414B59' BorderThickness='1' CornerRadius='5' Padding='4' MinWidth='{Binding ActualWidth,RelativeSource={RelativeSource TemplatedParent}}'><ScrollViewer MaxHeight='320' CanContentScroll='True'><ItemsPresenter/></ScrollViewer></Border></Popup>
</Grid><ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter TargetName='Outline' Property='Opacity' Value='.55'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Outline' Property='BorderBrush' Value='#768397'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Slider'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Height='24'><Border Background='#343E4D' Height='4' CornerRadius='2' VerticalAlignment='Center'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='{DynamicResource AuroraAccent}' CornerRadius='2' Height='4' VerticalAlignment='Center'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width='14' Height='14'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='#EDEFF4' BorderBrush='{DynamicResource AuroraAccent}' BorderThickness='2' CornerRadius='7'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ProgressBar'><Setter Property='Background' Value='#343E4D'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ProgressBar'><Grid><Border x:Name='PART_Track' Background='{TemplateBinding Background}' CornerRadius='3'/><Border x:Name='PART_Indicator' Background='{TemplateBinding Foreground}' HorizontalAlignment='Left' CornerRadius='3'/></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'>
<Setter Property='Background' Value='Transparent'/>
<Style.Triggers><Trigger Property='Orientation' Value='Vertical'>
<Setter Property='Width' Value='10'/><Setter Property='Template'><Setter.Value>
<ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent' Margin='2,0,0,0'>
<Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'>
<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border x:Name='Grip' Background='#555E77' CornerRadius='4' Margin='1,0'/><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Grip' Property='Background' Value='{DynamicResource AuroraAccent}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
</Track></Grid></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers>
</Style>
<Style TargetType='CheckBox'><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value>
<ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent' VerticalAlignment='Center'>
<Border x:Name='Track' Background='#34394C' Width='30' Height='17' CornerRadius='9' Margin='0,0,7,0'>
<Ellipse x:Name='Dot' Width='11' Height='11' Margin='3,0' HorizontalAlignment='Left' Fill='#C1C6D6'/></Border>
<ContentPresenter VerticalAlignment='Center'/></StackPanel><ControlTemplate.Triggers>
<Trigger Property='IsChecked' Value='True'><Setter TargetName='Dot' Property='HorizontalAlignment' Value='Right'/><Setter TargetName='Dot' Property='Fill' Value='White'/><Setter TargetName='Track' Property='Background' Value='#E63D62'/></Trigger>
<Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.5'/></Trigger>
<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Track' Property='BorderBrush' Value='White'/><Setter TargetName='Track' Property='BorderThickness' Value='1'/></Trigger>
</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
            Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(style));
        }
        static SolidColorBrush B(Color c){return new SolidColorBrush(c);}static Thickness T(double x){return new Thickness(x);}static TextBlock Text(string s,double size=13,bool bold=false,Color? c=null){return new TextBlock{Text=s,Foreground=B(c??TextColor),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};}
        static TextBlock Sub(string s){return Text(s,12,false,SubColor);}static StackPanel Stack(){return new StackPanel();}static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal};}
        static Border Card(UIElement child){return Glass(child,false);}
        static readonly Color buttonInk=Tone("110F19"),buttonText=Tone("EEEAF0FF");
        static readonly Brush buttonGlass=Wash(90,"F0303547","E2232838");
        static readonly Brush buttonEdge=Wash(90,"507C849C","21373D53");
        static ControlTemplate buttonSkin;
        static Button Button(string text,Action action,bool primary=false){
            var b=new Button{Content=text,Padding=new Thickness(13,8,13,8),Margin=new Thickness(0,0,8,8),
                FontWeight=primary?FontWeights.SemiBold:FontWeights.Normal,
                Foreground=primary?B(buttonInk):B(buttonText),
                Background=primary?ActionFill:buttonGlass,BorderThickness=T(1),
                BorderBrush=primary?ThemeEdge:buttonEdge,Cursor=Cursors.Hand,
                HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,
                Template=buttonSkin,RenderTransformOrigin=new Point(.5,.5)};
            b.Click+=(s,e)=>{
                var win=Window.GetWindow(b) as MainWindow;
                if(win!=null&&SystemParameters.ClientAreaAnimation)win.Feedback();
                action();
            };
            return b;
        }
        static TextBox Input(string text,int width=100){return new TextBox{Text=text,Width=width,MinHeight=32,Padding=new Thickness(8,5,8,5),Margin=new Thickness(0,5,10,7),Foreground=B(TextColor),Background=B(BackgroundColor),BorderBrush=B(LineColor),CaretBrush=B(AccentColor),VerticalContentAlignment=VerticalAlignment.Center};}
        static Slider Slider(double min,double max,double value){return new Slider{Minimum=min,Maximum=max,Value=value,IsMoveToPointEnabled=true,Foreground=B(AccentColor),Margin=new Thickness(0,10,0,10)};}
        static void Add(StackPanel panel,UIElement element,double gap=0){if(gap>0&&element is FrameworkElement)((FrameworkElement)element).Margin=new Thickness(0,0,0,gap);panel.Children.Add(element);}
        static Grid Columns(double a,double b){var g=new Grid();g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(a,GridUnitType.Star)});g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(b,GridUnitType.Star)});return g;}
        void BuildWindow(){var root=new Grid{Background=PageFill};root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(210)});root.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});Content=root;
            wallShade=new Border{IsHitTestVisible=false};Grid.SetColumnSpan(wallShade,2);root.Children.Add(wallShade);
            var rail=new DockPanel{Background=RailFill};root.Children.Add(rail);
            var logo=BrandHeader();DockPanel.SetDock(logo,Dock.Top);rail.Children.Add(logo);
            // 固定在菜单滚动区外 / Keep the reference visible on every page.
            var foot=Stack();foot.Margin=new Thickness(14,6,14,10);
            foot.Children.Add(BuildLoginOption());foot.Children.Add(ShortcutCard());
            DockPanel.SetDock(foot,Dock.Bottom);rail.Children.Add(foot);
            var menu=Stack();menu.Margin=new Thickness(13,0,13,0);rail.Children.Add(Scroll(menu));
            AddNavigation(menu,GuidePage,"M11,2 L14,8 20,11 14,14 11,20 8,14 2,11 8,8 Z");
            GroupLabel(menu,"灯光创作");AddNavigation(menu,"灯光工作室","M4,4 H18 Q20,4 20,6 V16 Q20,18 18,18 H4 Q2,18 2,16 V6 Q2,4 4,4 Z M6,8 h.7 M10.6,8 h.7 M15.2,8 h.7 M6,11 h.7 M10.6,11 h.7 M15.2,11 h.7 M7,14.3 H15");
            AddNavigation(menu,Lab,"M11,1 L20,6 V16 L11,21 L2,16 V6 Z M2,6 L11,11 20,6 M11,11 V21");
            AddNavigation(menu,"音乐与点阵","M3,9 V13 M7,5 V17 M11,2 V20 M15,7 V15 M19,9 V13");
            AddNavigation(menu,"灯条设计","M2,5 H20 V17 H2 Z M6,9 H7 M11,9 H12 M16,9 H17 M6,13 H7 M11,13 H12 M16,13 H17");
            GroupLabel(menu,"设备管理");AddNavigation(menu,"性能设置","M3,6 H7 M12,6 H19 M3,16 H11 M16,16 H19 M12,6 A2.5,2.5 0 1 1 7,6 A2.5,2.5 0 1 1 12,6 M16,16 A2.5,2.5 0 1 1 11,16 A2.5,2.5 0 1 1 16,16");
            AddNavigation(menu,CheckPage,"M2,4 H20 V18 H2 Z M6,10 L10,14 16,8");
            AddNavigation(menu,"设备与日志","M4,3 H18 V19 H4 Z M8,8 L11,11 8,14 M12,14 H15");
            bool compactRail=false;
            rail.SizeChanged+=(sender,args)=>{
                bool compact=args.NewSize.Height<870;
                if(compact==compactRail)return;
                compactRail=compact;
                logo.Margin=new Thickness(19,compact?6:20,10,compact?5:20);
                foreach(var item in nav.Values){
                    item.MinHeight=compact?30:42;item.Margin=new Thickness(0,0,0,compact?0:4);
                }
                foreach(var group in menu.Children.OfType<DockPanel>())
                    group.Margin=new Thickness(15,compact?4:16,12,compact?2:9);
            };
            var content=new Grid{Margin=new Thickness(24,21,24,12)};content.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});content.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});Grid.SetColumn(content,1);root.Children.Add(content);
            var top=new Grid{Margin=new Thickness(0,0,0,15)};top.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});top.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});var heading=Stack();pageTitle=Text("灯光控制台",28,true);heading.Children.Add(pageTitle);detail=Sub("AURORA65-V2    /    本地工作室");heading.Children.Add(detail);top.Children.Add(heading);var actions=Row();actions.VerticalAlignment=VerticalAlignment.Center;status=Text("●  未连接",13,true,SubColor);status.Margin=new Thickness(0,0,15,7);actions.Children.Add(status);actions.Children.Add(Button("外观",OpenAppearance));actions.Children.Add(Button("赞助开发 ♥",ShowSponsor));actions.Children.Add(Button("固件更新 ↗",OfficialUpdate));
            var warning=HelpDot("需要更新固件吗？","如果键盘目前使用正常，我们强烈建议保留当前稳定版本，不要只为追新而频繁刷写固件。\n\n如果新版修复了你遇到的问题，或官方发布了重要安全更新，再核对键盘型号和更新说明，按官方指引操作。");
            warning.Content="!";warning.ToolTip="查看固件更新建议";warning.FontSize=15;
            warning.Margin=new Thickness(0,0,12,7);warning.Foreground=B(Tone("FFD083"));warning.BorderBrush=B(Tone("976835"));
            System.Windows.Automation.AutomationProperties.SetName(warning,"查看固件更新建议");
            actions.Children.Add(warning);
            connectBtn=Button("连接键盘",()=>Run(ConnectFromWindow),true);actions.Children.Add(connectBtn);Grid.SetColumn(actions,1);top.Children.Add(actions);feedbackBar=new Border{Height=2,Background=ActionFill,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,-7),Opacity=0,RenderTransformOrigin=new Point(0,.5),RenderTransform=new ScaleTransform(0,1)};Grid.SetColumnSpan(feedbackBar,2);top.Children.Add(feedbackBar);content.Children.Add(top);
            content.RowDefinitions.Insert(1,new RowDefinition{Height=GridLength.Auto});
            miniPanel=BuildMini();Grid.SetRow(miniPanel,1);content.Children.Add(miniPanel);
            pageHost=new Grid();Grid.SetRow(pageHost,2);content.Children.Add(pageHost);pages["灯光工作室"]=BuildLighting();pages["音乐与点阵"]=BuildAudio();pages[Lab]=BuildLab();pages["灯条设计"]=BuildStripStudio();pages["性能设置"]=BuildPerformance();pages[CheckPage]=BuildCheck();pages["设备与日志"]=BuildDevice();pages[GuidePage]=BuildTour();foreach(var p in pages.Values)pageHost.Children.Add(p);Navigate(GuidePage);}
        ScrollViewer Scroll(UIElement e){return new ScrollViewer{Content=e,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly};}
        FrameworkElement BuildLighting(){var body=Stack();var preview=Stack();var title=Row();title.Children.Add(WithGuide(Section("键盘画布"),"怎么调颜色？","默认选中全部按键。单击上方 3D 键帽或画布选键，按住 Ctrl 多选，也可在画布上拖动框选。选择静态后拖动色板，在上方直接看结果。"));selected=Sub("全部选中");selected.Margin=new Thickness(14,0,0,0);title.Children.Add(selected);preview.Children.Add(title);keyboard.Height=180;keyboard.Margin=new Thickness(0,3,0,3);preview.Children.Add(KeyboardStage(keyboard));var groups=new WrapPanel();groups.Children.Add(Button("整机配色  →",()=>{SelectZone(Zone.Main);Navigate(ArtMode);},true));groups.Children.Add(Button("全键",()=>keyboard.Select(k=>true)));groups.Children.Add(Button("WASD",()=>keyboard.Select(k=>new[]{"W","A","S","D"}.Contains(k.Label))));groups.Children.Add(Button("字母区",()=>keyboard.Select(k=>k.Code>=4&&k.Code<=29)));groups.Children.Add(Button("方向键",()=>keyboard.Select(k=>k.Code>=79&&k.Code<=82)));groups.Children.Add(Button("清除选择",()=>keyboard.Select(k=>false)));groups.Children.Add(Button("保存配色",SavePreset));groups.Children.Add(Button("加载配色",LoadPreset));preview.Children.Add(groups);preview.Children.Add(Sub("单击选择 · Ctrl 多选 · 拖动框选区域"));body.Children.Add(Glass(preview,true));
            var lower=Columns(1,1);var editor=Stack();var studioTitle=Row();studioTitle.Children.Add(Section("颜色"));
            editA=Button("主色",()=>EditChannel(false));editA.Margin=new Thickness(14,0,6,0);
            editB=Button("副色",()=>EditChannel(true));editB.Margin=T(0);
            studioTitle.Children.Add(editA);studioTitle.Children.Add(editB);
            editor.Children.Add(studioTitle);colorBoard.Height=144;colorBoard.Margin=new Thickness(0,12,0,10);editor.Children.Add(colorBoard);var inputs=new WrapPanel();colorChip=new Border{Width=37,Height=32,CornerRadius=new CornerRadius(5),Background=B(paint),Margin=new Thickness(0,5,10,5)};inputs.Children.Add(colorChip);hex=Input("#F5495D",110);hex.LostFocus+=(s,e)=>ParseHex();hex.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)ParseHex();};inputs.Children.Add(hex);inputs.Children.Add(Sub("拖动取色或输入色值"));editor.Children.Add(inputs);var rgb=new WrapPanel();foreach(var channel in new[]{"R","G","B"}){var unit=Row();unit.Children.Add(Text(channel,12,true));var box=Input("0",62);box.Margin=new Thickness(6,5,12,7);box.LostFocus+=(s,e)=>ParseRgb();box.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)ParseRgb();};unit.Children.Add(box);rgb.Children.Add(unit);if(channel=="R")red=box;else if(channel=="G")green=box;else blue=box;}editor.Children.Add(rgb);var swatches=new WrapPanel();foreach(Color c in new[]{Colors.Red,Colors.Orange,Colors.Gold,Colors.Lime,Colors.Blue,Colors.DeepSkyBlue,Colors.BlueViolet,Colors.Magenta,Colors.White,Color.FromRgb(12,12,22)}){Color cp=c;var b=Button("",()=>EditStudioColor(cp,true));b.Width=30;b.Height=30;b.Padding=T(0);b.Background=B(c);b.ToolTip=ColorMath.Hex(c);swatches.Children.Add(b);}editor.Children.Add(swatches);var secondaryRow=new WrapPanel();secondaryChip=new Border{Width=30,Height=30,CornerRadius=new CornerRadius(6),Background=B(secondary),Margin=new Thickness(0,0,8,0),ToolTip="当前副色",Cursor=Cursors.Hand};
            secondaryChip.MouseLeftButtonDown+=(o,e)=>EditChannel(true);secondaryRow.Children.Add(secondaryChip);
            secondaryRow.Children.Add(Button("主色复制到副色",()=>ChangeSecondary(paint)));
            secondaryRow.Children.Add(Button("交换主副色",()=>SwapPair(true)));editor.Children.Add(secondaryRow);EditChannel(false);var ecard=Card(editor);ecard.Margin=new Thickness(0,0,10,12);lower.Children.Add(ecard);
            var fx=Stack();fx.Children.Add(WithGuide(Section("灯效引擎"),"怎样更柔和？","想要连续变色，可选柔和渐变分类里的渐变或极光，再把速度调低。音乐明暗变化太突然，请到音乐与点阵延长回落时间。"));var pickRow=new WrapPanel();category=new ComboBox{Width=150,Padding=new Thickness(5),Margin=new Thickness(0,8,10,8)};foreach(var name in new[]{"柔和渐变","流动动画","节奏与粒子","音乐响应","全部灯效"})category.Items.Add(name);category.SelectedIndex=0;pickRow.Children.Add(category);direction=new ComboBox{Width=122,Padding=new Thickness(5),Margin=new Thickness(0,8,0,8)};foreach(var name in new[]{"向右","向左","向下","向上"})direction.Items.Add(name);direction.SelectedIndex=0;pickRow.Children.Add(direction);fx.Children.Add(pickRow);modePanel=new WrapPanel{Margin=new Thickness(0,0,0,4)};foreach(string m in EffectEngine.Names){string captured=m;var b=Button(m,()=>{if(EffectEngine.IsAudio(captured))StartAudioEffect(captured);else ChooseEffect(captured);});effects[m]=b;modePanel.Children.Add(b);}fx.Children.Add(modePanel);category.SelectionChanged+=(o,e)=>FilterEffects();FilterEffects();brightnessLabel=Sub("亮度  100%");fx.Children.Add(brightnessLabel);brightness=Slider(0,100,100);brightness.ValueChanged+=(s,e)=>brightnessLabel.Text="亮度  "+(int)brightness.Value+"%";fx.Children.Add(brightness);speedLabel=Sub("速度  50%");fx.Children.Add(speedLabel);speed=Slider(0,100,50);speed.ValueChanged+=(s,e)=>speedLabel.Text="速度  "+(int)speed.Value+"%";fx.Children.Add(speed);var control=new WrapPanel();liveBtn=Button("开启键盘实时输出",()=>Run(ToggleLive),true);control.Children.Add(liveBtn);restoreBtn=Button("停止并恢复灯效",()=>Run(StopAndRestore));control.Children.Add(restoreBtn);fx.Children.Add(control);outputStatus=Sub("预览模式：尚未向键盘输出。");fx.Children.Add(outputStatus);rateStatus=Sub("预览 · 实时帧率将在输出后显示");fx.Children.Add(rateStatus);var fcard=Card(fx);Grid.SetColumn(fcard,1);lower.Children.Add(fcard);body.Children.Add(lower);ChooseEffect("静态");return Scroll(body);}
        FrameworkElement BuildAudio(){depthSlider=Slider(0,100,72);releaseSlider=Slider(65,350,140);var body=Stack();body.Children.Add(BuildMusicPresets());var top=Columns(1,1);var audioPanel=Stack();audioPanel.Children.Add(Section("系统音频"));Add(audioPanel,Sub("系统所有声音 · 不区分歌曲类型"),12);
            endpoints=new ComboBox{MinWidth=220,Margin=new Thickness(0,0,0,8),Padding=new Thickness(6)};endpoints.Items.Add(new LoopbackAudio.AudioEndpoint{Id=AudioCaptureHub.All,Label="全部播放设备（推荐）"});endpoints.Items.Add(new LoopbackAudio.AudioEndpoint{Label="系统默认播放设备"});endpoints.SelectedIndex=0;audioPanel.Children.Add(endpoints);audioPanel.Children.Add(Button("刷新播放设备",RefreshEndpoints));level=Text("00%",32,true,AccentColor);audioPanel.Children.Add(level);var meters=Columns(1,1);var left=Stack();left.Children.Add(Sub("低音（同一首歌）"));lows=new ProgressBar{Minimum=0,Maximum=1,Height=7,Margin=new Thickness(0,3,10,6),Foreground=B(AccentColor)};left.Children.Add(lows);left.Children.Add(Sub("中音（同一首歌）"));mids=new ProgressBar{Minimum=0,Maximum=1,Height=7,Margin=new Thickness(0,3,10,6),Foreground=B(Color.FromRgb(180,101,234))};left.Children.Add(mids);meters.Children.Add(left);var right=Stack();right.Children.Add(Sub("高音（同一首歌）"));highs=new ProgressBar{Minimum=0,Maximum=1,Height=7,Margin=new Thickness(0,3,0,6),Foreground=B(secondary)};right.Children.Add(highs);Grid.SetColumn(right,1);meters.Children.Add(right);audioPanel.Children.Add(meters);reactAll=new CheckBox{Content="让所有普通灯效也随音乐强弱变化",Foreground=B(TextColor),IsChecked=true,Margin=new Thickness(0,4,0,9)};audioPanel.Children.Add(reactAll);var ac=Card(audioPanel);ac.Margin=new Thickness(0,0,10,10);top.Children.Add(ac);
            var controls=Stack();controls.Children.Add(Section("装饰灯 / 灯条"));matrixAreas=new ComboBox{MinWidth=220,Margin=new Thickness(0,10,0,8),Padding=new Thickness(6)};matrixAreas.Items.Add("未识别物理区域 · 软件预览");matrixAreas.SelectedIndex=0;matrixAreas.SelectionChanged+=(o,a)=>{var area=matrixAreas.SelectedItem as LightingArea;matrix.Rows=area==null?4:area.Rows;matrix.Cols=area==null?98:area.Cols;matrix.Height=matrix.Rows<=4?82:245;matrix.Frame=null;matrix.InvalidateVisual();if(wireOrder!=null){loadingWire=true;int setting=0;if(area!=null)wireMappings.TryGetValue(area.Index,out setting);wireOrder.SelectedIndex=setting;loadingWire=false;}};controls.Children.Add(matrixAreas);
            matrixStatus=Sub("连接后自动读取真实装饰灯区域。");controls.Children.Add(matrixStatus);
            stripEnabled=new CheckBox{Content="同步所选装饰灯",IsChecked=true,Foreground=B(TextColor),Margin=new Thickness(0,8,0,8)};controls.Children.Add(stripEnabled);allAreas=new CheckBox{Content="同时同步所有识别到的装饰区",IsChecked=true,Foreground=B(TextColor),Margin=new Thickness(0,0,0,8)};controls.Children.Add(allAreas);
            stripMode=new ComboBox{Padding=new Thickness(6),Margin=new Thickness(0,5,0,8)};foreach(var item in new[]{"跟随主键盘","频谱","鼓点","渐变","波浪","呼吸","彩虹","流光","扫描","静态","音乐渐变","低音波纹","三频共振","高音星芒","低音推流","中高频频谱","环形声场","位置校验","全频律动"}.Concat(EffectEngine.MusicPresets))stripMode.Items.Add(item);stripMode.SelectedIndex=0;stripMode.SelectionChanged+=(o,e)=>{if(EffectEngine.IsAudio(stripMode.SelectedItem as string))StartCapture();};stripMode.Items.Add(ArtMode);controls.Children.Add(stripMode);controls.Children.Add(Button("文字与手绘  →",()=>{SelectZone(matrix.Rows==1&&matrix.Cols==12?Zone.Rear:Zone.Front);Navigate(ArtMode);}));wireOrder=new ComboBox{Padding=new Thickness(5),Margin=new Thickness(0,0,0,8)};foreach(var w in new[]{"行优先（官方协议默认）","行蛇形（仅校验后选）","列优先（仅校验后选）","列蛇形（仅校验后选）"})wireOrder.Items.Add(w);wireOrder.SelectedIndex=0;wireOrder.SelectionChanged+=(o,e)=>{if(loadingWire)return;var area=matrixAreas.SelectedItem as LightingArea;if(area!=null&&wireOrder.SelectedIndex>=0){wireMappings[area.Index]=wireOrder.SelectedIndex;areaHashes.Remove(area.Index);}};controls.Children.Add(wireOrder);
            var switches=new WrapPanel();stripReverse=new CheckBox{Content="左右反向",Foreground=B(TextColor),Margin=new Thickness(0,0,18,7)};stripFlip=new CheckBox{Content="上下反向",Foreground=B(TextColor),Margin=new Thickness(0,0,10,7)};switches.Children.Add(stripReverse);switches.Children.Add(stripFlip);controls.Children.Add(switches);controls.Children.Add(Sub("跟随主键盘时使用相同音乐灯效。所有播放声音均可参与；频谱只是一种可选表现方式。位置校验：左上红、右上绿、左下蓝、右下黄，中央白；一维灯带两端红绿。"));var sc=Card(controls);Grid.SetColumn(sc,1);top.Children.Add(sc);
            var display=Stack();display.Children.Add(WithGuide(Section("点阵实时预览"),"灯条只有一排亮？","先将灵敏度提高到 1.4×，再看是否有更多行亮起。若预览正常但实物方向不对，展开高级设置，选择对应灯区检查反向和排列。"));pixelOutput=Sub("RGB 输出峰值 0% · 非黑像素 0");display.Children.Add(pixelOutput);matrix.Height=82;matrix.Margin=new Thickness(0,8,0,8);display.Children.Add(matrix);body.Children.Add(Card(display));body.Children.Add(Fold("高级设置  ·  音源、频段和灯区映射",top));return Scroll(body);}
        ComboBox musicPicker;
        bool settingMusic;
        void UseMusicPicker(){
            if(musicPicker.SelectedIndex<0)return;
            stripMode.SelectedIndex=0;ChooseEffect((string)musicPicker.SelectedItem);
        }
        FrameworkElement BuildMusicPresets(){
            var panel=Stack();
            var bar=new WrapPanel();
            // The dropdown binds ItemsSource. Include every audio mode up front.
            var modes=new[]{"全频律动","频谱","鼓点"}.Concat(EffectEngine.MusicPresets)
                .Concat(EffectEngine.Names.Where(EffectEngine.IsAudio)).Distinct().ToArray();
            musicPicker=Dropdown(modes,0,166);
            musicPicker.SelectionChanged+=(s,e)=>{if(!settingMusic&&musicPicker.SelectedIndex>=0){
                stripMode.SelectedIndex=0;ChooseEffect((string)musicPicker.SelectedItem);
            }};
            bar.Children.Add(musicPicker);
            audioBtn=Button("试听灯效",()=>{if(!audio.Running&&!audio.Starting)UseMusicPicker();ToggleAudio();});
            audioLiveBtn=Button("同步到键盘",()=>Run(MusicSync),true);
            bar.Children.Add(audioBtn);bar.Children.Add(audioLiveBtn);
            bar.Children.Add(HelpDot("怎样跟随音乐？","先播放任意音乐，再点试听灯效，在上方看节奏。满意后点同步到键盘。\n\n不够顺滑就延长回落时间，没什么反应就提高灵敏度。灯总是亮满时降低灵敏度。"));
            panel.Children.Add(bar);
            musicChoice=Sub("先播放音乐，再点试听灯效。");panel.Children.Add(musicChoice);
            statusAudio=Sub("音频采集已关闭");Add(panel,statusAudio,12);
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,8,0,0)};
            string[] descriptions={"多层彩流跟随鼓点","高频驱动星点闪烁","低音带动波纹","旋转彩色追光","节拍双向扩散","五段频带联动"};
            var paletteA=new[]{Colors.DeepPink,Colors.MediumPurple,Colors.DeepSkyBlue,Colors.OrangeRed,Colors.Crimson,Colors.MediumSpringGreen};
            var paletteB=new[]{Colors.Gold,Colors.Cyan,Colors.MediumSpringGreen,Colors.Violet,Colors.HotPink,Colors.RoyalBlue};
            // Static sample thumbnails are generated from the same original effect renderer, no assets copied.
            var demo=new AudioSnapshot(Enumerable.Range(0,28).Select(i=>.35+.28*Math.Sin(i*.4)).ToArray(),.58,.72,true,.3);
            for(int i=0;i<EffectEngine.MusicPresets.Length;i++){
                string name=EffectEngine.MusicPresets[i];var content=Columns(1.15,1);content.IsHitTestVisible=false;
                var thumb=new MatrixView{Rows=4,Cols=28,Height=52,Frame=MatrixView.BuildFrame(4,28,demo,paletteA[i],paletteB[i],1,1,.7,.65,name,0,false,false)};
                var words=Stack();words.VerticalAlignment=VerticalAlignment.Center;
                words.Children.Add(Text(name,15,true));words.Children.Add(Sub(descriptions[i]));
                content.Children.Add(words);Grid.SetColumn(thumb,1);content.Children.Add(thumb);
                var card=Button(name,()=>SelectMusicPreset(name));card.Content=content;card.ToolTip=descriptions[i];card.Padding=new Thickness(8,5,8,8);card.Margin=new Thickness(0,0,8,8);card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                musicCards.Add(name,card);grid.Children.Add(card);
            }
            var colorPair=new Grid{Margin=new Thickness(0,4,8,0)};
            colorPair.ColumnDefinitions.Add(new ColumnDefinition());
            colorPair.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(70)});
            colorPair.ColumnDefinitions.Add(new ColumnDefinition());
            var left=BuildPaletteSide(false);var right=BuildPaletteSide(true);Grid.SetColumn(right,2);
            colorPair.Children.Add(left);colorPair.Children.Add(right);
            var swap=Button("⇄",()=>SwapPair(false));swap.FontSize=22;swap.Padding=T(0);swap.Width=42;swap.Height=38;
            swap.Margin=new Thickness(0,34,0,0);swap.HorizontalAlignment=HorizontalAlignment.Center;swap.VerticalAlignment=VerticalAlignment.Center;
            swap.ToolTip="交换主色和副色";System.Windows.Automation.AutomationProperties.SetName(swap,"交换主色和副色");
            Grid.SetColumn(swap,1);colorPair.Children.Add(swap);
            blendBar=new Border{Height=10,CornerRadius=new CornerRadius(5),Margin=new Thickness(0,9,8,0),ToolTip="主色到副色的渐变预览"};
            RefreshPalette();
            var knobs=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,4,0,12)};
            gain=Slider(.2,3,1);var gainLabel=Text("音乐灵敏度 1.0×",12,true);gain.ValueChanged+=(o,e)=>gainLabel.Text="音乐灵敏度 "+e.NewValue.ToString("0.0")+"×";
            stripBrightness=Slider(0,100,100);var stripLabel=Text("装饰灯亮度 100%",12,true);stripBrightness.ValueChanged+=(o,e)=>stripLabel.Text="装饰灯亮度 "+(int)e.NewValue+"%";
            ledFloorLabel=Text("灯珠阈值 35%",12,true);ledFloor=Slider(0,50,35);ledFloor.ToolTip="仅补偿音乐亮区，暗区保持熄灭。设为 0% 关闭补偿。";ledFloor.ValueChanged+=(o,e)=>{ledFloorLabel.Text="灯珠阈值 "+(int)e.NewValue+"%";areaHashes.Clear();lastHash=0;};
            knobs.Children.Add(LabKnob("灵敏度",gain,x=>x.ToString("0.0")+"×"));
            knobs.Children.Add(LabKnob("回落时间",releaseSlider,x=>Math.Round(x)+" ms"));
            knobs.Children.Add(LabKnob("亮度",stripBrightness,x=>Math.Round(x)+"%"));
            panel.Children.Add(knobs);
            var more=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,6,0,10)};
            more.Children.Add(LabKnob("速度",speed,x=>Math.Round(x)+"%"));
            more.Children.Add(LabKnob("起伏强度",depthSlider,x=>Math.Round(x)+"%"));
            more.Children.Add(LabKnob("灯珠阈值",ledFloor,x=>Math.Round(x)+"%"));
            var tune=Stack();tune.Children.Add(more);tune.Children.Add(grid);
            var palette=Stack();palette.Children.Add(colorPair);palette.Children.Add(blendBar);
            var options=new WrapPanel();
            foreach(var item in new[]{palette,tune}){
                var section=item;Button expand=null;string title=item==palette?"调整音乐配色":"更多调节与效果示例";
                section.Visibility=Visibility.Collapsed;
                expand=Button("＋  "+title,()=>{
                    bool show=section.Visibility!=Visibility.Visible;
                    section.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                    expand.Content=(show?"－  ":"＋  ")+title;
                });
                options.Children.Add(expand);
            }
            panel.Children.Add(options);panel.Children.Add(palette);panel.Children.Add(tune);
            return Glass(panel,true);
        }
        static Color MusicHex(string input){var v=input.Trim().TrimStart('#');if(v.Length!=6)throw new FormatException();return Color.FromRgb(byte.Parse(v.Substring(0,2),NumberStyles.HexNumber),byte.Parse(v.Substring(2,2),NumberStyles.HexNumber),byte.Parse(v.Substring(4,2),NumberStyles.HexNumber));}
        FrameworkElement BuildPaletteSide(bool second){
            var stack=Stack();var header=new DockPanel{Margin=new Thickness(0,0,0,5)};
            var chip=new Border{Width=34,Height=28,CornerRadius=new CornerRadius(5),BorderThickness=T(1),BorderBrush=B(LineColor),Margin=new Thickness(0,0,8,0)};
            header.Children.Add(chip);var name=second?"副色":"主色";var label=Text(name,14,true);label.Margin=new Thickness(0,0,9,0);header.Children.Add(label);
            var box=Input("",88);box.VerticalAlignment=VerticalAlignment.Center;box.Margin=new Thickness(0,0,8,0);box.MaxLength=7;box.ToolTip="输入六位 HEX 色值，按回车确认";
            System.Windows.Automation.AutomationProperties.SetName(box,name+" HEX");header.Children.Add(box);
            if(second){musicSecondary=box;chipB=chip;}else{musicPrimary=box;chipA=chip;}
            box.LostKeyboardFocus+=(o,e)=>CommitMusicHex(second);
            box.KeyDown+=(o,e)=>{if(e.Key==Key.Enter){CommitMusicHex(second);box.SelectAll();e.Handled=true;}else if(e.Key==Key.Escape){RefreshPalette();e.Handled=true;}};
            var chips=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            foreach(var color in new[]{Colors.Red,Colors.Orange,Colors.Gold,Colors.Lime,Colors.Cyan,Colors.Blue,Colors.BlueViolet,Colors.DeepPink,Colors.White,Colors.Black}){
                var value=color;var button=Button("",()=>SetMusicColor(second,value,null));
                button.Width=19;button.Height=19;button.Padding=T(0);button.Margin=new Thickness(2,1,0,1);
                button.Background=B(value);button.ToolTip=ColorMath.Hex(value);
                System.Windows.Automation.AutomationProperties.SetName(button,name+" "+ColorMath.Hex(value));chips.Children.Add(button);
            }
            header.Children.Add(chips);stack.Children.Add(header);
            var board=second?musicB:musicA;board.Height=117;board.Cursor=Cursors.Cross;
            board.Changed+=c=>SetMusicColor(second,c,board);stack.Children.Add(board);return stack;
        }
        void RefreshPalette(ColorBoard source=null){
            if(blendBar==null)return;
            if(source!=musicA)musicA.SetColor(paint);
            if(source!=musicB)musicB.SetColor(secondary);
            musicPrimary.Text=ColorMath.Hex(paint);musicSecondary.Text=ColorMath.Hex(secondary);
            chipA.Background=B(paint);chipB.Background=B(secondary);
            blendBar.Background=new LinearGradientBrush(paint,secondary,0);
        }
        void CommitMusicHex(bool second){
            var box=second?musicSecondary:musicPrimary;Color value;
            try{value=MusicHex(box.Text);}catch(FormatException){box.Text=ColorMath.Hex(second?secondary:paint);return;}
            if(value!=(second?secondary:paint))SetMusicColor(second,value,null);
            else box.Text=ColorMath.Hex(value);
        }
        void SetMusicColor(bool second,Color value,ColorBoard source){
            if(second)ChangeSecondary(value);else SetPaint(value,true,false);
            RefreshPalette(source);lastHash=0;areaHashes.Clear();
        }
        void ChangeSecondary(Color value,bool updateBoard=true){
            secondary=value;secondaryChip.Background=B(value);matrix.Secondary=value;
            if(editSecond)RefreshEditor(updateBoard);
        }
        void SwapPair(bool applyToKeys){
            var old=paint;SetPaint(secondary,true,applyToKeys);ChangeSecondary(old);
            RefreshPalette();areaHashes.Clear();lastHash=0;
        }
        void SelectMusicPreset(string name){if(stripMode!=null)stripMode.SelectedIndex=0;StartAudioEffect(name);}
        internal static BitmapImage LoadSponsorImage(string resource="AuroraLite.Sponsor"){
            // Only use the image bundled at build time. No external override or network request.
            using(var stream=typeof(MainWindow).Assembly.GetManifestResourceStream(resource)){
                if(stream==null)throw new InvalidDataException("缺少赞助图片");
                var image=new BitmapImage();
                image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=stream;image.EndInit();image.Freeze();
                return image;
            }
        }
        static void ShowCraftImage(Button owner,BitmapSource source){
            var popup=new Window{Owner=Window.GetWindow(owner),Title="DARKMAMIA · 手工作品",
                Background=B(BackgroundColor),WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(source.PixelWidth+20,SystemParameters.WorkArea.Width-32),
                Height=Math.Min(source.PixelHeight+55,SystemParameters.WorkArea.Height-32),
                ShowInTaskbar=false};
            var image=new Image{Source=source,Stretch=Stretch.Uniform,Margin=T(6)};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            popup.Content=image;
            popup.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;popup.Close();}};
            popup.ShowDialog();
        }
        static FrameworkElement SponsorPanel(Action dismiss){
            var panel=new Grid{Background=B(BackgroundColor),UseLayoutRounding=true};
            var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var body=new Grid{Margin=new Thickness(22,18,22,16),MinHeight=704};
            panel.Children.Add(scroll);scroll.Content=body;
            body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            body.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
            body.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var header=Stack();
            header.Children.Add(Text("支持 Aurora Lite",21,true));
            var note=Sub("LPL极光V2驱动  ·  所有功能均可免费使用，赞助完全自愿。");
            note.Margin=new Thickness(0,5,0,14);header.Children.Add(note);
            var maker=Stack();
            maker.Children.Add(Text("手工作品抖音：DARKMAMIA",16,true,AccentColor));
            var support=Text("对暗黑手作感兴趣的话，欢迎来抖音看看，支持一下我们自家的作品。",13);
            support.Margin=new Thickness(0,5,0,12);maker.Children.Add(support);
            var original=LoadSponsorImage("AuroraLite.DARKMAMIA");
            var preview=new Image{Source=new CroppedBitmap(original,new Int32Rect(26,55,1390,350)),Stretch=Stretch.Uniform};
            RenderOptions.SetBitmapScalingMode(preview,BitmapScalingMode.HighQuality);
            var gallery=new Button{Background=B(Colors.Transparent),BorderThickness=T(0),Padding=T(0),Content=preview,
                Cursor=Cursors.Hand,HorizontalContentAlignment=HorizontalAlignment.Stretch,ToolTip="点击查看 DARKMAMIA 作品原图"};
            System.Windows.Automation.AutomationProperties.SetName(gallery,"查看 DARKMAMIA 手工作品原图");
            gallery.Click+=(s,e)=>ShowCraftImage(gallery,original);
            maker.Children.Add(gallery);
            var hintArt=Sub("微恐风格  ·  点击图片放大");
            hintArt.Margin=new Thickness(0,6,0,10);maker.Children.Add(hintArt);
            var author=Text("软件作者抖音：Mantello    ID: 51626874952",13,true);
            author.Margin=new Thickness(0,11,0,0);
            maker.Children.Add(new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=buttonEdge,Child=author});
            var info=Card(maker);info.Padding=new Thickness(15,12,15,13);info.Margin=new Thickness(0,0,0,14);
            header.Children.Add(info);body.Children.Add(header);
            var image=new Image{Source=LoadSponsorImage(),Height=354,Stretch=Stretch.Uniform,SnapsToDevicePixels=true};
            System.Windows.Automation.AutomationProperties.SetName(image,"支付宝赞助二维码");
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
            Grid.SetRow(image,1);body.Children.Add(image);
            var footer=Stack();Grid.SetRow(footer,2);body.Children.Add(footer);
            var hint=Sub("请用支付宝扫码，付款前核对收款人。");
            hint.HorizontalAlignment=HorizontalAlignment.Center;hint.Margin=new Thickness(0,12,0,12);footer.Children.Add(hint);
            var close=Button("关闭",dismiss);close.Margin=T(0);close.HorizontalAlignment=HorizontalAlignment.Stretch;footer.Children.Add(close);
            return panel;
        }
        void ShowSponsor(){
            var window=new Window{Title="赞助开发",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(650,SystemParameters.WorkArea.Width-24),Height=Math.Min(916,SystemParameters.WorkArea.Height-24),
                Background=B(BackgroundColor),Foreground=B(TextColor),FontFamily=FontFamily,FontSize=FontSize,ShowInTaskbar=false,
                MinWidth=350,MinHeight=440,ResizeMode=ResizeMode.CanResizeWithGrip};
            window.Content=SponsorPanel(()=>window.Close());
            window.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Escape){args.Handled=true;window.Close();}};
            window.ShowDialog();
        }
        FrameworkElement BuildDevice(){var body=Stack();var p=Stack();p.Children.Add(Section("设备灯光基础参数"));deviceLightLabel=Sub("未连接设备");p.Children.Add(deviceLightLabel);baseBtn=Button("写入当前亮度和速度（保留模式）",()=>Run(WriteBase),true);baseBtn.HorizontalAlignment=HorizontalAlignment.Left;p.Children.Add(baseBtn);p.Children.Add(Sub("实时效果不会调用固件刷写或保存命令。此按钮只修改主键盘基础灯光参数。"));body.Children.Add(Card(p));var l=Stack();l.Children.Add(Text("通信记录",18,true));log=Sub("等待连接。");log.FontFamily=new FontFamily("Consolas");log.VerticalAlignment=VerticalAlignment.Top;log.TextWrapping=TextWrapping.Wrap;l.Children.Add(new ScrollViewer{Content=log,Height=320,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,12,0,0)});l.Children.Add(Button("复制记录",()=>{try{Clipboard.SetText(log.Text);}catch{} }));body.Children.Add(Card(l));return Scroll(body);}
        void Feedback(){if(feedbackBar==null)return;var dur=TimeSpan.FromMilliseconds(155);var scale=(ScaleTransform)feedbackBar.RenderTransform;scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(0,1,dur));feedbackBar.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(190)));}
        void Navigate(string name){
            if(demo&&name!=Lab)Demo(false);
            if(testing&&name!=CheckPage)StopCheck();
            if(currentPage==name&&model!=null&&pages[name].Visibility==Visibility.Visible&&miniStage.Children.Count>0)return;
            currentPage=name;PreviewPage();
            if(name==Lab){EnsureModel();trace.Reset();LabControls();labNext=0;}if(name==ArtMode){ShowZones();UpdateArtState();PreviewArt();}if(name=="音乐与点阵")RefreshPalette();if(!device.Connected)detail.Text=name==GuidePage?"探索灯光、点阵与按键响应":name==CheckPage?"逐键响应与实时行程":name==Lab?"键盘、点阵与灯条模拟":name==ArtMode?"主键盘、下灯条与背后灯条独立配色":name=="音乐与点阵"?"系统音频与灯光同步":name=="灯光工作室"?"键位配色与动态灯效":name=="性能设置"?"双键急停、快速触发与高级绑定":"固件信息与连接记录";if(pageTitle!=null)pageTitle.Text=name=="灯光工作室"?"灯光控制台":name;foreach(var pair in pages){pair.Value.Visibility=pair.Key==name?Visibility.Visible:Visibility.Collapsed;if(pair.Key==name&&IsLoaded&&SystemParameters.ClientAreaAnimation)pair.Value.BeginAnimation(OpacityProperty,new DoubleAnimation(.80,1,TimeSpan.FromMilliseconds(95)){FillBehavior=FillBehavior.Stop});}foreach(var item in nav){bool active=item.Key==name;item.Value.Foreground=active?ThemeLight:B(Tone("C9DDE4F6"));item.Value.Background=active?ActiveFill:Brushes.Transparent;
                item.Value.BorderBrush=Brushes.Transparent;navMarkers[item.Key].Opacity=active?1:0;
                item.Value.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;} }
        void FilterEffects(){if(category==null)return;int index=category.SelectedIndex;for(int i=0;i<EffectEngine.Names.Length;i++){var n=EffectEngine.Names[i];Button b;if(!effects.TryGetValue(n,out b))continue;bool show=index==4||index==0&&i<8||index==1&&i>=8&&i<17||index==2&&i>=17&&i<28||index==3&&i>=28;b.Visibility=show?Visibility.Visible:Visibility.Collapsed;}}
        void ChooseEffect(string m){if(effect!=m){transitionFrom=keyboard.Keys.Select(k=>k.Preview).ToArray();transitionAt=clock.Elapsed.TotalSeconds;effectTime=0;lastHash=0;}effect=m;if(category!=null&&effects.ContainsKey(m)&&effects[m].Visibility==Visibility.Collapsed){int idx=Array.IndexOf(EffectEngine.Names,m);category.SelectedIndex=idx<8?0:idx<17?1:idx<28?2:3;}foreach(var item in effects){item.Value.Background=item.Key==m?ActionFill:buttonGlass;item.Value.Foreground=B(item.Key==m?BackgroundColor:TextColor);}foreach(var item in musicCards){item.Value.BorderBrush=B(item.Key==m?AccentColor:LineColor);item.Value.Background=B(item.Key==m?Color.FromRgb(66,36,51):Color.FromRgb(36,39,47));}if(musicPicker!=null){settingMusic=true;
                try{musicPicker.SelectedIndex=Math.Max(0,musicPicker.Items.IndexOf(m));}
                finally{settingMusic=false;}}if(musicChoice!=null)musicChoice.Text=EffectEngine.IsAudio(m)?"当前动画："+m+" · 开启同步后输出到实体键盘":"先播放音乐，再点击试听灯效。"; }
        void SelectionInfo(){if(selected!=null)selected.Text="已选择 "+keyboard.Keys.Count(k=>k.Selected)+" 键";var chosen=keyboard.Keys.Where(k=>k.Selected).ToList();if(chosen.Count==1&&currentPage=="灯光工作室")Flash(keyboard.Keys.IndexOf(chosen[0]));if(chosen.Count>0&&chosen.All(k=>k.Paint==chosen[0].Paint))SetPaint(chosen[0].Paint,true,false);UpdateButtons();}
        void EditChannel(bool second){
            editSecond=second;
            editA.BorderBrush=!second?ThemeEdge:buttonEdge;editB.BorderBrush=second?ThemeEdge:buttonEdge;
            editA.Background=!second?ActiveFill:buttonGlass;editB.Background=second?ActiveFill:buttonGlass;
            RefreshEditor(true);
        }
        void RefreshEditor(bool updateBoard){
            var c=EditingColor;editingColor=true;
            try{
                if(updateBoard)colorBoard.SetColor(c);
                if(hex!=null)hex.Text=ColorMath.Hex(c);
                if(red!=null){red.Text=c.R.ToString();green.Text=c.G.ToString();blue.Text=c.B.ToString();}
                if(colorChip!=null)colorChip.Background=B(c);
            }finally{editingColor=false;}
        }
        void EditStudioColor(Color c,bool updateBoard){
            if(editSecond)ChangeSecondary(c,updateBoard);else SetPaint(c,updateBoard);
        }
        void SetPaint(Color c,bool updateBoard,bool apply=true){
            paint=c;matrix.Accent=c;if(!editSecond)RefreshEditor(updateBoard);
            if(apply){
                foreach(var k in keyboard.Keys.Where(k=>k.Selected)){k.Paint=c;if(effect=="静态"&&brightness!=null)k.Preview=ColorMath.Multiply(c,brightness.Value/100);}
                lastHash=0;labNext=0;keyboard.RefreshLights();
            }
        }
        void ParseHex(){if(editingColor||hex==null)return;try{var c=MusicHex(hex.Text);if(c!=EditingColor)EditStudioColor(c,true);else hex.Text=ColorMath.Hex(c);}catch(FormatException){RefreshEditor(true);}}
        void ParseRgb(){if(editingColor||red==null||green==null||blue==null)return;byte r,g,b;if(byte.TryParse(red.Text,out r)&&byte.TryParse(green.Text,out g)&&byte.TryParse(blue.Text,out b)){var c=Color.FromRgb(r,g,b);if(c!=EditingColor)EditStudioColor(c,true);}else RefreshEditor(true);}
        void OfficialUpdate(){if(MessageBox.Show("允许打开 IPI 官方在线驱动，检测键盘型号与官方固件？\n\n将在默认浏览器打开官方页面；下载和升级由官方页面确认，不会自动刷写。","官方固件更新",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;try{Process.Start(new ProcessStartInfo("https://dc.ipigame.cn/connect"){UseShellExecute=true});Log("已打开官方固件检测入口。");}catch(Exception ex){Log("无法打开官方入口："+ex.Message);}}
        void RefreshEndpoints(){try{var old=endpoints.SelectedItem as LoopbackAudio.AudioEndpoint;endpoints.Items.Clear();var all=new LoopbackAudio.AudioEndpoint{Id=AudioCaptureHub.All,Label="全部播放设备（推荐）"};endpoints.Items.Add(all);if(old!=null&&old.Id==all.Id)endpoints.SelectedItem=all;foreach(var item in LoopbackAudio.ListEndpoints()){endpoints.Items.Add(item);if(old!=null&&old.Id==item.Id)endpoints.SelectedItem=item;}if(endpoints.SelectedIndex<0)endpoints.SelectedIndex=0;}catch(Exception ex){endpoints.Items.Clear();endpoints.Items.Add(new LoopbackAudio.AudioEndpoint{Label="系统默认播放设备"});endpoints.SelectedIndex=0;Log("读取播放设备失败："+ex.Message);}}
        void StartAudioEffect(string mode){ChooseEffect(mode);StartCapture();}void StartCapture(){if(restoringSession)return;if(!audio.Running&&!audio.Starting){var endpoint=endpoints.SelectedItem as LoopbackAudio.AudioEndpoint;audio.Start(endpoint==null?AudioCaptureHub.All:endpoint.Id);audioBtn.Content="停止系统音频";Log("开始捕获所选播放设备。");}}
        void Log(string s){logs.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"  "+s);while(logs.Count>50)logs.Dequeue();if(log!=null)log.Text=String.Join("\n",logs);}
        async void Run(Func<Task> action){
            if(busy||closing)return;
            bool connected=device.Connected;
            busy=true;UpdateButtons();
            try{await action();}
            catch(Exception e){Log(e.Message);if(outputStatus!=null)outputStatus.Text=e.Message;}
            finally{
                busy=false;
                if(connected&&!device.Connected&&action!=ConnectFromWindow)ConnectionLost("设备通信中断。");
                UpdateButtons();
            }
        }
        async Task Connect(){TargetChanged();if(device.Connected){await StopAndRestore();device.Dispose();device.Areas.Clear();RefreshMatrixAreas();mapped=0;TargetChanged();Log("已断开键盘。");return;}await device.Connect();detail.Text="AURORA65-V2 · VID 1CA6 / PID 1A14 · 固件 "+device.Firmware+" · 协议 "+device.Protocol;deviceLightLabel.Text="读取的基础亮度 "+device.OriginalLighting[2]+"% · 速度 "+device.OriginalLighting[3]+"%";Log(AuroraDevice.DescribeLighting(0,device.OriginalLighting));await device.ReadLayout();try{await device.ReadAreas();}catch(Exception ex){Log("装饰区域识别失败："+ex.Message);device.Areas.Clear();}if(!device.Connected){await device.Connect();await device.ReadLayout();}RefreshMatrixAreas();SaveLightingDiagnostics();mapped=KeyboardModel.Map(keyboard.Keys,device.KeyCodes,device.Styles);TargetChanged();Log("已匹配 "+mapped+" / "+keyboard.Keys.Count+" 个物理键位。");outputStatus.Text=mapped>=60?"已连接，等待开启实时输出。":"映射不足，实时输出已锁定。";}
        async Task ToggleLive(){if(live){await StopAndRestore();return;}if(!device.Connected||mapped<60){Log("真实键位映射不足，不能启动输出。");return;}await PrepareArea();if(closing)return;device.ResumeFrames();outputConfirmed=false;live=true;SyncBackgroundTimer();cadence.Reset();lastHash=0;lastSend=0;lastMatrixSend=0;outputStatus.Text=activeMatrix==null?"正在输出主键盘 RGB 帧。":"正在输出主键盘与装饰区域。";Log("实时输出启动 · 自适应刷新，不写固件。");}
        List<LightingArea> OutputTargets(LightingArea chosen){
            return allAreas.IsChecked==true&&(stripMode.SelectedItem as string)!="位置校验"?device.Areas.Where(x=>x.Index>0&&((string)stripMode.SelectedItem!=ArtMode||FindArt(x.Rows,x.Cols)!=null)).ToList():new List<LightingArea>{chosen};
        }
        async Task PrepareArea(){var chosen=matrixAreas.SelectedItem as LightingArea;if(activeMatrix!=null||chosen==null||stripEnabled.IsChecked!=true)return;
            var targets=OutputTargets(chosen);areaBackups.Clear();areaHashes.Clear();areaSentAt.Clear();areaCursor=0;
            foreach(var area in targets){var original=await device.ReadLighting(area.Index);areaBackups.Add(area.Index,original);Log(AuroraDevice.DescribeLighting(area.Index,original));}
            SaveLightingDiagnostics();activeMatrix=chosen;lastMatrixSend=0;matrixStatus.Text="实体装饰区域："+String.Join(" / ",targets.Select(x=>x.Index+" · "+x.Cols+"×"+x.Rows));}
        // Save only device lighting parameters, not keypresses, audio or personal data.
        void SaveLightingDiagnostics(){
            if(device.OriginalLighting==null)return;
            try{var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AuroraLite");Directory.CreateDirectory(dir);
                var lines=new List<string>{"AURORA65-V2 Firmware "+device.Firmware+" Protocol "+device.Protocol,AuroraDevice.DescribeLighting(0,device.OriginalLighting)};
                foreach(var area in device.Areas){lines.Add("Area "+area.Index+" count "+area.Count+" "+area.Rows+"x"+area.Cols);byte[] data;if(areaBackups.TryGetValue(area.Index,out data))lines.Add(AuroraDevice.DescribeLighting(area.Index,data));}
                File.WriteAllLines(Path.Combine(dir,"device-lighting.txt"),lines);
            }catch(Exception ex){Log("本地参数记录未保存："+ex.Message);}
        }
        void RefreshMatrixAreas(){matrixAreas.Items.Clear();foreach(var area in device.Areas.Where(a=>a.Index>0).OrderByDescending(a=>a.Rows==4&&a.Cols==98).ThenByDescending(a=>a.Size))matrixAreas.Items.Add(area);if(matrixAreas.Items.Count==0)matrixAreas.Items.Add("未识别物理区域 · 软件预览");matrixAreas.SelectedIndex=0;matrixStatus.Text=matrixAreas.SelectedItem is LightingArea?"已识别："+String.Join(" / ",device.Areas.Select(x=>x.Kind+" "+x.Rows+"×"+x.Cols))+"。选择后开启同步。":"没有识别有效装饰区域，保留软件预览。";}
        async Task StopAndRestore(){if(!closing)RememberOutput();outputConfirmed=false;bool was=live;live=false;musicSyncActive=false;device.RequestFrameStop();while(sending)await Task.Delay(30);outputPixels.Clear();var backups=areaBackups.ToArray();activeMatrix=null;areaBackups.Clear();areaHashes.Clear();areaSentAt.Clear();if(was&&device.Connected&&device.OriginalLighting!=null){try{foreach(var item in backups){bool okMatrix=await device.WriteLighting(item.Key,item.Value);Log(okMatrix?"装饰灯 "+item.Key+" 原设置已恢复。":"装饰灯恢复未确认。");}bool ok=await device.WriteLighting(0,device.OriginalLighting);Log(ok?"原始灯光已恢复，回读一致。":"原始灯光恢复回读不一致。");}catch(Exception e){Log("恢复未确认："+e.Message+"；可用官方设置重新选择灯效。");}}if(outputStatus!=null)outputStatus.Text="实时输出已停止。";if(matrixStatus!=null)matrixStatus.Text="实体点阵输出已停止。";}
        async Task MusicSync(){if(live&&musicSyncActive){await StopAndRestore();await audio.StopAsync();return;}if(currentPage=="音乐与点阵")UseMusicPicker();StartCapture();for(int i=0;i<40&&!closing&&!audio.Running&&audio.Error==null;i++)await Task.Delay(75);if(closing)return;if(!audio.Running)throw new InvalidOperationException("无法启动系统音频："+(audio.Error??"播放设备未就绪"));if(!live)await ToggleLive();else await PrepareArea();musicSyncActive=live;outputStatus.Text=activeMatrix==null?"正在同步主键盘。":"主键盘与实体点阵同步已启动。";}
        void ToggleAudio(){if(audio.Running||audio.Starting){audio.StopAsync();audioBtn.Content="开启系统音频";statusAudio.Text="音频采集已关闭";if(live&&(musicSyncActive||EffectEngine.IsAudio(effect)||activeMatrix!=null&&EffectEngine.IsAudio(stripMode.SelectedIndex==0?effect:stripMode.SelectedItem as string)))Run(StopAndRestore);}else StartCapture();}
        async Task WriteBase(){if(live)throw new InvalidOperationException("请先停止实时输出。");var led=await device.ReadLighting(0);led[2]=(byte)brightness.Value;led[3]=(byte)speed.Value;bool ok=await device.WriteLighting(0,led);var actual=await device.ReadLighting(0);deviceLightLabel.Text="当前亮度 "+actual[2]+"% · 速度 "+actual[3]+"%";Log(ok?"基础灯光写入回读一致。":"基础灯光回读不一致。");}
        // While minimised only a live device needs light frames. Waking resets timing, not the selected animation.
        void SyncBackgroundTimer(){
            if(closing)return;
            if(WindowState==WindowState.Minimized){
                if(!live&&!testing&&!busy&&!sending&&!audio.Running&&!audio.Starting)timer.Stop();
                else if(!timer.IsEnabled){lastTick=clock.Elapsed.TotalSeconds;timer.Interval=TimeSpan.FromMilliseconds(16);timer.Start();}
                return;
            }
            lastTick=clock.Elapsed.TotalSeconds;labNext=nextMusicReadout=0;modelDirty=true;
            timer.Interval=TimeSpan.FromMilliseconds(16);timer.Start();
        }
        // Only the sender touches these buffers, and only after the preceding write completes.
        readonly Color[] keyOutput=new Color[AuroraDevice.Slots];
        readonly bool[] mappedSlots=new bool[AuroraDevice.Slots];
        readonly Dictionary<int,Color[]> outputPixels=new Dictionary<int,Color[]>();
        Color[] OutputFrame(LightingArea zone,AudioSnapshot a,double g,double floor,string mode,int dir,bool react){
            var art=mode==ArtMode?FindArt(zone.Rows,zone.Cols):null;
            double power=stripBrightness.Value/100;
            bool flip=stripFlip.IsChecked==true,rev=stripReverse.IsChecked==true;
            Color[] buffer;
            if(!outputPixels.TryGetValue(zone.Size,out buffer)){
                if(zone.Size<1||zone.Size>1500)throw new ArgumentOutOfRangeException();
                buffer=new Color[zone.Size];outputPixels.Add(zone.Size,buffer);
            }
            if(art!=null)return art.Render(power,rev,flip,buffer);
            return MatrixView.BuildFrame(zone.Rows,zone.Cols,a,paint,secondary,g,power,effectTime,beatPulse,
                mode==ArtMode?effect:mode,dir,rev,flip,react,floor,buffer);
        }
        double nextMusicReadout;
        void UpdateMatrixPreview(double now,AudioSnapshot a,double g,double floor,string mode,int dir,bool react,bool listening){
            matrix.Audio=a;matrix.Accent=paint;matrix.Secondary=secondary;matrix.Mode=mode;
            matrix.Gain=g;matrix.Power=stripBrightness.Value/100;matrix.Time=effectTime;
            matrix.Pulse=beatPulse;matrix.Direction=dir;
            matrix.Reverse=stripReverse.IsChecked==true;matrix.Flip=stripFlip.IsChecked==true;
            var custom=mode==ArtMode?FindArt(matrix.Rows,matrix.Cols):null;
            // A pending write may still be reading the last preview, even after stopping live mode.
            var buffer=sending?null:matrix.Frame;
            matrix.Frame=custom!=null?custom.Render(matrix.Power,matrix.Reverse,matrix.Flip,buffer):
                MatrixView.BuildFrame(matrix.Rows,matrix.Cols,a,paint,secondary,g,matrix.Power,effectTime,
                    beatPulse,mode==ArtMode?effect:mode,dir,matrix.Reverse,matrix.Flip,react,floor,buffer);
            if(currentPage!="音乐与点阵"||now<nextMusicReadout)return;
            nextMusicReadout=now+.12;
            int peak=0,lit=0;
            foreach(var c in matrix.Frame){
                int value=ColorMath.Peak(c);
                peak=Math.Max(peak,value);
                if(value>0)lit++;
            }
            pixelOutput.Text="RGB 帧峰值 "+(int)Math.Round(peak*100.0/255)+"% · 非黑像素 "+lit+"/"+matrix.Frame.Length+"（软件输出）";
            bool starting=audio.Starting;
            var error=audio.Error;
            endpoints.IsEnabled=!listening&&!starting;
            statusAudio.Text=error!=null?"音频异常："+error:listening?"● "+audio.EndpointLabel+" · 已采集 "+
                audio.SampleFrames.ToString("N0")+" 帧"+(a.Level<.005?" · 等待播放声音":" · 有音频信号"):
                starting?"正在连接播放设备…":"音频采集已关闭";
            audioBtn.Content=listening||starting?"停止试听":"试听灯效";
            level.Text=(int)(a.Level*100)+"%";lows.Value=a.Bass;mids.Value=a.Mid;
            highs.Value=Math.Max(a.Treble,a.Transient);
        }
        async void FrameTick(object sender,EventArgs e){
            if(closing)return;
            bool hidden=WindowState==WindowState.Minimized;
            if(hidden&&!live&&!testing){
                SyncBackgroundTimer();
                if(timer.IsEnabled&&timer.Interval.TotalMilliseconds!=150)timer.Interval=TimeSpan.FromMilliseconds(150);
                return;
            }
            bool listening=audio.Running;
            if(intro!=null&&!live&&!testing&&!listening){
                lastTick=clock.Elapsed.TotalSeconds;
                if(timer.Interval.TotalMilliseconds!=100)timer.Interval=TimeSpan.FromMilliseconds(100);
                return;
            }
            bool quiet=hidden&&live&&effect=="静态"&&!listening&&!audio.Starting&&
                (activeMatrix==null||stripMode.SelectedIndex==0||(string)stripMode.SelectedItem=="静态");
            bool idlePreview=!testing&&clock.Elapsed.TotalSeconds>pulseUntil&&!live&&!listening&&effect=="静态"&&currentPage!=Lab&&(currentPage!=GuidePage||!tourPlaying||!IsActive)&&currentPage!="音乐与点阵"&&(currentPage!=ArtMode||CurrentArt.Motion==0);
            var interval=TimeSpan.FromMilliseconds(quiet?90:idlePreview?65:16);
            if(timer.Interval!=interval)timer.Interval=interval;
            double now=clock.Elapsed.TotalSeconds,dt=Math.Min(.1,Math.Max(0,now-lastTick));
            lastTick=now;
            var raw=audio.Snapshot;var a=envelope.Advance(raw,dt);
            double g=gain.Value;double floor=ledFloor==null?.35:ledFloor.Value/100;
            bool react=listening&&reactAll!=null&&reactAll.IsChecked==true;
            bool rhythmic=listening&&(EffectEngine.IsAudio(effect)||EffectEngine.IsAudio(stripMode.SelectedItem as string)||react);
            effectTime+=dt*(.13+speed.Value/50)*(rhythmic?(.65+.85*ColorMath.Clamp((a.Level*.5+a.Bass*.35+a.Treble*.15)*g)):1);
            if(!Object.ReferenceEquals(raw,lastAudio)&&raw.Beat)beatPulse=1;else beatPulse*=Math.Exp(-dt*7);lastAudio=raw;
            int dir=direction.SelectedIndex;double power=brightness.Value/100;int hash=17;
            bool renderKeys=!hidden||(!sending&&cadence.MainReady(now)&&(!quiet||now-lastSend>=.45||lastHash==0));
            if(renderKeys){
                bool blend=effect!="静态"&&transitionFrom!=null&&now-transitionAt<.23;
                double t=blend?ColorMath.Clamp((now-transitionAt)/.23):0;
                double mix=t*t*(3-2*t);
                for(int i=0;i<keyboard.Keys.Count;i++){
                    var k=keyboard.Keys[i];
                    var target=KeyFrame(k,effect,paint,secondary,effectTime,a,g,beatPulse,dir,power,react,floor);
                    k.Preview=blend?ColorMath.Lerp(transitionFrom[i],target,mix):target;
                    hash=ColorMath.MixRgb(hash,k.Preview);
                }
            }
            if(!hidden&&currentPage=="灯光工作室"&&hash!=previewHash){previewHash=hash;keyboard.RefreshLights();}
            string strip=stripMode.SelectedItem as string;string mode=strip=="跟随主键盘"||strip==null?effect:strip;
            if(currentPage==ArtMode||mode==ArtMode){
                panelArt.Advance(dt);
                lineArt.Advance(dt);
                if(!hidden&&currentPage==ArtMode)PreviewArt();
            }
            if(!hidden&&(currentPage=="音乐与点阵"||activeMatrix!=null))
                UpdateMatrixPreview(now,a,g,floor,mode,dir,react,listening);
            if(!hidden)DrawLab(now,dt,a,mode,react);
            if(now-rateStart>=1){if(!hidden&&rateStatus!=null)rateStatus.Text=live?"传输实测 · 主键盘 "+rateMain+" 帧/秒 · 装饰区 "+rateArea+" 帧/秒":"预览 · 未发送硬件数据";rateStart=now;rateMain=rateArea=0;}
            if(live&&!busy&&(musicSyncActive||EffectEngine.IsAudio(effect)||activeMatrix!=null&&EffectEngine.IsAudio(mode))&&audio.Error!=null){Run(StopAndRestore);return;}
            if(testing||demo||!live||busy||sending||!device.Connected||mapped<60)return;
            LightingArea sendArea=null;Color[] dots=null;int dotHash=17;
            bool sendMain=renderKeys&&cadence.MainReady(now)&&(hash!=lastHash||now-lastSend>=.45);
            if(activeMatrix!=null&&cadence.AreaReady(now)&&
               (!quiet||areaBackups.Count>1||now-lastMatrixSend>=.45||areaSentAt.Count<areaBackups.Count)){
                var targets=device.Areas;
                for(int n=0;n<targets.Count;n++){
                    areaCursor%=targets.Count;
                    var candidate=targets[areaCursor++];
                    if(!areaBackups.ContainsKey(candidate.Index))continue;
                    bool primary=candidate.Index==activeMatrix.Index;
                    bool usePreview=!hidden&&primary&&matrix.Rows==candidate.Rows&&matrix.Cols==candidate.Cols;
                    var frame=usePreview?matrix.Frame:OutputFrame(candidate,a,g,floor,
                        mode,dir,react);
                    int order;
                    if(wireMappings.TryGetValue(candidate.Index,out order)&&order!=0)
                        frame=PixelMapper.ToWire(frame,candidate.Rows,candidate.Cols,order);
                    int value=ColorMath.MixFrame(17,frame);
                    int old;double sent;
                    if(areaHashes.TryGetValue(candidate.Index,out old)&&value==old&&
                       areaSentAt.TryGetValue(candidate.Index,out sent)&&now-sent<.45)continue;
                    sendArea=candidate;dots=frame;dotHash=value;
                    break;
                }
            }
            if(sendArea==null&&!sendMain)return;
            sending=true;
            try{
                if(sendMain){
                    double begin=clock.Elapsed.TotalSeconds;
                    Array.Clear(keyOutput,0,keyOutput.Length);
                    Array.Clear(mappedSlots,0,mappedSlots.Length);
                    foreach(var k in keyboard.Keys){
                        if(k.Slot<0)continue;
                        keyOutput[k.Slot]=k.Preview;
                        mappedSlots[k.Slot]=true;
                    }
                    await device.SendFrame(0,keyOutput,mappedSlots);
                    lastHash=hash;lastSend=clock.Elapsed.TotalSeconds;
                    cadence.MainDone(lastSend,lastSend-begin);rateMain++;
                }
                if(sendArea!=null&&activeMatrix!=null&&live){
                    double begin=clock.Elapsed.TotalSeconds;
                    await device.SendFrame(sendArea.Index,dots);
                    areaHashes[sendArea.Index]=dotHash;
                    lastMatrixSend=clock.Elapsed.TotalSeconds;
                    areaSentAt[sendArea.Index]=lastMatrixSend;
                    cadence.AreaDone(lastMatrixSend,lastMatrixSend-begin);rateArea++;
                }
                if(live&&!outputConfirmed&&lastSend>0&&areaSentAt.Count==areaBackups.Count){
                    outputConfirmed=true;
                    if(backgroundLogin){backgroundLogin=false;tray.Text="Aurora Lite · 已同步灯效";}
                    else RememberOutput();
                }
            }
            catch(Exception ex){ConnectionLost(ex.Message);}
            finally{sending=false;}
        }
        void UpdateButtons(){UpdateCheckControls();UpdateArtState();if(currentPage==Lab)LabControls();bool ready=device.Connected;bool idle=!busy&&!closing;if(connectBtn!=null){connectBtn.Content=ready?"断开设备":lostConnection?"重新连接":"连接键盘";retryConnection.IsEnabled=idle&&!testing&&!ready;connectBtn.IsEnabled=idle&&!testing;}if(status!=null){status.Text=testing&&hardwareTest?"●  测试中":busy?"●  处理中":ready?"●  已连接":"●  未连接";status.Foreground=B(ready?Color.FromRgb(98,212,155):SubColor);}if(liveBtn!=null){liveBtn.Content=live?"停止实时输出":"开启键盘实时输出";liveBtn.IsEnabled=idle&&ready&&mapped>=60;}if(restoreBtn!=null)restoreBtn.IsEnabled=idle&&ready&&live;if(endpoints!=null)endpoints.IsEnabled=!audio.Running&&!audio.Starting;if(matrixAreas!=null)matrixAreas.IsEnabled=idle&&!live;if(stripEnabled!=null)stripEnabled.IsEnabled=idle&&!live;if(allAreas!=null)allAreas.IsEnabled=idle&&!live;if(audioLiveBtn!=null){audioLiveBtn.Content=live&&musicSyncActive?"停止键盘同步":"同步到键盘";audioLiveBtn.IsEnabled=idle&&ready&&mapped>=60;}if(baseBtn!=null)baseBtn.IsEnabled=idle&&ready&&!live;KeyButtons();}
        void SavePreset(){var dlg=new SaveFileDialog{Filter="Aurora 配色|*.aurora",FileName="配色.aurora"};if(dlg.ShowDialog()!=true)return;try{var saved=Presets();if(currentPage==Lab&&demo){saved[1]=sampleMode;saved[7]="0";}File.WriteAllLines(dlg.FileName,saved);PresetMessage("已保存完整灯效方案。");}catch(Exception e){PresetMessage(e.Message);}}
        void PresetMessage(string message){Log(message);if(currentPage==ArtMode)artState.Text=message;if(currentPage==Lab){labMessage=message;messageUntil=clock.Elapsed.TotalSeconds+3;}}
        string[] Presets(){return new[]{"AURORA-LITE-6",effect,brightness.Value.ToString(CultureInfo.InvariantCulture),speed.Value.ToString(CultureInfo.InvariantCulture),ColorMath.Hex(paint),ColorMath.Hex(secondary),direction.SelectedIndex.ToString(),stripMode.SelectedIndex.ToString(),stripBrightness.Value.ToString(CultureInfo.InvariantCulture),stripReverse.IsChecked==true?"1":"0",stripFlip.IsChecked==true?"1":"0",gain.Value.ToString(CultureInfo.InvariantCulture),String.Join(",",wireMappings.OrderBy(x=>x.Key).Select(x=>x.Key+":"+x.Value)),panelArt.Pack(),lineArt.Pack(),(zone==Zone.Rear?"1":"0"),matrix.Rows+"x"+matrix.Cols}.Concat(keyboard.Keys.Select(k=>ColorMath.Hex(k.Paint))).Concat(new[]{
                depthSlider.Value.ToString("R",CultureInfo.InvariantCulture),
                releaseSlider.Value.ToString("R",CultureInfo.InvariantCulture),
                ledFloor.Value.ToString("R",CultureInfo.InvariantCulture)}).ToArray();}
        static double ParseRange(string s,double min,double max){double v=Double.Parse(s,CultureInfo.InvariantCulture);if(Double.IsNaN(v)||Double.IsInfinity(v)||v<min||v>max)throw new FormatException();return v;}
        void LoadPreset(){var dlg=new OpenFileDialog{Filter="Aurora 配色|*.aurora"};if(dlg.ShowDialog()!=true)return;try{ApplyPreset(File.ReadAllLines(dlg.FileName));if(demo)Demo(false);PresetMessage("已加载方案。");}catch(Exception e){PresetMessage("加载失败："+e.Message);}}
        void ApplyPreset(string[] p){
            double depth=72,release=140,floor=35;
            if(p.Length==keyboard.Keys.Count+20&&p[0]=="AURORA-LITE-6"){
                depth=ParseRange(p[p.Length-3],0,100);release=ParseRange(p[p.Length-2],65,350);floor=ParseRange(p[p.Length-1],0,50);
                p=p.Take(p.Length-3).ToArray();p[0]="AURORA-LITE-5";
            }
            bool v4=p.Length==keyboard.Keys.Count+17&&(p[0]=="AURORA-LITE-4"||p[0]=="AURORA-LITE-5");bool v3=v4||p.Length==keyboard.Keys.Count+13&&p[0]=="AURORA-LITE-3";bool v2=v3||p.Length==keyboard.Keys.Count+12&&p[0]=="AURORA-LITE-2";bool v1=p.Length==keyboard.Keys.Count+4&&p[0]=="AURORA-LITE-1";if((!v2&&!v1)||!effects.ContainsKey(p[1]))throw new FormatException("文件格式不匹配。");var colors=p.Skip(v4?17:v3?13:v2?12:4).Select(x=>(Color)ColorConverter.ConvertFromString(x)).ToList();double b=ParseRange(p[2],0,100),speedValue=ParseRange(p[3],0,100);Color main=v2?(Color)ColorConverter.ConvertFromString(p[4]):colors[0],second=v2?(Color)ColorConverter.ConvertFromString(p[5]):secondary;int dir=v2?(int)ParseRange(p[6],0,3):0,strip=v2?(int)ParseRange(p[7],0,stripMode.Items.Count-1):0;double sb=v2?ParseRange(p[8],0,100):100,ag=v2?ParseRange(p[11],.2,3):1;
            var loadedMappings=new Dictionary<byte,int>();if(v3&&!String.IsNullOrWhiteSpace(p[12]))foreach(var kv in p[12].Split(',')){var parts=kv.Split(':');byte id;int order;if(parts.Length!=2||!byte.TryParse(parts[0],out id)||id<1||id>5||!int.TryParse(parts[1],out order)||order<0||order>3||loadedMappings.ContainsKey(id))throw new FormatException("区域映射记录无效");loadedMappings.Add(id,order);}if(v4){
                var panel=StripArt.Unpack(p[13],4,98);var line=StripArt.Unpack(p[14],1,12);
                if(p[15]!="0"&&p[15]!="1")throw new FormatException("灯区无效");
                var target=matrixAreas.Items.OfType<LightingArea>().FirstOrDefault(x=>x.Rows+"x"+x.Cols==p[16]);
                if((string)stripMode.Items[strip]==ArtMode&&device.Connected&&(target==null||live&&matrixAreas.SelectedItem!=target))throw new FormatException("灯区不匹配，请停止输出并检查连接");
                if(!live&&target!=null)matrixAreas.SelectedItem=target;
                if(!live&&(string)stripMode.Items[strip]==ArtMode){stripEnabled.IsChecked=true;allAreas.IsChecked=true;}
                panelArt=panel;lineArt=line;SelectZone(p[15]=="1"?Zone.Rear:Zone.Front);
            }
            if(v3){wireMappings.Clear();areaHashes.Clear();foreach(var item in loadedMappings)wireMappings.Add(item.Key,item.Value);var area=matrixAreas.SelectedItem as LightingArea;int order=0;if(area!=null)wireMappings.TryGetValue(area.Index,out order);loadingWire=true;wireOrder.SelectedIndex=order;loadingWire=false;}for(int i=0;i<colors.Count;i++)keyboard.Keys[i].Paint=colors[i];SetPaint(main,true,false);ChangeSecondary(second);RefreshPalette();brightness.Value=b;speed.Value=speedValue;direction.SelectedIndex=dir;stripMode.SelectedIndex=strip;stripBrightness.Value=sb;stripReverse.IsChecked=v2&&p[9]=="1";stripFlip.IsChecked=v2&&p[10]=="1";gain.Value=ag;depthSlider.Value=depth;releaseSlider.Value=release;ledFloor.Value=floor;ChooseEffect(p[1]);ShowZones();UpdateArtState();if(currentPage==Lab)LabControls();}

        void TestPalette(){
            var before=keyboard.Keys.Select(k=>k.Paint).ToArray();
            foreach(int w in new[]{298,492}){
                musicA.Measure(new Size(w,117));musicA.Arrange(new Rect(0,0,w,117));
                musicA.PickAt(new Point(w-10,2));
                if(paint!=Colors.Red||musicPrimary.Text!="#FF0000")throw new Exception("hue strip red");
                musicA.PickAt(new Point(2,2));
                if(paint!=Colors.White)throw new Exception("white corner");
                musicA.PickAt(new Point(w-35,115));
                if(paint!=Colors.Black)throw new Exception("black corner");
                musicA.PickAt(new Point(w-35,2));
                if(paint!=Colors.Red)throw new Exception("red corner");
            }
            musicSecondary.Text="0000ff";CommitMusicHex(true);
            musicSecondary.Text="invalid";CommitMusicHex(true);
            if(secondary!=Colors.Blue||musicSecondary.Text!="#0000FF")throw new Exception("hex rollback");
            SwapPair(false);
            var stops=((LinearGradientBrush)blendBar.Background).GradientStops;
            if(paint!=Colors.Blue||secondary!=Colors.Red||stops[0].Color!=paint||stops[1].Color!=secondary)throw new Exception("gradient swap");
            EditChannel(true);EditStudioColor(Colors.BlueViolet,true);
            if(EditingColor!=Colors.BlueViolet||paint!=Colors.Blue||!before.SequenceEqual(keyboard.Keys.Select(k=>k.Paint)))throw new Exception("per-key colors changed");
            EditChannel(false);EditStudioColor(Colors.Gold,true);
            if(keyboard.Keys.First(k=>k.Label=="A").Paint!=Colors.Gold||keyboard.Keys.Any(k=>k.Label!="A"&&k.Paint==Colors.Gold))throw new Exception("primary selection");
        }
        void TestBackground(){
            WindowState=WindowState.Minimized;SyncBackgroundTimer();
            if(timer.IsEnabled)throw new Exception("idle timer");
            live=true;SyncBackgroundTimer();
            if(!timer.IsEnabled)throw new Exception("live timer restart");
            live=false;SyncBackgroundTimer();
            WindowState=WindowState.Normal;SyncBackgroundTimer();
            if(!timer.IsEnabled)throw new Exception("restore timer");
            var sample=new AudioSnapshot(Enumerable.Repeat(.05,28).ToArray(),.12,.1,false);
            foreach(var zone in new[]{new LightingArea(1,1,4,98),new LightingArea(2,1,1,12)}){
                foreach(var mode in new[]{"静态","波浪","五频跃动",ArtMode}){
                    var actual=OutputFrame(zone,sample,1,.35,mode,0,false);
                    var expected=mode==ArtMode?FindArt(zone.Rows,zone.Cols).Render(stripBrightness.Value/100,stripReverse.IsChecked==true,stripFlip.IsChecked==true):
                        MatrixView.BuildFrame(zone.Rows,zone.Cols,sample,paint,secondary,1,stripBrightness.Value/100,effectTime,beatPulse,mode,0,stripReverse.IsChecked==true,stripFlip.IsChecked==true,false,.35);
                    if(!actual.SequenceEqual(expected))throw new Exception("background mismatch "+mode);
                }
            }
            outputPixels.Clear();
        }
        public void OfflineUiTest(){try{TestBackground();TestAppearance();Navigate(GuidePage);
            var saved=Presets();for(int i=0;i<6;i++){ChooseTour(i);TourFrame(2);if(!pages.ContainsKey(targets[i])||!saved.SequenceEqual(Presets()))throw new Exception("guide isolation");}
            var layoutRoot=(FrameworkElement)Content;layoutRoot.Measure(new Size(964,680));layoutRoot.Arrange(new Rect(0,0,964,680));layoutRoot.UpdateLayout();
            Navigate(Lab);
            foreach(int h in new[]{754,760,766,760}){
                layoutRoot.Measure(new Size(1060,h));layoutRoot.Arrange(new Rect(0,0,1060,h));layoutRoot.UpdateLayout();
                if(Math.Abs(stage3D.Height-Math.Max(206,Math.Min(343,pageHost.ActualWidth*.30)))>.01)
                    throw new Exception("3D viewport must not depend on scrollbars");
            }
            Navigate("灯光工作室");layoutRoot.UpdateLayout();model.View(0,83,1);
            int picked=model.HitKey(new Point(model.ActualWidth/2,model.ActualHeight/2));
            if(picked<0||keyboard.Keys[picked].Y!=2)throw new Exception("3d hit "+picked);
            model.Pick(picked);if(!keyboard.Keys[picked].Selected||keyboard.Keys.Count(k=>k.Selected)!=1)throw new Exception("3d selection");
            var beforeMode=effect;
            foreach(string mode in EffectEngine.Names.Where(EffectEngine.IsAudio)){
                ChooseEffect(mode);
                if((string)musicPicker.SelectedItem!=mode||musicPicker.Items.Cast<string>().Count(x=>x==mode)!=1)
                    throw new Exception("music selection: "+mode);
            }
            ChooseEffect(beforeMode);
            TestCheck();TestKeyUI();TestIntro();TestArt();TestZoneColors();TestLab();var craft=LoadSponsorImage("AuroraLite.DARKMAMIA");if(craft.PixelWidth!=1449||craft.PixelHeight!=506)throw new Exception("DARKMAMIA dimensions");var sponsor=LoadSponsorImage();if(sponsor.PixelWidth!=1182||sponsor.PixelHeight!=1772)throw new Exception("Sponsor image dimensions");keyboard.Select(k=>k.Label=="A");SetPaint(Colors.Lime,true);if(keyboard.Keys.First(k=>k.Label=="A").Paint!=Colors.Lime||keyboard.Keys.Where(k=>k.Label!="A").Any(k=>k.Paint==Colors.Lime))throw new Exception("single key edit");ChooseEffect("渐变");SetPaint(Colors.Blue,true);if(effect!="渐变")throw new Exception("effect edit");Navigate("音乐与点阵");TestPalette();stripMode.SelectedIndex=3;matrix.Rows=1;matrix.Cols=96;matrix.Frame=MatrixView.BuildFrame(1,96,AudioSnapshot.Silence,paint,secondary,1,1,1,0,"渐变",0,false,false);if(matrix.Frame.Length!=96)throw new Exception("strip UI");foreach(var n in pages.Keys.ToArray()){Navigate(n);if(model.Parent!=(n==Lab?stage3D:n==GuidePage?tourStage:miniStage)||pages.Count(p=>p.Value.Visibility==Visibility.Visible)!=1)throw new Exception("navigation");}if(EffectEngine.Names.Length!=effects.Count||musicCards.Count!=EffectEngine.MusicPresets.Length)throw new Exception("effect buttons");foreach(var name in EffectEngine.MusicPresets){ChooseEffect(name);if(effect!=name||!stripMode.Items.Contains(name)||((SolidColorBrush)musicCards[name].BorderBrush).Color!=AccentColor)throw new Exception("music preset UI "+name);}}finally{timer.Stop();tray.Dispose();}}
        public void RenderPreview(string path,string page=null){
            if(page!=null&&page.StartsWith("tour")){
                Navigate(GuidePage);ChooseTour(page=="tourstrip"?3:page=="tourkeys"?5:0);
                startTour=0;tourPlaying=true;
            }else Navigate("灯光工作室");
            if(page!=null&&page.StartsWith("lab")){
                Navigate(Lab);Demo(true);
                if(page=="labheart")LabEffect("对称心跳");
                if(page=="labfront")model.View(0,10,1);
                if(page=="labrear")model.View(180,17,1);
                if(page=="labtop")model.View(0,83,1);
                int steps=page=="labtail"?123:page=="labsilent"?490:106;
                for(int j=0;j<steps;j++){
                    StepDemo();
                    if(j%3==0||j==steps-1)DrawLab(j*.02,0,AudioSnapshot.Silence,"静态",false);
                }
            }else if(page=="art"||page=="artmain"||page=="artsmall"||page=="artline"||page=="clock"||page=="pages"){Navigate(ArtMode);if(page=="clock")ChangeMotion(6);if(page=="pages"){caption.Text="MANTELLO | GG | ♥";ChangeMotion(5);}if(page=="artline")SelectZone(Zone.Rear);if(page=="artmain")SelectZone(Zone.Main);}else if(page=="performance"||page=="perfsmall"||page=="dks"||page=="rt"){Navigate("性能设置");ShowKeyMode(page=="dks"?1:page=="rt"?8:6);}else if(page=="device")Navigate("设备与日志");else if(page=="audio"||page=="compact"){Navigate("音乐与点阵");matrix.Rows=4;matrix.Cols=98;matrix.Height=82;ChooseEffect("五频跃动");matrix.Mode="五频跃动";var sample=new AudioSnapshot(Enumerable.Repeat(.04,28).ToArray(),.025,.04,false);matrix.Frame=MatrixView.BuildFrame(4,98,sample,paint,secondary,1,1,2,0,"五频跃动",0,false,false,false,.35);pixelOutput.Text="离线校验示例 · 35% 可见阈值";}if(page=="check"||page=="checksmall"){
                Navigate(CheckPage);for(int i=0;i<67;i++)keyboard.Keys[i].Slot=i;BeginCheck(true);
                for(int i=0;i<67;i++)if("WASD".Contains(keyboard.Keys[i].Label)){ObserveSample(i,625,1);ObserveSample(i,1275,1);if(keyboard.Keys[i].Label!="D")ObserveSample(i,0,0);}
                RefreshCheck();checkText.Text="离线演示    /    示例数据，不代表实机读数";
            }
            if(page!=null&&page.StartsWith("intro-")){PlayIntro(false);intro.SetValue(CapeIntro.TimeProperty,double.Parse(page.Substring(6),CultureInfo.InvariantCulture));}bool sponsor=page=="sponsor",shortcuts=page=="shortcuts";var root=shortcuts?ShortcutGuide(()=>{}):sponsor?SponsorPanel(()=>{}):(FrameworkElement)Content;
            if(sponsor||shortcuts){System.Windows.Documents.TextElement.SetFontFamily(root,FontFamily);System.Windows.Documents.TextElement.SetFontSize(root,FontSize);}
            if(page=="tourlook"||page=="tourlooksmall"){ApplyAppearance(new Look{Theme=1});OpenAppearance();}if(!sponsor&&currentPage!=Lab){if(currentPage==ArtMode)PreviewArt();DrawLab(1,0,AudioSnapshot.Silence,stripMode.SelectedIndex==0?effect:(string)stripMode.SelectedItem,false);}
            bool compact=page=="tourlooksmall"||page=="toursmall"||page=="checksmall"||page=="perfsmall"||page=="labsmall"||page=="artsmall"||page=="compact"||page=="compactstudio";int width=shortcuts?720:sponsor?632:compact?964:1360,height=shortcuts?575:sponsor?866:compact?680:900;
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);bmp.Render(root);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));using(var file=File.Create(path))png.Save(file);timer.Stop();tray.Dispose();}
        public void OfflineCloseTest(string path){
            // A hidden window plus simulated in-flight work, no HID, no visible desktop interaction.
            var frame=new DispatcherFrame();var sw=Stopwatch.StartNew();bool done=false;Closed+=(sender,args)=>{done=true;frame.Continue=false;};busy=true;
            var release=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(800)};release.Tick+=(sender,args)=>{busy=false;release.Stop();};release.Start();
            var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};timeout.Tick+=(sender,args)=>{frame.Continue=false;timeout.Stop();};timeout.Start();
            quitting=true;OnClosing(this,new System.ComponentModel.CancelEventArgs());long immediate=sw.ElapsedMilliseconds;Dispatcher.PushFrame(frame);timeout.Stop();release.Stop();if(!done||immediate>150)throw new Exception("close regression: "+immediate);
            File.WriteAllLines(path,new[]{"Close handler synchronous time: "+immediate+" ms","Cleanup finished: "+sw.ElapsedMilliseconds+" ms","Simulated pending work: 800 ms","Hidden window: passed"});
        }
        async Task ShutdownCleanup(){var stopped=audio.StopAsync();while(busy)await Task.Delay(20);try{await StopAndRestore();}catch{}await stopped;}
        async void OnClosing(object sender,System.ComponentModel.CancelEventArgs e){if(exitAfterRestore)return;e.Cancel=true;if(keyWriting){keyState.Text="写入校验中，请稍后再关闭。";return;}if(closing)return;
            if(started&&!quitting){
                // Defer Hide until WPF has finished cancelling the Close request.
                await Dispatcher.InvokeAsync(new Action(()=>{
                    if(closing||quitting)return;
                    if(WindowState==WindowState.Minimized)ParkStudio();
                    else WindowState=WindowState.Minimized;
                }));
                return;
            }
            closing=true;SaveSession();if(testing)StopCheck();EndIntro();timer.Stop();device.RequestFrameStop();Hide();tray.Visible=false;
            try{await Task.WhenAny(ShutdownCleanup(),Task.Delay(3000));}catch{}try{await Task.WhenAny(Task.Run(()=>device.Dispose()),Task.Delay(250));}catch{}tray.Dispose();exitAfterRestore=true;Close();}
    }
}
















