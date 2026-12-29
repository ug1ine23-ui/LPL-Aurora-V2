using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace AuroraLite
{
    // No capture, task or timer is created here. The existing preview passes us
    // exactly the five bins used by the five-band lighting effect.
    internal sealed class MusicMeter : FrameworkElement
    {
        const int Steps = 16;
        readonly int[] bars = new int[5];
        readonly FormattedText[] words = new FormattedText[5];
        readonly Brush dim, lit;
        double next, dpi;
        internal int Band(int i)
        {
            return bars[i];
        }

        internal MusicMeter(Brush accent)
        {
            IsHitTestVisible = false;
            Height = 114;
            lit = accent;
            dim = new SolidColorBrush(Color.FromArgb(30, 195, 199, 207));
            dim.Freeze();
        }

        internal void Clear()
        {
            next = 0;
            Update(0, AudioSnapshot.Silence, 1, false);
        }

        internal void Update(double now, AudioSnapshot a, double gain, bool listening)
        {
            if (listening && now < next)
                return;
            next = listening ? now + .04 : 0;
            bool dirty = false;
            for (int i = 0; i < 5; i++)
            {
                double raw = listening ? AudioSnapshot.Group(a.Bands, i * a.Bands.Length / 5, (i + 1) * a.Bands.Length / 5) : 0;
                int step = (int)Math.Round(Steps * Math.Sqrt(ColorMath.Clamp(raw * gain * (1 + a.Impact * .65))));
                if (bars[i] != step)
                {
                    bars[i] = step;
                    dirty = true;
                }
            }

            if (dirty)
                InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double scale = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (scale != dpi)
            {
                string[] labels =
                {
                    "低频",
                    "中低频",
                    "中频",
                    "中高频",
                    "高频"
                };
                for (int i = 0; i < 5; i++)
                    words[i] = new FormattedText(labels[i], CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Microsoft YaHei UI"), 12, Brushes.Gainsboro, scale);
                dpi = scale;
            }

            double width = ActualWidth / 5, high = ActualHeight - 24;
            if (width < 5 || high < Steps)
                return;
            double pitch = high / Steps;
            for (int i = 0; i < 5; i++)
            {
                var word = words[i];
                double center = (i + .5) * width;
                dc.DrawText(word, new Point(center - word.Width / 2, high + 6));
                for (int j = 0; j < Steps; j++)
                {
                    var paint = j >= bars[i] ? dim : j == bars[i] - 1 ? Brushes.WhiteSmoke : lit;
                    dc.DrawRoundedRectangle(paint, null, new Rect(center - .402 * width, high - (j + 1) * pitch, width * .804, pitch * .62), 1.4, 1.4);
                }
            }
        }
    }
}
