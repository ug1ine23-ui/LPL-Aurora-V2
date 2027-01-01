using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AuroraLite
{
    internal sealed partial class AuroraDevice
    {
        bool verified;
        internal int VerifiedLamps;

        static ConnectionIssue Incompatible(string message)
        {
            return new ConnectionIssue("PROFILE", message, "未通过兼容检查，已停止通信。点「复制诊断」，将文字发给开发者。");
        }

        // 以现有墨霜记录为严格基线。按顺序查询，任一不匹配立即关闭，禁止降级输出。
        // 七模式只按完整签名匹配，不放宽其他灯区上限。
        internal bool SilverSeven()
        {
            if (!IsCandidate || Protocol != "1.3.0.0" || Firmware != "0.2.0.0" || Areas.Count != 3)
                return false;
            var main = Areas[0];
            var rear = Areas[1];
            var front = Areas[2];
            return main.Index == 0 && main.Count == 20 && main.Rows == 6 && main.Cols == 15 &&
                   rear.Index == 1 && rear.Count == 7 && rear.Rows == 1 && rear.Cols == 12 &&
                   front.Index == 2 && front.Count == 11 && front.Rows == 4 && front.Cols == 98;
        }

        async Task VerifyProfile()
        {
            if (OriginalLighting[0] > 1 || OriginalLighting[2] > 100 || OriginalLighting[3] > 100)
                throw Incompatible("主灯区数据不匹配");
            ConnectionStage = "读取灯区规格";
            await ReadAreas();
            areasRead = true;
            bool probe = SilverSeven();
            if (probe) AreaSummary += "\r\n银翼 1A11 · 7 模式变体 · 实时帧独立输出，不选择未知灯效";
            if (!SupportedAreas())
                throw Incompatible("灯区规格不匹配，已禁用写入");
            ConnectionStage = "核对空格灯位";
            VerifiedLamps = await ReadSpaceLamps();
            AreaSummary += "\r\n空格灯位  " + (VerifiedLamps == 0 ? "描述无效" : VerifiedLamps.ToString());
            if (VerifiedLamps != 5) throw Incompatible("空格灯位不匹配");
            await ReadLayout();
            ConnectionStage = "核对 67 键物理位置";
            var keys = KeyboardModel.Build();
            int? origin = KeyboardModel.RowOrigin(keys, KeyCodes, Styles);
            if (keys.Count != 67 || !origin.HasValue || KeyboardModel.Map(keys, KeyCodes, Styles) != 67 ||
                keys.Any(k => k.Slot < 0 || (Styles[k.Slot] >> 11) - origin.Value != (int)(4*k.Y) ||
                    ((Styles[k.Slot] >> 4) & 127) != (int)(4*k.X)))
                throw Incompatible("键位布局不匹配");
            keysMatched = true;
            AreaSummary += "\r\n物理键位  67/67 坐标匹配";
            var lamps = new SpaceLighting();
            lamps.Configure(keys, KeyCodes, Styles, VerifiedLamps);
            if (lamps.Count != 5) throw Incompatible("空格灯位映射不匹配");
            spaceMatched = true;
            AreaSummary += "\r\n空格灯位映射  5/5 匹配";
        }

        // 诊断与可写的 Areas 分离。断开后仍可复制，下次连接前清空。
        string AreaSummary = "";
        bool areasRead, keysMatched, spaceMatched;
        void ResetCheck()
        {
            verified = false;
            Array.Clear(baseSnapshots, 0, baseSnapshots.Length);
            VerifiedLamps = 0;
            AreaSummary = "";
            areasRead = keysMatched = spaceMatched = false;
            Areas.Clear();
        }

        static string DescribeAreas(byte[] r)
        {
            if (r == null || r.Length < 4 || r[0] != 2 || r[1] != 8 || r[2] != 0)
                return "\r\n灯区  未获得有效描述";
            int n = r[3];
            string text = "\r\n灯区数量  " + n;
            if (n > 6 || r.Length < 4 + n * 4)
                return text + "（描述异常）";
            for (int i = 0; i < n; ++i)
            {
                int p = 4 + i * 4;
                text += "\r\nID " + r[p] + " · 模式数 " + r[p+1] +
                    " · 行 " + r[p+2] + " · 列 " + r[p+3];
            }
            return text;
        }

        // 仅接受已知形状和编号集合。装饰区按尺寸唯一匹配，帧使用实报 ID。
        // 不合成固件模式，基础亮度/速度编辑保留当前模式。只接受已知范围内的模式数。
        bool SupportedAreas()
        {
            if (SilverSeven()) return true;
            if (Areas.Count != 3 || Areas[0].Index != 0 || Areas[1].Index != 1 || Areas[2].Index != 2)
                return false;
            var main = Areas[0];
            return main.Rows == 6 && main.Cols == 15 && main.Count > 0 && main.Count <= 20 &&
                (main.Count == 20 || OriginalLighting[1] < main.Count) &&
                Areas.Any(a => a.Index != 0 && a.Rows == 1 && a.Cols == StripZones.RearCols &&
                    a.Count > 0 && a.Count <= 6) &&
                Areas.Any(a => a.Index != 0 && a.Rows == StripZones.FrontRows && a.Cols == StripZones.FrontCols &&
                    a.Count > 0 && a.Count <= 11);
        }

        static bool HandshakeRead(byte[] b)
        {
            if (b.Length == 2) return b[0] == 1 && (b[1] == 1 || b[1] == 2);
            if (b.Length == 3) return (b[0] == 2 && (b[1] == 8 || b[1] == 11) && b[2] == 0) ||
                (b[0] == 3 && b[1] == 5 && b[2] < Rows);
            return b.Length == 4 && b[1] == 1 && b[2] == 0 &&
                ((b[0] == 5 && b[3] == 0) || (b[0] == 3 && b[3] < Rows));
        }
    }
}
