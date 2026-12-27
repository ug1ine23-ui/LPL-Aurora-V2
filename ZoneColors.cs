using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace AuroraLite {
    internal sealed partial class MainWindow {
        // Only the editor focus changes when switching zones. The two canvases stay independent.
        enum Zone { Main, Front, Rear }
        Zone zone=Zone.Front;
        readonly Button[] zoneTabs=new Button[3];
        readonly Border[] zoneChips=new Border[3];
        readonly TextBlock[] zoneNotes=new TextBlock[3];
        readonly ColorBoard zoneBoard=new ColorBoard{Height=134,Margin=new Thickness(0,10,0,1),Cursor=Cursors.Cross,Visibility=Visibility.Collapsed};
        TextBox zoneHex;
        Button more;
        TextBlock zoneLabel,mainNote;
        CheckBox brushOnly,keepEffect,magnify;
        FrameworkElement stripControls,mainControls;
        Color ZoneColor{get{return zone==Zone.Main?paint:CurrentArt.Ink;}}
        void SelectZone(Zone next){
            if(zone==Zone.Main&&next!=Zone.Main)zoneBoard.Visibility=Visibility.Collapsed;
            if(next==Zone.Main)zoneBoard.Visibility=Visibility.Visible;
            boardDragging=false;zone=next;
            brushOnly.IsChecked=false;
            RefreshArt();
        }
        void ShowZones(bool movePicker=true){
            if(zoneHex==null)return;
            more.Content=zoneBoard.Visibility==Visibility.Visible?"收起色板":"自定义";
            var a=CurrentArt;
            bool main=zone==Zone.Main;
            bool drawing=!main&&!a.IsText;
            stripControls.Visibility=main?Visibility.Collapsed:Visibility.Visible;
            mainControls.Visibility=main?Visibility.Visible:Visibility.Collapsed;
            brushOnly.Visibility=drawing?Visibility.Visible:Visibility.Collapsed;
            zoneLabel.Text=main?"键盘主色":a.IsText?(a.Motion==6?"时钟颜色":"文字颜色"):brushOnly.IsChecked==true?"画笔颜色":"整条换色";
            zoneNotes[0].Text=effect=="静态"?"全键主色":effect;
            zoneNotes[1].Text=panelArt.Motion==6?"数字时钟":panelArt.IsText?"文字 · 4 × 98":"画布 · 4 × 98";
            zoneNotes[2].Text="灯带 · 1 × 12";
            for(int i=0;i<3;i++){
                bool on=i==(int)zone;
                zoneTabs[i].Background=on?ActiveFill:buttonGlass;
                zoneTabs[i].BorderBrush=on?ThemeEdge:buttonEdge;
                zoneNotes[i].Foreground=on?ThemeLight:B(SubColor);
            }
            zoneChips[0].Background=B(paint);
            zoneChips[1].Background=panelArt.IsText&&panelArt.Tint==1?new LinearGradientBrush(panelArt.Ink,Color.FromRgb(65,219,255),0):
                panelArt.IsText&&panelArt.Tint==2?(Brush)new LinearGradientBrush(new GradientStopCollection{
                    new GradientStop(Colors.Red,0),new GradientStop(Colors.Gold,.25),new GradientStop(Colors.Lime,.5),
                    new GradientStop(Colors.DeepSkyBlue,.75),new GradientStop(Colors.Magenta,1)},0):B(panelArt.Ink);
            zoneChips[2].Background=B(lineArt.Ink);
            zoneHex.Text=ColorMath.Hex(ZoneColor);zoneHex.BorderBrush=B(LineColor);
            if(movePicker)zoneBoard.SetColor(ZoneColor);
            mainNote.Text=keepEffect.IsChecked==true&&effect!="静态"?"调整「"+effect+"」的主色，部分多彩灯效使用独立配色。":"选色会将全部 67 键设为同一静态颜色。";
        }
        void SetZoneColor(Color c,bool all=false,bool fromBoard=false){
            bool brush=!all&&zone!=Zone.Main&&!CurrentArt.IsText&&brushOnly.IsChecked==true;
            if(all||zone==Zone.Main){
                bool solid=all||effect=="静态"||keepEffect.IsChecked!=true;
                if(solid){
                    if(effect!="静态")ChooseEffect("静态");
                    if(keyboard.Keys.Any(k=>!k.Selected))keyboard.Select(k=>true);
                }
                SetPaint(c,true,solid);
            }
            foreach(var a in new[]{panelArt,lineArt}){
                if(!all&&(zone==Zone.Main||a!=CurrentArt))continue;
                a.Ink=c;
                if(a.IsText){
                    a.Tint=0;
                    if(a==CurrentArt)tintMode.SelectedIndex=0;
                }else if(!brush){
                    a.Recolor(c,fromBoard&&boardDragging);
                }
                if(a==CurrentArt){pixelGrid.Ink=c;pixelGrid.InvalidateVisual();}
            }
            if(fromBoard)boardDragging=true;
            if(zone!=Zone.Main&&!CurrentArt.IsText)canvasNote.Text=pixelGrid.Ink==Colors.Black?"橡皮擦已开启，选颜色切回画笔":"左键绘制，右键擦除";
            ShowZones(!fromBoard);PreviewArt();labNext=0;modelDirty=true;
        }
        bool boardDragging;
        void CommitZoneHex(){
            try{
                Color c=MusicHex(zoneHex.Text);
                SetZoneColor(c);
            }catch(FormatException){zoneHex.BorderBrush=B(AccentColor);}
        }
        void TestZoneColors(){
            var before=Presets();
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".aurora");
            try{
                Navigate(ArtMode);SelectZone(Zone.Front);
                caption.Text="MANTELLO";ChangeMotion(3);tintMode.SelectedIndex=2;
                var canvas=panelArt.Pixels.ToArray();
                var rear=lineArt.Pack();var primary=paint;
                zoneHex.Text="#33AAFF";CommitZoneHex();
                var ink=MusicHex("#33AAFF");
                if(panelArt.Tint!=0||panelArt.Ink!=ink||!panelArt.Pixels.SequenceEqual(canvas)||
                   !artPreview.Frame.Contains(ink)||artPreview.Frame.Any(c=>c!=Colors.Black&&c!=ink)||
                   lineArt.Pack()!=rear||primary!=paint)throw new Exception("independent text colour");
                SelectZone(Zone.Rear);lineArt.Pixels[0]=Colors.Black;
                SetZoneColor(Colors.Gold);
                if(panelArt.Ink!=ink||lineArt.Pixels[0]!=Colors.Black||lineArt.Pixels.Skip(1).Any(c=>c!=Colors.Gold))
                    throw new Exception("rear pattern mask");
                SetZoneColor(Colors.Black,false,true);SetZoneColor(Colors.Gold,false,true);boardDragging=false;
                if(lineArt.Pixels[0]!=Colors.Black||lineArt.Pixels[1]!=Colors.Gold)throw new Exception("drag mask");
                brushOnly.IsChecked=true;SetZoneColor(Colors.Magenta);
                if(pixelGrid.Ink!=Colors.Magenta||lineArt.Pixels[1]!=Colors.Gold)throw new Exception("brush isolation");
                SelectZone(Zone.Main);keyboard.Select(k=>k.Label=="A");SetZoneColor(Colors.Lime);
                if(keyboard.Keys.Any(k=>k.Paint!=Colors.Lime)||lineArt.Pixels[1]!=Colors.Gold||panelArt.Ink!=ink)
                    throw new Exception("main colour selection");
                SelectZone(Zone.Front);stripMode.SelectedItem=ArtMode;
                var saved=Presets();SaveDesign(path);SaveDesign(path);
                SetZoneColor(Colors.White,true);
                if(keyboard.Keys.Any(k=>k.Paint!=Colors.White)||lineArt.Pixels[1]!=Colors.White||
                    panelArt.Tint!=0||panelArt.Ink!=Colors.White)throw new Exception("match all colours");
                LoadDesign(path);
                if(!Presets().SequenceEqual(saved)||live||audio.Running||audio.Starting)throw new Exception("session round trip");
                foreach(var area in new[]{new LightingArea(1,1,1,12),new LightingArea(2,1,4,98)}){
                    var frame=OutputFrame(area,AudioSnapshot.Silence,1,0,ArtMode,0,false);
                    if(!frame.SequenceEqual(FindArt(area.Rows,area.Cols).Render(1,false,false)))throw new Exception("zone output");
                }
            }finally{
                if(File.Exists(path))File.Delete(path);
                ApplyPreset(before);Navigate("灯光工作室");
            }
        }
        FrameworkElement BuildZoneColors(){
            var panel=Stack();
            var tabs=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,0,-8,10)};
            string[] names={"主键盘","下灯条","背后灯条"};
            for(int i=0;i<3;i++){
                var target=(Zone)i;
                var tab=Button(names[i],()=>SelectZone(target));
                tab.Padding=new Thickness(12,8,12,8);tab.Margin=new Thickness(0,0,8,0);
                tab.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var row=new DockPanel();
                zoneChips[i]=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(7),Margin=new Thickness(0,0,10,0),
                    BorderThickness=T(1),BorderBrush=B(Tone("55FFFFFF"))};
                row.Children.Add(zoneChips[i]);row.Children.Add(Text(names[i],15,true));
                zoneNotes[i]=Sub("");zoneNotes[i].HorizontalAlignment=HorizontalAlignment.Right;
                row.Children.Add(zoneNotes[i]);tab.Content=row;
                System.Windows.Automation.AutomationProperties.SetName(tab,names[i]+"配色");
                tabs.Children.Add(tab);zoneTabs[i]=tab;
            }
            panel.Children.Add(tabs);
            var colors=new WrapPanel();
            zoneLabel=Text("",14,true);zoneLabel.Width=76;zoneLabel.Height=36;colors.Children.Add(zoneLabel);
            foreach(string code in new[]{"#FF0000","#FF4164","#FF8533","#FFDA49","#41E783","#16E1E8","#40A0FF","#855CFF","#FC53BE","#FFFFFF"}){
                var value=MusicHex(code);
                var b=Button("",()=>SetZoneColor(value));b.Width=27;b.Height=27;b.Padding=T(0);
                b.Background=B(value);b.ToolTip=code;b.Margin=new Thickness(0,4,6,4);
                System.Windows.Automation.AutomationProperties.SetName(b,code);colors.Children.Add(b);
            }
            zoneHex=Input("",87);zoneHex.MaxLength=7;zoneHex.ToolTip="输入 6 位 HEX 色值，按回车换色";
            zoneHex.Margin=new Thickness(4,0,8,0);zoneHex.Height=35;
            zoneHex.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){CommitZoneHex();zoneHex.SelectAll();e.Handled=true;}
                else if(e.Key==Key.Escape){ShowZones();e.Handled=true;}};
            zoneHex.LostKeyboardFocus+=(s,e)=>{if(zoneHex.Text!=ColorMath.Hex(ZoneColor))CommitZoneHex();};
            colors.Children.Add(zoneHex);
            more=Button("自定义",()=>{
                bool open=zoneBoard.Visibility!=Visibility.Visible;
                zoneBoard.Visibility=open?Visibility.Visible:Visibility.Collapsed;more.Content=open?"收起色板":"自定义";
            });
            more.Margin=new Thickness(0,0,8,0);colors.Children.Add(more);
            var same=Button("三处同色",()=>SetZoneColor(ZoneColor,true));
            same.ToolTip="全键改为静态纯色，文字和两条灯带的亮点同步采用当前颜色，保留图案空隙。";
            same.Margin=T(0);colors.Children.Add(same);
            brushOnly=new CheckBox{Content="仅改画笔",Foreground=B(TextColor),Margin=new Thickness(12,6,0,4)};
            brushOnly.Click+=(s,e)=>{pixelGrid.Ink=CurrentArt.Ink;ShowZones();};
            colors.Children.Add(brushOnly);
            panel.Children.Add(colors);
            zoneBoard.PreviewMouseLeftButtonDown+=(s,e)=>boardDragging=false;
            zoneBoard.Changed+=c=>SetZoneColor(c,false,true);
            panel.Children.Add(zoneBoard);
            var controls=new WrapPanel{Margin=new Thickness(0,11,0,0)};
            keepEffect=new CheckBox{Content="保留动态灯效",Foreground=B(TextColor),Margin=new Thickness(0,0,14,0)};
            keepEffect.Click+=(s,e)=>ShowZones();controls.Children.Add(keepEffect);
            mainNote=Sub("");mainNote.Margin=new Thickness(0,0,16,0);controls.Children.Add(mainNote);
            var dimmer=Slider(0,100,brightness.Value);dimmer.Width=105;
            dimmer.SetBinding(System.Windows.Controls.Slider.ValueProperty,new System.Windows.Data.Binding("Value"){Source=brightness,Mode=System.Windows.Data.BindingMode.TwoWay});
            var levelText=Text("亮度",12,true);levelText.Width=76;
            Action updateLevel=()=>levelText.Text="亮度 "+(int)dimmer.Value+"%";
            dimmer.ValueChanged+=(s,e)=>updateLevel();updateLevel();
            var light=Row();light.Children.Add(levelText);light.Children.Add(dimmer);
            light.Margin=new Thickness(0,0,14,0);controls.Children.Add(light);
            var detailButton=Button("单键和副色  →",()=>Navigate("灯光工作室"));detailButton.Margin=T(0);
            controls.Children.Add(detailButton);mainControls=controls;panel.Children.Add(controls);
            var frame=Glass(panel,true);frame.Padding=new Thickness(15,12,15,12);
            return frame;
        }
    }
}
