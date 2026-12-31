using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Reflection;

[assembly: AssemblyTitle("MANTELLO")]
[assembly: AssemblyProduct("MANTELLO")]
[assembly: AssemblyVersion("1.0.12.0")]
[assembly: AssemblyFileVersion("1.0.12.0")]
[assembly: AssemblyInformationalVersion("1.0.12")]
namespace AuroraLite
{
    // 同一个图标资源用于侧栏、窗口和托盘 / One asset for every display scale.
    internal static class Brand
    {
        public const string Version = "1.0.12";
        public static readonly BitmapSource Cape;
        public static readonly BitmapSource Small;
        public static readonly Geometry Wordmark;
        public static readonly System.Drawing.Icon TrayIcon;
        static Brand()
        {
            using (var stream = typeof(Brand).Assembly.GetManifestResourceStream("AuroraLite.Cape"))
            {
                var frames = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames;
                Cape = frames.OrderByDescending(f => f.PixelWidth).First();
                Small = frames.First(f => f.PixelWidth == 64);
                Cape.Freeze();
                Small.Freeze();
                stream.Position = 0;
                using (var icon = new System.Drawing.Icon(stream, 32, 32))
                    TrayIcon = (System.Drawing.Icon)icon.Clone();
            }

            // Monogram and wordmark share the proportions of the title sequence.
            Wordmark = Geometry.Parse("M0 38V0H7L23 27.5 39 0H46V38H39.4V11.6L24.5 36H21.5L6.6 11.6V38Z " + "M55 38L73 0H80L98 38H90.3L86.5 30H66.5L62.7 38Z M69.3 24.4H83.7L76.5 8Z " + "M107 38V0H113.5L138 27.3V0H145V38H139L114 10.7V38Z " + "M154 0H191V6H176V38H169V6H154Z M200 0H232V6H207V16H229V22H207V32H232V38H200Z " + "M241 0H248V32H272V38H241Z M281 0H288V32H312V38H281Z " + "M342 39A21.5 20 0 1 0 342 -1A21.5 20 0 1 0 342 39Z M342 32.5A14.4 13.5 0 1 1 342 5.5A14.4 13.5 0 1 1 342 32.5Z");
            Wordmark.Freeze();
        }
    }

    internal sealed partial class MainWindow
    {
        Image railCape;
        CapeIntro intro;
        FrameworkElement BrandHeader()
        {
            var header = Row();
            header.Background = Brushes.Transparent;
            header.Margin = new Thickness(19, 20, 10, 20);
            header.Cursor = Cursors.Hand;
            header.ToolTip = "重播开场动画";
            railCape = new Image
            {
                Source = Brand.Small,
                Width = 45,
                Height = 45,
                Margin = new Thickness(0, 0, 10, 0)
            };
            RenderOptions.SetBitmapScalingMode(railCape, BitmapScalingMode.HighQuality);
            header.Children.Add(railCape);
            var label = Stack();
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Children.Add(new System.Windows.Shapes.Path { Data = Brand.Wordmark, Fill = inkMain, Stretch = Stretch.Uniform, Width = 121, Height = 15 });
            var version = Row();
            version.Margin = new Thickness(0, 5, 0, 0);
            var line = Text("键盘控制", 11, true);
            line.Foreground = ThemeLight;
            version.Children.Add(line);
            version.Children.Add(Text("    " + Brand.Version + "  测试版", 10, false, SubColor));
            label.Children.Add(version);
            header.Children.Add(label);
            header.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                PlayIntro();
            };
            return header;
        }

        readonly System.Collections.Generic.Dictionary<string, Border> navMarkers = new System.Collections.Generic.Dictionary<string, Border>();
        void AddNavigation(StackPanel menu, string name, string path, string description = null)
        {
            var b = Button(name, () =>
            {
                if (name == ArtMode)
                    OpenRailColor(0);
                else
                    Navigate(name);
            });
            var row = Row();
            var marker = new Border
            {
                Background = ActionFill,
                Width = 3,
                Height = 18,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 0, 13, 0)
            };
            navMarkers[name] = marker;
            row.Children.Add(marker);
            var icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(path),
                StrokeThickness = 1.55,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 13, 0)
            };
            icon.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
            row.Children.Add(icon);
            var labels = Stack();
            labels.VerticalAlignment = VerticalAlignment.Center;
            var title = new TextBlock
            {
                Text = MenuName(name),
                FontSize = description == null ? 14 : 15
            };
            labels.Children.Add(title);
            if (description != null)
            {
                title.FontWeight = FontWeights.SemiBold;
                var note = Text(description, 12, false, SubColor);
                note.Margin = new Thickness(0, 2, 0, 0);
                labels.Children.Add(note);
                b.Tag = note;
                icon.Width = icon.Height = 20;
            }

            row.Children.Add(labels);
            b.Content = row;
            System.Windows.Automation.AutomationProperties.SetName(b, MenuName(name));
            if (name == ArtMode)
                b.ToolTip = "调整主色、副色、单键和前后灯条";
            if (name == "音乐与点阵")
                b.ToolTip = "选择跟随音乐的灯光，点试听后才会采集声音";
            b.HorizontalContentAlignment = HorizontalAlignment.Left;
            b.Padding = new Thickness(0, 6, 6, 6);
            b.Margin = new Thickness(0, 0, 0, 4);
            b.MinHeight = 42;
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            nav[name] = b;
            menu.Children.Add(b);
        }

        void StartStudio(object sender, RoutedEventArgs e)
        {
            Loaded -= StartStudio;
            LoadAppearance();
            StartSession();
            // The v6 preset flag stores only the two strip editors. Restore
            // their artwork, then present the keyboard colour controls on launch.
            if (currentPage == ArtMode && zone != Zone.Main)
                OpenRailColor(0);
            if (!RestoreMode())
            {
                ShowBoards(true);
                return;
            }
            if (SystemParameters.ClientAreaAnimation)
                PlayIntro();
            Run(ConnectOnOpen);
        }

        void PlayIntro(bool animate = true)
        {
            if (intro != null || closing)
                return;
            var root = (Grid)Content;
            intro = new CapeIntro(railCape);
            Grid.SetColumnSpan(intro, 2);
            root.Children.Add(intro);
            railCape.Opacity = 0;
            intro.MouseDown += (s, e) =>
            {
                e.Handled = true;
                EndIntro();
            };
            PreviewKeyDown += SkipIntro;
            if (animate)
                intro.Play(EndIntro);
        }

        void SkipIntro(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.System)
                return;
            e.Handled = true;
            EndIntro();
        }

        void EndIntro()
        {
            if (intro == null)
                return;
            PreviewKeyDown -= SkipIntro;
            intro.BeginAnimation(CapeIntro.TimeProperty, null);
            ((Grid)Content).Children.Remove(intro);
            railCape.Opacity = 1;
            intro = null;
        }

        // Exercise the real WPF clock without showing the window or connecting to HID.
        void TestIntro()
        {
            var root = (Grid)Content;
            int count = root.Children.Count;
            PlayIntro();
            PlayIntro();
            if (root.Children.Count != count + 1 || railCape.Opacity != 0)
                throw new Exception("Duplicate intro");
            EndIntro();
            if (root.Children.Count != count || railCape.Opacity != 1)
                throw new Exception("Intro skip");
            PlayIntro();
            root.Measure(new Size(980, 720));
            root.Arrange(new Rect(0, 0, 980, 720));
            var frame = new System.Windows.Threading.DispatcherFrame();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var tick = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(35)
            };
            bool advanced = false;
            tick.Tick += (s, e) =>
            {
                if (intro == null || watch.ElapsedMilliseconds > 4500)
                {
                    frame.Continue = false;
                    return;
                }

                double t = (double)intro.GetValue(CapeIntro.TimeProperty);
                if (t > 0 && t < CapeIntro.DurationMs)
                    advanced = true;
            };
            tick.Start();
            try
            {
                System.Windows.Threading.Dispatcher.PushFrame(frame);
            }
            finally
            {
                tick.Stop();
            }

            if (!advanced || intro != null || root.Children.Count != count || railCape.Opacity != 1)
                throw new Exception("Intro playback or cleanup");
        }
    }
}
