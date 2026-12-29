using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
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
        private FileStream stream;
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
                return stream != null;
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
            stream = await Task.Run(() => OpenNative());
            try
            {
                var protocol = await Query(new byte[] { 1, 1 }, 6);
                Protocol = String.Join(".", protocol.Skip(2).Take(4));
                var info = await Query(new byte[] { 1, 2 }, 12);
                if (info[4] != 0 || info[5] != 0x1A || info[6] != 0 || info[7] != 0x14)
                    throw new InvalidDataException("设备标识不匹配，已拒绝操作。");
                Firmware = String.Join(".", info.Skip(8).Take(4));
                OriginalLighting = await ReadLighting(0);
                Note("设备已连接，读取协议及灯光成功。");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public async Task ReadLayout()
        {
            // 按行读取设备实际的键位样式和键码，用于布局映射。
            for (int row = 0; row < Rows; row++)
            {
                var style = await Query(new byte[] { 3, 5, (byte)row }, 45);
                var keys = await Query(new byte[] { 3, 1, 0, (byte)row }, 46);
                for (int c = 0; c < Cols; c++)
                {
                    Styles[row * Cols + c] = U16(style, 3 + 2 * c);
                    KeyCodes[row * Cols + c] = U16(keys, 4 + 2 * c);
                }
            }

            Note("已读取六行物理键位映射。");
        }

        // 从键盘读取灯区行列数，避免把预览尺寸当成设备能力。
        public async Task ReadAreas()
        {
            Areas.Clear();
            var reply = await Query(new byte[] { 2, 8, 0 }, 4);
            Areas.AddRange(ParseAreas(reply).OrderBy(a => a.Index));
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
            return r.Skip(4).Take(6).ToArray();
        }

        // 只读 RGB 校正值，不修改固件或校准。
        public async Task<byte[]> ReadColorCorrection(byte area)
        {
            var r = await Query(new byte[] { 5, 1, area, 2 }, 7);
            return r.Skip(4).Take(3).ToArray();
        }

        public static string DescribeLighting(byte area, byte[] v)
        {
            return "灯区 " + area + " · 开关 " + v[0] + " · 模式 " + v[1] + " · 亮度 " + v[2] + "% · 速度 " + v[3] + " · 方向 " + v[4] + " · 色号 " + v[5] + " · RAW " + BitConverter.ToString(v);
        }

        public async Task<bool> WriteLighting(byte area, byte[] values)
        {
            if (area > 5 || (area != 0 && !Areas.Any(a => a.Index == area)) || values.Length != 6)
                throw new ArgumentException();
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

                throw new IOException("设备未返回匹配应答。");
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
            if (stream == null)
                throw new IOException("设备未连接。");
            if (body.Length > 64)
                throw new ArgumentException();
            if (report == null)
                report = new byte[65];
            Array.Copy(body, 0, report, 1, body.Length);
            var owner = stream;
            var task = owner.WriteAsync(report, 0, report.Length);
            if (!task.IsCompleted && await Task.WhenAny(task, Task.Delay(1400)).ConfigureAwait(false) != task)
            {
                Dispose();
                throw new IOException("HID 写入超时，已断开。");
            }

            await task.ConfigureAwait(false);
        }

        private async Task<byte[]> ReadReport(int timeout)
        {
            if (stream == null)
                throw new IOException("设备未连接。");
            byte[] b = new byte[65];
            var owner = stream;
            var task = owner.ReadAsync(b, 0, b.Length);
            if (await Task.WhenAny(task, Task.Delay(timeout)) != task)
            {
                Dispose();
                throw new IOException("HID 读取超时，已断开。");
            }

            int n = await task;
            if (n < 2 || b[0] != 0)
                throw new IOException("HID 报告格式不匹配。");
            return b.Skip(1).Take(n - 1).ToArray();
        }

        public void Dispose()
        {
            var old = stream;
            stream = null;
            if (old != null)
                try
                {
                    old.Dispose();
                }
                catch
                {
                }
        }

        internal string InterfacePath { get; private set; }

        internal static Guid HidClass
        {
            get
            {
                Guid guid;
                Native.HidD_GetHidGuid(out guid);
                return guid;
            }
        }

        FileStream OpenNative()
        {
            Guid guid;
            Native.HidD_GetHidGuid(out guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1))
                throw new IOException("无法枚举 HID 设备。");
            int lastError = 0;
            try
            {
                for (uint i = 0;; i++)
                {
                    var data = new Native.InterfaceData();
                    data.Size = Marshal.SizeOf(data);
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data))
                        break;
                    int size;
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out size, IntPtr.Zero);
                    if (size < 8 || size > 32768)
                        continue;
                    IntPtr detail = Marshal.AllocHGlobal(size);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref data, detail, size, out size, IntPtr.Zero))
                            continue;
                        string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                        if (path == null || path.IndexOf("vid_1ca6&pid_1a14&mi_02", StringComparison.OrdinalIgnoreCase) < 0)
                            continue;
                        var handle = Native.CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
                        if (handle.IsInvalid)
                        {
                            lastError = Marshal.GetLastWin32Error();
                            handle.Dispose();
                            continue;
                        }

                        IntPtr prep;
                        bool ok = false;
                        if (Native.HidD_GetPreparsedData(handle, out prep))
                        {
                            try
                            {
                                Native.Caps caps;
                                ok = Native.HidP_GetCaps(prep, out caps) == 0x00110000 && caps.UsagePage == 0xffb0 && caps.Usage == 1 && caps.InputLength == 65 && caps.OutputLength == 65;
                            }
                            finally
                            {
                                Native.HidD_FreePreparsedData(prep);
                            }
                        }

                        if (!ok)
                        {
                            handle.Dispose();
                            continue;
                        }

                        try
                        {
                            var opened = new FileStream(handle, FileAccess.ReadWrite, 65, true);
                            InterfacePath = path;
                            return opened;
                        }
                        catch
                        {
                            handle.Dispose();
                            throw;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detail);
                    }
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }

            throw new IOException("未能打开 AURORA65-V2 厂商接口。请关闭原厂驱动或其他 MANTELLO 窗口后重试。" + (lastError == 0 ? "" : " Windows 错误 " + lastError));
        }

        static class Native
        {
            [StructLayout(LayoutKind.Sequential)]
            public struct InterfaceData
            {
                public int Size;
                public Guid Guid;
                public uint Flags;
                public IntPtr Reserved;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct Caps
            {
                public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
                [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
                public ushort[] Reserved;
                public ushort Links, InButtons, InValues, InData, OutButtons, OutValues, OutData, FeatureButtons, FeatureValues, FeatureData;
            }

            [DllImport("hid.dll")]
            public static extern void HidD_GetHidGuid(out Guid guid);
            [DllImport("hid.dll")]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
            [DllImport("hid.dll")]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_FreePreparsedData(IntPtr data);
            [DllImport("hid.dll")]
            public static extern int HidP_GetCaps(IntPtr data, out Caps caps);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr hwnd, uint flags);
            [DllImport("setupapi.dll", SetLastError = true)]
            public static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid guid, uint index, ref InterfaceData item);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData d, IntPtr detail, int length, out int required, IntPtr device);
            [DllImport("setupapi.dll")]
            public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint creation, uint flags, IntPtr template);
        }
    }
}
