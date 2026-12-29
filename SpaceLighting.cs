using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class AuroraDevice
    {
        // Vendor Global / SpecialLightingQuery. Only ask at connection time.
        internal static int DecodeSpaceLamps(byte[] reply)
        {
            if (reply == null || reply.Length < 4 || reply[0] != 2 || reply[1] != 11 || reply[2] != 0 || reply[3] > 2)
                return 0;
            return 1 + 2 * reply[3];
        }

        internal async Task<int> ReadSpaceLamps()
        {
            return DecodeSpaceLamps(await Query(new byte[] { 2, 11, 0 }, 4));
        }
    }

    // 空格的附加灯位只接收颜色，不能插入物理按键列表或触发行程表。
    internal sealed class SpaceLighting
    {
        int center = -1, radius;
        internal int Count
        {
            get
            {
                return center < 0 ? 0 : 1 + 2 * radius;
            }
        }

        internal void Configure(List<KeyDef> keys, ushort[] codes, ushort[] styles, int count)
        {
            center = -1;
            radius = 0;
            var space = keys.FirstOrDefault(k => k.Code == 44 && k.W == 6.25);
            if (space == null || space.Slot < 0 || space.Slot >= AuroraDevice.Slots)
                return;
            center = space.Slot;
            if (count != 3 && count != 5)
                return;
            int col = center % AuroraDevice.Cols, span = count / 2;
            if (center / AuroraDevice.Cols != AuroraDevice.Rows - 1 || col < span || col + span >= AuroraDevice.Cols)
                return;
            if (codes[center] != 44 && (styles[center] & 15) != 9)
                return;
            for (int p = center - span; p <= center + span; p++)
            {
                if (p == center)
                    continue;
                if (!Free(p, keys, codes, styles))
                    return;
            }

            radius = span;
            // For PID 1A14 the vendor's three-zone mode mirrors each outer colour
            // to the next slot too. Never extend across another physical key.
            if (count == 3 && col >= 2 && col + 2 < AuroraDevice.Cols && Free(center - 2, keys, codes, styles) && Free(center + 2, keys, codes, styles))
                radius = 2;
        }

        static bool Free(int p, List<KeyDef> keys, ushort[] codes, ushort[] styles)
        {
            int shape = styles[p] & 15;
            return (codes[p] == 0 || codes[p] == 65535) && (shape == 0 || shape == 12) && !keys.Any(k => k.Slot == p);
        }

        internal void Apply(Color[] rgb, bool[] active)
        {
            if (radius == 0 || !active[center])
                return;
            for (int i = center - radius; i <= center + radius; i++)
            {
                rgb[i] = rgb[center];
                active[i] = true;
            }
        }
    }
}
