using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // Only during the foreground physical test. A make report can arrive between two axis polls.
        // 只补充同型号键盘顶排响应，不以按键消息推算行程或修改物理槽位。
        [StructLayout(LayoutKind.Sequential)]
        struct InputRegistration
        {
            public ushort Page, Usage;
            public uint Flags;
            public IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KeyboardPacket
        {
            public uint Type, Size;
            public IntPtr Device, Param;
            public ushort Scan, Flags, Reserved, VKey;
            public uint Message, Extra;
        }

        [DllImport("user32.dll")]
        static extern bool RegisterRawInputDevices(ref InputRegistration device, uint count, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr handle, uint command, out KeyboardPacket packet, ref uint size, uint headerSize);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, StringBuilder buffer, ref uint length);
        HwndSource testSource;
        readonly bool[] reportOnly = new bool[67];
        void StartTopRow()
        {
            var handle = new WindowInteropHelper(this).Handle;
            var source = handle == IntPtr.Zero ? null : HwndSource.FromHwnd(handle);
            if (source == null || testSource != null)
                return;
            var keyboardInput = new InputRegistration
            {
                Page = 1,
                Usage = 6,
                Target = handle
            };
            if (!RegisterRawInputDevices(ref keyboardInput, 1, (uint)Marshal.SizeOf(typeof(InputRegistration))))
            {
                Log("未能启用顶排按键补充检测，仍使用轴体采样。");
                return;
            }

            testSource = source;
            source.AddHook(ReceiveTopRow);
        }

        void EndTopRow()
        {
            if (testSource == null)
                return;
            var remove = new InputRegistration
            {
                Page = 1,
                Usage = 6,
                Flags = 1
            };
            RegisterRawInputDevices(ref remove, 1, (uint)Marshal.SizeOf(typeof(InputRegistration)));
            if (!testSource.IsDisposed)
                testSource.RemoveHook(ReceiveTopRow);
            testSource = null;
        }

        static int TopIndex(ushort scan, ushort flags)
        {
            if (flags == 2 && scan == 0x52)
                return 14; // E0 Insert, excluding the number pad
            return flags == 0 && scan >= 1 && scan <= 14 ? scan - 1 : -1;
        }

        IntPtr ReceiveTopRow(IntPtr hwnd, int msg, IntPtr w, IntPtr data, ref bool handled)
        {
            if (msg != 0xff || w != IntPtr.Zero || !IsActive || !testing || !hardwareTest || stopRequested || closing || !device.Connected || currentPage != CheckPage || lookOverlay != null)
                return IntPtr.Zero;
            KeyboardPacket packet;
            uint size = (uint)Marshal.SizeOf(typeof(KeyboardPacket));
            if (GetRawInputData(data, 0x10000003, out packet, ref size, (uint)(8 + 2 * IntPtr.Size)) != size || packet.Type != 1 || packet.Device == IntPtr.Zero)
                return IntPtr.Zero;
            int i = TopIndex(packet.Scan, packet.Flags);
            if (i < 0 || checkedKeys[i])
                return IntPtr.Zero;
            uint length = 512;
            var path = new StringBuilder((int)length);
            uint n = GetRawInputDeviceInfo(packet.Device, 0x20000007, path, ref length);
            if (n > 0 && n < 512 && NoteTopRow(i, path.ToString()))
                RefreshCheck();
            return IntPtr.Zero; // let WPF and DefWindowProc finish processing WM_INPUT
        }

        bool NoteTopRow(int i, string path)
        {
            if (i < 0 || i >= 15 || checkedKeys[i] || path.IndexOf("VID_1CA6&PID_" + device.Pid + "&", StringComparison.OrdinalIgnoreCase) < 0)
                return false;
            var k = keyboard.Keys[i];
            // A remap may send a top-row key from another position. Only use unambiguous defaults.
            if (k.Slot >= 0 && device.KeyCodes[k.Slot] != k.Code || device.KeyCodes.Count(c => c == k.Code) > 1)
                return false;
            reportOnly[i] = checkedKeys[i] = true;
            lastHit = i;
            return true;
        }
    }
}
