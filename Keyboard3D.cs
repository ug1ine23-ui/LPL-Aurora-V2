using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;

namespace AuroraLite
{
    // 坐标单位为键距。保留网格，灯效更新仅修改贴图。
    internal sealed class Keyboard3D : Grid
    {
        readonly Viewport3D viewport = new Viewport3D();
        readonly OrthographicCamera camera = new OrthographicCamera();
        readonly Model3DGroup scene = new Model3DGroup();
        readonly IList<KeyDef> keys;
        const int pitch = 12, width = 16 * pitch;
        LightMap keysMap;
        readonly LightMap front = new LightMap(StripZones.FrontCols * 10, StripZones.FrontRows * 10), rear = new LightMap(StripZones.RearCols * 12, 6);
        readonly MeshGeometry3D shell = new MeshGeometry3D(), plate = new MeshGeometry3D(), sides = new MeshGeometry3D(), caps = new MeshGeometry3D(), edges = new MeshGeometry3D();
        double angle = -6, tilt = 38, zoom = 1;
        Point anchor;
        double initialAngle, initialTilt;
        // 最小拖动距离用 WPF 的逻辑像素，系统缩放不会让高 DPI 鼠标更容易误触。
        const double dragThreshold = 9;
        internal bool OrbitStage;
        internal bool Home { get; private set; }
        bool dragged;
        internal Action<int> Pick;
        internal Action<int> PickRegion;
        int[] focusKeys = new int[0];
        internal void ToggleMark(int index)
        {
            MarkKeys(focusKeys.Length == 1 && focusKeys[0] == index ? new int[0] : new[] { index });
        }

        internal void MarkKeys(int[] keys)
        {
            if (focusKeys.SequenceEqual(keys))
                return;
            focusKeys = keys;
            if (frost != null)
                frost.FocusKeys(keys);
            if (keysMap != null && !ProductView)
                OutlineCaps();
        }

        FrostView frost;
        readonly Color[] latestKeys = new Color[67];
        double latestLevel;
        bool hasKeys, meshDirty;
        internal bool HasMesh
        {
            get
            {
                return keysMap != null;
            }
        }

        internal bool ProductView
        {
            get
            {
                return frost != null && frost.Visibility == Visibility.Visible;
            }
        }

        readonly SolidColorBrush housing = Solid(10,11,17), rail = Solid(26,29,39),
            trimBrush = Solid(50,55,68), skirt = Solid(14,16,24);

        internal void ChangeFinish(int style)
        {
            if (ProductView)
                Product(style, zoom);
            else
                SetFinish(style);
        }

        internal void SetFinish(int style)
        {
            if (frost != null && frost.CapIndex == style)
                return;
            if (frost != null)
                Children.Remove(frost);
            frost = new FrostView(keys, style, front.bitmap, rear.bitmap);
            frost.Visibility = Visibility.Collapsed;
            Children.Add(frost);
            frost.FocusKeys(focusKeys);
            if (hasKeys)
                frost.Paint(latestKeys);
            faceAtlas.ImageSource = frost.Surface;
            bool silver = style == OverviewCanvas.Silver;
            housing.Color = silver ? Color.FromRgb(126, 125, 122) : Color.FromRgb(10, 11, 17);
            rail.Color = silver ? Color.FromRgb(184, 180, 171) : Color.FromRgb(26, 29, 39);
            trimBrush.Color = silver ? Color.FromRgb(222, 220, 215) : Color.FromRgb(50, 55, 68);
            skirt.Color = silver ? Color.FromRgb(153, 149, 144) : Color.FromRgb(14, 16, 24);
            if (HasMesh)
                MapSurface();
        }

        internal void Product(int style, double scale = 1)
        {
            SetFinish(style);
            angle = style == 0 ? 0 : -6.56;
            tilt = style == 0 ? 46 : 45.78;
            zoom = scale;
            Home = true;
            // 试灯页从第一帧就用同一套三维网格。其他页面只看默认视角时不分配网格。
            if (OrbitStage)
            {
                FreeView();
                Position();
                return;
            }
            frost.Scale = zoom;
            frost.InvalidateVisual();
            viewport.Visibility = Visibility.Collapsed;
            frost.Visibility = Visibility.Visible;
        }

        internal void TestProduct()
        {
            if (!Home || frost == null || (OrbitStage && !HasMesh))
                throw new Exception("missing front view");
            if (ProductView)
                frost.TestHits(keys);
            else
                TestOrbitHits();
        }

        // 共享同一份键位、前后灯条和键帽贴图。只有按需进三维时创建场景。
        void EnsureMesh()
        {
            if (keysMap != null)
                return;
            keysMap = new LightMap(width, 5 * pitch);
            scene.Children.Add(new AmbientLight(Color.FromRgb(115, 119, 133)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(170, 180, 196), new Vector3D(.23, -.52, -.88)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(65, 69, 88), new Vector3D(-.7, .53, -.4)));
            var shadow = new MeshGeometry3D();
            Vertex(shadow, new Point3D(-10, -4.1, -1.27), new Point(0, 1));
            Vertex(shadow, new Point3D(10, -4.1, -1.27), new Point(1, 1));
            Vertex(shadow, new Point3D(10, 4.1, -1.27), new Point(1, 0));
            Vertex(shadow, new Point3D(-10, 4.1, -1.27), new Point(0, 0));
            Tri(shadow, 0, 1, 2);
            Tri(shadow, 0, 2, 3);
            shadow.Freeze();
            var shade = new RadialGradientBrush(Color.FromArgb(234, 0, 0, 0), Color.FromArgb(0, 0, 0, 0));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(180, 0, 0, 0), .65));
            var floor = new GeometryModel3D(shadow, new DiffuseMaterial(shade));
            viewport.Children.Add(new ModelVisual3D { Content = floor });
            Chassis();
            // 沿用宣传片的五排高度和倾角，均为模型单位，不代表轴体行程。
            double[] heights = { .517, .490, .455, .468, .443 };
            double[] slopes = { .087, .046, .012, -.058, -.075 };
            foreach (var key in keys)
            {
                double x = key.X + key.W * .5 - 8, y = 2 - key.Y, z = .256 + heights[(int)key.Y];
                Block(stems, x, y, .06, .71, .68, .19, .058);
                Block(stems, x, y, .25, .29, .28, .15, .05);
                int extent = key.Code == 44 ? 2 : 0;
                for (int n = -extent; n <= extent; n++)
                    Block(led, x + n, y - .298, .247, .16, .062, .055, .02);
                var foot = Ring(x, y, .219, key.W - .068, .93, .069);
                var lip = Ring(x, y, .27, key.W - .05, .95, .071);
                var rim = Ring(x, y, z - .044, key.W - .188, .81, .089);
                var face = Ring(x, y, z - .011, key.W - .216, .782, .089);
                var bevel = Ring(x, y, z, key.W - .276, .722, .079);
                foreach (var ring in new[] { rim, face, bevel })
                    for (int i = 0; i < ring.Length; i++)
                        ring[i].Z += (ring[i].Y - y) * slopes[(int)key.Y] - .015;
                Wall(skirts, foot, lip);
                Wall(sides, lip, rim);
                Wall(edges, rim, face);
                Wall(edges, face, bevel);
                Lid(caps, bevel);
            }

            Attach(stems, MaterialFor(Solid(12, 14, 20), null, 20));
            Attach(led, MaterialFor(Solid(5, 5, 7), keysMap.brush, 0));
            Attach(skirts, MaterialFor(skirt, null, 41));
            // 原图已经包含镜面反射和按键发光，避免再叠加一遍场景光。
            // 黑底先写入深度，避免低角度时后排的自发光穿过前排。
            var skin = MaterialFor(Brushes.Black, faceAtlas, 0);
            sideMaterial.Children.Add(skin);
            edgeMaterial.Children.Add(skin);
            Attach(sides, sideMaterial);
            Attach(edges, edgeMaterial);
            // 仅测试与教程额外显示状态色。普通选键只有独立的白色边框。
            capSkin.Children.Add(skin);
            originalSkin = skin;
            feedback = new ImageBrush(keysMap.bitmap);
            Attach(caps, capSkin);
            MapSurface();
            viewport.Children.Add(new ModelVisual3D { Content = scene });
        }

        void FreeView()
        {
            if (frost == null)
                SetFinish(0);
            EnsureMesh();
            if (meshDirty && hasKeys)
                PaintMeshes(latestKeys, latestLevel);
            frost.Visibility = Visibility.Collapsed;
            if (viewport.Visibility != Visibility.Visible || (focusOutline == null && focusKeys.Length > 0))
                OutlineCaps();
            viewport.Visibility = Visibility.Visible;
        }

        // 在键帽顶面外沿加一圈独立的线，不修改灯光贴图。只在换选区时重建，旋转跟随场景。
        GeometryModel3D focusOutline;
        void OutlineCaps()
        {
            if (focusOutline != null)
            {
                scene.Children.Remove(focusOutline);
                focusOutline = null;
            }
            if (focusKeys.Length == 0)
                return;
            var mesh = new MeshGeometry3D();
            var top = rest[caps];
            foreach (int index in focusKeys)
            {
                if (index < 0 || index >= keys.Count)
                    continue;
                var k = keys[index];
                var outer = new Point3D[20];
                var inner = new Point3D[20];
                for (int j = 0; j < 20; j++)
                {
                    var p = top[index * 20 + j];
                    double dx = p.X - (k.X + k.W * .5 - 8), dy = p.Y - (2 - k.Y);
                    p.Z += .011;
                    outer[j] = p;
                    inner[j] = new Point3D(p.X - .085 * dx / (k.W - .29), p.Y - .125 * dy, p.Z);
                }
                Wall(mesh, outer, inner);
            }
            mesh.Freeze();
            focusOutline = new GeometryModel3D(mesh, MaterialFor(Brushes.Black, Brushes.White, 0));
            scene.Children.Add(focusOutline);
        }

        internal int HitKey(Point p)
        {
            if (ProductView)
                return frost.Hit(p);
            // 刚从紧凑预览移入大视口时，首个点击也要用新尺寸的投影。
            if (!viewport.IsArrangeValid)
                viewport.UpdateLayout();
            var hit = VisualTreeHelper.HitTest(viewport, p) as RayMeshGeometry3DHitTestResult;
            if (hit != null && hit.ModelHit == focusOutline)
                return focusKeys[hit.VertexIndex1 / 40];
            if (hit == null || !rest.ContainsKey(hit.MeshHit))
                return -1;
            int i = hit.VertexIndex1 / Stride(hit.MeshHit);
            return i < keys.Count ? i : -1;
        }

        int Stride(MeshGeometry3D m)
        {
            return m == caps ? 20 : m == edges ? 80 : 40;
        }

        internal int KeyCount
        {
            get
            {
                return keys.Count;
            }
        }

        internal double Angle
        {
            get
            {
                return angle;
            }
        }

        internal double Elevation
        {
            get
            {
                return tilt;
            }
        }

        internal double Magnification
        {
            get
            {
                return zoom;
            }
        }

        internal void Detach()
        {
            Pick = null;
            PickRegion = null;
            if (frost != null)
            {
                faceAtlas.ImageSource = null;
                Children.Remove(frost);
                frost = null;
            }

            if (IsMouseCaptured)
                ReleaseMouseCapture();
            viewport.Children.Clear();
            scene.Children.Clear();
        }

        sealed class LightMap
        {
            internal readonly int[] data;
            internal readonly WriteableBitmap bitmap;
            internal readonly ImageBrush brush;
            internal LightMap(int w, int h)
            {
                data = new int[w * h];
                bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                brush = new ImageBrush(bitmap)
                {
                    Stretch = Stretch.Fill
                };
                RenderOptions.SetCachingHint(brush, CachingHint.Unspecified);
            }

            internal void Flush()
            {
                bitmap.WritePixels(new Int32Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight), data, bitmap.PixelWidth * 4, 0);
            }

            // Pixel mask shared by all LEDs. Only redraw the RGB lookup for each dot.
            static readonly int[] lens = BuildLens();
            static int[] BuildLens()
            {
                var mask = new int[100];
                for (int i = 0; i < 100; i++)
                {
                    double x = i % 10 - 4.5, y = i / 10 - 4.5, r = Math.Sqrt(x * x + y * y);
                    mask[i] = r < 2.55 ? 0 : r < 3.35 ? 1 : r < 4.1 ? 2 : 3;
                }

                return mask;
            }

            readonly int[] levels = new int[4];
            internal void Dots(Color[] c)
            {
                for (int i = 0; i < StripZones.FrontSize; i++)
                {
                    var v = c != null && c.Length == StripZones.FrontSize ? c[i] : Colors.Black;
                    int at = i / StripZones.FrontCols * 10 * bitmap.PixelWidth + (i % StripZones.FrontCols) * 10;
                    levels[0] = Rgb(v, 1);
                    levels[1] = Rgb(v, .84);
                    levels[2] = Rgb(v, .33);
                    levels[3] = Rgb(v, .09);
                    for (int y = 0; y < 10; y++)
                        for (int x = 0; x < 10; x++)
                            data[at + y * bitmap.PixelWidth + x] = levels[lens[y * 10 + x]];
                }

                Flush();
            }

            internal void Diffuser(Color[] c)
            {
                // One continuous cover over 12 control points, in keyboard left-to-right order.
                for (int x = 0; x < bitmap.PixelWidth; x++)
                {
                    double u = (double)(StripZones.RearCols - 1) * x / (bitmap.PixelWidth - 1);
                    int a = (int)u;
                    Color v = c != null && c.Length == StripZones.RearCols ? ColorMath.Lerp(c[a], c[Math.Min(StripZones.RearCols - 1, a + 1)], u - a) : Colors.Black;
                    for (int y = 0; y < 6; y++)
                        data[x + y * bitmap.PixelWidth] = Rgb(v, y == 0 || y == 5 ? .4 : 1);
                }

                Flush();
            }
        }

        static int Rgb(Color c, double level)
        {
            return ((int)(c.R * level) << 16) | ((int)(c.G * level) << 8) | (int)(c.B * level);
        }

        static SolidColorBrush Solid(byte r, byte g, byte b)
        {
            return new SolidColorBrush(Color.FromRgb(r, g, b));
        }

        static Material MaterialFor(Brush surface, Brush leds = null, double shine = 16)
        {
            var m = new MaterialGroup();
            m.Children.Add(new DiffuseMaterial(surface));
            if (shine > 0)
                m.Children.Add(new SpecularMaterial(Solid(33, 36, 46), shine));
            if (leds != null)
                m.Children.Add(new EmissiveMaterial(leds));
            return m;
        }

        readonly MeshGeometry3D stems = new MeshGeometry3D(), led = new MeshGeometry3D(), skirts = new MeshGeometry3D();
        void Attach(MeshGeometry3D m, Material material)
        {
            // 画刷按网格纹理坐标范围拉伸。退化三角形锁定整张贴图的范围。
            if (m == caps || m == sides || m == edges || m == led)
            {
                int first = Vertex(m, new Point3D(), new Point(0, 0));
                Vertex(m, new Point3D(), new Point(1, 1));
                Tri(m, first, first + 1, first);
            }

            if (m == caps || m == skirts || m == edges || m == sides)
            {
                var original = m.Positions;
                original.Freeze();
                rest.Add(m, original);
            }
            else
                m.Freeze();
            var geo = new GeometryModel3D(m, material);
            scene.Children.Add(geo);
        }

        static int Vertex(MeshGeometry3D m, Point3D p, Point uv)
        {
            m.TextureCoordinates.Add(uv);
            m.Positions.Add(p);
            return m.Positions.Count - 1;
        }

        static void Tri(MeshGeometry3D m, int a, int b, int c)
        {
            m.TriangleIndices.Add(a);
            m.TriangleIndices.Add(b);
            m.TriangleIndices.Add(c);
        }

        static Point UV(Point3D p)
        {
            return new Point(.5 + p.X / 16, .5 - p.Y / 5);
        }

        static Point3D[] Ring(double x, double y, double z, double w, double h, double radius)
        {
            var r = new Point3D[20];
            double rx = w * .5 - radius, ry = h * .5 - radius;
            for (int corner = 0; corner < 4; corner++)
                for (int k = 0; k < 5; k++)
                {
                    double t = (corner + k / 4.0) * Math.PI * .5;
                    r[5 * corner + k] = new Point3D(x + (corner == 0 || corner == 3 ? rx : -rx) + Math.Cos(t) * radius, y + (corner < 2 ? ry : -ry) + Math.Sin(t) * radius, z);
                }

            return r;
        }

        static void Wall(MeshGeometry3D mesh, Point3D[] low, Point3D[] high)
        {
            int start = mesh.Positions.Count;
            for (int i = 0; i < low.Length; i++)
            {
                Vertex(mesh, low[i], UV(low[i]));
                Vertex(mesh, high[i], UV(high[i]));
            }

            for (int i = 0; i < low.Length; i++)
            {
                int a = start + 2 * i, b = start + 2 * ((i + 1) % low.Length);
                Tri(mesh, a, b, b + 1);
                Tri(mesh, a, b + 1, a + 1);
            }
        }

        static void Lid(MeshGeometry3D mesh, Point3D[] points)
        {
            int start = mesh.Positions.Count;
            foreach (var p in points)
                Vertex(mesh, p, UV(p));
            for (int i = 1; i < points.Length - 1; i++)
                Tri(mesh, start, start + i, start + i + 1);
        }

        void Panel(LightMap map, double w, double y, double z, double dy, double dz, bool rearFacing = false)
        {
            var m = new MeshGeometry3D();
            Vertex(m, new Point3D(-w / 2, y, z), new Point(0, 1));
            Vertex(m, new Point3D(w / 2, y, z), new Point(1, 1));
            Vertex(m, new Point3D(w / 2, y + dy, z + dz), new Point(1, 0));
            Vertex(m, new Point3D(-w / 2, y + dy, z + dz), new Point(0, 0));
            if (rearFacing)
            {
                Tri(m, 0, 2, 1);
                Tri(m, 0, 3, 2);
            }
            else
            {
                Tri(m, 0, 1, 2);
                Tri(m, 0, 2, 3);
            }

            Attach(m, MaterialFor(Solid(5, 6, 10), map.brush, 0));
        }

        // 外壳按照片近似，坐标使用键距单位，不能作为毫米实测值。
        // Approximate photo margins, equal pitch for the 98 columns and four rows.
        const double PanelWidth = 16.62 * .95, PanelHeight = PanelWidth * StripZones.FrontRows / StripZones.FrontCols;
        static void Block(MeshGeometry3D m, double x, double y, double z, double w, double d, double h, double r)
        {
            var low = Ring(x, y, z, w, d, r);
            var high = Ring(x, y, z + h, w, d, r);
            Wall(m, low, high);
            Lid(m, high);
        }

        void Chassis()
        {
            var trim = new MeshGeometry3D();
            var ridges = new MeshGeometry3D();
            var lo = Ring(0, .08, -.895, 16.51, 5.72, .085);
            var mid = Ring(0, .08, -.83, 16.62, 5.84, .085);
            var hi = Ring(0, .08, -.065, 16.62, 5.84, .085);
            var top = Ring(0, .08, 0, 16.5, 5.72, .075);
            Wall(shell, lo, mid);
            Wall(shell, mid, hi);
            Wall(plate, hi, top);
            Lid(shell, top);
            // Recessed front window between two narrow end caps and brushed rails.
            Block(plate, 0, -2.686, -.056, 16.16, .33, .082, .018);
            Block(trim, 0, -2.84, -.098, 16.18, .042, .043, .008);
            Block(plate, 0, -2.831, -.846, 16.18, .052, .06, .01);
            Block(plate, 0, 2.736, -.045, 16.16, .44, .064, .02);
            for (int side = -1; side <= 1; side += 2)
            {
                Block(plate, side * 8.207, .08, -.865, .245, 5.91, .893, .056);
                Block(trim, side * 8.195, .08, .027, .15, 5.8, .012, .024);
                for (int j = 0; j < 5; j++)
                    Block(ridges, side * 8.327, .08, -.115 - j * .158, .043, 5.78, .038, .018);
                Block(shell, side * 7.54, 1.65, -1.304, .98, 2.45, .45, .10);
            }

            // The rear wing is behind the number row. Its light faces away from the typist.
            Block(shell, 0, 3.04, -.73, 15.92, .24, .49, .085);
            Block(plate, 0, 3.11, -.348, 15.89, .205, .098, .04);
            Attach(shell, MaterialFor(housing, null, 28));
            Attach(plate, MaterialFor(rail, null, 34));
            Attach(trim, MaterialFor(trimBrush, null, 22));
            Attach(ridges, MaterialFor(Solid(36, 40, 50), null, 16));
            Panel(front, PanelWidth, -2.852, -.44 - PanelHeight * .5, 0, PanelHeight);
            // Reverse winding for the outward rear normal, keeping UV order fixed.
            Panel(rear, 15.38, 3.166, -.61, 0, .176, true);
            Panel(rear, 15.76, 3.083, .19, .085, 0);
        }

        readonly MaterialGroup capSkin = new MaterialGroup();
        ImageBrush feedback;
        readonly ImageBrush faceAtlas = new ImageBrush { Stretch = Stretch.Fill };
        // 顶面取原图字符，前侧按自己的灯位取样。侧面不能投到相邻键或下一排字符上。
        // 纹理坐标只在换键帽时更新，旋转只动相机，调色仅更新原有位图。
        readonly MaterialGroup sideMaterial = new MaterialGroup(), edgeMaterial = new MaterialGroup();
        Material originalSkin;
        SilverLegends silverLegends;

        void SetSurfaceMaterials(bool silver)
        {
            if (silver && silverLegends == null)
                silverLegends = new SilverLegends(keys);
            if (!silver) silverLegends = null;
            sideMaterial.Children[0] = silver ? MaterialFor(Solid(108,105,103), silverLegends.Brush, 21) : originalSkin;
            edgeMaterial.Children[0] = silver ? MaterialFor(Solid(170,165,155), null, 28) : originalSkin;
            capSkin.Children[0] = silver ? MaterialFor(Solid(166,162,152), null, 34) : originalSkin;
            if (silver && hasKeys) silverLegends.Paint(latestKeys);
        }

        void MapSurface()
        {
            // 把按键测试的 16 × 5 状态图叠在同一顶面上，侧壁和灯珠仍保留原材质。
            bool silver = frost.CapIndex == OverviewCanvas.Silver;
            SetSurfaceMaterials(silver);
            var origin = frost.SurfaceUV(-8, 2.5, .723);
            var dx = frost.SurfaceUV(8, 2.5, .723) - origin;
            var dy = frost.SurfaceUV(-8, -2.5, .723) - origin;
            feedback.RelativeTransform = silver ? Transform.Identity : new MatrixTransform(dx.X, dx.Y, dy.X, dy.Y, origin.X, origin.Y);
            foreach (var mesh in new[] { caps, edges, sides })
            {
                var uv = new PointCollection();
                int stride = Stride(mesh);
                var points = rest[mesh];
                for (int i = 0; i < keys.Count; i++)
                {
                    var key = keys[i];
                    double center = key.X + key.W / 2 - 8, y = 2 - key.Y;
                    for (int j = 0; j < stride; j++)
                    {
                        var p = points[i * stride + j];
                        if (silver)
                        {
                            // 只有朝向用户的两个角之间铺侧刻，其他三个面取无字边距。
                            uv.Add(mesh == sides ? SilverLegends.Uv(key, j) : UV(p));
                            continue;
                        }
                        else if (mesh == sides)
                        {
                            double h = (j & 1) == 0 ? 0 : 1;
                            bool frontFace = j / 2 == 14 || j / 2 == 15;
                            if (!frontFace)
                                p.X = center + Math.Sign(p.X - center) * (key.W * .5 - .067);
                            p.Y = y - .41;
                            p.Z = frost.CapIndex == 0 ? .301 + h * .355 : .386 + h * .322;
                            if (j / 2 == 4 || j / 2 == 5)
                                p.Z = .788;
                        }
                        else if (frost.CapIndex == 0)
                        {
                            // 将每个顶面限定到本排的字符区域，避免背缘映出上一排灯珠。
                            p.Y = y + (p.Y - y) * .774;
                            p.Z = .747;
                        }
                        uv.Add(frost.SurfaceUV(p.X, p.Y, p.Z));
                    }
                }
                // WPF 以纹理坐标的包围盒拉伸画刷。与 Attach 中的两个退化顶点对应。
                uv.Add(new Point(0, 0));
                uv.Add(new Point(1, 1));
                uv.Freeze();
                mesh.TextureCoordinates = uv;
            }
        }

        public Keyboard3D(IList<KeyDef> layout)
        {
            keys = layout;
            Background = Brushes.Transparent;
            ClipToBounds = true;
            Cursor = Cursors.Hand;
            Children.Add(viewport);
            viewport.IsHitTestVisible = false;
            viewport.Camera = camera;
            SizeChanged += (s, e) => Position();
            MouseLeftButtonDown += (s, e) =>
            {
                if (CaptureMouse())
                    BeginPointer(e.GetPosition(this));
                e.Handled = true;
            };
            MouseMove += (s, e) =>
            {
                if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                    MovePointer(e.GetPosition(this));
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!IsMouseCaptured)
                    return;
                var p = e.GetPosition(this);
                ReleaseMouseCapture();
                EndPointer(p);
                e.Handled = true;
            };
            LostMouseCapture += (s, e) => Cursor = Cursors.Hand;
            MouseWheel += (s, e) =>
            {
                ZoomBy(e.Delta);
                e.Handled = true;
            };
        }

        void BeginPointer(Point p)
        {
            anchor = p;
            initialAngle = angle;
            initialTilt = tilt;
            dragged = false;
        }

        void MovePointer(Point p)
        {
            var movement = p - anchor;
            double distance = movement.Length;
            if (distance <= dragThreshold && !dragged)
                return;
            dragged = true;
            Cursor = Cursors.SizeAll;
            // 扣掉点击容差，刚开始旋转时避免镜头突然跳动。
            double f = distance > dragThreshold ? 1 - dragThreshold / distance : 0;
            View(initialAngle + movement.X * f * .28, initialTilt + movement.Y * f * .25, zoom);
        }

        void EndPointer(Point p)
        {
            if (dragged || (p - anchor).Length > dragThreshold || Pick == null)
                return;
            if (ProductView && PickRegion != null)
            {
                int region = frost.ZoneHit(anchor);
                if (region >= 0)
                {
                    PickRegion(region);
                    return;
                }
            }
            int i = HitKey(anchor);
            if (i >= 0)
                Pick(i);
        }

        void ZoomBy(int delta)
        {
            zoom = Math.Max(.72, Math.Min(1.8, zoom * Math.Pow(1.1, delta / 120.0)));
            if (Home)
                Product(frost.CapIndex, zoom);
            else
                Position();
        }

        // Shared key meshes use fixed-size rings. Only move the keycap, leaving the LED fixed.
        readonly Dictionary<MeshGeometry3D, Point3DCollection> rest = new Dictionary<MeshGeometry3D, Point3DCollection>();
        // Alternate detached buffers so a key press cannot allocate a fresh large mesh each frame.
        readonly Dictionary<MeshGeometry3D, Point3DCollection[]> buffers = new Dictionary<MeshGeometry3D, Point3DCollection[]>();
        readonly double[][] previousDepth =
        {
            new double[67],
            new double[67]
        };
        int nextBuffer;
        internal void Press(double[] depths)
        {
            if (keysMap == null)
                return;
            int slot = nextBuffer;
            nextBuffer = 1 - slot;
            var previous = previousDepth[slot];
            foreach (var layer in rest)
            {
                Point3DCollection[] pair;
                if (!buffers.TryGetValue(layer.Key, out pair))
                {
                    pair = new[]
                    {
                        layer.Value.Clone(),
                        layer.Value.Clone()
                    };
                    buffers.Add(layer.Key, pair);
                }

                var points = pair[slot];
                int stride = Stride(layer.Key);
                for (int i = 0; i < keys.Count; i++)
                {
                    if (previous[i] == depths[i])
                        continue;
                    for (int j = i * stride; j < (i + 1) * stride; j++)
                    {
                        Point3D v = layer.Value[j];
                        v.Z -= .17 * depths[i];
                        points[j] = v;
                    }
                }

                layer.Key.Positions = points;
            }

            Array.Copy(depths, previous, keys.Count);
        }

        internal void View(double yaw, double elevation, double scale)
        {
            Home = false;
            FreeView();
            angle = yaw % 360;
            tilt = Math.Max(5, Math.Min(88, elevation));
            zoom = Math.Max(.72, Math.Min(1.8, scale));
            Position();
        }

        void Position()
        {
            if (!HasMesh || ProductView || ActualWidth < 1 || ActualHeight < 1)
                return;
            double a = angle * Math.PI / 180, t = tilt * Math.PI / 180;
            var eye = new Vector3D(Math.Sin(a) * Math.Cos(t), -Math.Cos(a) * Math.Cos(t), Math.Sin(t));
            var right = new Vector3D(Math.Cos(a), Math.Sin(a), 0);
            var up = Vector3D.CrossProduct(eye, right);
            double aspect = ActualWidth / ActualHeight;
            // 用正交相机匹配默认图的透视，按外壳投影计算画面留白。
            double h = Math.Abs(up.X) * 16.67 + Math.Abs(up.Y) * 5.99 + Math.Abs(up.Z) * 1.69;
            double w = Math.Abs(right.X) * 16.67 + Math.Abs(right.Y) * 5.99;
            double extent = Math.Max(17.65, w + .55);
            camera.Width = Math.Max(extent, (h + .43) * aspect) / zoom;
            var center = new Point3D(0, 0, 0) - up * .09;
            camera.Position = center + eye * 30;
            camera.LookDirection = -eye;
            camera.UpDirection = up;
        }

        void TestOrbitHits()
        {
            if (ActualWidth < 1 || ActualHeight < 1)
                throw new Exception("3D viewport not sized");
            var right = Vector3D.CrossProduct(camera.LookDirection, camera.UpDirection);
            double u = ActualWidth / camera.Width;
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                var v = new Point3D(k.X + k.W / 2 - 8, 2 - k.Y, rest[caps][20 * i].Z) - camera.Position;
                var p = new Point(ActualWidth * .5 + Vector3D.DotProduct(v, right) * u,
                    ActualHeight * .5 - Vector3D.DotProduct(v, camera.UpDirection) * u);
                if (HitKey(p) != i)
                    throw new Exception("3D key " + k.Label + " got " + HitKey(p));
            }
        }

        public void ShowFrame(Color[] colors, Color[] matrix, Color[] line, double tintLevel)
        {
            bool change = !hasKeys || latestLevel != tintLevel;
            for (int i = 0; i < latestKeys.Length; i++)
            {
                if (latestKeys[i] != colors[i])
                {
                    latestKeys[i] = colors[i];
                    change = true;
                }
            }

            if (change)
            {
                latestLevel = tintLevel;
                hasKeys = true;
                if (frost != null)
                    frost.Paint(colors);
                if (!ProductView && HasMesh)
                    PaintMeshes(colors, tintLevel);
                else
                    meshDirty = true;
            }

            front.Dots(matrix);
            rear.Diffuser(line);
        }

        void PaintMeshes(Color[] colors, double tintLevel)
        {
            if (silverLegends != null) silverLegends.Paint(colors);
            if (tintLevel > 0)
            {
                feedback.Opacity = tintLevel;
                if (capSkin.Children.Count == 1)
                    capSkin.Children.Add(new EmissiveMaterial(feedback));
            }
            else if (capSkin.Children.Count > 1)
                capSkin.Children.RemoveAt(1);
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                int x = (int)Math.Round(k.X * pitch), y = (int)k.Y * pitch, w = (int)Math.Round(k.W * pitch);
                int rgb = Rgb(colors[i], 1);
                for (int row = 0; row < pitch; row++)
                    for (int col = 0; col < w; col++)
                        keysMap.data[(row + y) * width + x + col] = rgb;
            }
            keysMap.Flush();
            meshDirty = false;
        }
    }
}
