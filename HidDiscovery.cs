using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AuroraLite
{
    internal sealed partial class AuroraDevice
    {
        // Windows 的复合设备接口编号可以变化。硬件 ID 只用来初筛，使用前再核对
        // 已打开句柄的 VID、PID、用途和双向报文长度。业务层另有固件身份检查。
        const ushort Vendor = 0x1ca6, Product = 0x1a14, Candidate = 0x1a11;
        internal ushort ProductId = Product;
        internal string Pid { get { return ProductId.ToString("X4"); } }
        internal bool IsCandidate { get { return ProductId == Candidate; } }
        internal ushort RequestedProduct;

        internal static bool IsControl(ushort vid, ushort pid, ushort page, ushort usage, int input, int output)
        {
            return vid == Vendor && (pid == Product || pid == Candidate) && page == 0xffb0 && usage == 1 && input == 65 && output == 65;
        }

        internal sealed class Scan
        {
            const string Prefix = @"HID\VID_1CA6&PID_";
            internal ushort Filter;
            internal bool TargetSeen, Seen11, Seen14;
            internal ushort Selected { get { return Seen11 ? Candidate : Product; } }
            internal string OtherProduct;
            internal int DetailError;
            internal readonly List<string> Paths = new List<string>();

            // 硬件 ID 为 REG_MULTI_SZ。只保留本厂商的四位产品号，不记录序列号和实例路径。
            internal bool Match(string[] ids)
            {
                bool target = false, usageKnown = false, vendorUsage = false;
                foreach (string id in ids)
                {
                    if (id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) && id.Length >= Prefix.Length + 4)
                    {
                        string product = id.Substring(Prefix.Length, 4);
                        if ((id.Length == Prefix.Length + 4 || id[Prefix.Length + 4] == '&') &&
                            Array.TrueForAll(product.ToCharArray(), Uri.IsHexDigit))
                        {
                            if (Filter != 0 && !String.Equals(product,Filter.ToString("X4"),StringComparison.OrdinalIgnoreCase)) continue;
                            if (String.Equals(product, "1A14", StringComparison.OrdinalIgnoreCase))
                                target = TargetSeen = Seen14 = true;
                            else if (String.Equals(product, "1A11", StringComparison.OrdinalIgnoreCase))
                                target = TargetSeen = Seen11 = true;
                            else
                                OtherProduct = product.ToUpperInvariant();
                        }
                    }
                    if (id.StartsWith("HID_DEVICE_UP:", StringComparison.OrdinalIgnoreCase))
                    {
                        usageKnown = true;
                        vendorUsage |= String.Equals(id, "HID_DEVICE_UP:FFB0_U:0001", StringComparison.OrdinalIgnoreCase);
                    }
                }
                return target && (vendorUsage || (!usageKnown && !Seen11));
            }

            internal string Summary
            {
                get
                {
                    if (TargetSeen)
                        return (Seen11 && Seen14 ? "1CA6:1A11 + 1A14" : "1CA6:" + Selected.ToString("X4")) + " · 候选接口 " + Paths.Count;
                    if (OtherProduct != null)
                        return "1CA6:" + OtherProduct + " · 未匹配 1A14 或 1A11";
                    return DetailError != 0 ? "设备列表读取不完整" : "未发现 1CA6:1A14 或 1A11";
                }
            }

            internal ConnectionIssue Missing()
            {
                if (DetailError != 0)
                    return new ConnectionIssue("SCAN", "无法完整读取设备列表", "请重新插入键盘，等系统完成设备识别后重试。", true, DetailError);
                if (TargetSeen)
                    return new ConnectionIssue("INTERFACE", "未找到键盘控制接口",
                        "已识别设备，但控制接口未就绪。请直连 USB，等待几秒后重试。", true);
                if (OtherProduct != null)
                    return new ConnectionIssue("MODEL", "未发现适配的型号",
                        "发现同厂商的其他设备编号。请点「识别我的键盘并绑定」，确认外壳颜色并复制结果。");
                return new ConnectionIssue("MISSING", "未检测到极光 65 V2",
                    "请核对键盘底标，用支持数据传输的 USB 线直连电脑。请先绕过扩展坞或 USB 集线器。", true);
            }
        }

        internal static Scan ScanHid(ushort filter = 0)
        {
            var scan = new Scan { Filter = filter };
            var guid = HidClass;
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12);
            if (set == new IntPtr(-1))
            {
                scan.DetailError = Marshal.GetLastWin32Error();
                return scan;
            }
            try
            {
                var ids = new byte[4096];
                for (uint i = 0;; i++)
                {
                    var item = new Native.InterfaceData();
                    item.Size = Marshal.SizeOf(item);
                    if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref item))
                    {
                        int code = Marshal.GetLastWin32Error();
                        if (code != 259) // ERROR_NO_MORE_ITEMS
                            scan.DetailError = code;
                        break;
                    }
                    int size;
                    var dev = new Native.DeviceData();
                    dev.Size = Marshal.SizeOf(dev);
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref item, IntPtr.Zero, 0, out size, ref dev);
                    if (size < 8 || size > 32768)
                    {
                        scan.DetailError = Marshal.GetLastWin32Error();
                        continue;
                    }
                    IntPtr detail = Marshal.AllocHGlobal(size);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref item, detail, size, out size, ref dev))
                        {
                            scan.DetailError = Marshal.GetLastWin32Error();
                            continue;
                        }
                        int type, bytes;
                        // SPDRP_HARDWAREID 只读系统枚举信息，不查询普通键盘的输入报告。
                        if (!Native.SetupDiGetDeviceRegistryProperty(set, ref dev, 1, out type, ids, ids.Length, out bytes))
                        {
                            scan.DetailError = Marshal.GetLastWin32Error();
                            continue;
                        }
                        if (type != 7 || bytes <= 0 || bytes > ids.Length || (bytes & 1) != 0)
                        {
                            scan.DetailError = 13;
                            continue;
                        }
                        if (scan.Match(Encoding.Unicode.GetString(ids, 0, bytes).Split('\0')))
                        {
                            string path = Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
                            if (!String.IsNullOrEmpty(path))
                                scan.Paths.Add(path);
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
            return scan;
        }

        void CheckControl(SafeFileHandle handle)
        {
            if (handle.IsInvalid)
                throw ConnectionIssue.OpenError(Marshal.GetLastWin32Error());
            var a = new Native.Attributes();
            a.Size = Marshal.SizeOf(a);
            if (!Native.HidD_GetAttributes(handle, ref a))
                throw ConnectionIssue.OpenError(Marshal.GetLastWin32Error());
            IntPtr prep;
            if (!Native.HidD_GetPreparsedData(handle, out prep))
                throw ConnectionIssue.OpenError(Marshal.GetLastWin32Error());
            try
            {
                Native.Caps c;
                if (Native.HidP_GetCaps(prep, out c) != 0x00110000)
                    throw Incompatible("无法读取控制接口");
                ControlSummary = String.Format("{0:X4}:{1:X4} · IN/OUT/Feature {2}/{3}/{4} · REV {5:X4}",
                    c.UsagePage,c.Usage,c.InputLength,c.OutputLength,c.FeatureLength,a.Version);
                if (
                    a.Product != ProductId || (IsCandidate && (a.Version != 0x0100 || c.FeatureLength != 0)) ||
                    !IsControl(a.Vendor, a.Product, c.UsagePage, c.Usage, c.InputLength, c.OutputLength))
                    throw new ConnectionIssue("CAPS", "控制接口规格不匹配",
                        "设备用途或报文长度与已适配版本不同。请反馈键盘底标和固件版本，软件已停止连接。");
            }
            finally
            {
                Native.HidD_FreePreparsedData(prep);
            }
        }

        static string SingleTarget(Scan scan)
        {
            if (scan.Seen11 && scan.Seen14)
                throw new ConnectionIssue("MULTIPLE", "同时发现两种键盘", "请先只连接要使用的一把键盘。");
            if ((scan.Seen11 || scan.Filter != 0) && scan.DetailError != 0)
                throw new ConnectionIssue("SCAN", "设备列表不完整", "请重新插拔后再试。");
            if (scan.Paths.Count == 0)
                throw scan.Missing();
            // 多把同号键盘没有可靠的颜色标识，禁止按枚举顺序选择写入目标。
            if (scan.Paths.Count > 1)
                throw new ConnectionIssue("MULTIPLE", "发现多个控制接口",
                    "请只保留要控制的一把极光 65 V2，再点「重新连接」。不会按外壳颜色选择设备。");
            return scan.Paths[0];
        }

        FileStream OpenNative()
        {
            ConnectionStage = "查找 USB 设备";
            ControlSummary = "未核实";
            var scan = ScanHid(SelectProduct());
            Detection = scan.Summary;
            string path = SingleTarget(scan);
            ProductId = scan.Selected;
            if (RequestedProduct != 0 && ProductId != RequestedProduct)
                throw new ConnectionIssue("CHANGED", "设备已更换", "请重新识别键盘。");
            if (IsCandidate && RequestedProduct != Candidate && !Bound)
                throw new ConnectionIssue("CHECK", "发现键盘 1CA6:1A11", "仅限极光 65 V2。点「识别我的键盘并绑定」发送查询，核对协议、键位和灯区。通过后自动连接。");
            // 传输查询需要双向句柄。先确认只读属性，再复核实际通信句柄。
            ConnectionStage = "读取控制接口规格";
            using (var info = Native.CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                CheckControl(info);

            ConnectionStage = "打开键盘控制接口";
            var handle = Native.CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            try
            {
                if (!handle.IsInvalid)
                    ConnectionStage = "复核控制接口规格";
                CheckControl(handle);
                ConnectionStage = "建立通信";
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
            public struct DeviceData
            {
                public int Size;
                public Guid ClassGuid;
                public uint DevInst;
                public IntPtr Reserved;
            }

            [StructLayout(LayoutKind.Sequential)]
            public struct Attributes
            {
                public int Size;
                public ushort Vendor, Product, Version;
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
            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            public static extern bool HidD_GetAttributes(SafeFileHandle handle, ref Attributes a);
            [DllImport("hid.dll", SetLastError = true)]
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
            public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData d, IntPtr detail, int length, out int required, ref DeviceData device);
            [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref DeviceData device, int property,
                out int type, [Out] byte[] data, int length, out int bytes);
            [DllImport("setupapi.dll")]
            public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint creation, uint flags, IntPtr template);
        }
    }
}
