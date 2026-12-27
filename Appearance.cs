using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using Microsoft.Win32;

namespace AuroraLite {
    internal sealed partial class MainWindow {
        static readonly SolidColorBrush ThemeLight=B(Tone("FF91A7")),ThemeEdge=B(Tone("A43F64"));
        static readonly string[] lookNames={"绯红","冰川","暮紫","石墨"};
        static readonly Color[] lookColors={Tone("FF536F"),Tone("54C9FF"),Tone("B497FF"),Tone("BBC3CF")};
        static readonly Brush[] otherWalls={null,Wash(61,"0B1626","15456A","0B162B","102E38"),
            Wash(47,"141126","40205A","171630","35225D"),Wash(80,"18191C","0C0D0F","24252B")};
        const int PictureLimit=20*1024*1024;
        sealed class Look {
            internal int Theme,Shade=48;
            internal byte[] Bytes;
            internal BitmapSource Image;
            internal Look Copy(){return (Look)MemberwiseClone();}
        }
        Border wallShade;
        Look appearance=new Look();
        Grid lookOverlay;
        Action cancelLook;
        static string LookPath {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AuroraLite","appearance.dat");}}
        static byte[] ReadLimited(string path,int max){
            using(var f=File.OpenRead(path)){
                if(f.Length<=0||f.Length>max)throw new InvalidDataException("请选择 20 MB 以内的图片。");
                using(var reader=new BinaryReader(f))return reader.ReadBytes((int)f.Length);
            }
        }
        static BitmapSource DecodeWallpaper(byte[] bytes){
            if(bytes==null||bytes.Length==0||bytes.Length>PictureLimit)throw new InvalidDataException();
            using(var stream=new MemoryStream(bytes,false)){
                var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation|BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.None);
                if(!(decoder is JpegBitmapDecoder||decoder is PngBitmapDecoder))throw new InvalidDataException();
                int w=decoder.Frames[0].PixelWidth,h=decoder.Frames[0].PixelHeight;
                if(w<1||h<1||(long)w*h>64000000)throw new InvalidDataException();
                var image=new BitmapImage();image.BeginInit();
                image.CacheOption=BitmapCacheOption.OnLoad;image.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
                if(w>=h)image.DecodePixelWidth=Math.Min(w,2560);else image.DecodePixelHeight=Math.Min(h,2560);
                image.StreamSource=new MemoryStream(bytes,false);image.EndInit();image.Freeze();return image;
            }
        }
        static void StoreLook(string path,Look look){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                using(var writer=new BinaryWriter(File.Open(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))){
                    writer.Write(0x41554C31);writer.Write(look.Theme);writer.Write(look.Shade);
                    if(look.Bytes!=null)writer.Write(look.Bytes);
                }
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            }finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        static Look ReadLook(string path){
            var bytes=ReadLimited(path,PictureLimit+12);
            using(var r=new BinaryReader(new MemoryStream(bytes))){
                if(r.ReadInt32()!=0x41554C31)throw new InvalidDataException();
                var l=new Look{Theme=r.ReadInt32(),Shade=r.ReadInt32()};
                if(l.Theme<0||l.Theme>=lookNames.Length||l.Shade<0||l.Shade>90)throw new InvalidDataException();
                if(bytes.Length>12){l.Bytes=r.ReadBytes(bytes.Length-12);l.Image=DecodeWallpaper(l.Bytes);}
                return l;
            }
        }
        void LoadAppearance(){
            try{if(File.Exists(LookPath))ApplyAppearance(ReadLook(LookPath));}
            catch{ApplyAppearance(new Look());Log("外观设置无法读取，已使用默认主题。");}
        }
        static void ChangeStops(Brush brush,params Color[] colors){
            var stops=((GradientBrush)brush).GradientStops;
            for(int i=0;i<colors.Length;i++)stops[i].Color=colors[i];
        }
        void ApplyAppearance(Look l){
            appearance=l;
            var c=lookColors[l.Theme];bool red=l.Theme==0;
            ThemeLight.Color=red?Tone("FF91A7"):ColorMath.Lerp(c,Colors.White,.33);
            ThemeEdge.Color=red?Tone("A43F64"):ColorMath.Lerp(c,Colors.Black,.38);
            ChangeStops(ActionFill,red?Tone("FF8293"):ThemeLight.Color,c,red?Tone("FF466A"):ColorMath.Lerp(c,Colors.Black,.09));
            // Slider templates may freeze a resource on first use. Keep the live button brush separate.
            Resources["AuroraAccent"]=ActionFill.Clone();
            ChangeStops(ActiveFill,red?Tone("883A1932"):ColorMath.Lerp(Tone("111320"),c,.27),
                red?Tone("7739253A"):ColorMath.Lerp(Tone("111320"),c,.18),red?Tone("40351E30"):ColorMath.Lerp(Tone("111320"),c,.09));
            ChangeStops(RailFill,red?Tone("F4161522"):ColorMath.Lerp(Tone("0E101A"),c,.105),Tone("E410121B"),Tone("C615101D"));
            ChangeStops(GlassFill,red?Tone("CA252734"):ColorMath.Lerp(Tone("111320"),c,.12),Tone("DC171B28"),Tone("DB161925"));
            var root=(Grid)Content;
            root.Background=l.Image==null?(otherWalls[l.Theme]??PageFill):new ImageBrush(l.Image){Stretch=Stretch.UniformToFill};
            wallShade.Background=B(Tone("070A14"));wallShade.Opacity=l.Image==null?0:l.Shade/100.0;
        }
        void OpenAppearance(){
            if(lookOverlay!=null){cancelLook();return;}
            if(testing)StopCheck();
            var root=(Grid)Content;var before=appearance;var draft=before.Copy();
            var overlay=new Grid{Background=Brushes.Transparent,Focusable=true};lookOverlay=overlay;
            Grid.SetColumnSpan(overlay,2);Panel.SetZIndex(overlay,80);
            var body=Stack();
            var shell=new Border{Child=body,Padding=T(21),Width=372,Margin=new Thickness(0,73,24,0),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,
                CornerRadius=new CornerRadius(16),BorderThickness=T(1),BorderBrush=GlassEdge,Background=B(Tone("FC161925"))};
            overlay.Children.Add(shell);
            Action dismiss=()=>{root.Children.Remove(overlay);lookOverlay=null;cancelLook=null;};
            cancelLook=()=>{ApplyAppearance(before);dismiss();};
            var header=new DockPanel();var close=Button("×",cancelLook);close.Margin=T(0);close.Padding=new Thickness(10,3,10,4);
            DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);header.Children.Add(Text("外观",20,true));Add(body,header,14);
            Add(body,Sub("主题配色    /    不改变键盘灯光"),9);
            var choices=new UniformGrid{Columns=2,Rows=2};var buttons=new Button[lookNames.Length];
            var photo=new Border{Height=86,CornerRadius=new CornerRadius(9),ClipToBounds=true,Margin=new Thickness(0,0,0,10)};
            var mask=new Border{CornerRadius=new CornerRadius(9),Background=B(Tone("070A14"))};photo.Child=mask;
            var shade=Slider(0,90,draft.Shade);var shadeLabel=Text("",13,true);
            var note=Sub("");Action preview=null;
            var remove=Button("移除壁纸",()=>{draft.Bytes=null;draft.Image=null;preview();});
            preview=()=>{
                ApplyAppearance(draft);
                for(int j=0;j<buttons.Length;j++){
                    buttons[j].BorderBrush=j==draft.Theme?ThemeLight:GlassEdge;
                    buttons[j].Background=j==draft.Theme?ActiveFill:GlassFill;
                }
                photo.Background=root.Background;mask.Opacity=wallShade.Opacity;
                shade.IsEnabled=remove.IsEnabled=draft.Image!=null;
                shade.Value=draft.Shade;shadeLabel.Text=draft.Image==null?"壁纸压暗    ·    选择图片后可调":"壁纸压暗    "+draft.Shade+"%";
                note.Text=draft.Image==null?"使用主题背景。支持 JPG、PNG，最大 20 MB。":"自定义壁纸 · 居中裁切填满窗口，图片只保存在本机。";
            };
            for(int j=0;j<buttons.Length;j++){
                int index=j;var b=Button("",()=>{draft.Theme=index;preview();});buttons[j]=b;
                b.Margin=new Thickness(j%2==0?0:4,0,j%2==0?4:0,8);
                var row=Row();row.Children.Add(new Border{Width=15,Height=15,Background=B(lookColors[j]),CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,9,0)});
                row.Children.Add(Text(lookNames[j],14,true));b.Content=row;choices.Children.Add(b);
            }
            Add(body,choices,10);Add(body,Text("背景壁纸",14,true),9);body.Children.Add(photo);
            var files=Row();
            files.Children.Add(Button("选择本地图片",()=>{
                var d=new OpenFileDialog{Filter="壁纸图片|*.jpg;*.jpeg;*.png",CheckFileExists=true,Multiselect=false};
                if(d.ShowDialog(this)!=true)return;
                try{
                    if(new Uri(d.FileName).IsUnc)throw new InvalidDataException();
                    var bytes=ReadLimited(d.FileName,PictureLimit);var image=DecodeWallpaper(bytes);
                    draft.Bytes=bytes;draft.Image=image;preview();
                }catch{note.Text="无法载入。请选择本机 JPG 或 PNG，最大 20 MB、6400 万像素。";}
            }));
            files.Children.Add(remove);body.Children.Add(files);Add(body,note,15);
            shade.ValueChanged+=(s,e)=>{draft.Shade=(int)Math.Round(e.NewValue);mask.Opacity=wallShade.Opacity=draft.Image==null?0:draft.Shade/100.0;
                if(draft.Image!=null)shadeLabel.Text="壁纸压暗    "+draft.Shade+"%";};
            body.Children.Add(shadeLabel);Add(body,shade,17);
            var actions=Row();actions.Children.Add(Button("恢复默认",()=>{draft=new Look();preview();}));
            actions.Children.Add(Button("取消",cancelLook));
            actions.Children.Add(Button("保存外观",()=>{
                try{StoreLook(LookPath,draft);dismiss();}
                catch{note.Text="保存失败，请检查本机存储空间或文件权限。";}
            },true));body.Children.Add(actions);
            overlay.PreviewMouseDown+=(s,e)=>{if(e.OriginalSource==overlay){e.Handled=true;cancelLook();}};
            overlay.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;cancelLook();}};
            KeyboardNavigation.SetTabNavigation(overlay,KeyboardNavigationMode.Cycle);
            root.Children.Add(overlay);preview();if(IsActive)overlay.Focus();
        }
        void TestAppearance(){
            string temp=Path.Combine(Path.GetTempPath(),"aurora-"+Guid.NewGuid().ToString("N")+".tmp");
            var original=appearance;var old=Presets();
            try{
                ((Brush)Resources["AuroraAccent"]).Freeze();
                if(ActionFill.IsFrozen)throw new Exception("accent resource must be independent");
                var l=new Look{Theme=1,Shade=64};
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2,1,96,96,PixelFormats.Bgra32,null,new byte[]{30,40,120,255,0,50,245,255},8)));
                using(var ms=new MemoryStream()){encoder.Save(ms);l.Bytes=ms.ToArray();}
                StoreLook(temp,l);l=ReadLook(temp);ApplyAppearance(l);
                if(l.Image.PixelWidth!=2||l.Theme!=1||wallShade.Opacity!=.64||!old.SequenceEqual(Presets()))throw new Exception("image appearance");
                OpenAppearance();ApplyAppearance(new Look());cancelLook();
                if(appearance!=l||lookOverlay!=null)throw new Exception("appearance cancel");
                StoreLook(temp,new Look());if(ReadLook(temp).Image!=null)throw new Exception("remove wallpaper");
                bool bad=false;try{DecodeWallpaper(new byte[]{0,1,2});}catch{bad=true;}
                if(!bad)throw new Exception("corrupt wallpaper");
            }finally{ApplyAppearance(original);if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
