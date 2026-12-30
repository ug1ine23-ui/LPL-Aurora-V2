using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Collections.Generic;

namespace AuroraLite
{
    internal sealed partial class OverviewCanvas
    {
        bool pressed;
        DispatcherTimer release;
        void Press()
        {
            if (release == null)
            {
                release = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(320)
                };
                release.Tick += (o, e) =>
                {
                    release.Stop();
                    pressed = false;
                    Repaint();
                };
            }

            release.Stop();
            pressed = true;
            release.Start();
            Repaint();
        }

        void Scene()
        {
            double ex = split, blend = Clamp(ex * 8);
            double width = (997 - 317 * ex) * Math.Min(zoom, 1.005 + .095 * (1 - ex));
            var viewport = R(272, 145, 1088, 501);
            double cx = 812 - 72 * ex, cy = 403 - 8 * ex;
            // A single orthographic scale keeps the caps and the other layers in registration.
            double sh = width / 18, sv = sh;
            Halo(cx, cy + 148 + ex * 26, 498, 83, day ? "67788DA9" : "E6000000");
            d.PushClip(new RectangleGeometry(viewport));
            double tilt = angle * (1 - .88 * ex) * (1 - .35 * flat);
            var rotate = new RotateTransform(tilt, cx, cy);
            var undo = new RotateTransform(-tilt, cx, cy);
            d.PushTransform(rotate);
            if (ex < .9)
            {
                d.PushOpacity((1 - ex) * (1 - flat));
                d.PushTransform(new RotateTransform(-6, cx, cy));
                Halo(cx + 18, cy + 109, 431, 42, "57000000");
                d.PushOpacity(power[1]);
                Halo(cx + 22, cy + 143, 461, 37, "4D" + colors[hues[1]]);
                d.Pop();
                d.Pop();
                d.Pop();
            }

            double[] y = new double[6];
            double[] spacing =
            {
                -107,
                -53,
                -9,
                34,
                75,
                109
            };
            string[] images =
            {
                "cap" + cap,
                "switch",
                "plate",
                "pcb",
                "foam",
                cap == Silver ? "silverShell" : "shell"
            };
            double totalFocus = 0;
            for (int j = 0; j < 6; j++)
            {
                totalFocus += prominence[j];
                double level = spacing[j] * ex * (1 - lights) + (j == 0 ? -57 : 67 + (j - 1) * 3) * lights;
                y[j] = cy + level - ((hover == j && flat < .1 && motion) ? 6 : 0) - prominence[j] * 5;
            }

            if (ex > .02)
            {
                d.PushOpacity(blend);
                for (int j = 5; j >= 0; j--)
                {
                    if (j == 0 && ex < .125)
                        d.PushOpacity(blend);
                    double fade = 1 - .86 * Clamp(totalFocus - prominence[j]);
                    if (hover >= 0 && hover != j && sel < 0 && lights < .15)
                        fade *= .68;
                    d.PushOpacity(fade);
                    double unit = sh * (1 + (j == 0 ? .215 * prominence[0] : 0));
                    if (j == 0)
                        y[j] += 60 * prominence[0];
                    var rect = R(cx - unit * 9, y[j] - unit * 3.8, unit * 18, unit * 7.6);
                    if (j == 5)
                        Rear(cx, y[j], sh, sv);
                    d.DrawImage(Lit(images[j]), rect);
                    if (j == 5)
                        Dots(cx, y[j], sh, sv);
                    if (j == 3 && sel == 3)
                        South(cx, y[j], sh, sv);
                    d.Pop();
                    if (j == 0 && ex < .125)
                        d.Pop();
                    int idx = j;
                    double center = y[j];
                    double dz = new[]
                    {
                        .86,
                        .6,
                        .34,
                        .20,
                        .08,
                        -.18
                    }[j];
                    Bind(viewport, () => SelectLayer(idx), idx, p =>
                    {
                        var q = undo.Transform(p);
                        double u = (q.X - cx) / unit, v = (center - q.Y) / unit - .698 * dz;
                        return Math.Abs(.99345 * u + .11425 * v / .7163) < (idx == 5 ? 8.33 : 8.04) && Math.Abs(-.11425 * u + .99345 * v / .7163) < (idx == 5 ? 3.18 : idx < 2 ? 2.7 : 2.54);
                    });
                }

                d.Pop();
            }

            if (ex < .125 && flat < 1)
            {
                d.PushOpacity((1 - blend) * (1 - flat));
                double hy = cy - (hover == 0 && motion ? 5 : 0);
                Rear(cx, hy, sh, sv);
                d.DrawImage(Lit("hero" + cap), R(cx - width / 2, hy - sv * 3.8, width, sv * 7.6));
                Dots(cx, hy, sh, sv);
                d.Pop();
                if (mode != 3)
                {
                    Bind(viewport, () => SelectLayer(0), 0, p =>
                    {
                        var q = undo.Transform(p);
                        double u = (q.X - cx) / sh, v = (hy - q.Y) / sv - .72;
                        return Math.Abs(.99345 * u + .11425 * v / .7163) < 8.05 && Math.Abs(-.11425 * u + .99345 * v / .7163) < 2.66;
                    });
                    Bind(viewport, () => SelectLayer(5), 5, p =>
                    {
                        var q = undo.Transform(p);
                        return Math.Abs((q.X - cx) / sh - .34) < 8.22 && Math.Abs(q.Y - hy + .08238 * (q.X - cx) - 2.31 * sv) < .32 * sv;
                    });
                }
            }

            if (flat > 0)
            {
                d.PushOpacity(flat);
                var ty = cy - 10;
                d.DrawImage(Lit("plan" + cap), R(cx - width / 2, ty - 3.8 * sh, width, 7.6 * sh));
                for (int j = 0; j < keys.Count; j++)
                {
                    var key = keys[j];
                    int idx = j;
                    var r = R(cx + sh * (key.X - 8) + 1, ty + sh * (key.Y - 2.5) + 1, sh * key.W - 2, sh - 2);
                    if (picked.Contains(j))
                        d.DrawRoundedRectangle(null, P("FFFFFF", 1.65), r, 5, 5);
                    Bind(rotate.TransformBounds(r), () =>
                    {
                        if (!picked.Add(idx))
                            picked.Remove(idx);
                        lastKey = idx;
                    }, -1, p => r.Contains(undo.Transform(p)));
                }

                d.Pop();
            }

            d.Pop();
            if (ex > .75)
            {
                d.PushOpacity(Clamp((ex - .75) / .23));
                for (int j = 0; j < 6; j++)
                {
                    int idx = j;
                    bool on = sel == j || hover == j;
                    double yy = 238 + j * 63;
                    Point anchor = rotate.Transform(Pt(cx + sh * (7.82 + (j == 0 ? .90 * prominence[0] : 0)), y[j] + sv * (j == 0 ? -1.4 - prominence[0] * 2.0 : .15)));
                    string col = on ? red : "8DA8AFBA";
                    if (j == 0 || prominence[0] < .1)
                    {
                        Line(anchor.X, anchor.Y, 1148, yy, col);
                        Dot(anchor.X, anchor.Y, 3, col);
                    }

                    Line(1148, yy, 1171, yy, col);
                    if (on)
                        Box(R(1178, yy - 17, 156, 34), "34" + red, 6);
                    Mono("0" + (j + 1), 1187, yy - 8, 14, on ? red : muted);
                    T(layers[j], 1216, yy - 11, 15, on ? white : "D0D4DB", on);
                    Bind(R(1169, yy - 23, 171, 46), () => SelectLayer(idx), idx);
                }

                d.Pop();
            }

            if (ex <= .75 && hover >= 0 && mode != 3 && sel == -1)
            {
                Point anchor = rotate.Transform(Pt(cx - 2.9 * sh, y[hover] + sv * (hover == 5 ? 2.1 : -.5)));
                double bx = anchor.X, by = anchor.Y, ey = hover >= 3 ? Math.Min(614, by + 73) : Math.Max(184, by - 83);
                Dot(bx, by, 4, red);
                Line(bx, by, bx + 36, ey, "E8FFFFFF");
                Line(bx + 36, ey, bx + 83, ey, "E8FFFFFF");
                Box(R(bx + 83, ey - 16, 97, 32), "EB181B20", 6, edge);
                T(layers[hover], bx + 131, ey - 11, 15, white, true, 1);
            }

            if (sel == 3 || sel == 1 || sel == 0)
            {
                if (sel == 0)
                    CapDetail();
                else
                {
                    Bind(R(307, 160, 226, 159), () =>
                    {
                    });
                    Inset();
                }
            }

            if (zone == 2 && (mode == 1 || (mode == 0 && split < .1)))
            {
                Box(R(515, 155, 469, 55), "F3191B21", 8, edge);
                T("背面示意", 533, 171, 14, muted);
                Bind(R(515, 155, 469, 55), () =>
                {
                });
                for (int i = 0; i < 12; i++)
                {
                    double x = 633 + i * 28;
                    d.PushOpacity(power[2]);
                    Halo(x, 181, 28, 17, "80" + colors[hues[2]]);
                    Box(R(x - 11, 179, 23, 5), colors[hues[2]], 2);
                    d.Pop();
                }
            }

            d.Pop();
            if (sel < 0 && ex < .6 && Math.Abs(angle) < 4 && zoom <= 1.04 && mode != 1 && mode != 3)
                T(mode == 3 ? "点选按键查看键宽  ·  再次点击取消" : mode == 1 ? "分区调光  ·  仅模拟光效" : "右键拖动调整角度    /    滚轮缩放    /    空格拆合", 310, 607, 13, "AAB0B8");
            if (sel < 0 && mode != 3)
                Mono("R2   /    " + (mode == 3 ? "TOP VIEW" : mode == 1 ? "LIGHTING" : sel >= 0 ? "LAYER 0" + (sel + 1) : ex > .6 ? "EXPLODED" : "ASSEMBLY"), 1315, 609, 12, dim, 2);
        }

        void Dots(double x, double y, double u, double v)
        {
            // 98 x 4 is the preview grid, not the number of LEDs per switch.
            double ww = u * 15.68, xx = x + u * .337, yy = y + v * 2.285;
            string c = colors[hues[1]];
            d.PushTransform(new RotateTransform(-Math.Atan(.08238 * v / u) * 180 / Math.PI, xx, yy));
            d.PushOpacity(power[1]);
            Halo(xx, yy, ww * .64, v * .36, "64" + c);
            Box(R(xx - ww * .5, yy - v * .22, ww, v * .44), "3E" + c, 2);
            var lens = B(c);
            var core = B("99FFFFFF");
            for (int i = 0; i < 98; i++)
            {
                // Real photo shows an edge-to-edge, four-high matrix under a solid effect.
                for (int j = 0; j < 4; j++)
                {
                    var pt = Pt(xx + (i - 48.5) * ww / 98, yy + (j - 1.5) * v * .106);
                    d.DrawEllipse(lens, null, pt, u * .067, v * .048);
                    if (c != "000000")
                        d.DrawEllipse(core, null, pt, u * .022, v * .017);
                }
            }

            d.Pop();
            d.Pop();
        }

        void Rear(double x, double y, double u, double v)
        {
            d.PushOpacity(power[2]);
            string c = colors[hues[2]];
            Line(x - u * 8.18, y - v * 1.56, x + u * 7.52, y - v * 2.86, c, 2);
            d.Pop();
        }

        void South(double cx, double y, double u, double v)
        {
            double x = cx + .41 * u;
            double sy = y + v * .85;
            Line(x, sy, x + 10, sy + 37, red, 2);
            Line(x + 10, sy + 37, x + 2, sy + 30, red, 2);
            Line(x + 10, sy + 37, x + 13, sy + 27, red, 2);
            Box(R(x + 22, sy + 12, 157, 30), "F1131519", 5, "90" + red);
            T("下灯位  ·  朝向使用者", x + 32, sy + 18, 13, white, true);
        }

        void CapDetail()
        {
            // True profile views rendered from the same A meshes used by the keyboard.
            Box(R(337, 462, 789, 172), "FA16191F", 12, "424C545F");
            Bind(R(337, 462, 789, 172), () =>
            {
            });
            for (int i = 0; i < caps.Length; i++)
            {
                int idx = i;
                double x = 349 + i * 140;
                Rect area = R(x, 471, 134, 154);
                if (cap == i)
                    Box(area, "1C" + red, 9, "9D" + red);
                d.DrawImage(Lit("sample" + i), R(x + 3, 486, 128, 128 * 300.0 / 396));
                T(caps[i], x + 67, 595, 14, cap == i ? white : muted, cap == i, 1);
                Bind(area, () => ChooseFinish(idx));
            }

            Line(915, 482, 915, 615);
            T("1U 键帽  ·  前侧", 936, 484, 15, white, true);
            T(cap == Silver ? "侧刻外观示意" : "Cherry 原厂高度", 936, 512, 14, white);
            Dot(951, 559, 14, "606977", "B4B9C2");
            Box(R(942, 556, 18, 6), "13161A");
            Box(R(948, 550, 6, 18), "13161A");
            T("接口示意", 978, 549, 13, muted);
            T("行高曲线与接口待实测", 936, 591, 13, muted);
        }

        void Inset()
        {
            double x = 307, y = 160;
            Box(R(x, y, 226, 159), "FA191D23", 10, "4C939CA9");
            T(sel == 3 ? "单键光路" : "轴心运动", x + 14, y + 10, 14, white, true);
            Mono("DETAIL", x + 206, y + 13, 11, muted, 2);
            double down = pressed && sel == 1 ? 11 : 0;
            Box(R(x + 34, y + 111, 158, 6), "677680", 2);
            Box(R(x + 76, y + 79, 60, 31), "545C67", 4, "9BA7B7");
            Box(R(x + 97, y + 59 + down, 18, 35), "B4B6BD", 2);
            d.PushTransform(new TranslateTransform(x + 106, y + 45 + down));
            var path = Geometry.Parse("M-60,30 L-52,2 Q-51,-1 -48,0 L48,0 Q52,0 53,3 L60,30 L53,30 L47,8 H-47 L-53,30 Z");
            d.DrawGeometry(B("424851"), P("B0BAC7"), path);
            d.Pop();
            if (sel == 3)
            {
                string clr = colors[hues[0]];
                Dot(x + 160, y + 107, 5, clr);
                Halo(x + 160, y + 88, 33, 34, "7A" + clr);
                Line(x + 160, y + 106, x + 160, y + 68, clr, 2);
                Line(x + 160, y + 68, x + 155, y + 76, clr, 2);
                Line(x + 160, y + 68, x + 165, y + 76, clr, 2);
                T("灯珠", x + 174, y + 88, 12, "FCD6D6");
                T("使用者方向  →", x + 121, y + 127, 12, muted);
            }
            else
            {
                T("示意行程", x + 19, y + 127, 12, muted);
                Button("按压", R(x + 141, y + 122, 65, 28), Press);
            }
        }
    }
}
