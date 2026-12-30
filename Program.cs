using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AuroraLite
{
    // 自检与截图使用独立入口，避免创建托盘实例或自动连接设备。
    internal static partial class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--bench")
            {
                LightBench.Run(args[1]);
                return;
            }

            if (args.Length > 0 && args[0] == "--self-test")
            {
                SelfTest();
                return;
            }

            if (args.Length == 2 && args[0] == "--probe")
            {
                Probe(args[1]);
                return;
            }

            if (args.Length == 2 && args[0] == "--audio-probe")
            {
                AudioProbe(args[1]);
                return;
            }

            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            if (args.Length == 2 && args[0] == "--lab-clip")
            {
                var win = new MainWindow();
                win.LabClip(args[1]);
                return;
            }

            if (args.Length == 2 && args[0] == "--close-test")
            {
                var win = new MainWindow();
                win.OfflineCloseTest(args[1]);
                return;
            }

            if (args.Length > 0 && args[0] == "--ui-test")
            {
                try
                {
                    var win = new MainWindow();
                    win.OfflineUiTest();
                }
                catch (Exception err)
                {
                    if (args.Length > 1)
                        File.WriteAllText(args[1], err.ToString());
                    Environment.ExitCode = 1;
                }

                return;
            }

            if (args.Length >= 2 && args[0] == "--preview")
            {
                var win = new MainWindow();
                win.RenderPreview(args[1], args.Length > 2 ? args[2] : null);
                return;
            }

            RunStudio(app, args.Length == 1 && args[0] == LoginShortcut.Argument);
        }

        static void AudioProbe(string path)
        {
            var lines = new List<string>();
            try
            {
                var endpoints = LoopbackAudio.ListEndpoints();
                lines.Add("Playback endpoints: " + (endpoints.Count - 1));
                using (var capture = new AudioCaptureHub())
                {
                    capture.Start(AudioCaptureHub.All);
                    System.Threading.Thread.Sleep(1700);
                    lines.Add("Running: " + capture.Running + " Frames: " + capture.SampleFrames + " " + capture.EndpointLabel + " Error: " + (capture.Error ?? "none"));
                    capture.StopAsync().GetAwaiter().GetResult();
                }
            }
            catch (Exception e)
            {
                lines.Add("Audio probe: " + e.Message);
            }

            File.WriteAllLines(path, lines);
        }

        static void Probe(string path)
        {
            var d = new AuroraDevice();
            var lines = new List<string>();
            d.Log += x => lines.Add(x);
            try
            {
                d.Connect().GetAwaiter().GetResult();
                lines.Add("Firmware " + d.Firmware + " / Protocol " + d.Protocol);
                lines.Add(AuroraDevice.DescribeLighting(0, d.OriginalLighting));
                d.ReadAreas().GetAwaiter().GetResult();
                foreach (var a in d.Areas)
                {
                    lines.Add("Area " + a.Index + " count " + a.Count + " rows " + a.Rows + " cols " + a.Cols);
                    if (a.Index != 0)
                        lines.Add(AuroraDevice.DescribeLighting(a.Index, d.ReadLighting(a.Index).GetAwaiter().GetResult()));
                }

                foreach (var id in d.Areas.Select(a => a.Index).Concat(new byte[] { 0 }).Distinct())
                {
                    var v = d.ReadColorCorrection(id).GetAwaiter().GetResult();
                    lines.Add("Color correction " + id + " R/G/B " + BitConverter.ToString(v));
                }
            }
            catch (Exception ex)
            {
                lines.Add(d.ConnectionSummary(ConnectionIssue.Describe(ex)));
                Environment.ExitCode = 2;
            }
            finally
            {
                d.Dispose();
                File.WriteAllLines(path, lines);
            }
        }

        static void SelfTest()
        {
            Regression.Run();
            var keys = KeyboardModel.Build();
            if (keys.Count != 67)
                throw new Exception("layout count " + keys.Count);
            var colors = Enumerable.Repeat(Colors.Red, AuroraDevice.Slots).ToArray();
            var active = Enumerable.Repeat(true, AuroraDevice.Slots).ToArray();
            var p = AuroraDevice.FramePacket(0, 0, colors, active, 0);
            if (p.Length != 64 || p[0] != 5 || p[1] != 5 || p[4] != 0 || p[5] != 0 || p[6] != 255 || p[7] != 255)
                throw new Exception("RGB packet");
            var analyzer = new SpectrumAnalyzer(48000);
            AudioSnapshot sig = null;
            for (int i = 0; i < 12000; i++)
            {
                var s = analyzer.Push(.5 * Math.Sin(2 * Math.PI * 100 * i / 48000));
                if (s != null)
                    sig = s;
            }

            if (sig == null || sig.Level < .2 || sig.Bass < .1)
                throw new Exception("audio analysis");
            double h, sat, v;
            ColorMath.ToHsv(Colors.Red, out h, out sat, out v);
            if (ColorMath.Hsv(h, sat, v) != Colors.Red || ColorBoard.SampleSv(0, 1, 0) != Colors.Red || ColorBoard.SampleSv(120, 1, 0) != Colors.Lime || ColorBoard.SampleSv(240, 1, 0) != Colors.Blue || ColorBoard.SampleSv(180, 0, 0) != Colors.White || ColorBoard.SampleSv(180, 1, 1) != Colors.Black)
                throw new Exception("HSV");
            var areas = AuroraDevice.ParseAreas(new byte[] { 2, 8, 0, 2, 0, 0, 6, 21, 1, 0, 14, 28 });
            if (areas.Count != 2 || areas[1].Size != 392)
                throw new Exception("area parser");
            var dots = MatrixView.CreateFrame(14, 28, sig, Colors.Red, 1, 1);
            if (dots.Length != 392 || !dots.Any(c => c.R > 0))
                throw new Exception("matrix spectrum");
            var dotPacket = AuroraDevice.FramePacket(1, 0, Enumerable.Repeat(Colors.Lime, 392).ToArray(), Enumerable.Repeat(true, 392).ToArray(), 0);
            if (dotPacket[2] != 1 || dotPacket[4] != 0 || dotPacket[5] != 255 || dotPacket[6] != 0)
                throw new Exception("area packet");
            foreach (var mode in EffectEngine.Names)
            {
                foreach (var key in keys)
                {
                    var result = EffectEngine.At(mode, key, Colors.Red, 1.25, sig, 1, .5);
                    if (result.A != 255)
                        throw new Exception("effect " + mode);
                }
            }
        }
    }
}
