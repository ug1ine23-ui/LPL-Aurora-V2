using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuroraLite
{
    // All values are thousandths of a millimetre, like KeyProtocol. This control
    // edits a draft text field only. It never opens the device or sends a report.
    internal sealed class TravelDial : FrameworkElement
    {
        internal Action<int> Edit;
        internal int Value = -1, Minimum = 1, Maximum = 3400;
        internal string Label = "";
        internal Brush Accent;
        BitmapSource dial;
        bool dragging;
        internal bool LoadedFace
        {
            get
            {
                return dial != null;
            }
        }

        internal void Release()
        {
            if (IsMouseCaptured)
                ReleaseMouseCapture();
            dragging = false;
            if (dial != null)
            {
                dial = null;
                InvalidateVisual();
            }
        }

        internal void Load()
        {
            if (dial != null)
                return;
            using (var stream = typeof(TravelDial).Assembly.GetManifestResourceStream("Mantello.Dial.png"))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                dial = image;
            }

            InvalidateVisual();
        }

        internal TravelDial()
        {
            Cursor = Cursors.Hand;
            Focusable = true;
            ToolTip = "拖动刻度调整数值。方向键微调，按住 Shift 以 0.001 mm 为步长。";
            System.Windows.Automation.AutomationProperties.SetName(this, "触发行程调节旋钮");
        }

        internal void Step(int direction, bool fine)
        {
            int step = fine ? 1 : 10;
            Change((Value < 0 ? Minimum : Value) + direction * step);
        }

        void Change(int value)
        {
            if (Edit != null && IsEnabled)
                Edit(Math.Max(Minimum, Math.Min(Maximum, value)));
        }

        internal void FromPoint(Point p)
        {
            double dx = p.X - ActualWidth / 2, dy = p.Y - ActualHeight / 2;
            if (dx * dx + dy * dy < 64)
                return;
            double angle = Math.Atan2(dx, -dy) * 180 / Math.PI;
            if (Math.Abs(angle) > 143)
                return;
            double f = Math.Max(0, Math.Min(1, (angle + 135) / 270));
            int value = (int)Math.Round(f * Maximum / 10) * 10;
            if (f > .999)
                value = Maximum;
            Change(value);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            Focus();
            dragging = CaptureMouse();
            FromPoint(e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging && IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                FromPoint(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (dragging)
            {
                dragging = false;
                ReleaseMouseCapture();
                e.Handled = true;
            }
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            dragging = false;
            base.OnLostMouseCapture(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            bool fine = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            switch (e.Key)
            {
                case Key.Up:
                case Key.Right:
                    Step(1, fine);
                    break;
                case Key.Down:
                case Key.Left:
                    Step(-1, fine);
                    break;
                case Key.Home:
                    Change(Minimum);
                    break;
                case Key.End:
                    Change(Maximum);
                    break;
                default:
                    base.OnKeyDown(e);
                    return;
            }

            e.Handled = true;
        }

        static Point At(double a, double r)
        {
            a *= Math.PI / 180;
            return new Point(128 + r * Math.Sin(a), 128 - r * Math.Cos(a));
        }

        void Center(DrawingContext dc, string title, double y, double size, Brush ink, bool bold)
        {
            var font = new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal);
            var text = new FormattedText(title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(128 - text.Width / 2, y - text.Height / 2));
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (dial == null)
                return;
            double side = Math.Min(ActualHeight, ActualWidth);
            dc.PushTransform(new TranslateTransform((ActualWidth - side) / 2, (ActualHeight - side) / 2));
            dc.PushTransform(new ScaleTransform(side / 256, side / 256));
            dc.DrawImage(dial, new Rect(0, 0, 256, 256));
            var ink = Accent ?? Brushes.Crimson;
            bool valid = Value >= Minimum && Value <= Maximum;
            if (valid)
            {
                double f = (double)Value / Maximum, angle = -135 + 270 * f;
                if (f > 0)
                {
                    var arc = new StreamGeometry();
                    using (var g = arc.Open())
                    {
                        g.BeginFigure(At(-135, 96), false, false);
                        g.ArcTo(At(angle, 96), new Size(96, 96), 0, f > 2.0 / 3, SweepDirection.Clockwise, true, false);
                    }

                    arc.Freeze();
                    dc.DrawGeometry(null, new Pen(ink, 3.6), arc);
                }

                dc.DrawLine(new Pen(ink, 4.3), At(angle, 86), At(angle, 116));
                dc.DrawLine(new Pen(Brushes.White, 1.7), At(angle, 89), At(angle, 116));
                dc.DrawEllipse(Brushes.White, null, At(angle, 84), 3.0, 3.0);
            }

            Center(dc, Label, 85, 15, Brushes.Gainsboro, true);
            Center(dc, valid ? (Value / 1000m).ToString("0.000", CultureInfo.InvariantCulture) : "—", 127, 38, Brushes.White, true);
            Center(dc, valid ? "mm" : IsEnabled ? "检查数值" : "未读取", 163, 14, valid ? Brushes.LightGray : Brushes.Salmon, false);
            if (IsKeyboardFocused)
                dc.DrawEllipse(null, new Pen(ink, 1.6), new Point(128, 128), 126, 126);
            dc.Pop();
            dc.Pop();
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            InvalidateVisual();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            InvalidateVisual();
        }
    }
}
