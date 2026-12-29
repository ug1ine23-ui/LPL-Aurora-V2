using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // 整个工作室只有一块编辑画布。静态时直接编辑预览，播放动画时移到下方，
        // 上方显示实际输出帧。这样每个位置既有固定的编辑坐标，也能预览滚动效果。
        Border stripDisplay;
        Decorator movingCanvas;
        ScrollViewer stripZoom;
        Button editStill;
        TextBlock positionLabel;
        TextBlock stripTitle;
        int lastPoint = -1;

        void BuildDrawingSurface(StackPanel display)
        {
            var header = new WrapPanel();
            header.Children.Add(new Border { Width = 3, Height = 15, Background = ActionFill, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 10, 0) });
            stripTitle = Text("点灯手绘", 17, true);
            header.Children.Add(WithGuide(stripTitle, "怎么逐格点亮？",
                "点「清空重画」从全黑开始。左键点亮，按住拖动连画，右键擦除。清空和每一笔都能撤销。\n\n" +
                "下灯条从左到右 98 列、从上到下 4 排。背后灯条有 12 个控制点。点数按画布中非黑色的格子计算。"));
            playSummary = Sub("");
            playSummary.Margin = new Thickness(12, 0, 16, 0);
            header.Children.Add(playSummary);
            positionLabel = Text("", 12, true);
            positionLabel.Width = 126;
            positionLabel.Foreground = ThemeLight;
            header.Children.Add(positionLabel);
            editStill = Button("返回手绘", EditStill);
            header.Children.Add(editStill);
            var blank = Button("清空重画", BeginBlank);
            blank.ToolTip = "只清空当前灯条，保留画笔颜色。可撤销。";
            header.Children.Add(blank);
            header.Children.Add(Button("撤销", UndoDrawing));
            magnify = new CheckBox { Content = "放大画布", Foreground = B(TextColor), Margin = new Thickness(6, 4, 0, 4) };
            magnify.Checked += (s, e) => ResizeGrid();
            magnify.Unchecked += (s, e) => ResizeGrid();
            header.Children.Add(magnify);
            display.Children.Add(header);

            pixelGrid.Edited = OnPixelsChanged;
            pixelGrid.Pointed = ShowPosition;
            pixelGrid.Height = 78;
            stripZoom = new ScrollViewer
            {
                Content = new Border { Padding = new Thickness(10, 0, 10, 0), Child = pixelGrid },
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            stripDisplay = new Border
            {
                Background = B(Color.FromRgb(10, 12, 20)),
                BorderBrush = B(LineColor),
                BorderThickness = T(1),
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(0, 0, 0, 8)
            };
            display.Children.Add(stripDisplay);
            movingCanvas = new Decorator();
            stripFlip.Checked += OnDirectionChanged;
            stripFlip.Unchecked += OnDirectionChanged;
            stripReverse.Checked += OnDirectionChanged;
            stripReverse.Unchecked += OnDirectionChanged;
        }

        void OnDirectionChanged(object sender, RoutedEventArgs args)
        {
            UpdateOrientation();
            PreviewArt();
        }

        void UpdateOrientation()
        {
            bool still = CurrentArt.Motion == 0;
            pixelGrid.SetOrientation(still && stripReverse.IsChecked == true, still && stripFlip.IsChecked == true);
        }

        void ShowDrawingSurface()
        {
            bool still = CurrentArt.Motion == 0;
            if (still && stripDisplay.Child != stripZoom)
            {
                movingCanvas.Child = null;
                stripDisplay.Child = stripZoom;
            }
            else if (!still && stripDisplay.Child != artPreview)
            {
                stripDisplay.Child = artPreview;
                movingCanvas.Child = stripZoom;
            }

            stripTitle.Text = still ? "点灯手绘" : "灯条预览";
            editStill.Visibility = still ? Visibility.Collapsed : Visibility.Visible;
            magnify.Visibility = CurrentArt.Rows == 4 && !CurrentArt.IsText ? Visibility.Visible : Visibility.Collapsed;
            movingCanvas.Visibility = still ? Visibility.Collapsed : Visibility.Visible;
            UpdateOrientation();
            ShowPosition(-1);
            UpdateDrawingCount();
        }

        void ShowPosition(int index)
        {
            if (index >= 0) lastPoint = index;
            if (lastPoint < 0 || lastPoint >= CurrentArt.Pixels.Length)
            {
                positionLabel.Text = "";
                return;
            }
            int cols = CurrentArt.Cols;
            positionLabel.Text = CurrentArt.Rows == 1
                ? "第 " + (lastPoint + 1) + " 个控制点"
                : "第 " + (lastPoint / cols + 1) + " 排  第 " + (lastPoint % cols + 1) + " 列";
        }

        void UpdateDrawingCount()
        {
            var art = CurrentArt;
            if (art.Motion != 0) return;
            int lit = 0;
            foreach (var color in art.Pixels)
                if (ColorMath.Peak(color) > 0) lit++;
            string shape = art.Rows == 1 ? "背后控制点" : art.Rows + " 排 × " + art.Cols + " 列";
            playSummary.Text = shape + "   ·   已画 " + lit + " / " + art.Pixels.Length;
        }

        void UseDrawingInk()
        {
            brushOnly.IsChecked = true;
            CurrentArt.BrushOnly = true;
            if (ColorMath.Peak(CurrentArt.Ink) == 0)
                CurrentArt.Ink = Color.FromRgb(255, 34, 52);
            pixelGrid.Ink = CurrentArt.Ink;
            canvasNote.Text = "左键点亮，按住连画，右键擦除";
            ShowZones();
        }

        void EditStill()
        {
            ChangeMotion(0);
            UseDrawingInk();
        }

        void BeginBlank()
        {
            pixelGrid.CancelStroke();
            var art = CurrentArt;
            if (art.Motion != 0 || art.Pixels.Any(c => ColorMath.Peak(c) > 0))
                art.RememberCanvas();
            for (int i = 0; i < art.Pixels.Length; i++) art.Pixels[i] = Colors.Black;
            lastPoint = -1;
            EditStill();
            pixelGrid.InvalidateVisual();
            RefreshDrawing();
        }

        void UndoDrawing()
        {
            pixelGrid.CancelStroke();
            CurrentArt.Undo();
            RefreshArt();
        }

        void OnPixelsChanged()
        {
            // 点亮后改色默认只选画笔，避免把整条已画好的像素一起染色。
            if (brushOnly.IsChecked != true)
            {
                brushOnly.IsChecked = true;
                ShowZones(false);
            }
            CurrentArt.BrushOnly = true;
            RefreshDrawing();
        }

        void RefreshDrawing()
        {
            UpdateDrawingCount();
            PreviewArt();
            labNext = 0;
            modelDirty = true;
        }
    }
}
