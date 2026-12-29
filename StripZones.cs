using System.Collections.Generic;

namespace AuroraLite
{
    // 行列来自 AURORA65-V2 灯区描述。Count 是另一个协议字段，不能拿来计算像素数。
    // 背面为可寻址的控制点数，不据此推断扩散罩下的物理 LED 数量。
    internal static class StripZones
    {
        public const int FrontRows = 4;
        public const int FrontCols = 98;
        public const int FrontSize = FrontRows * FrontCols;
        public const int RearCols = 12;

        // 连接时按行列识别，编号取自当前设备。相同总数而排列不同也不能互换。
        // 此方法也用于输出帧检查，不分配临时集合。
        public static LightingArea Resolve(List<LightingArea> areas, StripArt canvas)
        {
            if (canvas == null) return null;
            LightingArea result = null;
            foreach (var area in areas)
            {
                if (area.Index == 0 || area.Rows != canvas.Rows || area.Cols != canvas.Cols)
                    continue;
                if (result != null) return null;
                result = area;
            }
            return result;
        }
    }
}
