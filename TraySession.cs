using System;
using System.IO;
using System.Threading;
using System.Windows;
using Forms=System.Windows.Forms;

namespace AuroraLite {
    internal static partial class Program {
        // A second double-click brings the tray instance back instead of opening a competing HID client.
        static void RunStudio(Application app,bool background){
            bool first;
            using(var open=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\AuroraLite.ShowStudio",out first)){
                if(!first){if(!background)open.Set();return;}
                var win=new MainWindow();
                var wait=ThreadPool.RegisterWaitForSingleObject(open,(state,timeout)=>{
                    if(!win.Dispatcher.HasShutdownStarted)win.Dispatcher.BeginInvoke(new Action(win.ShowWindow));
                },null,Timeout.Infinite,false);
                try{
                    if(background){
                        app.MainWindow=win;
                        app.Dispatcher.BeginInvoke(new Action(win.BeginBackground));
                        app.Run();
                    }else app.Run(win);
                }finally{wait.Unregister(null);}
            }
        }
    }

    internal sealed partial class MainWindow {
        bool quitting,restoringSession,notified,started;
        static string SessionFile{get{return Path.Combine(Path.GetDirectoryName(LookPath),"last-lighting.aurora");}}
        void SaveDesign(string path,string[] lines=null){
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.WriteAllLines(temp,lines??Presets());
                if(File.Exists(path))File.Replace(temp,path,null);
                else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        bool SaveSession(){
            if(!started)return true;
            try{
                if(zoneHex.IsKeyboardFocused&&zoneHex.Text!=ColorMath.Hex(ZoneColor))CommitZoneHex();
                RememberOutput();
                if(!unopenedLogin)SaveDesign(SessionFile);
                return true;
            }
            catch(Exception ex){Log("自动保存失败："+ex.Message);return false;}
        }
        void LoadDesign(string path){
            // Restore the editable design only. Never resume previous hardware or audio access here.
            restoringSession=true;
            try{
                if(new FileInfo(path).Length>65536)throw new InvalidDataException("方案过大");
                ApplyPreset(File.ReadAllLines(path));
            }finally{restoringSession=false;}
        }
        void StartSession(){
            started=true;WatchKeyboard();
            try{loginToggle.IsChecked=LoginShortcut.Enabled();LoginStatus();}
            catch(Exception ex){Log("无法读取开机自启设置："+ex.Message);}
            if(File.Exists(SessionFile)){
                try{LoadDesign(SessionFile);Log("已恢复上次配色和灯条设计。点击同步后输出到键盘。");}
                catch(Exception ex){Log("未能恢复上次配色："+ex.Message);}
            }
            Application.Current.SessionEnding+=(s,e)=>{quitting=true;SaveSession();};
        }
        void SetupTray(){
            tray=new Forms.NotifyIcon{Icon=Brand.TrayIcon,Text="Aurora Lite",Visible=false};
            var ctx=new Forms.ContextMenuStrip();
            ctx.Items.Add("打开 Aurora Lite",null,(s,e)=>Dispatcher.BeginInvoke(new Action(ShowWindow)));
            ctx.Items.Add("退出并恢复原灯效",null,(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                if(keyWriting){ShowWindow();keyState.Text="写入校验中，请稍后再退出。";return;}
                quitting=true;Close();
            })));
            tray.ContextMenuStrip=ctx;
            tray.BalloonTipClicked+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(lostConnection)ShowWindow();}));
            tray.DoubleClick+=(s,e)=>Dispatcher.BeginInvoke(new Action(ShowWindow));
            StateChanged+=(s,e)=>{
                SyncBackgroundTimer();
                if(started&&!closing&&!quitting&&WindowState==WindowState.Minimized)ParkStudio();
            };
        }
        void ParkStudio(){
            if(testing)StopCheck();
            EndIntro();
            if(demo)Demo(false);
            bool saved=SaveSession();
            tray.Visible=true;
            tray.Text=lostConnection?"Aurora Lite · 等待重新连接":"Aurora Lite · 后台运行";
            Hide();SyncBackgroundTimer();
            if(!notified||!saved){
                tray.ShowBalloonTip(3200,"Aurora Lite · 已缩到托盘",
                    (saved?"设计已保存。":"自动保存失败，请手动保存方案。")+
                    (live?"灯效继续运行。":"当前未开启实时输出。")+"双击图标打开，右键可退出。",
                    saved?Forms.ToolTipIcon.Info:Forms.ToolTipIcon.Warning);
                notified=true;
            }
        }
        internal void ShowWindow(){
            if(closing||quitting)return;
            if(unopenedLogin)LoadAppearance();
            backgroundLogin=false;unopenedLogin=false;
            Show();WindowState=WindowState.Normal;SyncBackgroundTimer();Activate();tray.Visible=false;
        }
    }
}