using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace AuroraLite
{
    // 只连接型号匹配的厂商接口，不读取普通键盘输入。
    internal sealed class LightingArea
    {
        public readonly byte Index, Count;
        public readonly int Rows, Cols;
        public int Size
        {
            get
            {
                return Rows * Cols;
            }
        }

        public LightingArea(byte index, byte count, int rows, int cols)
        {
            Index = index;
            Count = count;
            Rows = rows;
            Cols = cols;
        }

        public string Kind
        {
            get
            {
                return Rows == 4 && Cols == 98 ? "矩阵灯" : Rows == 1 && Cols == 12 ? "独立灯条" : Rows == 5 && Cols == 15 ? "键盘灯区" : "灯光区域";
            }
        }

        public override string ToString()
        {
            return Kind + " " + Index + " · " + Rows + " 行 × " + Cols + " 列";
        }
    }

    internal sealed partial class AuroraDevice : IDisposable
    {
        private Stream stream;
        volatile bool pauseFrames;
        public void RequestFrameStop()
        {
            pauseFrames = true;
        }

        public void ResumeFrames()
        {
            pauseFrames = false;
        }

        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        public bool Connected
        {
            get
            {
                return stream != null && (!StrictProfile || verified);
            }
        }

        public string Firmware = "—", Protocol = "—";
        public byte[] OriginalLighting;
        public readonly List<LightingArea> Areas = new List<LightingArea>();
        public const int Rows = 6, Cols = 21, Slots = Rows * Cols;
        public readonly ushort[] KeyCodes = new ushort[Slots];
        public readonly ushort[] Styles = new ushort[Slots];
        public event Action<string> Log;
        void Note(string s)
        {
            var f = Log;
            if (f != null)
                f(s);
        }

        public async Task Connect()
        {
            if (Connected)
                return;
            ResetCheck();
            Protocol = Firmware = "—";
            InterfacePath = null;
            OriginalLighting = null;
            Detection = "尚未完成";
            var opened = await Task.Run(() => OpenNative());
            await Handshake(opened);
            if (IsCandidate && RequestedProduct == 0 && !Bound && !SilverSeven())
            {
                Dispose();
                throw new ConnectionIssue("CHECK", "发现键盘 1CA6:1A11", "请点「识别我的键盘并绑定」确认目标。");
            }
        }

        // 传输与握手分开，测试可用内存流验证不兼容设备在身份校验后立即停止。
        async Task Handshake(Stream opened)
        {
            ResetCheck();
            stream = opened;
            try
            {
                ConnectionStage = "读取协议";
                var protocol = await Query(new byte[] { 1, 1 }, 6);
                Protocol = String.Join(".", protocol.Skip(2).Take(4));
                if (StrictProfile && Protocol != "1.3.0.0")
                    throw Incompatible("协议 " + Protocol + " 未适配");
                ConnectionStage = "核对设备标识";
                var info = await Query(new byte[] { 1, 2 }, 12);
                if (!MatchesIdentity(info) || (StrictProfile && info.Skip(8).Take(4).All(x => x == 0 || x == 255)))
                    throw new ConnectionIssue("IDENTITY", "设备标识不匹配", "键盘返回的标识与极光 65 V2 不符。请反馈型号及固件版本，已停止后续读写。");
                Firmware = String.Join(".", info.Skip(8).Take(4));
                ConnectionStage = "读取主键区灯光";
                OriginalLighting = await ReadLighting(0);
                if (StrictProfile) { await VerifyProfile(); CheckBinding(); }
                verified = true;
                ConnectionStage = "基础握手通过";
                Note("设备已连接，读取协议及灯光成功。");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal bool MatchesIdentity(byte[] info)
        {
            return info != null && info.Length >= 12 && info[0] == 1 && info[1] == 2 &&
                info[4] == 0 && info[5] == 0x1A && info[6] == 0 && info[7] == (ProductId & 255);
        }

        public async Task ReadLayout()
        {
            // 按行读取设备实际的键位样式和键码，用于布局映射。
            for (int row = 0; row < Rows; row++)
            {
                ConnectionStage = "读取键位表 " + (row + 1) + " / " + Rows;
                var style = await Query(new byte[] { 3, 5, (byte)row }, 45);
                var keys = await Query(new byte[] { 3, 1, 0, (byte)row }, 46);
                for (int c = 0; c < Cols; c++)
                {
                    Styles[row * Cols + c] = U16(style, 3 + 2 * c);
                    KeyCodes[row * Cols + c] = U16(keys, 4 + 2 * c);
                }
            }

            ConnectionStage = "键位读取完成";
            Note("已读取六行物理键位映射。");
        }

        // 从键盘读取灯区行列数，避免把预览尺寸当成设备能力。
        public async Task ReadAreas()
        {
            Areas.Clear();
            var reply = await Query(new byte[] { 2, 8, 0 }, 4);
            if (StrictProfile) AreaSummary = DescribeAreas(reply);
            try { Areas.AddRange(ParseAreas(reply).OrderBy(a => a.Index)); }
            catch (IOException)
            {
                if (StrictProfile) throw Incompatible("灯区描述异常，已禁用写入");
                throw;
            }
            Note("识别灯光区域：" + String.Join(" / ", Areas.Select(a => a.Index + ":" + a.Cols + "×" + a.Rows)));
        }

        internal static List<LightingArea> ParseAreas(byte[] r)
        {
            var result = new List<LightingArea>();
            if (r == null || r.Length < 4 || r[0] != 2 || r[1] != 8 || r[2] != 0 || r[3] > 6 || r.Length < 4 + r[3] * 4)
                throw new IOException("灯光区域应答无效。");
            var indexes = new HashSet<byte>();
            for (int i = 0; i < r[3]; i++)
            {
                int p = 4 + i * 4;
                byte id = r[p], count = r[p + 1];
                int rows = r[p + 2], cols = r[p + 3];
                if (id > 5 || !indexes.Add(id) || rows < 1 || cols < 1 || rows * cols > 1500)
                    throw new IOException("灯光区域尺寸异常，禁止装饰灯输出。");
                result.Add(new LightingArea(id, count, rows, cols));
            }

            return result;
        }

        public static ushort U16(byte[] a, int i)
        {
            return (ushort)(a[i] | a[i + 1] << 8);
        }

        public static void SetU16(byte[] a, int i, int v)
        {
            a[i] = (byte)v;
            a[i + 1] = (byte)(v >> 8);
        }

        public async Task<byte[]> ReadLighting(byte area)
        {
            var r = await Query(new byte[] { 5, 1, area, 0 }, 10);
            var snapshot = r.Skip(4).Take(6).ToArray();
            if (IsCandidate && area < baseSnapshots.Length) baseSnapshots[area] = (byte[])snapshot.Clone();
            return snapshot;
        }

        // 只读 RGB 校正值，不修改固件或校准。
        public async Task<byte[]> ReadColorCorrection(byte area)
        {
            var r = await Query(new byte[] { 5, 1, area, 2 }, 7);
            return r.Skip(4).Take(3).ToArray();
        }

        public static string DescribeLighting(byte area, byte[] v)
        {
            return "灯区 " + area + " · 开关 " + v[0] + " · 模式 " + v[1] + " · 亮度 " + v[2] + "% · 速度 " + v[3] + " · 方向 " + v[4] + " · 色号 " + v[5];
        }

        readonly byte[][] baseSnapshots = new byte[3][];

        // DirectDrive 不含模式号。基础参数报文包含模式，只允许回写已知范围。
        internal bool SafeBase(byte area, byte[] v)
        {
            if (!SilverSeven()) return true;
            var read = area <= 2 ? baseSnapshots[area] : null;
            return read != null && v != null && v.Length == 6 && v[0] <= 1 &&
                v[0] == read[0] && v[1] == read[1] && v[4] == read[4] && v[5] == read[5] &&
                v[1] < (area == 0 ? 20 : area == 1 ? 6 : 11) && v[2] <= 100 && v[3] <= 100;
        }

        public async Task<bool> WriteLighting(byte area, byte[] values)
        {
            if (area > 5 || (area != 0 && !Areas.Any(a => a.Index == area)) || values.Length != 6)
                throw new ArgumentException();
            if (!SafeBase(area, values)) throw Incompatible("当前灯效编号或参数未核实，已阻止写入");
            var result = await Query(new byte[] { 5, 2, area, 0 }.Concat(values).ToArray(), 10, 4);
            var actual = await ReadLighting(area);
            return actual.SequenceEqual(values);
        }

        public async Task SendFrame(byte area, Color[] colors, bool[] active = null)
        {
            int size = area == 0 ? Slots : 0;
            if (area != 0)
                foreach (var zone in Areas)
                    if (zone.Index == area)
                    {
                        size = zone.Size;
                        break;
                    }

            // 只有装饰灯区可省略掩码。主键区中未映射的槽位必须关闭。
            if (size == 0 || colors.Length != size || (active == null ? area == 0 : active.Length != size))
                throw new ArgumentException("无有效区域或帧尺寸不匹配。");
            await gate.WaitAsync();
            try
            {
                // 每批发送独占缓冲，超时重连后也不能复用上一批的数组。
                var packet = new byte[64];
                var report = new byte[65];
                for (int start = 0; start < colors.Length && !pauseFrames; start += 15)
                {
                    FramePacket(area, start / 15, colors, active, start, packet);
                    await WriteReport(packet, report).ConfigureAwait(false);
                }
            }
            finally
            {
                gate.Release();
            }
        }

        internal static byte[] FramePacket(byte area, int index, Color[] colors, bool[] active, int start, byte[] packet = null)
        {
            if (packet == null)
                packet = new byte[64];
            int count = Math.Min(15, colors.Length - start);
            if (count < 15)
                Array.Clear(packet, 4 + 4 * count, 4 * (15 - count));
            packet[0] = 5;
            packet[1] = 5;
            packet[2] = area;
            packet[3] = (byte)index;
            for (int n = 0; n < count; n++)
            {
                var c = colors[start + n];
                int j = 4 + 4 * n;
                packet[j] = c.B;
                packet[j + 1] = c.G;
                packet[j + 2] = c.R;
                packet[j + 3] = (byte)(active == null || active[start + n] ? 255 : 0);
            }

            return packet;
        }

        // 同一把锁覆盖发送和应答。设备还可能回传按键状态，仅接收长度和命令头都匹配的包。
        private async Task<byte[]> Query(byte[] command, int min, int headerLength = -1)
        {
            if (headerLength < 0)
                headerLength = command.Length;
            await gate.WaitAsync();
            try
            {
                await WriteReport(command);
                DateTime until = DateTime.UtcNow.AddMilliseconds(2200);
                while (DateTime.UtcNow < until)
                {
                    var reply = await ReadReport(Math.Max(50, (int)(until - DateTime.UtcNow).TotalMilliseconds));
                    bool matches = reply.Length >= min;
                    for (int i = 0; i < headerLength && matches; i++)
                        matches = reply[i] == command[i];
                    if (matches)
                        return reply;
                }

                throw new ConnectionIssue("REPLY", "未收到匹配的键盘应答", "请关闭其他键盘软件，重新插好 USB 再试。", true);
            }
            catch
            {
                Dispose();
                throw;
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task WriteReport(byte[] body, byte[] report = null)
        {
            var owner = stream;
            if (owner == null)
                throw new IOException("设备未连接。");
            // 未通过复核时只允许握手本身的查询，保护帧、设置和按键写入。
            if (StrictProfile && !verified && !HandshakeRead(body))
                throw Incompatible("兼容检查未完成，已禁用写入");
            if (body.Length > 64)
                throw new ArgumentException();
            if (report == null)
                report = new byte[65];
            Array.Copy(body, 0, report, 1, body.Length);
            var task = owner.WriteAsync(report, 0, report.Length);
            if (!task.IsCompleted && await Task.WhenAny(task, Task.Delay(1400)).ConfigureAwait(false) != task)
            {
                Dispose();
                throw new ConnectionIssue("SEND", "向键盘发送请求超时", "请直连 USB，并关闭可能同时控制键盘的程序后重试。", true);
            }

            await task.ConfigureAwait(false);
        }

        private async Task<byte[]> ReadReport(int timeout)
        {
            var owner = stream;
            if (owner == null)
                throw new IOException("设备未连接。");
            byte[] b = new byte[65];
            var task = owner.ReadAsync(b, 0, b.Length);
            if (!task.IsCompleted && await Task.WhenAny(task, Task.Delay(timeout)) != task)
            {
                Dispose();
                throw new ConnectionIssue("TIMEOUT", "等待键盘应答超时", "请关闭网页驱动或其他键盘控制软件，换用电脑直连的 USB 接口后重试。", true);
            }

            int n = await task;
            if (n < 2 || b[0] != 0 || (StrictProfile && n != 65))
                throw new ConnectionIssue("REPORT", "键盘报文格式不同", "请核对型号与固件版本，复制诊断后反馈。");
            return b.Skip(1).Take(n - 1).ToArray();
        }

        public void Dispose()
        {
            verified = false;
            var old = Interlocked.Exchange(ref stream, null);
            if (old != null)
                try
                {
                    old.Dispose();
                }
                catch
                {
                }
        }
    }
}
