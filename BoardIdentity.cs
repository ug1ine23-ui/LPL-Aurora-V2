using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace AuroraLite
{
    // 只读 Windows 即插即用属性。不打开设备，不读序列号，不发 HID 报告。
    // 不参与驱动的准入判断，外壳标注永远不能改变设备可用的指令。
    internal sealed class BoardIdentity
    {
        internal const string KnownId = "1CA6:1A14";
        internal string Id, Revision, Model, Finish;
        internal bool HasControl, HasKeys;
        static readonly Regex Usb = new Regex(@"^USB\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})(?:&REV_([0-9A-F]{4}))?$");
        static readonly Regex Hid = new Regex(@"^HID\\VID_([0-9A-F]{4})&PID_([0-9A-F]{4})(?:&|$)");
        static readonly Regex Aurora = new Regex(@"^(?:IPI )?AURORA ?65 ?V2(?: (WHITE|BLACK|SILVER|白色|黑色|银色|墨霜))?$");

        // 对描述只接受完整匹配。未审核的后缀可能是其他机型或序列号，绝不原样显示。
        internal static BoardIdentity Parse(string hardware, string description)
        {
            var m = Usb.Match(hardware.ToUpperInvariant());
            if (!m.Success)
                return null;
            var label = Regex.Replace(description.Trim().ToUpperInvariant(), @"[ _-]+", " ");
            var name = Aurora.Match(label);
            string id = m.Groups[1].Value + ":" + m.Groups[2].Value;
            if (!name.Success && m.Groups[1].Value != "1CA6")
                return null;
            string color = null;
            switch (name.Groups[1].Value)
            {
                case "白色": case "WHITE": color = "白色"; break;
                case "黑色": case "BLACK": case "墨霜": color = "黑色"; break;
                case "银色": case "SILVER": color = "银色"; break;
            }
            return new BoardIdentity {
                Id = id, Revision = m.Groups[3].Success ? m.Groups[3].Value : "未知",
                Model = name.Success ? "AURORA65-V2" : null, Finish = color
            };
        }

        public string Heading
        {
            get { return (Model ?? "同厂商候选设备") + "  ·  " + Id + "  ·  REV " + Revision; }
        }

        internal string Status
        {
            get
            {
                if (Id == "1CA6:1A11")
                    return Revision == "0100" && HasKeys && HasControl ? "候选设备 · 需核对通信协议" : "设备版本或接口不匹配";
                if (Id != KnownId)
                    return "设备编号待核对，暂不开放控制";
                return HasControl ? "与已适配编号一致，仍需驱动握手" : "编号一致，未发现目标控制接口";
            }
        }

        internal string Report(string manual)
        {
            return Heading + "\r\n接口   " + (HasKeys ? "键盘" : "未发现键盘用途") + "   /   " +
                (HasControl ? "FFB0:0001" : "未发现 FFB0:0001") +
                "\r\n外壳   设备标注 " + (Finish ?? "未知") + "   /   手动 " + manual +
                "\r\n判断   " + Status;
        }

        // 复合 USB 父节点提供产品描述，HID 子节点提供用途。只在同一编号仅有一台时显示。
        internal static List<BoardIdentity> Read()
        {
            var boards = new List<BoardIdentity>();
            var usages = new Dictionary<string, HashSet<string>>();
            Enumerate("USB", (dev, ids) => {
                string id = ids.FirstOrDefault(s => Usb.IsMatch(s));
                if (id == null) return;
                var board = Parse(id, Product(dev));
                if (board != null) boards.Add(board);
            });
            if (boards.Count == 0) return boards;
            Enumerate("HID", (dev, ids) => {
                var m = ids.Select(s => Hid.Match(s)).FirstOrDefault(x => x.Success);
                if (m == null) return;
                string id = m.Groups[1].Value + ":" + m.Groups[2].Value;
                if (!boards.Any(b => b.Id == id)) return;
                HashSet<string> set;
                if (!usages.TryGetValue(id, out set)) usages[id] = set = new HashSet<string>();
                foreach (string usage in ids.Where(x => x.StartsWith("HID_DEVICE_UP:"))) set.Add(usage);
            });
            foreach (var b in boards)
            {
                HashSet<string> set;
                if (!usages.TryGetValue(b.Id, out set)) continue;
                b.HasControl = set.Contains("HID_DEVICE_UP:FFB0_U:0001");
                b.HasKeys = set.Contains("HID_DEVICE_UP:0001_U:0006");
            }
            return boards.Where(b => b.Model != null || b.Id == KnownId || b.Id == "1CA6:1A11" || b.HasKeys || b.HasControl).ToList();
        }

        // 该结构仅在同步枚举回调内有效，不保留设备集合或实例标识。
        struct Device { public IntPtr List; public Data Info; }
        [StructLayout(LayoutKind.Sequential)]
        struct Data { public int Size; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        struct Property { public Guid Guid; public uint Id; }

        static string Product(Device d)
        {
            var key = new Property { Guid = new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), Id = 4 };
            var buf = new byte[1024];
            int type, size;
            if (!SetupDiGetDeviceProperty(d.List, ref d.Info, ref key, out type, buf, buf.Length, out size, 0)
                || type != 18 || size < 2 || size > buf.Length || size % 2 != 0) return "";
            return Encoding.Unicode.GetString(buf, 0, size).TrimEnd('\0');
        }

        static void Enumerate(string bus, Action<Device,string[]> visit)
        {
            IntPtr list = SetupDiGetClassDevs(IntPtr.Zero, bus, IntPtr.Zero, 6); // PRESENT | ALLCLASSES
            if (list == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
            try
            {
                var buf = new byte[8192];
                for (uint i = 0; ; i++)
                {
                    var item = new Device { List = list, Info = new Data { Size = Marshal.SizeOf(typeof(Data)) } };
                    if (!SetupDiEnumDeviceInfo(list, i, ref item.Info))
                    {
                        int error = Marshal.GetLastWin32Error();
                        if (error == 259) break;
                        throw new System.ComponentModel.Win32Exception(error);
                    }
                    int type, size;
                    if (!SetupDiGetDeviceRegistryProperty(list, ref item.Info, 1, out type, buf, buf.Length, out size) ||
                        type != 7 || size <= 0 || size > buf.Length || size % 2 != 0) continue;
                    visit(item, Encoding.Unicode.GetString(buf, 0, size).ToUpperInvariant().Split('\0'));
                }
            }
            finally { SetupDiDestroyDeviceInfoList(list); }
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(IntPtr guid, string bus, IntPtr window, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInfo(IntPtr list, uint index, ref Data info);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceRegistryProperty(IntPtr list, ref Data info, int key, out int type, [Out] byte[] buffer, int length, out int size);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceProperty(IntPtr list, ref Data info, ref Property key, out int type, [Out] byte[] buffer, int length, out int size, int flags);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr list);
    }
}
