using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuroraLite
{
    internal sealed partial class MainWindow
    {
        // Read embedded originals only when opening this dialog. No image cache or web view.
        internal static BitmapImage LoadSponsorImage(string resource = "AuroraLite.Sponsor")
        {
            using (var stream = typeof(MainWindow).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null)
                    throw new InvalidDataException("缺少赞助图片");
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        static void ShowCraftImage(Button owner, BitmapSource source)
        {
            var popup = new Window
            {
                Owner = Window.GetWindow(owner),
                Title = "DARKMAMIA · 手工作品",
                Background = B(BackgroundColor),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(source.PixelWidth + 20, SystemParameters.WorkArea.Width - 32),
                Height = Math.Min(source.PixelHeight + 55, SystemParameters.WorkArea.Height - 32),
                ShowInTaskbar = false
            };
            var image = new Image
            {
                Source = source,
                Stretch = Stretch.Uniform,
                Margin = T(6)
            };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            popup.Content = image;
            popup.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    popup.Close();
                }
            };
            popup.ShowDialog();
        }

        static FrameworkElement SponsorPanel(Action dismiss)
        {
            // The close action remains in reach on short displays. The QR image is never cropped.
            var panel = new DockPanel
            {
                Background = B(Tone("111318")),
                UseLayoutRounding = true
            };
            var footer = new DockPanel
            {
                Margin = new Thickness(23, 11, 23, 14)
            };
            var close = Button("关闭", dismiss);
            close.MinWidth = 90;
            close.Margin = T(0);
            DockPanel.SetDock(close, Dock.Right);
            footer.Children.Add(close);
            footer.Children.Add(Sub("感谢你使用 MANTELLO"));
            DockPanel.SetDock(footer, Dock.Bottom);
            panel.Children.Add(footer);
            var body = Stack();
            body.Margin = new Thickness(23, 21, 23, 4);
            panel.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            var heading = Row();
            heading.Children.Add(new Border { Width = 3, Height = 22, Background = ActionFill, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 12, 0) });
            heading.Children.Add(Text("支持 MANTELLO", 22, true));
            Add(body, heading, 6);
            Add(body, Sub("适配 IPI 极光 65 V2   /   第三方键盘驱动"), 16);
            var pair = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var qr = new Image
            {
                Source = LoadSponsorImage(),
                Height = 348,
                Width = 234,
                Stretch = Stretch.Uniform,
                SnapsToDevicePixels = true
            };
            System.Windows.Automation.AutomationProperties.SetName(qr, "支付宝赞助二维码");
            RenderOptions.SetBitmapScalingMode(qr, BitmapScalingMode.HighQuality);
            pair.Children.Add(qr);
            var intro = Stack();
            intro.Width = 226;
            intro.VerticalAlignment = VerticalAlignment.Center;
            intro.Margin = new Thickness(21, 14, 6, 12);
            var support = Text("自愿赞助", 20, true);
            support.Foreground = ThemeLight;
            Add(intro, support, 9);
            Add(intro, Text("所有功能均可免费使用，赞助完全自愿。", 14), 14);
            Add(intro, Text("请用支付宝扫码，付款前核对收款人。", 13, false, SubColor), 22);
            Add(intro, new Border { Background = GlassEdge, Height = 1 }, 17);
            Add(intro, Sub("软件作者抖音"), 6);
            Add(intro, Text("Mantello", 17, true), 4);
            intro.Children.Add(Text("ID  51626874952", 13, false, SubColor));
            pair.Children.Add(intro);
            var supportCard = Card(pair);
            supportCard.Padding = T(13);
            supportCard.Margin = new Thickness(0, 0, 0, 18);
            body.Children.Add(supportCard);
            var maker = Text("手工作品抖音 · DARKMAMIA", 16, true);
            maker.Foreground = ThemeLight;
            Add(body, maker, 5);
            Add(body, Text("对暗黑手作感兴趣的话，欢迎来抖音看看，支持一下我们自家的作品。", 13), 10);
            var original = LoadSponsorImage("AuroraLite.DARKMAMIA");
            var preview = new Image
            {
                Source = new CroppedBitmap(original, new Int32Rect(26, 55, 1390, 350)),
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
            var gallery = new Button
            {
                Template = buttonSkin,
                Cursor = Cursors.Hand
            };
            gallery.Content = preview;
            gallery.Background = Brushes.Transparent;
            gallery.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            gallery.Padding = T(0);
            gallery.Margin = T(0);
            gallery.BorderThickness = T(0);
            gallery.ToolTip = "点击查看 DARKMAMIA 作品原图";
            System.Windows.Automation.AutomationProperties.SetName(gallery, "查看 DARKMAMIA 手工作品原图");
            gallery.Click += (s, e) => ShowCraftImage(gallery, original);
            Add(body, gallery, 7);
            body.Children.Add(Sub("微恐风格  ·  点击图片放大"));
            return panel;
        }

        void ShowSponsor()
        {
            var area = SystemParameters.WorkArea;
            var window = new Window
            {
                Title = "赞助开发",
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = Math.Min(650, area.Width - 24),
                Height = Math.Min(916, area.Height - 24),
                Background = B(BackgroundColor),
                Foreground = B(TextColor),
                FontFamily = FontFamily,
                FontSize = FontSize,
                ShowInTaskbar = false,
                MinWidth = Math.Min(350, area.Width - 24),
                MinHeight = Math.Min(440, area.Height - 24),
                ResizeMode = ResizeMode.CanResizeWithGrip
            };
            window.Content = SponsorPanel(() => window.Close());
            window.PreviewKeyDown += (sender, args) =>
            {
                if (args.Key == Key.Escape)
                {
                    args.Handled = true;
                    window.Close();
                }
            };
            window.ShowDialog();
        }
    }
}
