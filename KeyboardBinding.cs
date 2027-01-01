using System;
using System.IO;
using System.Linq;

namespace AuroraLite
{
    internal sealed partial class AuroraDevice
    {
        // Capability binding, never a USB serial or instance path. 每次重新握手，不信任缓存。
        internal string BindingPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AuroraLite", "keyboard-binding-v1.txt");
        internal string ControlSummary = "未核实";
        string expected;
        internal bool StrictProfile { get { return IsCandidate || RequestedProduct != 0 || expected != null; } }
        internal bool Bound { get { return expected != null && expected != "off"; } }

        internal ushort BoundProduct
        {
            get { return !Bound ? (ushort)0 : expected.StartsWith("1A11|",StringComparison.Ordinal) ? Candidate : Product; }
        }

        internal ushort SelectProduct()
        {
            expected = null;
            if (RequestedProduct != 0) return RequestedProduct;
            try { expected = File.ReadAllText(BindingPath); }
            catch (FileNotFoundException) { return 0; }
            catch (DirectoryNotFoundException) { return 0; }
            if (expected.StartsWith("1A11|",StringComparison.Ordinal)) return Candidate;
            if (expected.StartsWith("1A14|",StringComparison.Ordinal)) return Product;
            throw new ConnectionIssue("BIND","请重新绑定键盘","点击「识别我的键盘并绑定」，选择当前设备。");
        }

        string Signature()
        {
            return Pid+"|"+ControlSummary+"|"+Protocol+"|"+Firmware+"|"+VerifiedLamps+"|"+
                String.Join(";",Areas.Select(a=>a.Index+":"+a.Count+":"+a.Rows+"x"+a.Cols));
        }

        internal void CheckBinding()
        {
            if (expected != null && expected != Signature())
                throw Incompatible("已绑定的设备规格发生变化，请重新识别");
        }

        internal bool AutoBindSeven { get { return RequestedProduct == 0 && expected == null && SilverSeven(); } }

        internal void SaveBinding(bool bind)
        {
            if (bind && (!Connected || !verified || (RequestedProduct != ProductId && !AutoBindSeven) || !SupportedAreas() || VerifiedLamps != 5))
                throw Incompatible("设备尚未通过绑定检查");
            string value = bind ? Signature() : "off";
            Directory.CreateDirectory(Path.GetDirectoryName(BindingPath));
            string tmp = BindingPath + ".new";
            File.WriteAllText(tmp,value);
            if (File.Exists(BindingPath)) File.Replace(tmp,BindingPath,null);
            else File.Move(tmp,BindingPath);
            expected = value;
        }
    }
}
