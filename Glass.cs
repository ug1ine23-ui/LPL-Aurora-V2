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
        // 65 V2 600 v0.2.0.0 默认布局 / Static reference only. Never hook keys or change the keyboard.
        Border ShortcutCard(){
            var box=Stack();
            var heading=new DockPanel();
            heading.Children.Add(Text("默认快捷键",13,true));
            var more=Button("更多  ↗",ShowShortcuts);
            more.Margin=T(0);more.Padding=new Thickness(5,1,5,1);more.FontSize=11;
            more.HorizontalAlignment=HorizontalAlignment.Right;more.Foreground=ThemeLight;
            more.ToolTip="查看配置、系统和媒体组合键";
            heading.Children.Add(more);box.Children.Add(heading);
            box.Children.Add(new Border{Height=1,Background=B(Tone("32B1BDD4")),Margin=new Thickness(0,5,0,1)});
            AddShortcut(box,"↑  ↓","调亮 / 调暗");
            AddShortcut(box,"←  →","减速 / 加速");
            AddShortcut(box,"R","主键盘灯效");
            AddShortcut(box,"Enter","主键盘换色");
            AddShortcut(box,"T","背后灯效");
            AddShortcut(box,"O / P","点阵模式/颜色");
            AddShortcut(box,"Win","锁定 / 解锁");
            AddShortcut(box,"1–9, 0","F1–F10");
            AddShortcut(box,"− / =","F11 / F12");
            AddShortcut(box,"Ins","反引号  `");
            return new Border{Background=GlassFill,BorderBrush=GlassEdge,BorderThickness=T(1),
                CornerRadius=new CornerRadius(11),Padding=new Thickness(10,8,10,9),Child=box,
                ToolTip="按住 Fn，再按其中一个键。默认键位随固件和改键设置而异。"};
        }
        static void AddShortcut(StackPanel box,string key,string action,string modifier="Fn"){
            var row=new DockPanel{Margin=new Thickness(0,modifier=="Fn"?3:6,0,0)};
            var fn=Text(modifier,12,true);fn.Foreground=ThemeLight;
            row.Children.Add(new Border{Child=fn,Background=ActiveFill,BorderBrush=ThemeEdge,
                BorderThickness=T(1),CornerRadius=new CornerRadius(4),Padding=new Thickness(4,1,4,1)});
            var plus=Sub("+");plus.Margin=new Thickness(4,0,4,0);row.Children.Add(plus);
            var cap=Text(key,12,true);cap.HorizontalAlignment=HorizontalAlignment.Center;
            row.Children.Add(new Border{Child=cap,MinWidth=38,Padding=new Thickness(2,0,2,0),Background=B(Tone("16D6DFF9")),
                BorderBrush=B(Tone("3EB4BFDE")),BorderThickness=T(1),CornerRadius=new CornerRadius(4)});
            var label=Text(action,12,true);label.HorizontalAlignment=HorizontalAlignment.Right;
            row.Children.Add(label);box.Children.Add(row);
        }
        FrameworkElement ShortcutGuide(Action close){
            var body=Stack();body.Margin=new Thickness(22,18,22,14);
            var header=new DockPanel{Margin=new Thickness(0,0,0,6)};
            header.Children.Add(Text("键盘快捷键",22,true));
            var done=Button("关闭",close);done.HorizontalAlignment=HorizontalAlignment.Right;done.Margin=T(0);
            header.Children.Add(done);body.Children.Add(header);
            body.Children.Add(Sub("极光 65 V2  ·  600 版默认键位    /    斜线表示任选一个键，按顺序对应右侧功能。"));
            var columns=Columns(1,1);columns.Margin=new Thickness(0,16,0,0);body.Children.Add(columns);
            var left=Stack();var right=Stack();Grid.SetColumn(right,1);
            left.Margin=new Thickness(0,0,6,0);right.Margin=new Thickness(6,0,0,0);
            columns.Children.Add(left);columns.Children.Add(right);
            var light=Stack();light.Children.Add(Section("板载灯光"));
            AddShortcut(light,"↑ / ↓","主键盘调亮 / 调暗");
            AddShortcut(light,"← / →","灯效减速 / 加速");
            AddShortcut(light,"R","切换主键盘灯效");
            AddShortcut(light,"Enter","切换主键盘颜色");
            AddShortcut(light,"T","切换背后灯条效果");
            AddShortcut(light,"O","切换下方点阵效果");
            AddShortcut(light,"P","切换下方点阵颜色");
            left.Children.Add(Glass(light,false));
            var keys=Stack();keys.Children.Add(Section("功能键与系统"));
            AddShortcut(keys,"1–9 / 0","F1–F9 / F10");
            AddShortcut(keys,"− / =","F11 / F12");
            AddShortcut(keys,"Ins","反引号  `");
            AddShortcut(keys,"Win","锁定 / 解锁 Win 键");
            AddShortcut(keys,"Z / X / C / V","切换配置 1 / 2 / 3 / 4");
            AddShortcut(keys,"A / S","长按 3 秒切换 Win / Mac");
            AddShortcut(keys,"I","网页驱动（部分版本）");
            left.Children.Add(Glass(keys,false));
            var media=Stack();media.Children.Add(Section("媒体与音量"));
            var note=Sub("先按住 Fn，再按住右 Alt，最后按对应键。");note.Margin=new Thickness(0,7,0,3);media.Children.Add(note);
            const string alt="Fn + 右 Alt";
            AddShortcut(media,"6","停止播放",alt);
            AddShortcut(media,"7 / 9","上一曲 / 下一曲",alt);
            AddShortcut(media,"8","播放 / 暂停",alt);
            AddShortcut(media,"0","静音 / 取消静音",alt);
            AddShortcut(media,"− / =","音量减 / 加",alt);
            right.Children.Add(Glass(media,false));
            var apps=Stack();apps.Children.Add(Section("Windows 快速启动"));
            AddShortcut(apps,"1","文件资源管理器",alt);
            AddShortcut(apps,"2","浏览器主页",alt);
            AddShortcut(apps,"3","邮件",alt);
            AddShortcut(apps,"4","计算器",alt);
            AddShortcut(apps,"5","媒体控制（视系统而定）",alt);
            var hint=Sub("启动结果取决于 Windows 的默认应用。");hint.Margin=new Thickness(0,9,0,0);apps.Children.Add(hint);
            right.Children.Add(Glass(apps,false));
            body.Children.Add(Sub("灯光按键控制键盘自带的灯效。若软件正在实时输出，请先停止同步再试。不同固件或自定义配置可能改变键位。"));
            return new Border{Background=B(BackgroundColor),Child=Scroll(body)};
        }
        void ShowShortcuts(){
            var w=new Window{Title="Aurora Lite · 默认快捷键",Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=746,Height=Math.Min(622,SystemParameters.WorkArea.Height-20),ResizeMode=ResizeMode.NoResize,
                Background=B(BackgroundColor),FontFamily=FontFamily,FontSize=FontSize,ShowInTaskbar=false};
            w.Content=ShortcutGuide(w.Close);
            w.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;w.Close();}};
            w.ShowDialog();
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
