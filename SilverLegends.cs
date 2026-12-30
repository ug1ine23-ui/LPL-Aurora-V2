using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AuroraLite
{
    // 为 3D 前侧单独生成文字遮罩。只在进入银白视图时排字，音乐帧只更新发光像素。
    internal sealed class SilverLegends
    {
        const int Unit = 80, Row = 40, W = 16 * Unit, H = 5 * Row;
        readonly WriteableBitmap map = new WriteableBitmap(W,H,96,96,PixelFormats.Bgr32,null);
        readonly int[] pixels = new int[W * H];
        readonly byte[] mask = new byte[W * H];
        readonly List<int>[] ink;
        readonly Color[] previous;
        internal readonly ImageBrush Brush;

        internal SilverLegends(IList<KeyDef> keys)
        {
            Brush = new ImageBrush(map) { Stretch = Stretch.Fill };
            var visual = new DrawingVisual();
            var type = new Typeface("Segoe UI Semibold");
            using (var dc = visual.RenderOpen())
            {
                for (int i = 0; i < keys.Count; i++)
                {
                    var k = keys[i];
                    string label = k.Code == 44 ? "━━" : k.Label;
                    if (k.Code >= 30 && k.Code <= 39) label += " " + "!@#$%^&*()"[k.Code - 30];
                    var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        type, label.Length > 2 ? 15 : 19, Brushes.White, 1.0);
                    var pos = new Point((k.X + .5*k.W)*Unit - text.Width*.5, (k.Y+.35)*Row - text.Height*.5);
                    dc.DrawText(text,pos);
                }
            }
            var image = new RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
            image.Render(visual);
            image.CopyPixels(pixels,W*4,0);
            ink = new List<int>[keys.Count];
            previous = new Color[keys.Count];
            for (int i=0; i<keys.Count; i++)
            {
                var k=keys[i];
                ink[i]=new List<int>();
                int x=(int)(Unit*k.X), y=(int)(Row*k.Y);
                for(int row=y;row<y+Row;row++)
                    for(int n=row*W+x;n<row*W+x+Unit*k.W;n++)
                        if (pixels[n]!=0)
                        {
                            mask[n]=(byte)(pixels[n]>>24);
                            ink[i].Add(n);
                        }
            }
            Array.Clear(pixels,0,pixels.Length);
        }

        internal static Point Uv(KeyDef k, int vertex)
        {
            int corner = vertex / 10;
            double u = corner == 1 || corner == 2 ? .03 : .97;
            double v = corner < 2 ? .97 : (vertex % 2 == 0 ? .96 : .02);
            return new Point((k.X + k.W*u)/16, (k.Y+v)/5);
        }

        internal void Paint(Color[] frame)
        {
            bool changed=false;
            for(int i=0;i<ink.Length;i++)
            {
                Color c=frame[i];
                if (previous[i]==c) continue;
                changed=true;
                previous[i]=c;
                foreach(int p in ink[i])
                {
                    int a=mask[p];
                    pixels[p]=(a*c.R/255<<16) | (a*c.G/255<<8) | a*c.B/255;
                }
            }
            if(changed) map.WritePixels(new Int32Rect(0,0,W,H), pixels, W*4,0);
        }
    }
}
