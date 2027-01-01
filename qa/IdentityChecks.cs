using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

partial class Walkthrough
{
    // 由程序集载入同一窗口。只模拟总线属性，不访问实物和剪贴板。
    static void IdentityChecks()
    {
        Type board = app.GetType("AuroraLite.BoardIdentity", true);
        string hardware = @"USB\VID_1CA6&PID_1A14&REV_0100";
        Func<string,string,object> parse = (usb,desc) => StaticCall(board,"Parse",usb,desc);
        var same = parse(hardware, "AURORA65-V2");
        Check(Get(same,"Finish") == null && (string)Get(same,"Revision") == "0100", "guessed colour");
        Check(parse(hardware + "&MI_02", "AURORA65-V2 WHITE") == null, "child counted");
        Check(parse(@"USB\VID_1240&PID_5678", "Gaming Keyboard") == null, "unexpected device");
        Check(parse(@"USB\VID_1240&PID_5678", "AURORA65-V2 PRO") == null, "wrong model");
        Check(parse(@"USB\VID_1240&PID_5678", "AURORA65-V2") != null, "other vendor revision not visible");
        foreach (var pair in new[] {"WHITE/白色","BLACK/黑色","SILVER/银色","墨霜/黑色","白色/白色"})
        {
            var p = pair.Split('/');
            var obj = parse(hardware, "IPI Aurora 65-V2 " + p[0]);
            Check((string)Get(obj,"Finish") == p[1], "colour suffix " + p[0]);
        }
        var unverified = parse(@"USB\VID_1CA6&PID_ABCD", "AURORA65-V2 WHITE DO-NOT-SHARE");
        Check(Get(unverified,"Finish") == null && Get(unverified,"Model") == null, "raw string escaped");
        board.GetField("HasKeys", M).SetValue(same,true);
        board.GetField("HasControl", M).SetValue(same,true);
        var ui = (Window)Activator.CreateInstance(app.GetType("AuroraLite.IdentifyWindow",true), M, null,
            new object[] {app.GetName().Version.ToString(3)}, null);
        var save = root;
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(board));
        root = new Border { Background = ui.Background, Child = null, UseLayoutRounding = true };
        var child = (FrameworkElement)ui.Content;
        ui.Content = null;
        child.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,ui.FontFamily);
        ((Border)root).Child = child;
        viewWidth = 550; viewHeight = 458; testScale = 2;
        var copy = (Button)Get(ui,"copy");
        var buttons = (Button[])Get(ui,"choices");
        Run(ui,"Present",list,false);
        bool enhanced=ui.GetType().GetField("scanFailure",M)!=null;
        Check(copy.IsEnabled==enhanced && !(bool)buttons[1].IsEnabled, "empty enabled");
        if(enhanced) Check(((string)Run(ui,"Report")).Contains("未发现匹配键盘"),"empty report");
        list.Add(same);
        Run(ui,"Present",list,false);
        Layout();
        Check(copy.IsEnabled && (int)Get(ui,"choice")==0,"wrong default");
        Click(buttons[1]);
        string text = (string)Run(ui,"Report");
        Check(text.Contains("设备标注 未知") && text.Contains("手动 白色") && text.Contains("1CA6:1A14") &&
              text.Contains("FFB0:0001") && text.Contains("握手"), "manual selection");
        Pic("white-example");
        Check(((ScrollViewer)child).ScrollableHeight == 0, "identity window too tall");
        Click(buttons[2]);
        Check(((string)Run(ui,"Report")).Contains("手动 黑色") && Get(same,"Finish")==null, "selection changed identity");
        list.Add(same);
        Run(ui,"Present",list,false);
        Check(!copy.IsEnabled && (string)Run(ui,"Report")=="" && (int)Get(ui,"choice")==0,"ambiguous result");
        list.Clear(); list.Add(unverified);
        Run(ui,"Present",list,false);
        Click(buttons[1]);
        string other = (string)Run(ui,"Report");
        Check(other.Contains("待核对") && other.Contains("ABCD") && !other.Contains("DO-NOT-SHARE"), "unknown device");
        Pic("unknown-model");
        Check(!((Button)Get(ui,"inspect")).IsEnabled,"unknown enabled");
        var candidate = parse(@"USB\VID_1CA6&PID_1A11&REV_0100","unknown");
        board.GetField("HasKeys",M).SetValue(candidate,true);
        board.GetField("HasControl",M).SetValue(candidate,true);
        list.Clear(); list.Add(candidate); list.Add(same);
        Run(ui,"Present",list,false);
        var devices=(ComboBox)Get(ui,"devices");
        Check(devices.Items.Count==2 && devices.SelectedIndex==-1 && !((Button)Get(ui,"inspect")).IsEnabled,"implicit choice");
        Check(board.GetProperty("Heading")!=null,"visible device labels");
        devices.SelectedIndex=1;
        Check((string)Get(Get(ui,"board"),"Id")=="1CA6:1A14","mixed selection");
        devices.SelectedIndex=0;
        Check(((Button)Get(ui,"inspect")).IsEnabled && (string)Get(Get(ui,"board"),"Id")=="1CA6:1A11","silver selection");
        list.Clear(); list.Add(candidate);
        Run(ui,"Present",list,false);
        Click(buttons[1]);
        Layout();
        Check(((Button)Get(ui,"inspect")).IsEnabled, "candidate disabled");
        Pic("compatibility");
        var checkWindow = (Window)Activator.CreateInstance(ui.GetType(), M, null, new object[]{"test"}, null);
        Run(checkWindow,"Present",list,false);
        Click((Button)Get(checkWindow,"inspect"));
        Check((bool)Get(checkWindow,"CheckRequested") && (string)Get(checkWindow,"CheckId")=="1CA6:1A11","check target");
        Run(ui,"Present",null,true);
        string failedReport=(string)Run(ui,"Report");
        Check(copy.IsEnabled==enhanced && !failedReport.Contains("1A11") && (enhanced?failedReport.Contains("设备列表读取失败"):failedReport==""), "failed scan retained stale state");
        ui.Close();
        root = save; viewWidth = 1360; viewHeight = 900; testScale = 1;
    }
}
