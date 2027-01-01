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
        internal byte[] last;
        internal byte[] light,setting;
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
            if (fault=="keys" || fault=="sevenKeys") codes[0]=0;
        }

        public override Task WriteAsync(byte[] b,int start,int count,CancellationToken token)
        {
            Check(count==65 && b[0]==0,"packet");
            Sends++;
            if(Sends>17 && Fault=="seven")
            {
                last=(byte[])b.Clone();
                if(b[1]==5 && b[2]==5) return Task.FromResult(0);
                if(b[1]==5 && b[2]==2) light=b.Skip(5).Take(6).ToArray();
                else if(b[1]==4 && b[2]==2) setting=b.Skip(5).Take(23).ToArray();
                else Check(b[2]==1 && (b[1]==5 || b[1]==4),"unknown output");
                reply=b.Skip(1).Take(4).Concat(b[1]==5?light:setting).ToArray();
                return Task.FromResult(0);
            }
            if(Sends==1) reply=new byte[]{1,1,1,(byte)(Fault=="protocol"?4:3),0,0};
            else if(Sends==2) reply=new byte[]{1,2,0,0,0,26,0,(byte)(Fault=="id" || Fault=="black" || Fault=="sevenBlack"?20:17),0,(byte)(Fault=="sevenFirmware"?3:2),0,0};
            else if(Sends==3) reply=new byte[]{5,1,0,0,1,14,100,50,0,1};
            else if(Sends==4)
            {
                reply=new byte[]{2,8,0,3,0,20,6,15,1,6,1,12,2,11,4,(byte)(Fault=="areas"?97:98)};
                if(Fault=="swapped") reply=new byte[]{2,8,0,3,1,10,4,98,0,18,6,15,2,5,1,12};
                if(Fault.StartsWith("seven")) reply[9]=7;
                if(Fault=="sevenShape") reply[15]=97;
                if(Fault=="sevenOther") reply[9]=8;
                if(Fault=="duplicate") reply[12]=1;
                if(Fault=="unknown") reply[12]=4;
                if(Fault=="missing") reply[3]=2;
                if(Fault=="empty") reply[3]=0;
                if(Fault=="overflow") reply[3]=255;
                if(Fault=="invalid") reply[10]=0;
                if(Fault=="zero") reply[9]=0;
                if(Fault=="mode") reply[5]=14;
                if(Fault=="extra") reply[13]=12;
                if(Fault=="reshape") { reply[14]=8; reply[15]=49; }
            }
            else if(Sends==5) reply=new byte[]{2,11,0,(byte)(Fault=="space" || Fault=="sevenSpace"?1:2)};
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
            b[64]=241;
            return Task.FromResult((Fault=="sevenCut" && Sends==8) || Fault=="short" || (Fault=="truncated" && Sends==4)?7:65);
        }
    }

    static void CandidateChecks(Type device)
    {
        // 复用同一连接对象，持久记录只写入本次测试的隔离目录。
        var unit=Activator.CreateInstance(device,true);
        device.GetField("ProductId",M).SetValue(unit,(ushort)0x1A11);
        foreach(string fault in new[]{"seven","sevenSpace","sevenKeys","sevenShape","sevenOther","sevenFirmware","sevenBlack","sevenCut","seven"})
        {
            ushort pid=(ushort)(fault=="sevenBlack"?0x1A14:0x1A11);
            device.GetField("ProductId",M).SetValue(unit,pid);
            device.GetField("RequestedProduct",M).SetValue(unit,pid);
            var input=new CandidateReports(fault);
            Exception error=null;
            try { ((Task)Run(unit,"Handshake",input)).GetAwaiter().GetResult(); }
            catch(IOException ex) { error=ex; }
            int count=fault=="seven" || fault=="sevenKeys"?17:fault=="sevenSpace"?5:fault=="sevenCut"?8:4;
            bool passSeven=fault=="seven";
            Check((error==null)==passSeven && (bool)Get(unit,"Connected")==passSeven && input.CanRead==passSeven && input.Sends==count,"read-only "+fault);
            var summary=(string)Run(unit,"ConnectionSummary",error);
            Check(!summary.Contains("READONLY") && summary.Contains("67/67")== (fault=="seven"),"result "+fault);
            Check(summary.Contains("7 模式变体")== (count>4),"scope "+fault);
            if(fault=="seven") {
                Check(summary.Contains("5/5") && summary.Contains("模式数 7") && (bool)Run(unit,"SupportedAreas"),"mapping");
                File.WriteAllText(Path.Combine(dir,"simulated-seven.txt"),summary);
            }
            Console.WriteLine(fault+" queries="+input.Sends+" "+(error==null?"ready":error.Message));
            ((IDisposable)unit).Dispose();
        }
        device.GetField("RequestedProduct",M).SetValue(unit,(ushort)0);
        foreach(string fault in new[]{"areas","swapped","duplicate","unknown","empty","missing","overflow","invalid","zero","mode","extra","reshape","truncated","protocol","ok"})
        {
            bool pass=fault=="ok" || fault=="swapped";
            var input=new CandidateReports(fault);
            Exception error=null;
            try { ((Task)Run(unit,"Handshake",input)).GetAwaiter().GetResult(); }
            catch(IOException ex) { error=ex; }
            Check((error==null)==pass && (bool)Get(unit,"Connected")==pass,"admission "+fault);
            Check(input.Sends==(pass?17:fault=="protocol"?1:4),"read-only boundary "+fault);
            var areas=(System.Collections.IList)Get(unit,"Areas");
            if(fault=="swapped") Check((int)Get(areas[1],"Cols")==98 && (byte)Get(areas[2],"Count")==5,"actual mapping");
            areas.Clear();
            var summary=(string)Run(unit,"ConnectionSummary",error);
            if(fault=="areas") Check(summary.Contains("灯区数量  3") && summary.Contains("ID 2 · 模式数 11 · 行 4 · 列 97"),"rejected diagnostics");
            if(fault=="swapped") Check(summary.Contains("ID 1 · 模式数 10 · 行 4 · 列 98"),"accepted diagnostics");
            if(fault=="protocol" || fault=="truncated") Check(!summary.Contains("灯区数量"),"stale data");
            Check(!summary.Contains("241") && !summary.Contains("RAW") && !summary.Contains("DO-NOT-SHARE"),"privacy");
            ((IDisposable)unit).Dispose();
        }
        foreach(var command in new[]{ new byte[]{5,2,0,0}, new byte[]{5,5,1,0}, new byte[]{3,2,0,0} })
            Check(!(bool)StaticCall(device,"HandshakeRead",(object)command),"write allowed before validation");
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

    static void BindingChecks(Type device)
    {
        string path=Path.Combine(dir,"test-binding-"+Guid.NewGuid().ToString("N")+".txt");
        var d=Field("device");
        string old=(string)Get(d,"BindingPath");
        Action<object,string,object> put=(o,k,v)=>device.GetField(k,M).SetValue(o,v);
        put(d,"BindingPath",path);
        Check((ushort)Run(d,"SelectProduct")==0,"first run");
        foreach(string variant in new[]{"seven","swapped","black"})
        {
            ushort pid=(ushort)(variant=="black"?0x1A14:0x1A11);
            put(d,"ProductId",pid);
            put(d,"RequestedProduct",variant=="seven"?(ushort)0:pid);
            Check((ushort)Run(d,"SelectProduct")== (variant=="seven"?0:pid),"selection");
            put(d,"ControlSummary","FFB0:0001 · IN/OUT/Feature 65/65/0 · REV 0100");
            var sim=new CandidateReports(variant);
            ((Task)Run(d,"Handshake",sim)).GetAwaiter().GetResult();
            Set("spaceLampReport",Get(d,"VerifiedLamps"));
            Call("LoadVerifiedControls");
            Call("UpdateButtons");
            Check((bool)Get(d,"Bound") && (int)Field("mapped")==67 && ((Button)Field("liveBtn")).IsEnabled &&
                ((ComboBox)Field("matrixAreas")).Items.Count==2 && sim.Sends==17,"controls not loaded");
            if(variant=="seven")
            {
                Call("ClearConnectionNotice");
                Nav("设备与日志");
                Draw();
                if(window.GetType().GetField("deviceDiagnosis",M)!=null)
                    Check(((Button)Field("deviceDiagnosis")).Visibility==Visibility.Collapsed,"copy on success");
                Pic("seven-bound");
                Check(File.ReadAllText(path).Contains("1:7:1x12"),"persist real count");
                File.WriteAllText(Path.Combine(dir,"seven-ui.txt"),(string)Call("ConnectionText"));

                Run(d,"ResumeFrames");
                foreach(byte zone in new byte[]{0,1,2})
                {
                    int n=zone==0?126:zone==1?12:392;
                    var pixels=Enumerable.Repeat(System.Windows.Media.Color.FromRgb(12,34,56),n).ToArray();
                    int before=sim.Sends;
                    ((Task)Run(d,"SendFrame",zone,pixels,zone==0?Enumerable.Repeat(true,n).ToArray():null)).GetAwaiter().GetResult();
                    Check(sim.Sends-before==(n+14)/15 && sim.last.Take(9).SequenceEqual(new byte[]{0,5,5,zone,(byte)((n-1)/15),56,34,12,255}) &&
                        sim.last.Skip(5+4*((n-1)%15+1)).All(v=>v==0),"frame "+zone);
                    sim.light=new byte[]{1,3,90,50,0,1};
                    var param=((Task<byte[]>)Run(d,"ReadLighting",zone)).GetAwaiter().GetResult();
                    param[2]=80; param[3]=55;
                    Check(((Task<bool>)Run(d,"WriteLighting",zone,param)).GetAwaiter().GetResult() &&
                        sim.light.SequenceEqual(param) && sim.last.Take(5).SequenceEqual(new byte[]{0,5,1,zone,0}),"lighting "+zone);
                }
                foreach(byte mode in new byte[]{2,6,7,255})
                {
                    sim.light=new byte[]{1,(byte)(mode==2?3:mode),90,50,0,0};
                    ((Task)Run(d,"ReadLighting",(byte)1)).GetAwaiter().GetResult();
                    int guard=sim.Sends;
                    try { ((Task)Run(d,"WriteLighting",(byte)1,new byte[]{1,mode,90,50,0,0})).GetAwaiter().GetResult(); throw new Exception("preset"); }
                    catch(IOException) { Check(sim.Sends==guard,"unsafe write"); }
                }
                sim.setting=new byte[23];
                sim.setting[19]=160;
                var key=((Task<byte[]>)Run(d,"ReadSetting",0,4)).GetAwaiter().GetResult();
                key[5]=100;
                ((Task)Run(d,"WriteSetting",key)).GetAwaiter().GetResult();
                Check(sim.last.Take(5).SequenceEqual(new byte[]{0,4,2,0,0}) &&
                    ((Task<byte[]>)Run(d,"ReadSetting",0,4)).GetAwaiter().GetResult().SequenceEqual(key),"key readback");
                Console.WriteLine("PASS auto binding, frames 9+1+27, base readback, blocked unknown presets, key roundtrip");
            }
            put(d,"RequestedProduct",(ushort)0);
            Set("usbEvents",true);
            Call("ConnectionLost","QA");
            Check((bool)Call("CanDetectUsb") && !((Button)Field("liveBtn")).IsEnabled,"unplug");
            Check((ushort)Run(d,"SelectProduct")==pid,"replug target");
            ((Task)Run(d,"Handshake",new CandidateReports(variant))).GetAwaiter().GetResult();
            Check((bool)Get(d,"Connected"),"replug handshake");
            ((IDisposable)d).Dispose();
            Set("usbEvents",false);
            Call("ClearConnectionNotice");
            var fresh=Activator.CreateInstance(device,true);
            put(fresh,"BindingPath",path);
            Check((ushort)Run(fresh,"SelectProduct")==pid,"restart binding");
            put(fresh,"ProductId",pid);
            put(fresh,"ControlSummary",Get(d,"ControlSummary"));
            ((Task)Run(fresh,"Handshake",new CandidateReports(variant))).GetAwaiter().GetResult();
            ((IDisposable)fresh).Dispose();
            if(variant!="black")
            {
                try { ((Task)Run(fresh,"Handshake",new CandidateReports("ok"))).GetAwaiter().GetResult(); throw new Exception("changed layout admitted"); }
                catch(IOException) { Check(!(bool)Get(fresh,"Connected"),"changed layout"); }
            }
            Run(d,"SaveBinding",false);
            try { Run(fresh,"SelectProduct"); throw new Exception("unbind ignored"); }
            catch(TargetInvocationException ex) { Check((string)Get(ex.InnerException,"Code")=="BIND","unbind"); }
        }
        put(d,"BindingPath",old);
        var filter=Activator.CreateInstance(device.GetNestedType("Scan",BindingFlags.NonPublic),true);
        filter.GetType().GetField("Filter",M).SetValue(filter,(ushort)0x1A11);
        string control="HID_DEVICE_UP:FFB0_U:0001";
        Check(!(bool)Run(filter,"Match",(object)new[]{@"HID\VID_1CA6&PID_1A14",control}) &&
            (bool)Run(filter,"Match",(object)new[]{@"HID\VID_1CA6&PID_1A11",control}),"PID filtering");
    }

    static void Connections()
    {
        Type device = Field("device").GetType(), issue = app.GetType("AuroraLite.ConnectionIssue", true);
        Type scanType = device.GetNestedType("Scan", BindingFlags.NonPublic);
        HandshakeCheck(device, issue);
        CandidateChecks(device);
        Call("ShowBoards",true);
        Click((Button)Field("silverCard"));
        SettleTheme();
        BindingChecks(device);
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
        device.GetField("ProductId",M).SetValue(d,(ushort)0x1A11);
        device.GetField("Detection",M).SetValue(d,"1CA6:1A11 · 候选接口 1");
        device.GetProperty("InterfacePath",M).SetValue(d,@"HID\DO-NOT-SHARE",null);
        try { ((Task)Run(d,"Handshake",new CandidateReports("areas"))).GetAwaiter().GetResult(); throw new Exception("unsafe"); }
        catch(IOException e) { Call("ShowConnectionNotice",e,false); }
        ((System.Collections.IList)Get(d,"Areas")).Clear();
        string rejected=(string)Call("ConnectionText");
        Check(rejected.Contains("PROFILE") && rejected.Contains("ID 2 · 模式数 11 · 行 4 · 列 97") &&
              !rejected.Contains("DO-NOT-SHARE") && !rejected.Contains("RAW"),"rejected UI diagnosis");
        Check(!(bool)Get(Field("liveBtn"),"IsEnabled") && !(bool)Get(Field("baseBtn"),"IsEnabled"),"unsafe UI");
        Pic("silver-failed");
        File.WriteAllText(Path.Combine(dir,"simulated-silver.txt"),rejected);
        if(window.GetType().GetField("deviceDiagnosis",M)!=null)
            Check(rejected.Contains("未完成或未确认") && rejected.Contains("67 键坐标") &&
                ((Button)Field("deviceDiagnosis")).Visibility==Visibility.Visible,"missing checks");
        Call("ClearConnectionNotice");
        Run(d,"ResetCheck");
        device.GetField("ProductId",M).SetValue(d,(ushort)0x1A14);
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
        Check(Walk<Button>(Page).Any(b => b.Content as string == "识别我的键盘并绑定"), "identity shortcut");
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
