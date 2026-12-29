using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using NotifyIcon = System.Windows.Forms.NotifyIcon;

class OfflineBench
{
    static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static Type driver;
    static Window window;
    static NotifyIcon tray;
    static DispatcherTimer driverTimer;
    static int ticks;
    static readonly Process process = Process.GetCurrentProcess();
    static TextWriter output;
    static object Field(string name)
    {
        var f = driver.GetField(name, Flags);
        if (f == null)
            throw new MissingFieldException(name);
        return f.GetValue(window);
    }

    static void Call(string name, params object[] args)
    {
        var m = driver.GetMethod(name, Flags);
        if (m == null)
            throw new MissingMethodException(name);
        m.Invoke(window, args);
    }

    static void IfAvailable(string name)
    {
        if (driver.GetMethod(name, Flags) != null)
            Call(name);
    }

    static bool Property(object o, string name)
    {
        return (bool)o.GetType().GetProperty(name, Flags).GetValue(o, null);
    }

    static void Verify()
    {
        if ((bool)Field("started") || (bool)Field("live") || (bool)Field("testing") || (bool)Field("busy") || (bool)Field("sending") || (bool)Field("backgroundLogin") || tray.Visible || Property(Field("device"), "Connected") || Property(Field("audio"), "Running") || Property(Field("audio"), "Starting"))
            throw new InvalidOperationException("Isolation failed");
        if (window.IsActive)
            throw new InvalidOperationException("Unexpected activation");
    }

    static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var done = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds)
        };
        done.Tick += (s, e) =>
        {
            done.Stop();
            frame.Continue = false;
        };
        done.Start();
        try
        {
            Dispatcher.PushFrame(frame);
        }
        finally
        {
            done.Stop();
        }

        Verify();
    }

    static void Minimize()
    {
        Verify();
        window.WindowState = WindowState.Minimized;
        window.Hide();
        IfAvailable("ParkVisuals");
        Call("SyncBackgroundTimer");
        if (window.IsVisible || window.WindowState != WindowState.Minimized)
            throw new Exception("hide failed");
        Verify();
    }

    static void Restore()
    {
        Verify();
        window.WindowState = WindowState.Normal;
        window.Show();
        IfAvailable("WakeVisuals");
        Call("SyncBackgroundTimer");
        window.UpdateLayout();
        if (!window.IsVisible || window.WindowState != WindowState.Normal)
            throw new Exception("restore failed");
        Verify();
    }

    static void Print(string s)
    {
        output.WriteLine(s);
        output.Flush();
        Console.WriteLine(s);
    }

    // PROCESS_MEMORY_COUNTERS_EX2 on x64. Read only this helper's own resident pages.
    [StructLayout(LayoutKind.Explicit, Size = 96)]
    struct MemoryCounters
    {
        [FieldOffset(0)]
        public uint size;
        [FieldOffset(16)]
        public ulong workingSet;
        [FieldOffset(80)]
        public ulong privateWorkingSet;
    }

    [DllImport("psapi.dll")]
    static extern bool GetProcessMemoryInfo(IntPtr process, out MemoryCounters counters, int size);
    static string Resident()
    {
        MemoryCounters mem;
        if (!GetProcessMemoryInfo(process.Handle, out mem, 96) || mem.size != 96 || mem.privateWorkingSet == 0 || mem.privateWorkingSet > mem.workingSet)
            return "n/a";
        return (mem.privateWorkingSet / 1048576.0).ToString("F1", CultureInfo.InvariantCulture);
    }

    static void Sample(string stage, int wait, int ms)
    {
        Pump(wait);
        process.Refresh();
        double start = process.TotalProcessorTime.TotalSeconds;
        int tick0 = ticks;
        var sw = Stopwatch.StartNew();
        Pump(ms);
        process.Refresh();
        double elapsed = sw.Elapsed.TotalSeconds;
        double cpu = (process.TotalProcessorTime.TotalSeconds - start) * 100 / elapsed / Environment.ProcessorCount;
        Print(String.Format(CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0.00}\t{3:0.000}\t{4:0.0}\t{5:0.0}\t{6}\t{7}\t{8:0}\t{9}\t{10}\t{11}", stage, Field("currentPage"), elapsed, cpu, process.WorkingSet64 / 1048576.0, process.PrivateMemorySize64 / 1048576.0, driverTimer.IsEnabled ? "on" : "off", ticks - tick0, driverTimer.Interval.TotalMilliseconds, window.WindowState, window.IsVisible ? "offscreen" : "hidden", Resident()));
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 2 || args.Length > 3)
            return 2;
        int periods = args.Length == 3 ? int.Parse(args[2]) : 0;
        try
        {
            var assembly = Assembly.LoadFrom(args[0]);
            driver = assembly.GetType("AuroraLite.MainWindow", true);
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            app.DispatcherUnhandledException += (s, e) =>
            {
                Console.Error.WriteLine(e.Exception);
                Environment.Exit(2);
            };
            window = (Window)Activator.CreateInstance(driver);
            // Remove the connection/session path before dispatching or creating a visible WPF surface.
            var start = (RoutedEventHandler)Delegate.CreateDelegate(typeof(RoutedEventHandler), window, driver.GetMethod("StartStudio", Flags));
            window.Loaded -= start;
            driver.GetField("restoringSession", Flags).SetValue(window, true); // disallow capture startup callbacks
            tray = (NotifyIcon)Field("tray");
            driverTimer = (DispatcherTimer)Field("timer");
            driverTimer.Tick += (s, e) => ticks++;
            Verify();
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.IsHitTestVisible = false;
            window.Left = SystemParameters.VirtualScreenLeft - 2400;
            window.Top = SystemParameters.VirtualScreenTop - 1800;
            window.Width = 1360;
            window.Height = 900;
            window.Show();
            window.UpdateLayout();
            if (window.Left + window.ActualWidth > SystemParameters.VirtualScreenLeft && window.Top + window.ActualHeight > SystemParameters.VirtualScreenTop)
                throw new Exception("Could not keep WPF surface off screen");
            using (output = new StreamWriter(args[1], false, new UTF8Encoding(true)))
            {
                Print("version=" + assembly.GetName().Version + "  logical CPUs=" + Environment.ProcessorCount + "  1360x900 DIP  optional ParkVisuals=" + (driver.GetMethod("ParkVisuals", Flags) != null));
                Print("离屏非激活窗口。移除 StartStudio，禁用采集启动。不连接设备，不读写个人会话，不启用自启、通知区域或音频。");
                Print("使用原程序主计时器。隐藏模拟为 Minimized + Hide + 可选 ParkVisuals。无设备输出，未测 GPU。工具不请求 GC，保留各版本自带的清理逻辑。");
                Print("CPU 为进程 CPU 时间增量占整机的百分比。内存取段末。计时器为主调度器，不代表屏幕帧率。离屏窗口可能被系统节流。");
                Print("stage\tpage\tseconds\tcpuPercent\tworkingSetMiB\tprivateMiB\ttimer\tticks\tintervalMs\tstate\tsurface\tprivateWorkingSetMiB");
                Call("Navigate", "性能设置");
                window.UpdateLayout();
                Sample("trigger", 1500, 3000);
                Minimize();
                Sample("hidden-trigger", 1300, 3000);
                Restore();
                Pump(350);
                Call("Navigate", "音乐与点阵");
                window.UpdateLayout();
                Sample("music-idle", 1150, 3000);
                Minimize();
                Sample("hidden-music-idle", 1300, 3000);
                Restore();
                Pump(350);
                Call("Navigate", "3D 试灯台");
                window.UpdateLayout();
                Sample("3D", 1150, 3000);
                Minimize();
                Sample("hidden-3D", 1300, 3000);
                for (int i = 1; i <= 5; i++)
                {
                    Restore();
                    Pump(680);
                    if ((string)Field("currentPage") != "3D 试灯台")
                        throw new Exception("wrong page after restore");
                    if (i < 5)
                    {
                        Minimize();
                        Pump(750);
                    }
                }

                Sample("3D-after-5-restores", 600, 3000);
                Minimize();
                Sample("hidden-after-5-restores", 1300, 3000);
                for (int i = 1; i <= periods; i++)
                {
                    int previous = ticks;
                    Sample("idle-" + (i * 30) + "s", 0, 30000);
                    if (driverTimer.IsEnabled || ticks != previous || window.IsVisible)
                        throw new Exception("Parked preview woke");
                }

                Restore();
                Pump(350);
                if ((string)Field("currentPage") != "3D 试灯台")
                    throw new Exception("lost page");
                Print("PASS 5/5 cycles and final wake. Isolation checks passed.");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
        finally
        {
            if (driverTimer != null)
                driverTimer.Stop();
            if (window != null && window.IsVisible)
                window.Hide();
            if (tray != null)
                tray.Dispose();
            process.Dispose();
        }
    }
}
