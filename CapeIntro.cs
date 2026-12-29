using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AuroraLite
{
    // A short, dismissible title. There is no global composition/rendering handler.
    internal sealed class CapeIntro : FrameworkElement
    {
        public const double DurationMs = 860;
        public static readonly DependencyProperty TimeProperty = DependencyProperty.Register("Time", typeof(double), typeof(CapeIntro), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly FrameworkElement destination;
        readonly Brush face = new LinearGradientBrush(Colors.White, Color.FromRgb(164, 171, 184), 80);
        readonly Brush edge = new SolidColorBrush(Color.FromRgb(196, 14, 34));
        readonly Geometry mark = Geometry.Parse("M0 100L32 0H54L80 51 106 0H128L160 100H134L114 39 86 94H74L46 39 26 100Z");
        public CapeIntro(FrameworkElement target)
        {
            destination = target;
            ClipToBounds = true;
            face.Freeze();
            edge.Freeze();
            mark.Freeze();
        }

        public void Play(Action finish)
        {
            var clock = new DoubleAnimation(0, DurationMs, TimeSpan.FromMilliseconds(DurationMs));
            clock.Completed += (s, e) => finish();
            BeginAnimation(TimeProperty, clock);
        }

        static double Ease(double f)
        {
            f = ColorMath.Clamp(f);
            return f * f * (3 - 2 * f);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, t = (double)GetValue(TimeProperty);
            if (w <= 0 || h <= 0)
                return;
            var target = destination.TranslatePoint(new Point(destination.ActualWidth / 2, destination.ActualHeight / 2), this);
            double fly = Ease((t - 552) / 308), settle = Ease(t / 370), show = Ease((t - 168) / 193);
            double x = w * .5 + (target.X - w * .5) * fly, y = h * .46 + (target.Y - h * .46) * fly;
            dc.PushOpacity(1 - Ease((t - 565) / 240));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(6, 6, 8)), null, new Rect(0, 0, w, h));
            dc.PushOpacity(show * (1 - Ease((t - 500) / 115)));
            dc.PushTransform(new TranslateTransform(w * .5 - 181.75, h * .46 + 99 + (1 - show) * 20));
            dc.DrawGeometry(face, null, Brand.Wordmark);
            dc.Pop();
            dc.Pop();
            dc.Pop();
            double size = (1 - fly) * (1.17 + .76 * (1 - settle)) + fly * destination.ActualWidth / 174;
            dc.PushTransform(new TranslateTransform(x, y));
            dc.PushTransform(new ScaleTransform(size, size));
            dc.PushTransform(new TranslateTransform(-80, -50));
            dc.PushTransform(new TranslateTransform(0, 5 + 21 * (1 - settle)));
            dc.DrawGeometry(edge, null, mark);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(0, -25 * (1 - settle)));
            dc.DrawGeometry(face, null, mark);
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}
