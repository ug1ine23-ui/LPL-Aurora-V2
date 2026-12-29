using System;
using System.Windows.Media;

namespace AuroraLite
{
    // Continuous, time-based lighting engine. Preview and physical output share these calculations.
    internal static class EffectEngine
    {
        public static readonly string[] Names =
        {
            "静态",
            "呼吸",
            "渐变",
            "双色呼吸",
            "极光",
            "日落",
            "海洋",
            "熔岩",
            "波浪",
            "彩虹",
            "流光",
            "扫描",
            "彗星",
            "径向扩散",
            "双向光带",
            "旋涡",
            "潮汐",
            "雨滴",
            "星火",
            "脉冲",
            "棋盘",
            "经典循环",
            "流星雨",
            "火焰",
            "冰晶",
            "霓虹",
            "追光",
            "心跳",
            "频谱",
            "鼓点",
            "音乐渐变",
            "低音波纹",
            "三频共振",
            "高音星芒",
            "低音推流",
            "中高频频谱",
            "环形声场",
            "全频律动",
            "节拍涌流",
            "星尘脉冲",
            "深海声浪",
            "棱镜追光",
            "对称心跳",
            "五频跃动"
        };
        public static readonly string[] MusicPresets =
        {
            "节拍涌流",
            "星尘脉冲",
            "深海声浪",
            "棱镜追光",
            "对称心跳",
            "五频跃动"
        };
        public static bool IsAudio(string name)
        {
            return Array.IndexOf(Names, name, 28) >= 0;
        }

        static double Wave(double x)
        {
            return .5 + .5 * Math.Sin(x * 2 * Math.PI);
        }

        static double Wrap(double x)
        {
            return x - Math.Floor(x);
        }

        static double Hash(double x)
        {
            return Wrap(Math.Sin(x * 127.1 + 311.7) * 43758.5453);
        }

        static double Distance(double a, double b)
        {
            double d = Math.Abs(Wrap(a) - Wrap(b));
            return Math.Min(d, 1 - d);
        }

        static double Smooth(double x)
        {
            x = ColorMath.Clamp(x);
            return x * x * (3 - 2 * x);
        }

        static Color Blend(Color a, Color b, double x)
        {
            return ColorMath.Lerp(a, b, Smooth(x));
        }

        public static double Band(AudioSnapshot a, double x)
        {
            double p = ColorMath.Clamp(x) * (a.Bands.Length - 1);
            int i = (int)p;
            return a.Bands[i] + (a.Bands[Math.Min(i + 1, a.Bands.Length - 1)] - a.Bands[i]) * (p - i);
        }

        public static Color MusicModulation(Color c, AudioSnapshot a, double gain, double pulse)
        {
            double energy = ColorMath.Clamp((a.Level * .62 + Math.Max(a.Bass, Math.Max(a.Mid, a.Treble)) * .38 + pulse * .18) * gain * 1.6);
            return ColorMath.Multiply(c, energy);
        }

        // A zero mask stays black through LED compensation. Width responds to the music.
        static double LightShape(double field, double energy, double threshold)
        {
            double edge = threshold - .24 * energy;
            return Smooth((field - edge) / (1 - edge));
        }

        static double MusicEnergy(AudioSnapshot a, double gain, double pulse, double x)
        {
            double local = Band(a, x);
            double global = .47 * a.Level + .19 * a.Bass + .15 * a.Mid + .12 * a.Treble + .07 * a.Transient;
            double baseLevel = ColorMath.Clamp((global * .65 + local * .35 + pulse * .14) * gain * 1.38);
            double e = Math.Pow(baseLevel, .72);
            // Contrast affects both brightness and occupied area. Preserve black at silence.
            return ColorMath.Clamp(e * (1 + Math.Min(0, a.Impact) * .92) + Math.Max(0, a.Impact) * (1 - e) * Math.Min(1, e * 3));
        }

        public static Color At(string name, KeyDef key, Color accent, double time, AudioSnapshot audio, double gain, double pulse)
        {
            double h, s, v;
            ColorMath.ToHsv(accent, out h, out s, out v);
            return AtPoint(name, key.Paint, accent, ColorMath.Hsv(h + 65, Math.Max(s, .45), v), (key.X + key.W * .5) / 16, (key.Y + .5) / 5, time, audio, gain, pulse, 0);
        }

        public static Color AtPoint(string name, Color local, Color accent, Color secondary, double x, double y, double time, AudioSnapshot audio, double gain, double pulse, int direction)
        {
            x = ColorMath.Clamp(x);
            y = ColorMath.Clamp(y);
            if (direction == 1)
                x = 1 - x;
            else if (direction == 2)
            {
                double p = x;
                x = y;
                y = p;
            }
            else if (direction == 3)
            {
                double p = x;
                x = 1 - y;
                y = p;
            }

            double h, s, v;
            ColorMath.ToHsv(accent, out h, out s, out v);
            double radial = Math.Sqrt((x - .5) * (x - .5) + (y - .5) * (y - .5) * .55);
            switch (name)
            {
                case "波浪":
                    return ColorMath.Multiply(local, .1 + .9 * Wave(x * 1.4 + y * .13 - time * .35));
                case "呼吸":
                    return ColorMath.Multiply(local, .035 + .965 * Wave(time * .26));
                case "双色呼吸":
                    return ColorMath.Multiply(Blend(accent, secondary, Wave(time * .16)), .12 + .88 * Wave(time * .32));
                case "流光":
                    return ColorMath.Lerp(ColorMath.Multiply(local, .04), accent, Math.Pow(Wave(x - time * .28), 5));
                case "渐变":
                    return Blend(accent, secondary, Wave(x * .65 + y * .2 - time * .08));
                case "彩虹":
                    return ColorMath.Hsv(time * 65 + x * 360 + y * 32, .95, 1);
                case "扫描":
                    return ColorMath.Multiply(accent, .035 + .965 * Math.Exp(-Math.Pow((x - Wave(time * .3)) * 6, 2)));
                case "彗星":
                {
                    double d = Distance(time * .28, x);
                    return ColorMath.Lerp(ColorMath.Multiply(accent, .025), Blend(accent, Colors.White, .25), Math.Exp(-d * 14));
                }

                case "径向扩散":
                    return ColorMath.Multiply(accent, .035 + .965 * Math.Pow(Wave(radial * 3 - time * .45), 4));
                case "极光":
                    return Blend(ColorMath.Multiply(accent, .28 + .7 * Wave(time * .16 + x + y)), secondary, Wave(x * .72 + y * .42 - time * .18));
                case "雨滴":
                {
                    double lane = Hash(Math.Floor(x * 21)), d = Distance(time * (.32 + lane * .2) + lane, y);
                    return ColorMath.Lerp(ColorMath.Multiply(accent, .02), secondary, Math.Exp(-d * d * 55));
                }

                case "星火":
                {
                    double seed = Hash(Math.Floor(x * 37) * 43 + Math.Floor(y * 19) * 307);
                    return ColorMath.Lerp(ColorMath.Multiply(accent, .025), Blend(accent, Colors.White, seed * .45), Math.Pow(Wave(time * (.36 + seed * .5) + seed), 8));
                }

                case "脉冲":
                    return ColorMath.Multiply(accent, .025 + .975 * Math.Pow(Wave(time * .42), 9));
                case "双向光带":
                    return ColorMath.Lerp(ColorMath.Multiply(accent, .035), secondary, Math.Max(Math.Exp(-Distance(time * .22, x) * 22), Math.Exp(-Distance(1 - time * .22, x) * 22)));
                case "棋盘":
                    return Blend(accent, secondary, Wave(time * .27 + (Math.Floor(x * 15) + Math.Floor(y * 5)) % 2 * .5));
                case "经典循环":
                    return ColorMath.Hsv(h + time * 32, Math.Max(s, .55), v);
                case "日落":
                    return Blend(ColorMath.Hsv(9, 1, .95), ColorMath.Hsv(305, .8, .72), Wave(x * .55 + y * .2 - time * .075));
                case "海洋":
                    return Blend(ColorMath.Hsv(206, .95, .22), ColorMath.Hsv(169, .85, 1), Wave(x * 1.2 + y * .45 - time * .22));
                case "熔岩":
                    return Blend(ColorMath.Hsv(0, 1, .1), ColorMath.Hsv(39, 1, 1), Math.Pow(Wave(x * 1.3 + y * .7 - time * .21), 2));
                case "旋涡":
                    return ColorMath.Hsv(h + Math.Atan2(y - .5, x - .5) * 57.2958 + radial * 160 - time * 70, .88, v);
                case "潮汐":
                    return Blend(accent, secondary, Wave(x * .8 + y * .3 - time * .18) * Wave(x * .4 - time * .12));
                case "流星雨":
                    return ColorMath.Lerp(ColorMath.Multiply(accent, .025), secondary, Math.Pow(Wave(x + y * .7 - time * .52 + Hash(Math.Floor(x * 13)) * .27), 12));
                case "火焰":
                    return Blend(ColorMath.Hsv(0, 1, .17), ColorMath.Hsv(43, 1, 1), Math.Pow(Wave(x * 2.2 + time * .39 + y * .7) * (.55 + .45 * y), 1.1));
                case "冰晶":
                    return Blend(ColorMath.Hsv(218, .9, .32), ColorMath.Hsv(180, .25, 1), Math.Pow(Wave(x * 2 + y * 2 - time * .2), 5));
                case "霓虹":
                    return Blend(accent, secondary, Wave(x * 1.5 + y * .3 - time * .22));
                case "追光":
                    return ColorMath.Multiply(accent, .08 + .92 * Math.Pow(Wave(x * 2 - time * .45), 5));
                case "心跳":
                    return ColorMath.Multiply(accent, .045 + .955 * Math.Max(Math.Exp(-Math.Pow(Distance(time * .55, .18) * 14, 2)), .7 * Math.Exp(-Math.Pow(Distance(time * .55, .36) * 17, 2))));
                case "频谱":
                    return ColorMath.Multiply(Blend(accent, secondary, x), ColorMath.Clamp(Band(audio, x) * gain * 1.4 * 5 - (4 - Math.Floor(y * 4.999))));
                case "鼓点":
                {
                    double hit = ColorMath.Clamp(pulse * .82 + audio.Bass * gain * .65);
                    double d = Math.Abs(x - .5) * 2;
                    return ColorMath.Multiply(Blend(accent, secondary, pulse * .65), Math.Sqrt(hit) * Smooth((.29 + .62 * hit - d) / .24));
                }

                case "音乐渐变":
                    return ColorMath.Multiply(Blend(accent, secondary, Wave(x * .65 - time * .15 + audio.Bass * .3)), ColorMath.Clamp(audio.Level * gain * 1.5));
                case "低音波纹":
                    return ColorMath.Multiply(Blend(accent, secondary, x), ColorMath.Clamp(LightShape(Wave(radial * 3 - time * .55), audio.Bass, .63) * (pulse + audio.Bass * gain)));
                case "全频律动":
                {
                    double energy = ColorMath.Clamp((audio.Level * .50 + Band(audio, x) * .35 + audio.Bass * .15 + pulse * .18) * gain * 1.6);
                    double pattern = Wave(x * 1.75 + y * .33 - time * .24 + audio.Bass * .2);
                    return ColorMath.Multiply(Blend(accent, secondary, ColorMath.Clamp(x * .7 + audio.Treble * .3)), Math.Sqrt(energy) * LightShape(pattern, energy, .58));
                }

                case "三频共振":
                {
                    double low = audio.Bass, mid = audio.Mid, high = Math.Max(audio.Treble, audio.Transient * .7);
                    double l = ColorMath.Clamp(1 - x * 2), r = ColorMath.Clamp(x * 2 - 1), m = 1 - l - r;
                    double strength = ColorMath.Clamp((l * low + m * mid + r * high) * gain * 1.5);
                    return ColorMath.Multiply(Blend(accent, secondary, x), strength);
                }

                case "高音星芒":
                    return ColorMath.Multiply(Blend(accent, secondary, Wave(x + y * .45)), ColorMath.Clamp((audio.Treble * .6 + audio.Transient * .9) * gain * LightShape(Wave(x * 3 + y * 2 - time * .8), audio.Treble, .72)));
                case "低音推流":
                    return ColorMath.Multiply(Blend(accent, secondary, x), ColorMath.Clamp((audio.Bass + pulse * .35) * gain * LightShape(Wave(x * 1.1 - time * .24), audio.Bass, .57)));
                case "中高频频谱":
                    return ColorMath.Multiply(Blend(accent, secondary, x), ColorMath.Clamp(Band(audio, .25 + x * .75) * gain * 1.45));
                case "环形声场":
                    return ColorMath.Multiply(Blend(accent, secondary, radial * 1.8), ColorMath.Clamp((audio.Bass * .4 + audio.Mid * .3 + audio.Treble * .3 + pulse * .4) * gain * LightShape(Wave(radial * 3 - time * .52), audio.Mid, .55)));
                // Original audio-reactive animations. A continuous energy field drives all rows,
                // not a vertical threshold. Palette is controlled by the user's two colors.
                case "节拍涌流":
                {
                    double energy = MusicEnergy(audio, gain, pulse, x);
                    double ridge = Wave(x * 1.6 + y * .24 - time * .41);
                    double crest = Wave(x * 2.8 - y * .33 - time * .29);
                    return ColorMath.Multiply(Blend(accent, secondary, .2 + .8 * crest), energy * LightShape(ridge, energy, .64));
                }

                case "星尘脉冲":
                {
                    double energy = MusicEnergy(audio, gain, pulse, x);
                    double seed = Hash(Math.Floor(x * 45) * 31 + Math.Floor(y * 4.01) * 17);
                    double spark = Math.Pow(Wave(time * (.22 + seed * .36) + seed), 5);
                    double high = ColorMath.Clamp((audio.Treble + audio.Transient * .7) * gain);
                    return ColorMath.Multiply(Blend(accent, secondary, .25 + .75 * spark), energy * LightShape(spark, energy, .33) * (.60 + .4 * high));
                }

                case "深海声浪":
                {
                    double energy = MusicEnergy(audio, gain, pulse, x);
                    double sway = Wave(x * .85 + y * .31 - time * .16 + audio.Bass * .23);
                    double drift = Wave(x * 1.7 - y * .16 - time * .11);
                    return ColorMath.Multiply(Blend(accent, secondary, .12 + .76 * sway), energy * LightShape(.72 * sway + .28 * drift, energy, .50));
                }

                case "棱镜追光":
                {
                    double energy = MusicEnergy(audio, gain, pulse, x);
                    double head = Wave(x * 1.9 + y * .21 - time * .42);
                    double h2, s2, v2;
                    ColorMath.ToHsv(secondary, out h2, out s2, out v2);
                    double baseHue = Wrap(h / 360.0 + x * .75 + y * .07 - time * .16);
                    Color tint = ColorMath.Hsv(baseHue * 360, Math.Max(.42, (s + s2) * .5), Math.Max(v, v2));
                    return ColorMath.Multiply(Blend(tint, secondary, .24 * Wave(x * 2 - time * .2)), energy * LightShape(head, energy, .70));
                }

                case "对称心跳":
                {
                    double d = Math.Abs(x - .5) * 2;
                    double energy = MusicEnergy(audio, gain, pulse, d);
                    double spread = ColorMath.Clamp(.16 + audio.Bass * .45 + pulse * .27 + audio.Impact * .14);
                    double echo = Math.Exp(-Math.Pow((d - spread) * 4.0 + (y - .5) * .35, 2));
                    double center = Math.Exp(-Math.Pow(d * 2.7, 2));
                    return ColorMath.Multiply(Blend(accent, secondary, .15 + .65 * d), energy * LightShape(Math.Max(echo, center * pulse), energy, .53));
                }

                case "五频跃动":
                {
                    double energy = MusicEnergy(audio, gain, pulse, x);
                    double lane = x * 4;
                    int lo = (int)lane, hi = Math.Min(4, lo + 1);
                    double mix = Smooth(lane - lo);
                    double a = AudioSnapshot.Group(audio.Bands, lo * audio.Bands.Length / 5, (lo + 1) * audio.Bands.Length / 5), b = AudioSnapshot.Group(audio.Bands, hi * audio.Bands.Length / 5, (hi + 1) * audio.Bands.Length / 5);
                    double band = Math.Sqrt(ColorMath.Clamp((a + (b - a) * mix) * gain * (1 + audio.Impact * .65)));
                    double glow = Wave(lane * .45 + y * .42 - time * .24);
                    return ColorMath.Multiply(Blend(accent, secondary, .06 + .74 * x + .14 * Wave(lane - time * .14)), energy * LightShape(glow, .54 * band + .46 * energy, .66 - .13 * audio.Impact) * (.5 + .5 * band));
                }

                default:
                    return local;
            }
        }
    }

    // Independent frame cadence is bounded by transport throughput; no queue of stale frames.
    internal sealed class FrameCadence
    {
        double mainNext, areaNext;
        public bool MainReady(double now)
        {
            return now >= mainNext;
        }

        public bool AreaReady(double now)
        {
            return now >= areaNext;
        }

        public void MainDone(double now, double elapsed)
        {
            mainNext = now + Math.Max(.008, .033 - elapsed);
        }

        public void AreaDone(double now, double elapsed)
        {
            areaNext = now + Math.Max(.008, .040 - elapsed);
        }

        public void Reset()
        {
            mainNext = areaNext = 0;
        }
    }
}
