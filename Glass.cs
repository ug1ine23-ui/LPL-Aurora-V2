using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AuroraLite {
    internal sealed partial class MainWindow {
        // Static vector layers keep the translucent finish independent of desktop capture.
        static Color Tone(string s){return (Color)ColorConverter.ConvertFromString("#"+s);}
        static LinearGradientBrush Wash(double angle,params string[] stops) {
            var g=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(Math.Cos(angle*Math.PI/180), Math.Sin(angle*Math.PI/180))};
            for(int i=0;i<stops.Length;i++)g.GradientStops.Add(new GradientStop(Tone(stops[i]),i/(double)(stops.Length-1)));
            g.Freeze();return g;
        }
        static readonly Brush GlassFill=Wash(76,"CA252734","DC171B28","DB161925").Clone();
        static readonly Brush GlassEdge=Wash(66,"5F979AB4","23444B66","3A565D76");
        static readonly Brush RailFill=Wash(88,"F4161522","E410121B","C615101D").Clone();
        static readonly Brush ActiveFill=Wash(0,"883A1932","7739253A","40351E30").Clone();
        static readonly Brush ActionFill=Wash(12,"FF8293","FF536F","FF466A").Clone();
        static readonly Brush PageFill=Backdrop();
        static Brush Backdrop(){
            var group=new DrawingGroup();
            using(var dc=group.Open()){
                dc.PushClip(new RectangleGeometry(new Rect(0,0,1360,900)));
                dc.DrawRectangle(Wash(80,"1B1727","0C0E18","101424"),null,new Rect(0,0,1360,900));
                foreach(var spot in new[]{new Point(915,25),new Point(90,775),new Point(1280,695)}){
                    Color c=spot.X>1100?Tone("55383584"):Tone("53AC164E");
                    dc.DrawEllipse(new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B)),null,spot,525,425);
                }
                dc.DrawGeometry(Wash(14,"00921648","5DFF285C","087C1537"),null,Geometry.Parse("M330,210 C740,-65 787,166 1120,-32 L1440,-74 C1060,220 936,-12 330,210Z"));
                dc.DrawGeometry(Wash(32,"00AC2251","B7FC3156","1ADB2E5A"),null,Geometry.Parse("M-10,605 C80,852 202,572 562,945 L-25,945Z"));
                dc.DrawGeometry(Wash(65,"00464D99","516749A7","277155C8"),null,Geometry.Parse("M690,942 C1140,900 1040,517 1380,332 L1380,942Z"));
                for(int i=0;i<17;i++){
                    int v=i*4;
                    var pen=new Pen(B(Color.FromArgb((byte)(i==0?105:32),255,109,150)),i==0?1.6:.6);
                    dc.DrawGeometry(null,pen,Geometry.Parse("M310,"+(211+v)+" C660,"+(-45+v*2)+" 877,"+(160-v)+" "+(1085+v*4)+",-35"));
                    dc.DrawGeometry(null,pen,Geometry.Parse("M-10,"+(615+v*3)+" C84,839 275,"+(660+v)+" "+(530-v*4)+",930"));
                }
                dc.Pop();
            }
            var b=new DrawingBrush(group){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,1360,900)};b.Freeze();return b;
        }
        static Border Glass(UIElement child,bool hero){
            var b=new Border{Background=hero?Wash(76,"B52F2537","D71B1C2A","DE141925"):GlassFill,
                BorderBrush=GlassEdge,BorderThickness=T(1),CornerRadius=new CornerRadius(15),
                Padding=new Thickness(18,15,18,15),Margin=new Thickness(0,0,0,12),Child=child};
            return b;
        }
        static FrameworkElement Section(string label){
            var row=Row();row.Margin=new Thickness(0,0,0,1);
            row.Children.Add(new Border{Background=ActionFill,Width=3,Height=15,CornerRadius=new CornerRadius(2),Margin=new Thickness(0,0,10,0)});
            row.Children.Add(Text(label,17,true));return row;
        }
        static void GroupLabel(StackPanel menu,string title){
            var line=new DockPanel{Margin=new Thickness(15,16,12,9)};
            var t=Text(title,11,true,Tone("A7B9C5DE"));t.Margin=new Thickness(0,0,12,0);
            line.Children.Add(t);line.Children.Add(new Border{Height=1,VerticalAlignment=VerticalAlignment.Center,Background=B(Tone("26B1BDD4"))});
            menu.Children.Add(line);
        }
        static UIElement DeviceBadge(){
            var box=Stack();var title=Text("AURORA  65  V2",13,true);title.Foreground=ThemeLight;
            Add(box,title,6);box.Children.Add(Sub("67 键    ·    RGB 点阵"));
            return new Border{Background=B(Tone("9D1D2030")),BorderBrush=GlassEdge,BorderThickness=T(1),CornerRadius=new CornerRadius(11),
                Padding=new Thickness(14,12,8,12),Child=box};
        }
        static FrameworkElement KeyboardStage(FrameworkElement keys){
            var stage=new Grid{Margin=new Thickness(0,8,0,10),ClipToBounds=true};
            stage.Children.Add(new Border{Background=Wash(88,"A10B0D16","661D1625","A00F1019"),CornerRadius=new CornerRadius(11),BorderThickness=T(1),BorderBrush=B(Tone("483C4056"))});
            var dots=new DrawingGroup();
            using(var dc=dots.Open()){dc.DrawEllipse(B(Tone("36D5CFE9")),null,new Point(8,8),.8,.8);}
            var texture=new DrawingBrush(dots){Viewport=new Rect(0,0,16,16),Viewbox=new Rect(0,0,16,16),TileMode=TileMode.Tile,
                ViewportUnits=BrushMappingMode.Absolute,ViewboxUnits=BrushMappingMode.Absolute};texture.Freeze();
            stage.Children.Add(new Border{Background=texture,Margin=T(3),IsHitTestVisible=false});
            stage.Children.Add(keys);return stage;
        }
    }
}
