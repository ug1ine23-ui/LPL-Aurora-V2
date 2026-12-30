using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

// 测试与主程序分开编译。只给握手传内存流，不访问 USB、剪贴板或用户会话。
partial class Walkthrough
{
    static object StaticCall(Type owner, string method, params object[] values)
    {
        return owner.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, values);
    }

    // 从驱动的实际 67 键几何生成合成 USB 回包，不使用实机、缓存或用户设置。
    sealed class CandidateReports : MemoryStream
    {
        internal int Sends;
        internal string Fault;
        byte[] reply;
        readonly ushort[] codes = new ushort[126], styles = new ushort[126];
        internal CandidateReports(string fault)
        {
            Fault = fault;
            var keys = (System.Collections.IEnumerable)app.GetType("AuroraLite.KeyboardModel").GetMethod("Build").Invoke(null,null);
            int n=0;
            foreach(var key in keys)
            {
                int x=(int)(4*(double)Get(key,"X")), y=(int)(double)Get(key,"Y");
                int pos = y==4 ? 105 + (x<=10 ? x/5 : x==15 ? 6 : 9 + n - 62) : n;
                ushort code=(ushort)Get(key,"Code");
                codes[pos]=code==0 ? (ushort)999 : code;
                styles[pos]=(ushort)(((4+4*y)<<11) | (x<<4) | 1);
                n++;
            }
            if (fault=="keys") codes[0]=0;
        }

        public override Task WriteAsync(byte[] b,int start,int count,CancellationToken token)
        {
            Check(count==65 && b[0]==0,"packet");
            Sends++;
            if(Sends==1) reply=new byte[]{1,1,1,(byte)(Fault=="protocol"?4:3),0,0};
            else if(Sends==2) reply=new byte[]{1,2,0,0,0,26,0,(byte)(Fault=="id"?20:17),0,0,6,0};
            else if(Sends==3) reply=new byte[]{5,1,0,0,1,14,100,50,0,1};
            else if(Sends==4) reply=new byte[]{2,8,0,3,0,20,6,15,1,6,1,12,2,11,4,(byte)(Fault=="areas"?97:98)};
            else if(Sends==5) reply=new byte[]{2,11,0,(byte)(Fault=="space"?1:2)};
            else
            {
                int row=(Sends-6)/2;
                bool style=Sends%2==0;
                reply=new byte[64];
                reply[0]=3; reply[1]=(byte)(style?5:1); reply[style?2:3]=(byte)row;
                Buffer.BlockCopy(style?styles:codes,42*row,reply,style?3:4,42);
            }
            Check(b[1]==reply[0] && b[2]==reply[1],"unexpected write");
            return Task.FromResult(0);
        }
        public override Task<int> ReadAsync(byte[] b,int start,int count,CancellationToken token)
        {
            Array.Copy(reply,0,b,1,reply.Length);
            return Task.FromResult(Fault=="short"?7:65);
        }
    }

    static void CandidateChecks(Type device)
    {
        string[] faults={"protocol","short","id","areas","space","keys","ok"};
        int[] sends={1,1,2,4,5,17,17};
        for(int i=0;i<faults.Length;i++)
        {
            var d=Activator.CreateInstance(device,true);
            device.GetField("ProductId",M).SetValue(d,(ushort)0x1A11);
            var sim=new CandidateReports(faults[i]);
            try { ((Task)Run(d,"Handshake",sim)).GetAwaiter().GetResult(); }
            catch(IOException) { Check(faults[i]!="ok" && !sim.CanRead,"unexpected rejection "+faults[i]+" "+Get(d,"ConnectionStage")); }
            Check((bool)Get(d,"Connected")==(faults[i]=="ok") && sim.Sends==sends[i],"wrong stop "+faults[i]+" "+sim.Sends);
            ((IDisposable)d).Dispose();
        }
    }

    sealed class Reports : MemoryStream
    {
        internal int Sends;
        internal bool WrongId, WrongReport;
        public override Task WriteAsync(byte[] b, int offset, int count, CancellationToken token)
        {
            Check(count == 65 && b[offset] == 0, "invalid report");
            byte[] commands = { 1, 1, 1, 2, 5, 1 };
            Check(Sends < 3 && b[offset + 1] == commands[Sends * 2] &&
                  b[offset + 2] == commands[Sends * 2 + 1], "unexpected packet");
            Sends++;
            return Task.FromResult(0);
        }

        public override Task<int> ReadAsync(byte[] b, int offset, int count, CancellationToken token)
        {
            byte[] response = Sends == 1 ? new byte[] { 1, 1, 1, 0, 0, 1 } :
                Sends == 2 ? new byte[] { 1, 2, 0, 0, 0, 26, 0, (byte)(WrongId ? 19 : 20), 1, 0, 0, 2 } :
                new byte[] { 5, 1, 0, 0, 1, 5, 55, 30, 0, 0 };
            b[offset] = WrongReport ? (byte)4 : (byte)0;
            Array.Copy(response, 0, b, offset + 1, response.Length);
            return Task.FromResult(65);
        }
    }

    static void HandshakeCheck(Type deviceType, Type issueType)
    {
        foreach (string result in new[] { "IDENTITY", "REPORT", "OK" })
        {
            var d = Activator.CreateInstance(deviceType, true);
            var stream = new Reports { WrongId = result == "IDENTITY", WrongReport = result == "REPORT" };
            try
            {
                ((Task)Run(d, "Handshake", stream)).GetAwaiter().GetResult();
                Check(result == "OK" && (bool)Get(d, "Connected") && stream.Sends == 3 &&
                    ((byte[])Get(d, "OriginalLighting"))[2] == 55, "valid readback");
            }
            catch (IOException ex)
            {
                Check(result == (string)Get(ex, "Code") && !stream.CanRead && !(bool)Get(d, "Connected") &&
                    stream.Sends == (result == "IDENTITY" ? 2 : 1), "refuse before further queries");
                Check((int)StaticCall(issueType, "RetryDelay", 0, ex) == 0, "refusal retried");
            }
            finally
            {
                ((IDisposable)d).Dispose();
            }
        }
    }

    static void Connections()
    {
        Type device = Field("device").GetType(), issue = app.GetType("AuroraLite.ConnectionIssue", true);
        Type scanType = device.GetNestedType("Scan", BindingFlags.NonPublic);
        HandshakeCheck(device, issue);
        CandidateChecks(device);
        Func<object> newScan = () => Activator.CreateInstance(scanType, true);
        string prefix = @"HID\VID_1CA6&PID_1A14", control = "HID_DEVICE_UP:FFB0_U:0001";
        foreach (var suffix in new[] { "&MI_02", "&MI_03&Col01", "", "&REV_0100&MI_05" })
        {
            var s = newScan();
            Check((bool)Run(s, "Match", (object)new[] { (prefix + suffix).ToLowerInvariant(), control }), "MI " + suffix);
        }

        foreach (var id in new[] { prefix + "0", @"HID\VID_1234&PID_1A14", @"HID\VID_1CA6&PID_0012" })
            Check(!(bool)Run(newScan(), "Match", (object)new[] { id, control }), "accepted wrong VID or PID");
        var other = newScan();
        Run(other, "Match", (object)new[] { @"HID\VID_1CA6&PID_1234&MI_02", control });
        Check((string)Get(Run(other, "Missing"), "Code") == "MODEL", "wrong model message");
        var keyboard = newScan();
        Check(!(bool)Run(keyboard, "Match", (object)new[] { prefix + "&MI_00", "HID_DEVICE_UP:0001_U:0006" }) &&
            (string)Get(Run(keyboard, "Missing"), "Code") == "INTERFACE", "keyboard interface rejected");
        Func<int,int,int,int,int,int,bool> caps = (v,p,u,g,i,o) =>
            (bool)StaticCall(device, "IsControl", (ushort)v,(ushort)p,(ushort)u,(ushort)g,i,o);
        int[] spec = { 0x1ca6, 0x1a14, 0xffb0, 1, 65, 65 };
        for (int n = -1; n < spec.Length; n++)
        {
            var x = (int[])spec.Clone();
            if (n >= 0) x[n]++;
            Check(caps(x[0],x[1],x[2],x[3],x[4],x[5]) == (n == -1), "caps " + n);
        }
        var mixed = newScan();
        Check((bool)Run(mixed,"Match",(object)new[]{@"HID\VID_1CA6&PID_1A11&MI_02", control}),"missing 11");
        Run(mixed,"Match",(object)new[]{prefix,control});
        try { StaticCall(device,"SingleTarget",mixed); throw new Exception("mixed accepted"); }
        catch(TargetInvocationException ex){ Check((string)Get(ex.InnerException,"Code")=="MULTIPLE","mixed"); }
        var ready = newScan();
        ((System.Collections.Generic.List<string>)Get(ready, "Paths")).Add("USB-Test-Target");
        Check((bool)StaticCall(window.GetType(), "MatchesArrival", ready, new[] { "usb-test-target", "other" }) &&
            !(bool)StaticCall(window.GetType(), "MatchesArrival", ready, new[] { "other" }), "arrival filtering");
        Check((string)StaticCall(device, "SingleTarget", ready) == "USB-Test-Target", "single target");
        ((System.Collections.Generic.List<string>)Get(ready, "Paths")).Add("Same-ID-Second");
        try
        {
            StaticCall(device, "SingleTarget", ready);
            Check(false, "ambiguous target opened");
        }
        catch (TargetInvocationException ex)
        {
            Check((string)Get(ex.InnerException, "Code") == "MULTIPLE", "ambiguous target");
        }
        var missing = Run(newScan(), "Missing");
        Check((int)StaticCall(issue,"RetryDelay",0,missing) == 450 && (int)StaticCall(issue,"RetryDelay",1,missing) == 1100 &&
              (int)StaticCall(issue,"RetryDelay",2,missing) == 0, "bounded retry");
        var blocked = StaticCall(issue, "OpenError", 5);
        var occupied = StaticCall(issue, "OpenError", 32);
        Check((string)Get(blocked,"Code") == "ACCESS" && (string)Get(occupied,"Code") == "BUSY", "access versus sharing");
        Check((string)Get(StaticCall(issue, "Describe", new UnauthorizedAccessException()), "Code") == "ACCESS", "permission");
        Check((bool)Get(missing,"WaitForArrival") && !(bool)Get(blocked,"WaitForArrival"), "wrong event retry");

        Nav("3D 试灯台");
        Draw();
        var d = Field("device");
        device.GetField("Detection",M).SetValue(d,"1CA6:1A14 · 候选接口 1");
        device.GetField("ConnectionStage",M).SetValue(d,"读取控制接口规格");
        device.GetProperty("InterfacePath",M).SetValue(d,@"HID\DO-NOT-SHARE",null);
        Call("ShowConnectionNotice",blocked,false);
        Call("UpdateButtons");
        testScale = 2;
        Pic("access");
        testScale = 1;
        string text = (string)Call("ConnectionText");
        Check(text.Contains("Windows 5") && text.Contains("ACCESS") && !text.Contains("DO-NOT-SHARE"), "private details leaked");
        var notice = (Border)Field("reconnectNotice");
        Check(Walk<Button>(notice).Count() == 4 && Walk<Button>(notice).All(b => b.IsEnabled && b.ActualWidth > 73), "missing actions");
        Check(!(bool)Get(Field("liveBtn"),"IsEnabled") && !(bool)Get(Field("baseBtn"),"IsEnabled"), "write enabled");
        Call("DismissNotice");
        Nav("设备与日志");
        Pic("connection");
        Check(Walk<Button>(Page).Any(b => b.Content as string == "识别键盘"), "identity shortcut");
        Call("Log", @"C:\DO-NOT-SHARE");
        Check(text == (string)Call("ConnectionText"), "communication log copied");
        Check(((string)Get(blocked, "DisplayCode")).Contains("Windows 5"), "missing system error");
        Check(Walk<Button>(Page).Any(b => (string)(b.Content as string) == "复制诊断"), "no diagnostic button");

        viewWidth = 980;
        viewHeight = 720;
        testScale = 1.5;
        Nav("3D 试灯台");
        device.GetField("Detection",M).SetValue(d,"未发现 1CA6:1A14");
        device.GetField("ConnectionStage",M).SetValue(d,"查找 USB 设备");
        Set("waitingForUsb",true);
        Call("ShowConnectionNotice",missing,false);
        Pic("missing");
        Check((bool)Call("CanDetectUsb"), "arrival not armed");
        foreach (string field in new[] {"busy", "testing", "live", "quitting", "closing", "backgroundLogin", "sending", "resumeLights"})
        {
            Set(field,true);
            Check(!(bool)Call("CanDetectUsb"), "reconnect disallowed " + field);
            Set(field,false);
        }
        Click(Walk<Button>(notice).Single(b => (b.Content as string) == "稍后再说"));
        Check(!(bool)Call("CanDetectUsb") && notice.Visibility != Visibility.Visible, "dismiss ignored");
        Set("waitingForUsb",true);
        Call("ClearConnectionNotice");
        Check(!(bool)Call("CanDetectUsb") && Field("lastIssue") == null && !(bool)Field("lostConnection"), "manual disconnect");
        Call("ShowConnectionNotice",Run(other,"Missing"),false);
        Pic("model");
        var checkIssue = Activator.CreateInstance(issue,M,null,new object[]{"CHECK","发现键盘 1CA6:1A11","仅限极光 65 V2。点「检查兼容性」发送查询，核对协议、键位和灯区。通过后自动连接。",false,0},null);
        Call("ShowConnectionNotice",checkIssue,false);
        Pic("first-check");
        Check(!(bool)Call("CanDetectUsb"), "unexpected automatic connection");
        Call("ClearConnectionNotice");
    }
}
