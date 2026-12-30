using System;
using System.Windows;
using System.Windows.Media;
using System.Linq;

namespace AuroraLite
{
    internal sealed partial class OverviewCanvas
    {
        void Controls()
        {
            Box(R(270, 647, 1090, 253), "F414161B");
            Line(270, 647, 1360, 647);
            Button("合拢", R(307, 669, 82, 37), Home, split < .01 && mode != 3);
            Button("展开", R(396, 669, 82, 37), () =>
            {
                mode = 0;
                Animate(1, -1, false);
            }, split > .99 && sel == -1);
            Mono("00", 537, 681, 13, muted, 2);
            double len = split * 532;
            Line(552, 688, 1084, 688, "474A51", 3);
            Line(552, 688, 552 + len, 688, red, 3);
            for (int k = 0; k <= 10; k++)
                Line(552 + k * 53.2, 697, 552 + k * 53.2, 700, "484B52");
            Dot(552 + len, 688, 7, white);
            Dot(552 + len, 688, 3, red);
            Bind(R(539, 664, 558, 49), () =>
            {
                drag = 1;
                Scrub(mouse.X);
            });
            Mono(Math.Round(split * 100) + "%", 1105, 678, 16, white);
            Button(motion ? "动效 开" : "动效 关", R(1209, 669, 106, 37), () =>
            {
                Finish();
                motion = !motion;
            }, false, motion ? "\uE768" : "\uE769");
            Line(308, 727, 1315, 727);
            T("键盘外观", 308, 748, 16, white, true);
            T("适配说明  ↗", 722, 750, 13, muted, false, 2);
            Bind(R(628, 740, 100, 32), () => panel = 5);
            for (int i = 0; i < caps.Length; i++)
            {
                int j = i;
                double x = 308 + 105 * i;
                var r = R(x, 783, 99, 76);
                Box(r, cap == i ? "23" + red : "1D2025", 9, cap == i ? red : edge);
                d.DrawImage(Art("sample" + i), R(x + 19, 783, 61, 61 * 300.0 / 396));
                T(caps[i], x + 50, 830, 13, cap == i ? white : "BFC3CD", cap == i, 1);
                Bind(r, () => ChooseFinish(j));
            }

            Line(752, 748, 752, 862);
            T("试色预览", 784, 748, 16, white, true);
            for (int i = 0; i < 3; i++)
            {
                int j = i;
                var r = R(927 + i * 96, 743, 91, 32);
                if (zone == i)
                    Box(r, "2B2F37", 6, edge);
                T(zones[i], r.X + 46, 749, 13, zone == i ? white : muted, zone == i, 1);
                Bind(r, () => zone = j);
            }

            Button("预览同色", R(1219, 743, 97, 32), () =>
            {
                for (int j = 0; j < 3; j++)
                {
                    hues[j] = hues[zone];
                    power[j] = power[zone];
                }

                if (Tint != null)
                    Tint(C(colors[hues[0]]));
            });
            for (int i = 0; i < 5; i++)
            {
                int j = i;
                double x = 799 + 44 * i;
                if (hues[zone] == i)
                    Dot(x, 813, 17, "14161B", white);
                Dot(x, 813, 12, colors[i]);
                Bind(R(x - 19, 793, 38, 40), () =>
                {
                    hues[zone] = j;
                    if (zone == 0 && Tint != null)
                        Tint(C(colors[j]));
                });
            }

            T("亮度", 1038, 801, 14, muted);
            double a = 156 * power[zone];
            Line(1092, 812, 1248, 812, "41444A", 4);
            Line(1092, 812, 1092 + a, 812, colors[hues[zone]], 4);
            Dot(1092 + a, 812, 7, white);
            Bind(R(1080, 788, 180, 44), () =>
            {
                drag = 2;
                Bright(mouse.X);
            });
            Mono(Math.Round(power[zone] * 100) + "%", 1316, 803, 16, white, 2);
            T("试色与亮度仅供预览", 784, 846, 13, muted);
            if (zone == 0 && mode == 3 && picked.Count == 0)
                T("请先选键", 1065, 846, 14, muted, false, 1);
            else if (zone == 0)
                Button(mode == 3 ? "选键静态色 ↗" : "全键静态色 ↗", R(992, 838, 137, 35), () => UseColor(false));
            else
            {
                Button("图案换色 ↗", R(947, 838, 116, 35), () => UseColor(false));
                Button("整条常亮 ↗", R(1073, 838, 116, 35), () => UseColor(true));
            }

            Mono("#" + colors[hues[zone]], 1315, 848, 14, muted, 2);
        }

        internal Action<Color> Tint;
        internal Action<int, Color, int[], bool> Apply;
        internal Color MainTint
        {
            get
            {
                return C(colors[hues[0]]);
            }
        }

        internal Action<int> Route;
        internal void Accent(Color c)
        {
            red = ColorMath.Hex(c).TrimStart('#');
            Repaint();
        }

        internal void SetMain(Color c)
        {
            SetZone(0, c);
            Repaint();
        }

        void SetZone(int i, Color c)
        {
            colors[5 + i] = ColorMath.Hex(c).TrimStart('#');
            int j = Array.IndexOf(colors, colors[5 + i], 0, 5);
            hues[i] = j < 0 ? 5 + i : j;
        }

        internal void Resume(Color main, Color front, Color rear, double level, double strips)
        {
            sleeping = false;
            SetMain(main);
            SetZone(1, front);
            SetZone(2, rear);
            power[0] = Clamp(level);
            power[1] = power[2] = Clamp(strips);
            Repaint();
        }

        void UseColor(bool solid)
        {
            if (Apply != null)
                Apply(zone, C(colors[hues[zone]]), mode == 3 ? picked.ToArray() : new int[0], solid);
        }

        void Bar()
        {
            double x = 302;
            for (int j = 0; j < 6; j++)
            {
                int index = j;
                bool on = sel == j || hover == j;
                double w = j == 3 ? 133 : j == 2 || j == 4 ? 92 : 80;
                var r = R(x, 91, w, 36);
                if (on)
                    Box(r, "24" + red, 7, "77" + red);
                Mono("0" + (j + 1), x + 8, 102, 12, on ? red : muted);
                T(layers[j], x + 30, 99, 14, on ? white : "D7D9DF", on);
                Bind(r, () => SelectLayer(index), index);
                x += w + 4;
            }

            Button("试灯", R(934, 90, 78, 36), () => Page(1), mode == 1);
            Button("选键", R(1021, 90, 78, 36), () => Page(3), mode == 3);
            Button("复位", R(1108, 90, 78, 36), () =>
            {
                angle = 0;
                zoom = 1;
            }, false);
            Button("返回总览", R(1195, 90, 121, 36), Home, mode == 0 && sel < 0 && split == 0);
            Line(306, 141, 1315, 141);
            if (mode == 3)
            {
                T((lastKey < 0 ? "点选键帽，支持多选" : keys[lastKey].Label + "  ·  " + keys[lastKey].W.ToString("0.##") + "U") + "    /    已选 " + picked.Count + " 键", 310, 600, 15);
                Button("清空选择", R(933, 591, 104, 36), () =>
                {
                    picked.Clear();
                    lastKey = -1;
                });
                Button("去调整按键灯光", R(1048, 591, 130, 36), () => Route(0));
                Button("实体按键测试", R(1188, 591, 127, 36), () => Route(1));
            }
            else if (sel >= 0)
            {
                double start = sel == 0 ? 1135 : 307;
                if (sel == 0)
                    T(source[0], start, 600, 14, muted);
                else
                {
                    Box(R(295, 590, 1038, 53), "EE121519", 7, "1AFFFFFF");
                    T(source[sel], start + 5, 607, 14, white, true);
                    T(info[sel], 414, 606, 13.5, "D5DAE2");
                    if (sel == 1)
                        Button("设置触发 ↗", R(1192, 599, 126, 34), () => Route(2));
                    if (sel == 5)
                        Button("调整灯条 ↗", R(1192, 599, 126, 34), () => Route(3));
                }
            }
        }

        void Overlay()
        {
            hits.Clear();
            Box(R(270, 75, 1090, 825), "BB050709");
            Bind(R(270, 75, 1090, 825), () => panel = 0);
            var r = R(507, 260, 620, 352);
            Box(r, Grad("2B2E35", "16191E"), 14, "56606B");
            Bind(r, () =>
            {
            });
            T("键帽适配说明", 540, 291, 23, white, true);
            Button("关闭", R(1011, 289, 85, 34), () => panel = 0);
            T(cap == Silver ? "银白侧刻   /   参照实物照片，硬件兼容性待验证。" : "客服确认   /   Cherry 原厂高度，空格 6.25U，下灯位。", 540, 367, 16, white, true);
            T("驱动布局   /   右 Shift 1.75U，Enter 2.25U，退格 2U。", 540, 416, 15);
            T("透光侧刻的字符朝向使用者。下灯位与前沿四排点阵分属不同部件。更换前请核对轴心、行高、裙边和卫星轴。仅凭套装键数或高度名称无法确认兼容。", 540, 464, 15, muted, false, 0, 553);
        }

        internal void TransferSelection(Action<int[]> action)
        {
            action(picked.ToArray());
        }

        internal const int Silver = 3;
        internal Action<int> FinishChanged;
        internal void ChooseFinish(int index)
        {
            if (index == cap || index < 0 || index >= caps.Length)
                return;
            cap = index;
            Repaint();
            if (FinishChanged != null)
                FinishChanged(index);
        }

        internal int CapStyle
        {
            get
            {
                return cap;
            }
        }

        internal bool Ready
        {
            get
            {
                return !sleeping;
            }
        }

        internal bool Empty
        {
            get
            {
                return cache.Count == 0 && !rendering && (release == null || !release.IsEnabled);
            }
        }

        internal void Example(string name)
        {
            if (name == "overviewopen")
                Animate(1, -1, false);
            if (name == "overviewcaps")
                SelectLayer(0);
            if (name == "overviewpcb")
                SelectLayer(3);
            if (name == "overviewkeys")
                Page(3);
            if (name == "overviewlight")
                Page(1);
            if (name == "overviewside")
                cap = 1;
            if (name == "overviewmatte")
                cap = 2;
            Finish();
        }

        internal void Check()
        {
            for (int j = 0; j < 6; j++)
            {
                SelectLayer(j);
                Step(.4);
                Home();
                Step(.25);
                SelectLayer(j);
                Finish();
                if (sel != j || split != 1 || rendering)
                    throw new Exception("R2 layer");
            }

            Scrub(818);
            if (split != .5)
                throw new Exception("R2 scrub");
            Page(3);
            Finish();
            if (flat != 1 || keys.Count != 67)
                throw new Exception("R2 top view");
            using (var ctx = drawing.Open())
                Draw(ctx);
            double u = 997.0 / 18;
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                var hit = Find(Pt(812 + u * (k.X + k.W / 2 - 8), 393 + u * (k.Y - 2)));
                if (hit == null)
                    throw new Exception("R2 key miss " + i);
                hit.A();
                if (lastKey != i || !picked.Contains(i))
                    throw new Exception("R2 key mismatch " + i);
            }

            picked.Clear();
            lastKey = -1;
            Find(Pt(843, 813)).A();
            if (C(colors[hues[0]]) != C("66D9FF"))
                throw new Exception("R2 color swatch");
            Find(Pt(799, 813)).A();
            Find(Pt(468, 799)).A();
            if (cap != 1)
                throw new Exception("R2 side");
            Find(Pt(570, 799)).A();
            if (cap != 2)
                throw new Exception("R2 matte");
            Find(Pt(675, 799)).A();
            if (cap != Silver)
                throw new Exception("Silver finish");
            Find(Pt(330, 799)).A();
            if (cap != 0)
                throw new Exception("R2 original");
            Press();
            Home();
            Finish();
            if (pressed || release.IsEnabled)
                throw new Exception("R2 input release");
        }
    }
}
