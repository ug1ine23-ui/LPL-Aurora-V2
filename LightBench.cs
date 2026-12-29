using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Globalization;

namespace AuroraLite
{
    // A deterministic input for the same FFT, smoothing and frame path as playback audio.
    // These samples are only processed in memory, never sent to an audio device.
    internal sealed class BeatSource
    {
        readonly SpectrumAnalyzer fft = new SpectrumAnalyzer(48000);
        int pos;
        public AudioSnapshot Next()
        {
            AudioSnapshot result = null;
            for (int i = 0; i < 960; i++, pos++)
            {
                double t = pos / 48000.0, b = t % .5;
                double amp = (t < 1.5 ? .012 : t < 5.5 ? .128 : t < 8 ? .31 : 0);
                const double tau = 2 * Math.PI;
                double bass = .82 * Math.Exp(-b * 16) * Math.Sin(tau * (55 * b + 1.6 * (1 - Math.Exp(-b * 36))));
                double chord = .17 * Math.Sin(tau * 330 * t) + .13 * Math.Sin(tau * 495 * t) + .11 * Math.Sin(tau * 740 * t);
                double click = .26 * Math.Exp(-(t % .25) * 60) * (Math.Sin(tau * 4200 * t) + .6 * Math.Sin(tau * 7200 * t));
                var val = fft.Push(amp * (bass + chord + click));
                if (val != null)
                    result = val;
            }

            return result ?? AudioSnapshot.Silence;
        }
    }

    internal static class LightBench
    {
        public static void Run(string path)
        {
            var metrics = new List<string>
            {
                "mode,quiet_mean,hit_mean,tail_mean,contrast,loud_mean,full_frames,last_lit,beats"
            };
            var generator = new BeatSource();
            var signals = Enumerable.Range(0, 500).Select(i => generator.Next()).ToArray();
            foreach (string name in EffectEngine.MusicPresets)
            {
                var env = new AudioEnvelope();
                double pulse = 0, tm = 0;
                var means = new double[500];
                int full = 0, last = 0, beats = 0;
                for (int i = 0; i < 500; i++)
                {
                    var raw = signals[i];
                    var a = env.Advance(raw, .02);
                    if (raw.Beat)
                    {
                        pulse = 1;
                        beats++;
                    }
                    else
                        pulse *= Math.Exp(-.14);
                    tm += .02 * 1.13 * (.65 + .85 * ColorMath.Clamp(a.Level * .5 + a.Bass * .35 + a.Treble * .15));
                    var f = MatrixView.BuildFrame(4, 98, a, Color.FromRgb(255, 80, 110), Colors.DeepSkyBlue, 1, 1, tm, pulse, name, 0, false, false, false, .35);
                    if (f.Length != 392 || f.Any(c => ColorMath.Peak(c) > 0 && ColorMath.Peak(c) < 88))
                        throw new Exception("invalid matrix " + name);
                    int n = f.Count(c => ColorMath.Peak(c) > 0);
                    if (n == 392)
                        full++;
                    if (n > 0)
                        last = i;
                    means[i] = f.Average(c => ColorMath.Peak(c) / 255.0);
                }

                var idx = Enumerable.Range(100, 175);
                double hit = idx.Where(i => i % 25 >= 3 && i % 25 <= 8).Average(i => means[i]);
                double tail = idx.Where(i => i % 25 >= 19 && i % 25 <= 24).Average(i => means[i]);
                metrics.Add(string.Format(CultureInfo.InvariantCulture, "{0},{1:F4},{2:F4},{3:F4},{4:F4},{5:F4},{6},{7},{8}", name, means.Skip(25).Take(50).Average(), hit, tail, hit - tail, means.Skip(300).Take(100).Average(), full, last, beats));
                if (full > 0 || last >= 490 || last < 370)
                    throw new Exception("response bounds " + name);
            }

            System.IO.File.WriteAllLines(path, metrics, System.Text.Encoding.UTF8);
        }
    }
}
