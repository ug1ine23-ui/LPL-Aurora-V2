using System;
using System.Windows;

namespace AuroraLite
{
    // 独立程序只有识别窗口，和完整驱动使用相同的两个源文件。
    internal static class Identify
    {
        [STAThread]
        static void Main()
        {
            var app = new Application();
            app.Run(new IdentifyWindow(typeof(Identify).Assembly.GetName().Version.ToString(3)) { Standalone = true });
        }
    }
}
