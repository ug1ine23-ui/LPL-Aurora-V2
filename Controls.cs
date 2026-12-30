using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace AuroraLite
{
    // 共用控件工厂。样式和控件模板在 Theme.xaml，业务操作由各页面绑定。
    internal sealed partial class MainWindow
    {
        void InstallTheme()
        {
            Resources["ControlInk"] = inkMain.Clone();
            Resources["ControlFace"] = B(Tone("202732"));
            Resources["ItemHover"] = B(Tone("354052"));
            Resources["AuroraAccent"] = ActionFill.Clone();
            Resources["AuroraSelection"] = ActiveFill.Clone();
            // 主题随 EXE 一起发布。动态颜色仍挂在窗口资源上，用户切换主题时可以单独替换。
            using (var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("Mantello.Theme.xaml"))
            {
                if (stream == null)
                    throw new InvalidOperationException("缺少 Theme.xaml 主题资源。");
                var theme = (ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
                Resources.MergedDictionaries.Add(theme);
                buttonSkin = (ControlTemplate)theme["MantelloButton"];
            }
        }

        static SolidColorBrush B(Color c)
        {
            return new SolidColorBrush(c);
        }

        static Thickness T(double x)
        {
            return new Thickness(x);
        }

        static TextBlock Text(string s, double size = 13, bool bold = false, Color? c = null)
        {
            return new TextBlock
            {
                Text = s,
                Foreground = c == null || c == TextColor ? inkMain : c == SubColor ? inkSub : B(c.Value),
                FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        static TextBlock Sub(string s)
        {
            return Text(s, 12, false, SubColor);
        }

        static StackPanel Stack()
        {
            return new StackPanel();
        }

        static StackPanel Row()
        {
            return new StackPanel
            {
                Orientation = Orientation.Horizontal
            };
        }

        static Border Card(UIElement child)
        {
            return Glass(child, false);
        }

        static readonly Color buttonInk = Tone("110F19");
        static Color buttonText { get { return Tone("EEEAF0FF"); } }
        static readonly Brush buttonGlass = Wash(90, "F02F3035", "F01D1E22").Clone();
        static readonly Brush buttonEdge = Wash(90, "537F848E", "35555962");
        static ControlTemplate buttonSkin;
        static Button Button(string text, Action action, bool primary = false)
        {
            var b = new Button
            {
                Content = text,
                Padding = new Thickness(13, 8, 13, 8),
                Margin = new Thickness(0, 0, 8, 8),
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = primary ? B(buttonInk) : inkButton,
                Background = primary ? ActionFill : buttonGlass,
                BorderThickness = T(1),
                BorderBrush = primary ? ThemeEdge : buttonEdge,
                Cursor = Cursors.Hand,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Template = buttonSkin,
                RenderTransformOrigin = new Point(.5, .5)
            };
            b.Click += (s, e) =>
            {
                var win = Window.GetWindow(b) as MainWindow;
                if (win != null && SystemParameters.ClientAreaAnimation)
                    win.Feedback();
                action();
            };
            return b;
        }

        static TextBox Input(string text, int width = 100)
        {
            return new TextBox
            {
                Text = text,
                Width = width,
                MinHeight = 32,
                Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(0, 5, 10, 7),
                Foreground = inkMain,
                Background = paper,
                BorderBrush = B(LineColor),
                CaretBrush = B(AccentColor),
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        static Slider Slider(double min, double max, double value)
        {
            return new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = value,
                IsMoveToPointEnabled = true,
                Foreground = B(AccentColor),
                Margin = new Thickness(0, 10, 0, 10)
            };
        }

        static void Add(StackPanel panel, UIElement element, double gap = 0)
        {
            if (gap > 0 && element is FrameworkElement)
                ((FrameworkElement)element).Margin = new Thickness(0, 0, 0, gap);
            panel.Children.Add(element);
        }

        static Grid Columns(double a, double b)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(a, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(b, GridUnitType.Star) });
            return g;
        }

        ScrollViewer Scroll(UIElement e)
        {
            return new ScrollViewer
            {
                Content = e,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly
            };
        }
    }
}

