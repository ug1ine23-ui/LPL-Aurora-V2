using System;
using System.IO;

namespace AuroraLite
{
    // 用户可复制的内容只从下列固定字段生成，绝不拼接异常原文、设备路径或通信日志。
    internal sealed class ConnectionIssue : IOException
    {
        internal readonly string Code, Title, Advice;
        internal readonly int WindowsError;
        internal readonly bool Retry;

        internal ConnectionIssue(string code, string title, string advice, bool retry = false, int error = 0)
            : base(title + " [" + code + "]" + (error == 0 ? "" : " · Windows " + error))
        {
            Code = code;
            Title = title;
            Advice = advice;
            Retry = retry;
            WindowsError = error;
        }

        internal string DisplayCode
        {
            get { return Code + (WindowsError == 0 ? "" : "   /   Windows " + WindowsError); }
        }

        internal bool WaitForArrival
        {
            get { return Code == "MISSING" || Code == "INTERFACE" || Code == "MODEL" || Code == "REMOVED"; }
        }

        internal static ConnectionIssue OpenError(int error)
        {
            switch (error)
            {
                case 5:
                    return new ConnectionIssue("ACCESS", "Windows 拒绝访问键盘",
                        "已找到设备。请先退出其他键盘驱动和网页驱动，再重试。若仍失败，请检查电脑的设备访问限制。", true, error);
                case 32:
                    return new ConnectionIssue("BUSY", "键盘接口被占用",
                        "请关闭网页驱动，并从系统托盘退出其他键盘控制软件，再点「重新连接」。", true, error);
                case 2:
                case 3:
                case 1167:
                    return new ConnectionIssue("REMOVED", "连接时设备已移除",
                        "请用支持数据传输的 USB 线直连电脑，等待系统识别。", true, error);
                default:
                    return new ConnectionIssue("OPEN", "无法打开键盘接口",
                        "请换一个 USB 接口直连电脑。仍然失败时，请复制诊断并附上键盘型号。", true, error);
            }
        }

        internal static ConnectionIssue Describe(Exception error)
        {
            var known = error as ConnectionIssue;
            if (known != null)
                return known;
            if (error is UnauthorizedAccessException)
                return OpenError(5);
            int win = (error.HResult & 0xffff0000L) == 0x80070000L ? error.HResult & 0xffff : 0;
            if (win == 5 || win == 32 || win == 1167)
                return OpenError(win);
            return new ConnectionIssue("READ", "键盘初始化未完成",
                "请先退出其他驱动，拔插后重试。若仍失败，请复制诊断，反馈型号和固件版本。", error is IOException, win);
        }

        // 只在首次连接、用户要求重连时短暂重试。机型不匹配和不兼容的报文直接停止。
        internal static int RetryDelay(int attempt, Exception ex)
        {
            if (attempt >= 2 || !Describe(ex).Retry)
                return 0;
            return attempt == 0 ? 450 : 1100;
        }
    }

    internal sealed partial class AuroraDevice
    {
        internal string ConnectionStage = "尚未连接";
        internal string Detection = "未扫描";

        internal string ConnectionSummary(ConnectionIssue issue)
        {
            string status = issue != null ? issue.Code + " · " + issue.Title : Connected ? "已连接" : "未连接";
            if (issue != null && issue.WindowsError != 0)
                status += " · Windows " + issue.WindowsError;
            var missing = new System.Collections.Generic.List<string>();
            if (ControlSummary == "未核实") missing.Add("控制接口");
            if (Protocol == "—") missing.Add("协议");
            if (Firmware == "—") missing.Add("固件");
            if (!areasRead) missing.Add("灯区描述");
            if (VerifiedLamps == 0) missing.Add("空格灯位");
            if (!keysMatched) missing.Add("67 键坐标");
            if (!spaceMatched) missing.Add("空格映射");
            string pending = issue == null || missing.Count == 0 ? "" : "\r\n未完成或未确认  " + String.Join("、", missing);
            return "MANTELLO " + Brand.Version + " · 适配 IPI 极光 65 V2" +
                   "\r\n结果  " + status + "\r\n步骤  " + ConnectionStage +
                   "\r\n识别  " + Detection + "\r\n协议  " + Protocol + "    固件  " + Firmware + "\r\n接口  " + ControlSummary + AreaSummary + pending;
        }
    }
}
