using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AuroraLite
{
    // 渲染和命中共用同一个格距与原点。WPF 鼠标坐标本身是 DIP，不要再乘屏幕缩放。
    internal struct StripLayout
    {
        readonly int rows, cols;
        readonly double left, top, step;

        internal StripLayout(int rows, int cols, Size bounds)
        {
            this.rows = rows;
            this.cols = cols;
            step = Math.Max(0, Math.Min(44, Math.Min(bounds.Width / cols, bounds.Height / rows)));
            left = (bounds.Width - cols * step) / 2;
            top = (bounds.Height - rows * step) / 2;
        }

        internal Rect Cell(int index)
        {
            return new Rect(left + index % cols * step, top + index / cols * step, step, step);
        }

        internal int Hit(Point position)
        {
            double x = position.X - left;
            double y = position.Y - top;
            if (step <= 0 || x < 0 || y < 0 || x >= cols * step || y >= rows * step)
                return -1;

            int col = (int)(x / step), row = (int)(y / step);
            return col < cols && row < rows ? row * cols + col : -1;
        }
    }

    internal sealed class StripGrid : FrameworkElement
    {
        static readonly Brush Off = new SolidColorBrush(Color.FromRgb(47, 52, 64));
        static readonly Pen Outline = new Pen(Brushes.White, 1.3);
        StripArt art;
        bool mirror, flip, writing, remembered;
        int hover = -1, last = -1;
        Color stroke;
        MouseButton button;

        public Color Ink;
        public Action Edited;
        public Action<int> Pointed;

        public StripArt Art
        {
            get { return art; }
            set
            {
                if (art == value) return;
                CancelStroke();
                art = value;
                InvalidateVisual();
            }
        }

        internal StripLayout Layout
        {
            get { return new StripLayout(Art.Rows, Art.Cols, RenderSize); }
        }

        // 静态手绘区与用户看到的灯条方向相同。写入时把显示坐标反算到原始画布。
        // 播放动画时，下方保留未移动的源画布，避免追着移动的图案编辑。
        internal void SetOrientation(bool reversed, bool flipped)
        {
            if (mirror == reversed && flip == flipped) return;
            CancelStroke();
            mirror = reversed;
            flip = flipped;
            InvalidateVisual();
        }

        int SourceIndex(int index)
        {
            int row = index / Art.Cols, col = index % Art.Cols;
            if (mirror) col = Art.Cols - 1 - col;
            if (flip) row = Art.Rows - 1 - row;
            return row * Art.Cols + col;
        }

        void Hover(int index)
        {
            if (hover == index) return;
            hover = index;
            if (Pointed != null) Pointed(index);
            InvalidateVisual();
        }

        void Paint(int index)
        {
            int source = SourceIndex(index);
            if (Art.Pixels[source] == stroke) return;
            if (!remembered)
            {
                Art.Remember();
                remembered = true;
            }
            Art.Pixels[source] = stroke;
        }

        internal bool StartStroke(Point point, bool erase)
        {
            if (Art == null || Art.IsText || writing) return false;
            int index = Layout.Hit(point);
            if (index < 0) return false;
            writing = true;
            remembered = false;
            stroke = erase ? Colors.Black : Ink;
            last = index;
            Hover(index);
            Paint(index);
            NotifyEdit();
            return true;
        }

        internal void ContinueStroke(Point point)
        {
            if (Art == null) return;
            int index = Layout.Hit(point);
            Hover(index);
            if (!writing || index == last) return;
            if (index >= 0)
            {
                // 快拖时补齐同一笔经过的格子。离开画布再进入时从新位置落笔，不跨空白连线。
                if (last < 0)
                    Paint(index);
                else
                {
                    int cols = Art.Cols;
                    int x = last % cols, y = last / cols;
                    int dx = index % cols - x, dy = index / cols - y;
                    int steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    for (int i = 1; i <= steps; i++)
                    {
                        int row = y + (int)Math.Round((double)dy * i / steps);
                        int col = x + (int)Math.Round((double)dx * i / steps);
                        Paint(row * cols + col);
                    }
                }
                NotifyEdit();
            }
            last = index;
        }

        void NotifyEdit()
        {
            InvalidateVisual();
            if (Edited != null) Edited();
        }

        internal void EndStroke()
        {
            writing = false;
            last = -1;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        internal void CancelStroke()
        {
            EndStroke();
            Hover(-1);
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (writing || (e.ChangedButton != MouseButton.Left && e.ChangedButton != MouseButton.Right))
                return;
            var point = e.GetPosition(this);
            if (Art == null || Art.IsText || Layout.Hit(point) < 0 || !CaptureMouse()) return;
            button = e.ChangedButton;
            if (!StartStroke(point, button == MouseButton.Right))
                ReleaseMouseCapture();
            else
                e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            ContinueStroke(e.GetPosition(this));
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (!writing || e.ChangedButton != button) return;
            EndStroke();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            writing = false;
            last = -1;
            base.OnLostMouseCapture(e);
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            last = -1;
            Hover(-1);
            base.OnMouseLeave(e);
        }

        // 未点亮的格子只画低对比度底色。悬停只描边，不点亮相邻灯位。
        protected override void OnRender(DrawingContext dc)
        {
            if (Art == null || ActualWidth <= 0 || ActualHeight <= 0) return;
            var layout = Layout;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            Color previous = Colors.Black;
            Brush brush = Off;
            for (int i = 0; i < Art.Pixels.Length; i++)
            {
                Color color = Art.Pixels[SourceIndex(i)];
                if (color != previous)
                {
                    brush = color == Colors.Black ? Off : new SolidColorBrush(color);
                    previous = color;
                }
                Rect r = layout.Cell(i);
                double gap = Math.Min(2, r.Width * .11);
                r.Inflate(-gap, -gap);
                double radius = Math.Min(3.5, r.Width * .25);
                dc.DrawRoundedRectangle(brush, i == hover ? Outline : null, r, radius, radius);
            }
        }
    }
}

