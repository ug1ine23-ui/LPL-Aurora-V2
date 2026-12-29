using System;
using System.Linq;
using System.Windows.Media;

namespace AuroraLite
{
    internal static class Regression
    {
        static void Assert(bool ok, string message)
        {
            if (!ok)
                throw new Exception("Regression: " + message);
        }

        static int Difference(Color a, Color b)
        {
            return Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
        }

        static AudioSnapshot Tone(double hz)
        {
            var analyzer = new SpectrumAnalyzer(48000);
            AudioSnapshot result = null;
            for (int i = 0; i < 18000; i++)
            {
                var next = analyzer.Push(.3 * Math.Sin(2 * Math.PI * hz * i / 48000));
                if (next != null)
                    result = next;
            }

            Assert(result != null, "tone FFT");
            return result;
        }

        public static void Run()
        {
            KeyRegression.Test();
            var sign = new StripArt(4, 98)
            {
                Script = "AURORA | LITE",
                Ink = System.Windows.Media.Colors.Red
            };
            foreach (int motion in new[]
            {
                3,
                4,
                5,
                6
            })
                foreach (int legacy in new[]
                {
                    0,
                    1,
                    2
                })
                {
                    sign.Motion = motion;
                    sign.Tint = legacy;
                    var pixels = sign.Render(1, true, true);
                    if (pixels.Length != 392 || !Array.Exists(pixels, c => c == sign.Ink) || !Array.Exists(pixels, c => c == System.Windows.Media.Colors.Black) || Array.Exists(pixels, c => c != sign.Ink && c != System.Windows.Media.Colors.Black))
                        throw new Exception("single ink dot text");
                }

            var signal = new AudioSnapshot(Enumerable.Range(0, 28).Select(i => i / 27.0).ToArray(), .6, .8, true);
            Assert(ColorMath.Lerp(Colors.Red, Colors.Blue, 0) == Colors.Red && ColorMath.Lerp(Colors.Red, Colors.Blue, 1) == Colors.Blue, "interpolation endpoints");
            Assert(ColorMath.Lerp(Colors.Red, Colors.Blue, .5) == Color.FromRgb(128, 0, 128), "midpoint");
            foreach (var name in EffectEngine.Names)
            {
                var prev = EffectEngine.AtPoint(name, Colors.Red, Colors.Red, Colors.Blue, .43, .58, 0, signal, 1, .4, 0);
                int max = 0;
                for (int n = 1; n <= 600; n++)
                {
                    var next = EffectEngine.AtPoint(name, Colors.Red, Colors.Red, Colors.Blue, .43, .58, n / 120.0, signal, 1, .4, 0);
                    max = Math.Max(max, Difference(prev, next));
                    prev = next;
                }

                Assert(max <= 30, "smooth temporal " + name + " max delta " + max);
            }

            foreach (int rows in new[]
            {
                1,
                3,
                14,
                96
            })
                foreach (int cols in new[]
                {
                    1,
                    4,
                    28,
                    96
                })
                {
                    if (rows * cols > 1500)
                        continue;
                    var f = MatrixView.BuildFrame(rows, cols, signal, Colors.Red, Colors.Blue, 1, 1, 2, .8, "频谱", 0, false, false);
                    Assert(f.Length == rows * cols, "area size");
                }

            var left = MatrixView.BuildFrame(1, 96, signal, Colors.Red, Colors.Red, 1, 1, 0, 0, "频谱", 0, false, false);
            var right = MatrixView.BuildFrame(1, 96, signal, Colors.Red, Colors.Red, 1, 1, 0, 0, "频谱", 0, true, false);
            Assert(left.SequenceEqual(right.Reverse()), "horizontal reverse");
            var vertical = MatrixView.BuildFrame(96, 1, signal, Colors.Red, Colors.Red, 1, 1, 0, 0, "频谱", 0, false, false);
            Assert(left.SequenceEqual(vertical), "vertical strip scale");
            var black = MatrixView.BuildFrame(1, 96, signal, Colors.Red, Colors.Blue, 1, 0, 0, 0, "彩虹", 0, false, false);
            Assert(black.All(c => c == Colors.Black), "zero brightness");
            var colors = MatrixView.BuildFrame(4, 98, signal, Colors.Red, Colors.Blue, 1, 1, 0, 0, "频谱", 0, false, false);
            var flags = Enumerable.Repeat(true, colors.Length).ToArray();
            int read = 0;
            for (int n = 0; n < colors.Length; n += 15)
            {
                var p = AuroraDevice.FramePacket(2, n / 15, colors, flags, n);
                Assert(p[2] == 2 && p[3] == n / 15, "area packet index");
                for (int j = 0; j < 15 && n + j < colors.Length; j++)
                {
                    var c = colors[n + j];
                    Assert(p[4 + j * 4] == c.B && p[5 + j * 4] == c.G && p[6 + j * 4] == c.R && p[7 + j * 4] == 255, "area packet payload");
                    read++;
                }
            }

            Assert(read == 392, "complete packet coverage");
            var packet = new byte[64];
            for (int n = 0; n < colors.Length; n += 15)
            {
                AuroraDevice.FramePacket(2, n / 15, colors, null, n, packet);
                Assert(packet.SequenceEqual(AuroraDevice.FramePacket(2, n / 15, colors, flags, n)), "reused packet and tail padding");
            }

            Assert(packet.Skip(12).All(x => x == 0), "unused LEDs in last packet");
            // EchoRGB UI confirmed 5x15 + 1x12 + 4x98. These synthetic IDs test parsing, not physical IDs.
            var officialLayout = AuroraDevice.ParseAreas(new byte[] { 2, 8, 0, 3, 0, 0, 5, 15, 1, 0, 1, 12, 2, 0, 4, 98 });
            Assert(officialLayout[0].Size == 75 && officialLayout[1].Size == 12 && officialLayout[2].Size == 392, "observed zone dimensions");
            var soft = new AudioSnapshot(Enumerable.Repeat(.04, 28).ToArray(), .025, .04, false);
            var quietMatrix = MatrixView.BuildFrame(4, 98, soft, Colors.Red, Colors.Red, 1, 1, 0, 0, "频谱", 0, false, false);
            Assert(quietMatrix.Take(294).All(c => c == Colors.Black) && quietMatrix.Skip(294).Any(c => c.R > 0), "quiet spectrum leaves upper rows dark");
            var singleBand = new double[28];
            singleBand[4] = .95;
            var single = MatrixView.BuildFrame(4, 98, new AudioSnapshot(singleBand, .6, .5, true), Colors.Red, Colors.Blue, 1, 1, 0, 0, "频谱", 0, false, false, false, .35);
            Assert(single.Take(98).Any(c => c != Colors.Black) && single.Skip(294).Count(c => c != Colors.Black) < 10, "spectrum isolated band reaches top");
            Assert(MatrixView.BuildFrame(4, 98, AudioSnapshot.Silence, Colors.Red, Colors.Blue, 1, 1, 0, 0, "频谱", 0, false, false).All(c => c == Colors.Black), "silent matrix black");
            Assert(MatrixView.BuildFrame(1, 12, soft, Colors.Red, Colors.Blue, 1, 1, 0, 0, "频谱", 0, false, false).Length == 12, "12 LED strip");
            bool rejected = false;
            try
            {
                AuroraDevice.ParseAreas(new byte[] { 2, 8, 0, 2, 1, 0, 0, 28, 2, 0, 1, 96 });
            }
            catch
            {
                rejected = true;
            }

            Assert(rejected, "invalid geometry blocked");
            var envelope = new AudioEnvelope();
            var a = envelope.Advance(signal, .016);
            var b = envelope.Advance(signal, .016);
            var c0 = envelope.Advance(AudioSnapshot.Silence, .016);
            Assert(a.Level > 0 && b.Level > a.Level && c0.Level < b.Level && c0.Level > 0, "audio envelope");
            // Compare three synthetic, non-musical frequency inputs; no recordings or music are used.
            var low = Tone(90);
            var mid = Tone(1000);
            var high = Tone(8000);
            Assert(low.Bass > low.Mid && low.Bass > low.Treble, "low frequency separation");
            Assert(mid.Mid > mid.Bass && mid.Mid > mid.Treble, "mid frequency separation");
            Assert(high.Treble > high.Bass && high.Treble > high.Mid, "high frequency separation");
            var fast = new AudioEnvelope();
            var all = new AudioSnapshot(Enumerable.Repeat(.7, 28).ToArray(), .5, .7, false);
            var step = fast.Advance(all, .016);
            Assert(step.Bands[27] > step.Bands[0], "higher frequencies attack faster");
            var map = new[]
            {
                Colors.Red,
                Colors.Green,
                Colors.Blue,
                Colors.White,
                Colors.Gold,
                Colors.Magenta
            };
            Assert(PixelMapper.ToWire(map, 2, 3, 0).SequenceEqual(map), "row-major");
            Assert(PixelMapper.ToWire(map, 2, 3, 1).SequenceEqual(new[] { map[0], map[1], map[2], map[5], map[4], map[3] }), "row serpentine");
            for (int order = 0; order < 4; order++)
                Assert(PixelMapper.ToWire(map, 2, 3, order).Distinct().Count() == 6, "mapping bijection");
            var calibration = MatrixView.BuildFrame(14, 28, AudioSnapshot.Silence, Colors.Red, Colors.Blue, 1, 1, 0, 0, "位置校验", 0, false, false);
            Assert(calibration[0].R > 0 && calibration[27].G > 0 && calibration[13 * 28].B > 0 && calibration[391].R > 0, "calibration corners");
            var merged = AudioCaptureHub.Merge(new[] { low, high });
            Assert(merged.Bands.Zip(low.Bands, (x, y) => x >= y).All(x => x) && merged.Bands.Zip(high.Bands, (x, y) => x >= y).All(x => x), "multi-device frequency merge");
            var quiet = new AudioSnapshot(Enumerable.Repeat(.015, 28).ToArray(), .006, .015, false);
            var response = new AudioEnvelope();
            for (int i = 0; i < 80; i++)
                response.Advance(quiet, .016);
            var q = response.Advance(quiet, .016);
            Assert(q.Level > .005, "quiet track response");
            var fullSilent = EffectEngine.AtPoint("全频律动", Colors.Red, Colors.Red, Colors.Blue, .2, .5, 0, AudioSnapshot.Silence, 1, 0, 0);
            var fullMusic = MatrixView.BuildFrame(4, 98, signal, Colors.Red, Colors.Blue, 1, 1, 0, 0, "全频律动", 0, false, false);
            Assert(fullSilent == Colors.Black && fullMusic.Any(c => c != Colors.Black), "full-range reaction");
            Assert(EffectEngine.MusicModulation(Colors.Red, signal, 1, 0).R > EffectEngine.MusicModulation(Colors.Red, AudioSnapshot.Silence, 1, 0).R, "regular effect modulation");
            // Actual EchoRGB-reported geometry, with synthetic frequency data (no recorded music).
            var distinct = new System.Collections.Generic.HashSet<string>();
            foreach (var mode in EffectEngine.MusicPresets)
            {
                Assert(EffectEngine.IsAudio(mode), "music preset routed " + mode);
                var f = MatrixView.BuildFrame(4, 98, signal, Colors.Red, Colors.Blue, 1, 1, .5, .7, mode, 0, false, false);
                var quietFrame = MatrixView.BuildFrame(4, 98, soft, Colors.Red, Colors.Blue, 1, 1, .5, 0, mode, 0, false, false);
                Assert(f.Length == 392 && f.Distinct().Count() > 10, "matrix animation " + mode);
                for (int row = 0; row < 4; row++)
                {
                    Assert(f.Skip(row * 98).Take(98).Any(c => c != Colors.Black), "matrix row " + mode);
                    Assert(quietFrame.Skip(row * 98).Take(98).Any(c => c != Colors.Black), "quiet row " + mode);
                }

                Assert(!f.Take(98).SequenceEqual(f.Skip(98).Take(98)), "vertical variation " + mode);
                var silence = MatrixView.BuildFrame(4, 98, AudioSnapshot.Silence, Colors.Red, Colors.Blue, 1, 1, .5, 0, mode, 0, false, false);
                Assert(silence.All(c => c == Colors.Black), "silent " + mode);
                var strip = MatrixView.BuildFrame(1, 12, signal, Colors.Red, Colors.Blue, 1, 1, .5, .7, mode, 0, false, false);
                Assert(strip.Length == 12 && strip.Distinct().Count() > 2, "strip " + mode);
                var lowFrame = MatrixView.BuildFrame(4, 98, low, Colors.Red, Colors.Blue, 1, 1, .5, 0, mode, 0, false, false);
                var highFrame = MatrixView.BuildFrame(4, 98, high, Colors.Red, Colors.Blue, 1, 1, .5, 0, mode, 0, false, false);
                Assert(!lowFrame.SequenceEqual(highFrame), "frequency reaction " + mode);
                Assert(distinct.Add(String.Join(",", f.Select(c => c.ToString()))), "distinct pattern " + mode);
                var palette = MatrixView.BuildFrame(4, 98, signal, Colors.Lime, Colors.Gold, 1, 1, .5, .7, mode, 0, false, false);
                Assert(!f.SequenceEqual(palette), "custom palette " + mode);
                var muted = MatrixView.BuildFrame(4, 98, signal, Colors.Red, Colors.Blue, 1, 0, .5, .7, mode, 0, false, false);
                Assert(muted.All(c => c == Colors.Black), "brightness zero " + mode);
            }

            // Simulate the user's physical 30% visibility threshold (not measured by the HID protocol).
            var floor = .35;
            int cutoff = (int)Math.Ceiling(.30 * 255);
            Assert(ColorMath.VisibleLed(Colors.Black, floor) == Colors.Black && ColorMath.VisibleLed(Colors.Red, floor) == Colors.Red, "calibration black and maximum");
            Assert(ColorMath.VisibleLed(Color.FromRgb(40, 20, 0), 0) == Color.FromRgb(40, 20, 0), "zero calibration bypass");
            var corrected = ColorMath.VisibleLed(Color.FromRgb(40, 20, 0), floor);
            Assert(corrected.R >= cutoff && Math.Abs(corrected.R - 2 * corrected.G) <= 1 && corrected.B == 0, "hue-preserving correction");
            Assert(ColorMath.VisibleLed(Color.FromRgb(3, 2, 1), floor) == Colors.Black, "noise rejection");
            int lastPeak = 0;
            for (int n = 4; n <= 255; n++)
            {
                int peak = ColorMath.Peak(ColorMath.VisibleLed(Color.FromRgb((byte)n, 0, 0), floor));
                Assert(peak >= cutoff && peak >= lastPeak && peak <= 255, "LED calibration curve");
                lastPeak = peak;
            }

            foreach (var mode in EffectEngine.MusicPresets.Concat(new[] { "频谱", "鼓点", "全频律动" }))
            {
                var f = MatrixView.BuildFrame(4, 98, soft, Colors.Red, Colors.Blue, 1, 1, .5, 0, mode, 0, false, false, false, floor);
                Assert(f.Any(c => ColorMath.Peak(c) >= cutoff) && f.Any(c => c == Colors.Black), "lit and dark LEDs " + mode);
                var loud = new AudioSnapshot(Enumerable.Range(0, 28).Select(i => .12 + .46 * (.5 + .5 * Math.Sin(i * .65))).ToArray(), .42, .61, true, .2);
                int weakCount = 0, strongCount = 0;
                foreach (var signalFrame in new[]
                {
                    soft,
                    loud
                })
                {
                    for (int tick = 0; tick < 40; tick++)
                    {
                        double beat = signalFrame.Beat ? .8 : 0;
                        var frame = MatrixView.BuildFrame(4, 98, signalFrame, Color.FromRgb(255, 80, 110), Colors.DeepSkyBlue, 1, 1, tick * .1, beat, mode, 0, false, false, false, floor);
                        int lit = frame.Count(c => ColorMath.Peak(c) >= cutoff);
                        Assert(lit > 0 && lit < frame.Length, "matrix contrast " + mode);
                        if (signalFrame.Beat)
                            strongCount += lit;
                        else
                            weakCount += lit;
                    }

                    var keys = KeyboardModel.Build().Select(k => ColorMath.VisibleLed(EffectEngine.At(mode, k, Colors.Red, .5, signalFrame, 1, signalFrame.Beat ? .8 : 0), floor)).ToArray();
                    Assert(keys.Any(c => c == Colors.Black) && keys.Any(c => c != Colors.Black), "key contrast " + mode);
                }

                Assert(weakCount < strongCount, "expands on strong audio " + mode);
                Assert(f.All(c => ColorMath.Peak(c) == 0 || ColorMath.Peak(c) >= cutoff), "no subthreshold matrix pixel " + mode);
                var strip = MatrixView.BuildFrame(1, 12, soft, Colors.Red, Colors.Blue, 1, 1, .5, 0, mode, 0, false, false, false, floor);
                Assert(strip.Any(c => ColorMath.Peak(c) >= cutoff), "physical threshold strip " + mode);
                if (mode != "频谱")
                    Assert(strip.Any(c => c == Colors.Black), "strip background " + mode);
                Assert(MatrixView.BuildFrame(4, 98, AudioSnapshot.Silence, Colors.Red, Colors.Blue, 1, 1, .5, 0, mode, 0, false, false, false, floor).All(c => c == Colors.Black), "calibrated silence " + mode);
                Assert(MatrixView.BuildFrame(4, 98, soft, Colors.Red, Colors.Blue, 1, 0, .5, 0, mode, 0, false, false, false, floor).All(c => c == Colors.Black), "calibrated mute " + mode);
            }

            Assert(EffectEngine.MusicModulation(Colors.Red, AudioSnapshot.Silence, 1, 0) == Colors.Black, "silence without residual background");
            var exact = MatrixView.BuildFrame(4, 98, AudioSnapshot.Silence, Color.FromRgb(40, 20, 0), Colors.Black, 1, 1, 0, 0, "静态", 0, false, false, false, floor);
            Assert(exact.All(c => c == Color.FromRgb(40, 20, 0)), "static color unaffected");
            var verify = MatrixView.BuildFrame(4, 98, AudioSnapshot.Silence, Colors.Red, Colors.Blue, 1, 1, 0, 0, "位置校验", 0, false, false, false, floor);
            Assert(ColorMath.Peak(verify[0]) >= cutoff && ColorMath.Peak(verify[391]) >= cutoff, "visible location calibration");
            var cadence = new FrameCadence();
            Assert(cadence.MainReady(0) && cadence.AreaReady(0), "independent cadence");
            cadence.MainDone(.01, .01);
            Assert(!cadence.MainReady(.011) && cadence.AreaReady(.011), "cadence independence");
            cadence.Reset();
            Assert(cadence.MainReady(0), "cadence reset");
        }
    }
}
