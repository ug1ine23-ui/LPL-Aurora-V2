using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AuroraLite
{
    internal sealed partial class AuroraDevice
    {
        // 仅记住该批次通过过测试。每次打开都重新核对真实句柄和应答。
        const string Profile = "1CA6:1A11/0100/1.3.0.0/67/6x15/1x12/4x98/5";
        static string ProfilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AuroraLite", "compatibility-1A11.txt"); }
        }
        bool verified;
        internal int VerifiedLamps;

        static bool ProfileSaved()
        {
            try { return File.Exists(ProfilePath) && File.ReadAllText(ProfilePath) == Profile; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal void RememberProfile()
        {
            if (!IsCandidate || !Connected || ProfileSaved()) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ProfilePath));
                File.WriteAllText(ProfilePath, Profile);
                Note("已在本机记住 1A11，下次连接自动复核。");
            }
            catch (IOException) { Note("本次已连接，下次需要重新检查。"); }
            catch (UnauthorizedAccessException) { Note("无法保存兼容记录，下次需要重新检查。"); }
        }

        static ConnectionIssue Incompatible(string message)
        {
            return new ConnectionIssue("PROFILE", message, "未通过兼容检查，已停止通信。可在「设备与连接」复制诊断。");
        }

        // 以现有墨霜记录为严格基线。按顺序查询，任一不匹配立即关闭，禁止降级输出。
        async Task VerifyProfile()
        {
            if (OriginalLighting[0] > 1 || OriginalLighting[2] > 100 || OriginalLighting[3] > 100)
                throw Incompatible("主灯区数据不匹配");
            ConnectionStage = "核对三个灯区";
            await ReadAreas();
            if (Areas.Count != 3 || !AreaMatches(0,20,6,15) || !AreaMatches(1,6,1,12) || !AreaMatches(2,11,4,98))
                throw Incompatible("灯区规格不匹配");
            ConnectionStage = "核对空格灯位";
            VerifiedLamps = await ReadSpaceLamps();
            if (VerifiedLamps != 5) throw Incompatible("空格灯位不匹配");
            await ReadLayout();
            ConnectionStage = "核对 67 键物理位置";
            var keys = KeyboardModel.Build();
            int? origin = KeyboardModel.RowOrigin(keys, KeyCodes, Styles);
            if (keys.Count != 67 || !origin.HasValue || KeyboardModel.Map(keys, KeyCodes, Styles) != 67 ||
                keys.Any(k => k.Slot < 0 || (Styles[k.Slot] >> 11) - origin.Value != (int)(4*k.Y) ||
                    ((Styles[k.Slot] >> 4) & 127) != (int)(4*k.X)))
                throw Incompatible("键位布局不匹配");
            var lamps = new SpaceLighting();
            lamps.Configure(keys, KeyCodes, Styles, VerifiedLamps);
            if (lamps.Count != 5) throw Incompatible("空格灯位映射不匹配");
        }

        bool AreaMatches(int id, int count, int rows, int cols)
        {
            var a = Areas[id];
            return a.Index == id && a.Count == count && a.Rows == rows && a.Cols == cols;
        }
    }
}
