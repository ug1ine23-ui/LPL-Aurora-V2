using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;

namespace AuroraLite
{
    // 槽位取自设备矩阵。屏幕上的第几个键不能用作硬件地址。
    internal static class KeyProtocol
    {
        public static readonly string[] Names =
        {
            "未绑定",
            "动态键程 DKS",
            "多段触发 MPT",
            "双效点击 MT",
            "按键锁定 TGL",
            "松开触发 END",
            "方向优先 SOCD",
            "深度急停 RS",
            "快速触发 RT"
        };
        static readonly int[] Lengths =
        {
            5,
            21,
            17,
            11,
            9,
            11,
            14,
            13
        };
        public static readonly int[] Bits =
        {
            1,
            2,
            4,
            24,
            32,
            64,
            128
        };
        public static int Slot(byte[] p)
        {
            return p[2] * AuroraDevice.Cols + p[3];
        }

        static void Require(bool b, string error)
        {
            if (!b)
                throw new InvalidDataException(error);
        }

        public static byte[] Header(int slot, int type, int mode)
        {
            Require(slot >= 0 && slot < AuroraDevice.Slots && mode >= 0 && mode <= 8 && (mode == 8) == (type == 4), "键位或模式无效。");
            var b = new byte[type == 4 ? 27 : Lengths[mode]];
            b[0] = (byte)type;
            b[1] = 2;
            b[2] = (byte)(slot / AuroraDevice.Cols);
            b[3] = (byte)(slot % AuroraDevice.Cols);
            b[4] = (byte)(mode == 8 ? 0 : mode);
            return b;
        }

        // 按模式截取有效字段，转换为写入用快照。不要回传报文尾部的填充数据。
        public static byte[] Snapshot(int slot, int type, byte[] reply)
        {
            Require(reply != null && reply.Length >= 5 && reply[0] == type && reply[1] == 1 && reply[3] < AuroraDevice.Cols && Slot(reply) == slot, "设备返回了其他按键的数据。");
            int mode = reply[4];
            Require(type == 4 ? mode <= 1 : mode < Lengths.Length, "设备返回未知按键模式，已停止。");
            var p = Header(slot, type, type == 4 ? 8 : mode);
            Require(reply.Length >= p.Length, "设备应答不完整。");
            Array.Copy(reply, 4, p, 4, p.Length - 4);
            if (type == 4)
                p[20] = 0;
            return p;
        }

        static void Put(byte[] p, int i, int x)
        {
            AuroraDevice.SetU16(p, i, x);
        }

        static int Get(byte[] p, int i)
        {
            return AuroraDevice.U16(p, i);
        }

        static void Key(int x)
        {
            Require(x >= 4 && x <= 231, "请选择有效输出键。");
        }

        static int MirrorRule(int rule)
        {
            if (rule == 1) return 2;
            if (rule == 2) return 1;
            return rule;
        }

        public static byte[][] Pair(int a, int b, int ca, int cb, int mode, int rule, int delay)
        {
            Require(a != b && ca != cb, "两个按键不能相同。");
            Key(ca);
            Key(cb);
            Require((mode == 6 || mode == 7) && rule >= 0 && rule <= 3 && delay >= 0 && delay <= 50, "急停模式无效或延迟超出 0–50 ms。");
            var x = Header(a, 6, mode);
            var y = Header(b, 6, mode);
            x[5] = y[2];
            x[6] = y[3];
            y[5] = x[2];
            y[6] = x[3];
            Put(x, 7, ca);
            Put(x, 9, cb);
            Put(y, 7, cb);
            Put(y, 9, ca);
            Put(x, 11, delay);
            Put(y, 11, delay);
            if (mode == 6)
            {
                x[13] = (byte)rule;
                y[13] = (byte)MirrorRule(rule);
            }

            return new[]
            {
                x,
                y
            };
        }

        public static byte[] Single(int slot, int mode, int[] keys, int[] strokes, int[] masks, int delay)
        {
            Require(mode >= 1 && mode <= 5, "单键模式无效。");
            var p = Header(slot, 6, mode);
            int count = new[]
            {
                0,
                4,
                3,
                2,
                1,
                2
            }[mode];
            Require(keys.Length == count && keys.Any(k => k != 0), "请选择输出键。");
            for (int i = 0; i < count; i++)
            {
                if (mode == 1)
                {
                    int mask = masks[i];
                    Require(mask >= 0 && mask <= 255 && ((mask & 24) == 0 || (mask & 24) == 24) && (mask == 0) == (keys[i] == 0), "动态键程的输出键与触发阶段需成对选择。");
                    p[13 + i] = (byte)mask;
                }

                if (mode != 1 || keys[i] != 0)
                    Key(keys[i]);
                Put(p, 5 + 2 * i, keys[i]);
            }

            if (mode <= 2)
            {
                Require(strokes.Length == (mode == 1 ? 2 : 3), "行程数不匹配。");
                for (int i = 0; i < strokes.Length; i++)
                {
                    Require(strokes[i] > (i == 0 ? 0 : strokes[i - 1]) && strokes[i] <= 3400, "行程应从浅到深递增，最高 3.400 mm。");
                    Put(p, (mode == 1 ? 17 : 11) + 2 * i, strokes[i]);
                }
            }
            else
            {
                Require(delay >= 0 && delay <= (mode == 5 ? 50 : 1000), "时间超出范围。");
                Put(p, 5 + 2 * count, delay);
            }

            return p;
        }

        // 触发配置从偏移 23 读取本键上限，单位为千分之一毫米。0 表示未报告。
        // 3400 是编辑器支持的范围上限。硬件值更小时按硬件值收紧。
        internal static int ReportedLimit(byte[] p)
        {
            return p != null && p.Length >= 25 && p[0] == 4 ? Get(p, 23) : 0;
        }

        internal static int TravelLimit(byte[] p)
        {
            int raw = ReportedLimit(p);
            return raw > 0 ? Math.Min(raw, 3400) : 3400;
        }

        // 编辑器和封包共用同一份限制，避免某个分组键在提交阶段才发现越界。
        internal static string TravelProblem(byte[] p, bool rt, int depth, int down, int up, int start, int end)
        {
            int max = TravelLimit(p);
            if (start < 0 || end < 0 || start > 1000 || end > 1000 || start + end >= max)
                return "两端死区各为 0–1 mm，不能占满行程。";
            if (depth < Math.Max(1, start) || depth > max - end)
                return "触发点应位于有效行程内。";
            if (rt && (down < 1 || up < 1 || Math.Max(down, up) > max - start - end))
                return "RT 行程超出可用范围。";
            return null;
        }

        // 5 是普通触发点，9、11、13 为 RT 首触发、下压和回弹，15、17 是两端死区。
        // 标准触发和 RT 共用一份配置，保留未编辑模式的值。偏移 20 写入时必须为零。
        public static byte[] Travel(byte[] source, bool rt, int normal, int first, int down, int up, int start, int end)
        {
            var p = (byte[])source.Clone();
            Require(p.Length == 27 && p[0] == 4 && p[4] <= 1, "请重新读取按键。");
            string problem = TravelProblem(p, rt, rt ? first : normal, down, up, start, end);
            Require(problem == null, problem);
            p[4] = (byte)(rt ? 1 : 0);
            p[20] = 0;
            if (rt)
            {
                Put(p, 9, first);
                Put(p, 11, down);
                Put(p, 13, up);
            }
            else
                Put(p, 5, normal);
            Put(p, 15, start);
            Put(p, 17, end);
            return p;
        }

        // 共用草稿只覆盖当前模式的触发值。每键沿用自身校准、死区和另一模式的参数。
        internal static byte[][] TravelDraft(byte[][] source, bool rt, int[] distances, bool requireLimit)
        {
            Require(source.Length == 1 || source.Length == 4 || source.Length == 26, "触发设置范围无效。");
            var result = new byte[source.Length][];
            for (int i = 0; i < source.Length; i++)
            {
                var p = source[i];
                if ((source.Length > 1 || requireLimit) && ReportedLimit(p) == 0)
                    throw new InvalidDataException("键盘未报告行程上限，无法应用建议值。");
                int start = source.Length == 1 ? distances[4] : Get(p, 15);
                int end = source.Length == 1 ? distances[5] : Get(p, 17);
                result[i] = Travel(p, rt, distances[0], distances[1], distances[2], distances[3], start, end);
            }
            return result;
        }

        public static void CheckBinding(byte[][] old, int mode)
        {
            if (mode == 8)
                return;
            if (old.All(x => x[4] == 0))
                return;
            if (old.Length == 1)
            {
                Require(old[0][4] == mode, "该键已有其他高级绑定，请先在对应模式中处理。");
                return;
            }

            var a = old[0];
            var b = old[1];
            // 两端必须互指，且输出键恰好交换。SOCD 的左右优先规则也要互换。
            Require(a[4] >= 6 && a[4] == b[4],
                "已有其他绑定或两端不一致，请先读取原配对。未改动。");
            bool paired = a[5] == b[2] && a[6] == b[3]
                && b[5] == a[2] && b[6] == a[3];
            bool sameOutput = Get(a, 7) == Get(b, 9) && Get(a, 9) == Get(b, 7);
            bool sameDelay = Get(a, 11) == Get(b, 11);
            bool sameRule = a[4] == 7 || (a[13] <= 3 && b[13] == MirrorRule(a[13]));
            Require(paired && sameOutput && sameDelay && sameRule,
                "已有其他绑定或两端不一致，请先读取原配对。未改动。");
        }

        public static bool Equal(byte[][] a, byte[][] b)
        {
            return a.Length == b.Length && a.Zip(b, (x, y) => x.SequenceEqual(y)).All(s => s);
        }

        // 批量仅支持触发配置。禁止把一键的校准、死区或保留字段复制到其他键。
        static void CheckTravelGroup(byte[][] before, byte[][] after)
        {
            Require(before.Length == 4 || before.Length == 26, "该范围不支持成组调整。");
            for (int i = 0; i < before.Length; i++)
            {
                byte[] a = before[i], b = after[i];
                Require(a.Length == 27 && b.Length == 27 && a[0] == 4 && a[1] == 2 &&
                    a[3] < AuroraDevice.Cols && Slot(a) < AuroraDevice.Slots && a[4] <= 1 &&
                    b[4] <= 1 && a[20] == 0 && ReportedLimit(a) > 0, "逐键行程数据不完整。");
                Require(a[7] == b[7] && a[8] == b[8] && a.Skip(15).SequenceEqual(b.Skip(15)),
                    "成组调整必须保留各键的死区和校准。");
            }
            Require(before.Select(Slot).Distinct().Count() == before.Length, "存在重复键位。");
        }

        // 双键绑定需同时还原两端。成组时仅回滚本次已尝试且仍是目标值的键。
        public static async Task Commit(byte[][] before, byte[][] after, Func<Task<byte[][]>> read, Func<byte[], Task> write)
        {
            Require(before.Length == after.Length && before.Length >= 1 &&
                before.Zip(after, (x, y) => x != null && y != null && x.Length >= 5 &&
                    x.Take(4).SequenceEqual(y.Take(4))).All(s => s), "目标键位已变化。");
            bool group = before.Length > 2;
            if (group)
                CheckTravelGroup(before, after);
            int attempted = 0;
            Require(Equal(before, await read()), "设备参数已变化，请重新读取后再应用。");
            Exception failure = null;
            try
            {
                for (int i = 0; i < after.Length; i++)
                {
                    if (group && before[i].SequenceEqual(after[i]))
                        continue;
                    attempted = i + 1;
                    await write(after[i]);
                }
                Require(Equal(after, await read()), "设备回读不一致。");
            }
            catch (Exception e)
            {
                failure = e;
            }

            if (failure != null)
            {
                bool restored = false;
                try
                {
                    var current = await read();
                    if (!Equal(current, before))
                    {
                        for (int i = 0; i < before.Length; i++)
                        {
                            if (group && (i >= attempted || current[i].SequenceEqual(before[i]) ||
                                !current[i].SequenceEqual(after[i])))
                                continue;
                            await write(before[i]);
                        }
                        current = await read();
                    }

                    restored = Equal(current, before);
                }
                catch
                {
                }

                throw new IOException(failure.Message + (restored ? " 已验证原设置未变或已恢复。" : " 无法确认恢复，请重连并检查涉及的所有按键。"), failure);
            }
        }
    }

    internal sealed partial class AuroraDevice
    {
        internal async Task<byte[]> ReadSetting(int slot, int type)
        {
            var header = KeyProtocol.Header(slot, type, type == 4 ? 8 : 0).Take(4).ToArray();
            header[1] = 1;
            return KeyProtocol.Snapshot(slot, type, await Query(header, 5));
        }

        internal async Task WriteSetting(byte[] p)
        {
            if (p == null || p.Length < 5 || (p[0] != 4 && p[0] != 6)
                || p[1] != 2 || p[3] >= Cols || KeyProtocol.Slot(p) >= Slots
                || (p[0] == 4 && (p.Length != 27 || p[4] > 1 || p[20] != 0))
                || (p[0] == 6 && p.Length != KeyProtocol.Header(KeyProtocol.Slot(p), 6, p[4]).Length))
                throw new InvalidDataException("按键报文无效。");
            await Query(p, 5, 4);
        }
    }
}
