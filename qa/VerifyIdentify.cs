using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;

// 仅在本机验收时执行。加载独立工具，检查导入、可见内容和设备树刷新。不会点击复制。
internal static class VerifyIdentify
{
    const BindingFlags flags = BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static void Assert(bool ok, string msg) {if(!ok) throw new Exception(msg);}
    static object Field(object o, string name) {return o.GetType().GetField(name,flags).GetValue(o);}
    static string Report(Window w) {return (string)w.GetType().GetMethod("Report",flags).Invoke(w,null);}

    [STAThread]
    static int Main(string[] args)
    {
        var a = Assembly.LoadFrom(args[0]);
        Assert(a.GetType("AuroraLite.AuroraDevice")==null && a.GetType("AuroraLite.MainWindow")==null, "contains driver");
        foreach (var t in a.GetTypes())
        foreach (var m in t.GetMethods(flags|BindingFlags.Static))
        {
            var attr = Attribute.GetCustomAttribute(m,typeof(DllImportAttribute)) as DllImportAttribute;
            if(attr != null) Assert(attr.Value=="setupapi.dll" && (m.Name.StartsWith("SetupDiGet") ||
                m.Name=="SetupDiDestroyDeviceInfoList" || m.Name=="SetupDiEnumDeviceInfo"), "non-enumeration import");
        }
        var app = new Application();
        var w = (Window)Activator.CreateInstance(a.GetType("AuroraLite.IdentifyWindow",true),flags,null,
            new object[]{a.GetName().Version.ToString(3)},null);
        w.WindowStartupLocation=WindowStartupLocation.Manual;
        w.Left=-16000; w.Top=-16000; w.ShowInTaskbar=false;
        w.ShowActivated=false;
        int exit=1;
        w.Loaded += async (s,e) =>
        {
            try
            {
                for(int i=0;i<80 && Report(w)=="";i++) await Task.Delay(50);
                string value=Report(w);
                Assert(value.Contains("AURORA65-V2") && value.Contains("1CA6:1A14") &&
                    value.Contains("FFB0:0001") && value.Contains("REV 0100") && !value.Contains("\\"), "unexpected local board");
                Console.WriteLine(value);
                var color = ((Button[])Field(w,"choices"))[2];
                color.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(Report(w).Contains("手动 黑色"),"black");
                w.UpdateLayout();
                var root=(FrameworkElement)w.Content;
                var bmp=new RenderTargetBitmap((int)(root.ActualWidth*2),(int)(root.ActualHeight*2),192,192,PixelFormats.Pbgra32);
                bmp.Render(root);
                var enc=new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
                using(var f=File.Create(args[1])) enc.Save(f);
                var change=w.GetType().GetMethod("Changed",flags);
                for(int i=0;i<4;i++) change.Invoke(w,new object[]{IntPtr.Zero,0x219,new IntPtr(7),IntPtr.Zero,false});
                Assert(Report(w)=="" && !((Button)Field(w,"copy")).IsEnabled,"stale board");
                for(int i=0;i<80 && Report(w)=="";i++) await Task.Delay(50);
                Assert(Report(w)==value, "refresh");
                Console.WriteLine("PASS standalone read-only tool / local metadata / simulated refresh");
                exit=0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); }
            finally { w.Close(); }
        };
        app.Run(w);
        return exit;
    }
}
