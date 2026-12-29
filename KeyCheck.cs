using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;

namespace AuroraLite
{
    internal sealed partial class AuroraDevice
    {
        // IPI AxisData: 01 = travel in micrometres, 03 = key status. No calibration requests.
        internal static ushort[] DecodeRow(byte[] report, int row, int kind)
        {
            if (row < 0 || row >= Rows || (kind != 1 && kind != 3) || report == null || report.Length < 4 + 2 * Cols || report[0] != 4 || report[1] != 3 || report[2] != kind || report[3] != row)
                throw new IOException("行程报告格式不匹配。");
            var values = new ushort[Cols];
            for (int i = 0; i < Cols; i++)
                values[i] = U16(report, 4 + i * 2);
            return values;
        }

        internal async Task<ushort[]> AxisRow(int row, int kind)
        {
            if (row < 0 || row >= Rows || (kind != 1 && kind != 3))
                throw new ArgumentException();
            var cmd = new byte[]
            {
                4,
                3,
                (byte)kind,
                (byte)row
            };
            return DecodeRow(await Query(cmd, 4 + 2 * Cols), row, kind);
        }
    }

    internal sealed partial class MainWindow
    {
        const string CheckPage = "按键测试";
        Button startCheck, windowCheck;
        TextBlock checkText, checkCount, checkDetail, checkRest;
        ProgressBar checkBar;
        readonly bool[] checkedKeys = new bool[67], held = new bool[67];
        readonly int[] measured = new int[67], peakTravel = new int[67], triggerSample = new int[67];
        int lastHit = -1;
        bool testing, hardwareTest, checkResult, stopRequested;
        FrameworkElement BuildCheck()
        {
            var page = Stack();
            var p = Stack();
            Add(p, WithGuide(Section("逐键测试"), "怎样看测试结果？", "绿色待测，红色表示本轮收到过触发信号。灰色表示未映射。轻按可以看到实时行程，不一定触发。触发采样是最近一次检测到按下时邻近的行程读数，和真实触发点可能有差异。\n\n请逐个按下再松开。顶排短按漏采时，前台会补查极光 V2 的按键信号。仅收到按键信号时不显示触发行程。此测试不会校准轴体。"), 10);
            var buttons = new WrapPanel();
            startCheck = Button("开始实体测试", () =>
            {
                if (testing)
                    StopCheck();
                else
                    Run(CheckDevice);
            }, true);
            windowCheck = Button("窗口试按", () =>
            {
                if (!busy && !live && !testing)
                    BeginCheck(false);
            });
            buttons.Children.Add(startCheck);
            buttons.Children.Add(windowCheck);
            buttons.Children.Add(Button("重新计数", () =>
            {
                if (!stopRequested)
                    ResetChecks();
            }));
            Add(p, buttons, 6);
            checkText = Sub("");
            Add(p, checkText, 12);
            checkCount = Text("", 18, true);
            Add(p, checkCount, 7);
            checkBar = new ProgressBar
            {
                Height = 6,
                Maximum = 67,
                Foreground = B(AccentColor),
                Background = B(SurfaceColor)
            };
            Add(p, checkBar, 12);
            checkDetail = Text("", 15, true, AccentColor);
            Add(p, checkDetail, 10);
            checkRest = Sub("");
            p.Children.Add(checkRest);
            page.Children.Add(Card(p));
            var note = Stack();
            Add(note, Text("绿色待测   ·   红色已响应   ·   灰色未映射", 14, true), 8);
            note.Children.Add(Sub("实体测试会暂时接管主键盘灯光，退出时尝试恢复。切换页面或离开窗口会停止测试。\n窗口试按仅检查当前窗口收到的按键，无法区分多把键盘，Fn、Win 等系统键可能无法识别。测试不保存输入。"));
            page.Children.Add(Card(note));
            ResetChecks();
            return Scroll(page);
        }

        void UpdateCheckControls()
        {
            if (startCheck == null)
                return;
            bool ready = device.Connected && mapped >= 60;
            startCheck.Content = testing ? (stopRequested ? "正在恢复…" : "停止测试") : "开始实体测试";
            startCheck.IsEnabled = testing ? !stopRequested : ready && !busy && !live && !closing;
            windowCheck.IsEnabled = !busy && !testing && !live && !closing;
            if (!testing && !checkResult)
                checkText.Text = live ? "请先停止灯光实时输出。" : ready ? "实体测试读取键盘的触发状态和行程。" : "连接极光 65 V2 后可测试行程。也可以先试按窗口。";
        }

        void ResetChecks()
        {
            Array.Clear(reportOnly, 0, 67);
            Array.Clear(checkedKeys, 0, 67);
            Array.Clear(measured, 0, 67);
            Array.Clear(peakTravel, 0, 67);
            Array.Clear(triggerSample, 0, 67);
            Array.Clear(held, 0, 67);
            lastHit = -1;
            checkResult = testing;
            RefreshCheck();
            UpdateCheckControls();
        }

        void RefreshCheck()
        {
            int n = checkedKeys.Count(x => x);
            checkBar.Value = n;
            checkCount.Text = n + " / 67   ·   " + (n == 67 ? "所有键均收到响应" : "已响应");
            bool physical = hardwareTest && checkResult;
            string pending = String.Join("   ", keyboard.Keys.Where((k, i) => !checkedKeys[i] && (!physical || k.Slot >= 0)).Select(KLabel));
            string missing = physical ? String.Join("   ", keyboard.Keys.Where((k, i) => k.Slot < 0 && !checkedKeys[i]).Select(KLabel)) : "";
            checkRest.Text = (pending.Length > 0 ? "尚未响应   " + pending : n == 67 ? "本轮已完成。" : "已映射按键均收到响应。") + (missing.Length > 0 ? "\n未映射   " + missing : "");
            int extra = reportOnly.Count(x => x);
            if (physical && extra > 0)
                checkCount.Text += "    ·    仅收到按键信号 " + extra + " 键";
            checkDetail.Text = lastHit < 0 ? "等待按键" : KLabel(keyboard.Keys[lastHit]) + (physical && reportOnly[lastHit] ? "     已收到极光 V2 按键信号，未采到轴体触发。" : hardwareTest ? (testing ? "     行程 " : "     最后采样 ") + (measured[lastHit] / 1000.0).ToString("0.000") + " mm" + (checkedKeys[lastHit] ? (triggerSample[lastHit] > 0 ? "     触发采样 " + (triggerSample[lastHit] / 1000.0).ToString("0.000") + " mm" : "     未采到触发时的行程") : "") + "     峰值 " + (peakTravel[lastHit] / 1000.0).ToString("0.000") + " mm     " + (held[lastHit] ? "已触发" : checkedKeys[lastHit] ? "已松开" : "尚未触发") : "     收到窗口按键事件   ·   无行程数据");
            modelDirty = true;
        }

        void BeginCheck(bool physical)
        {
            testing = true;
            hardwareTest = physical;
            stopRequested = false;
            ResetChecks();
            model.View(0, 83, 1);
            checkText.Text = physical ? "正在读取行程，请先松开全部按键…" : "窗口试按中   ·   不会向实体键盘发灯光。";
            checkBar.Focusable = true;
            if (IsActive)
                Keyboard.Focus(checkBar);
            UpdateButtons();
        }

        void StopCheck()
        {
            if (!testing)
                return;
            if (hardwareTest)
            {
                stopRequested = true;
                EndTopRow();
            }
            else
            {
                testing = false;
                checkText.Text = "窗口试按已结束。";
                UpdateButtons();
            }

            UpdateCheckControls();
        }

        static int KeyCode(Key k)
        {
            if (k >= Key.A && k <= Key.Z)
                return (int)k - (int)Key.A + 4;
            if (k >= Key.D1 && k <= Key.D9)
                return (int)k - (int)Key.D1 + 30;
            switch (k)
            {
                case Key.D0:
                    return 39;
                case Key.Return:
                    return 40;
                case Key.Escape:
                    return 41;
                case Key.Back:
                    return 42;
                case Key.Tab:
                    return 43;
                case Key.Space:
                    return 44;
                case Key.OemMinus:
                    return 45;
                case Key.OemPlus:
                    return 46;
                case Key.OemOpenBrackets:
                    return 47;
                case Key.OemCloseBrackets:
                    return 48;
                case Key.OemPipe:
                    return 49;
                case Key.OemSemicolon:
                    return 51;
                case Key.OemQuotes:
                    return 52;
                case Key.OemComma:
                    return 54;
                case Key.OemPeriod:
                    return 55;
                case Key.OemQuestion:
                    return 56;
                case Key.CapsLock:
                    return 57;
                case Key.Insert:
                    return 73;
                case Key.PageUp:
                    return 75;
                case Key.Delete:
                    return 76;
                case Key.PageDown:
                    return 78;
                case Key.Right:
                    return 79;
                case Key.Left:
                    return 80;
                case Key.Down:
                    return 81;
                case Key.Up:
                    return 82;
                case Key.LeftCtrl:
                    return 224;
                case Key.LeftShift:
                    return 225;
                case Key.LeftAlt:
                    return 226;
                case Key.LWin:
                    return 227;
                case Key.RightShift:
                    return 229;
                case Key.RightAlt:
                    return 230;
            }

            return -1;
        }

        void ObserveKey(object sender, KeyEventArgs e)
        {
            if (closing || !IsActive || intro != null || Keyboard.FocusedElement is TextBox || !testing && Keyboard.FocusedElement is ComboBox)
                return;
            int code = KeyCode(e.Key == Key.System ? e.SystemKey : e.Key);
            if (code < 0)
                return;
            int i = keyboard.Keys.FindIndex(k => k.Code == code);
            if (i < 0)
                return;
            if (testing)
                e.Handled = true;
            if (e.IsRepeat || testing && hardwareTest)
                return;
            Flash(i);
            if (testing)
            {
                checkedKeys[i] = true;
                lastHit = i;
                RefreshCheck();
            }
        }

        bool ObserveSample(int i, int travel, int state)
        {
            if (travel > 4000 || state > 7)
                throw new IOException("键盘返回了未识别的行程或按键状态。");
            bool press = state > 0;
            bool changed = press && !checkedKeys[i];
            if (press && !held[i])
                triggerSample[i] = travel;
            if (press && !held[i] || travel > 30 && (lastHit < 0 || travel > measured[lastHit]))
                lastHit = i;
            held[i] = press;
            measured[i] = travel;
            peakTravel[i] = Math.Max(peakTravel[i], travel);
            if (press)
            {
                reportOnly[i] = false;
                checkedKeys[i] = true;
            }

            return changed;
        }

        async Task CheckDevice()
        {
            if (testing || live || !device.Connected || mapped < 60 || currentPage != CheckPage)
                return;
            BeginCheck(true);
            var active = new bool[AuroraDevice.Slots];
            var colors = new Color[active.Length];
            foreach (var k in keyboard.Keys)
                if (k.Slot >= 0)
                    active[k.Slot] = true;
            byte[] original = null;
            bool sent = false;
            string result = "测试已结束。";
            try
            {
                while (sending && !stopRequested)
                    await Task.Delay(20);
                if (!stopRequested)
                    original = await device.ReadLighting(0);
                int count = -1;
                bool baseline = true;
                while (!stopRequested && !closing)
                {
                    bool heldAtStart = false;
                    for (int row = 0; row < AuroraDevice.Rows && !stopRequested; row++)
                    {
                        if (!active.Skip(row * AuroraDevice.Cols).Take(AuroraDevice.Cols).Any(x => x))
                            continue;
                        var travel = await device.AxisRow(row, 1);
                        if (stopRequested)
                            break;
                        var state = await device.AxisRow(row, 3);
                        for (int i = 0; i < keyboard.Keys.Count; i++)
                        {
                            int slot = keyboard.Keys[i].Slot;
                            if (slot < 0 || slot / AuroraDevice.Cols != row)
                                continue;
                            int col = slot % AuroraDevice.Cols;
                            if (baseline)
                            {
                                if (state[col] > 7 || travel[col] > 4000)
                                    throw new IOException("不支持的行程或状态读数。");
                                heldAtStart |= state[col] != 0;
                            }
                            else
                                ObserveSample(i, travel[col], state[col]);
                        }
                    }

                    if (stopRequested || closing)
                        break;
                    if (heldAtStart)
                    {
                        checkText.Text = "请先松开所有按键，等待绿灯。";
                        await Task.Delay(150);
                        continue;
                    }

                    if (baseline)
                        StartTopRow();
                    baseline = false;
                    int number = checkedKeys.Count(x => x);
                    if (number != count)
                    {
                        count = number;
                        for (int i = 0; i < 67; i++)
                        {
                            int slot = keyboard.Keys[i].Slot;
                            if (slot >= 0)
                                colors[slot] = checkedKeys[i] ? Colors.Red : Colors.Lime;
                        }

                        spaceLighting.Apply(colors, active);
                        device.ResumeFrames();
                        sent = true;
                        await device.SendFrame(0, colors, active);
                    }

                    checkText.Text = "实体测试中   ·   逐键按下并松开，观测行程与触发状态。";
                    RefreshCheck();
                    await Task.Delay(15);
                }
            }
            catch (Exception ex)
            {
                result = "测试中断：" + ex.Message;
            }
            finally
            {
                EndTopRow();
            }

            {
                if (sent)
                {
                    bool ok = false;
                    try
                    {
                        if (device.Connected)
                            ok = await device.WriteLighting(0, original);
                    }
                    catch
                    {
                    }

                    result += ok ? " 已恢复原灯效。" : " 未确认灯光恢复，请重新连接后检查。";
                }

                testing = false;
                stopRequested = false;
                RefreshCheck();
                checkText.Text = result;
                UpdateCheckControls();
                Log(result);
            }
        }

        void TestCheck()
        {
            Navigate(CheckPage);
            if (keyboard.Keys.Single(k => k.Code == KeyCode(Key.Escape)).Label != "ESC" || keyboard.Keys.Single(k => k.Code == KeyCode(Key.Tab)).Label != "TAB")
                throw new Exception("window Esc/Tab");
            BeginCheck(true);
            const string board = "HID#VID_1CA6&PID_1A14&MI_00";
            if (TopIndex(0x52, 0) >= 0 || TopIndex(1, 1) >= 0 || TopIndex(15, 0) >= 0 || NoteTopRow(0, "HID#VID_0001&PID_0002"))
                throw new Exception("unrelated keyboard");
            for (int i = 0; i < 15; i++)
            {
                int hit = TopIndex((ushort)(i == 14 ? 0x52 : i + 1), (ushort)(i == 14 ? 2 : 0));
                if (hit != i || !NoteTopRow(hit, board) || NoteTopRow(hit, board) || !reportOnly[hit] || triggerSample[hit] != 0)
                    throw new Exception("top key " + i);
            }

            RefreshCheck();
            if (checkBar.Value != 15 || checkedKeys[15] || checkDetail.Text.Contains("mm"))
                throw new Exception("top reports");
            ObserveSample(0, 1100, 1);
            RefreshCheck();
            if (checkBar.Value != 15 || reportOnly[0] || triggerSample[0] != 1100)
                throw new Exception("top double count");
            ResetChecks();
            var sample = new byte[46];
            sample[0] = 4;
            sample[1] = 3;
            sample[2] = 1;
            sample[3] = 2;
            AuroraDevice.SetU16(sample, 44, 623);
            if (AuroraDevice.DecodeRow(sample, 2, 1)[20] != 623)
                throw new Exception("travel units");
            bool rejected = false;
            try
            {
                AuroraDevice.DecodeRow(sample, 2, 3);
            }
            catch (IOException)
            {
                rejected = true;
            }

            if (!rejected || ObserveSample(0, 300, 0) || checkedKeys[0] || !ObserveSample(0, 623, 1) || ObserveSample(0, 800, 1))
                throw new Exception("trigger");
            ObserveSample(0, 0, 0);
            if (held[0] || triggerSample[0] != 623 || peakTravel[0] != 800 || !checkedKeys[0] || KeyCode(Key.A) != 4 || KeyCode(Key.Left) != 80)
                throw new Exception("travel peak");
            for (int i = 1; i < 67; i++)
                ObserveSample(i, 1560, 1);
            RefreshCheck();
            if (checkBar.Value != 67)
                throw new Exception("test coverage");
            testing = false;
            hardwareTest = false;
            ResetChecks();
            BeginCheck(false);
            if (checkBar.Value != 0 || triggerSample.Any(x => x != 0))
                throw new Exception("test reset");
            Navigate("灯光工作室");
            if (testing)
                throw new Exception("page switch while testing");
        }
    }
}
