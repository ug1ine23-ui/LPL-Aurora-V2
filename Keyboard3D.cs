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
        readonly PerspectiveCamera camera = new PerspectiveCamera();
        readonly Model3DGroup scene = new Model3DGroup();
        readonly IList<KeyDef> keys;
        const int pitch = 24, width = 16 * pitch;
        LightMap feedback, keysMap;
        readonly LightMap front = new LightMap(StripZones.FrontCols * 10, StripZones.FrontRows * 10), rear = new LightMap(StripZones.RearCols * 12, 6);
        readonly MeshGeometry3D shell = new MeshGeometry3D(), plate = new MeshGeometry3D(), sides = new MeshGeometry3D(), caps = new MeshGeometry3D(), edges = new MeshGeometry3D();
        double angle = -6, tilt = 38, zoom = 1;
        Point last, anchor;
        bool dragged;
        internal Action<int> Pick;
        internal Action<int> PickRegion;
        int[] focusKeys = new int[0];
        internal void MarkKeys(int[] keys)
        {
            focusKeys = keys;
            if (frost != null)
                frost.FocusKeys(keys);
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

        internal void Product(int style, double scale = 1)
        {
            if (frost == null || frost.CapIndex != style)
            {
                if (frost != null)
                    Children.Remove(frost);
                frost = new FrostView(keys, style, front.bitmap, rear.bitmap);
                Children.Add(frost);
                frost.FocusKeys(focusKeys);
            }

            angle = style == 0 ? 0 : -6.56;
            tilt = style == 0 ? 46 : 38.73;
            zoom = scale;
            if (hasKeys)
                frost.Paint(latestKeys);
            frost.Scale = zoom;
            frost.InvalidateVisual();
            viewport.Visibility = Visibility.Hidden;
            frost.Visibility = Visibility.Visible;
        }

        internal void TestProduct()
        {
            if (!ProductView)
                throw new Exception("missing R2 front");
            frost.TestHits(keys);
        }

        // 默认视角使用预渲染图片。首次旋转或切换俯视时才分配网格和贴图。
        void EnsureMesh()
        {
            if (keysMap != null)
                return;
            feedback = new LightMap(width, 5 * pitch);
            keysMap = new LightMap(width, 5 * pitch);
            scene.Children.Add(new AmbientLight(Color.FromRgb(128, 132, 154)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(205, 210, 222), new Vector3D(.23, -.52, -.88)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(112, 87, 102), new Vector3D(-.7, .53, -.4)));
            scene.Transform = new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), Incline));
            // A soft contact shadow sits below the inclined, retained model.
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
            // R2 profile() from the Blender generator, in U from the plate.
            double[] heights =
            {
                .576,
                .543,
                .518,
                .510,
                .526
            }, slopes =
            {
                .125,
                .077,
                .015,
                -.064,
                -.09
            };
            foreach (var key in keys)
            {
                double x = key.X + key.W * .5 - 8, y = 2 - key.Y, z = .13 + heights[(int)key.Y];
                Block(stems, x, y, .02, .60, .57, .18, .075);
                Block(stems, x, y, .21, .32, .32, .2, .044);
                Block(led, x, y - .32, .08, .30, .15, .12, .035);
                var foot = Ring(x, y, .034, key.W - .052, .948, .072);
                var lip = Ring(x, y, .09, key.W - .052, .948, .074);
                var rim = Ring(x, y, z - .048, key.W - .184, .79, .11);
                var face = Ring(x, y, z, key.W - .247, .724, .086);
                var bevel = Ring(x, y, z + .009, key.W - .29, .68, .074);
                foreach (var ring in new[]
                {
                    rim,
                    face,
                    bevel
                })
                    for (int i = 0; i < ring.Length; i++)
                        ring[i].Z += (ring[i].Y - y) * slopes[(int)key.Y];
                Wall(skirts, foot, lip);
                Wall(sides, lip, rim);
                Wall(edges, rim, face);
                Wall(edges, face, bevel);
                Lid(caps, bevel);
            }

            Attach(stems, MaterialFor(Solid(31, 34, 43), keysMap.brush, 10));
            Attach(led, MaterialFor(Solid(20, 22, 28), keysMap.brush, 0));
            Attach(skirts, MaterialFor(Solid(39, 42, 51), keysMap.brush, 24));
            // Smoke-tinted shell over a separate switch and south-facing light source.
            Attach(sides, MaterialFor(new SolidColorBrush(Color.FromArgb(151, 46, 46, 54)), keysMap.brush, 34));
            Attach(edges, MaterialFor(new SolidColorBrush(Color.FromArgb(133, 139, 149, 165)), null, 46));
            Attach(caps, MaterialFor(faceAtlas, feedback.brush, 57));
            viewport.Children.Add(new ModelVisual3D { Content = scene });
        }

        void FreeView()
        {
            EnsureMesh();
            LoadFaces(frost == null ? 0 : frost.CapIndex);
            if (meshDirty && hasKeys)
                PaintMeshes(latestKeys, latestLevel);
            if (frost != null)
                frost.Visibility = Visibility.Collapsed;
            viewport.Visibility = Visibility.Visible;
        }

        internal int HitKey(Point p)
        {
            if (ProductView)
                return frost.Hit(p);
            var hit = VisualTreeHelper.HitTest(viewport, p) as RayMeshGeometry3DHitTestResult;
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
            // WPF stretches an ImageBrush over the mesh UV bounds. Anchor every
            // per-key layer to the full 16 x 5 atlas even on the smaller key tops.
            if (m == caps || m == stems || m == led || m == skirts)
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
        const double PanelWidth = 16.62 * .95, PanelHeight = PanelWidth * StripZones.FrontRows / StripZones.FrontCols, Incline = 7;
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
            Attach(shell, MaterialFor(Solid(18, 20, 26), null, 28));
            Attach(plate, MaterialFor(Solid(53, 56, 64), null, 34));
            Attach(trim, MaterialFor(Solid(114, 119, 132), null, 22));
            Attach(ridges, MaterialFor(Solid(77, 82, 94), null, 16));
            Panel(front, PanelWidth, -2.852, -.44 - PanelHeight * .5, 0, PanelHeight);
            // Reverse winding for the outward rear normal, keeping UV order fixed.
            Panel(rear, 15.38, 3.166, -.61, 0, .176, true);
        }

        // UVs use the same 16 x 5 key rectangle as the orthographic Blender plan.
        // Decode it only on the first free orbit, retaining the live emissive map.
        readonly ImageBrush faceAtlas = new ImageBrush
        {
            Stretch = Stretch.Fill
        };
        int atlasStyle = -1;
        void LoadFaces(int style)
        {
            if (atlasStyle == style)
                return;
            const int w = 960, h = 300;
            var pixels = new int[w * h];
            using (var file = typeof(Keyboard3D).Assembly.GetManifestResourceStream("plan" + style + ".png"))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = file;
                bmp.DecodePixelWidth = 1080;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                var rgba = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                rgba.CopyPixels(new Int32Rect(60, 78, w, h), pixels, w * 4, 0);
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                int p = pixels[i], r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
                int neutral = Math.Min(r, Math.Max(g, b));
                int alpha = style == 0 ? Math.Min(255, 171 + neutral) : 255;
                int grain = Math.Min(255, neutral + Math.Max(0, r - neutral) / 6);
                pixels[i] = (alpha << 24) | (grain * 0x10101);
            }

            var img = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
            img.Freeze();
            faceAtlas.ImageSource = img;
            atlasStyle = style;
        }

        public Keyboard3D(IList<KeyDef> layout)
        {
            keys = layout;
            Background = Brushes.Transparent;
            ClipToBounds = true;
            Cursor = Cursors.SizeAll;
            Children.Add(viewport);
            viewport.IsHitTestVisible = false;
            viewport.Camera = camera;
            SizeChanged += (s, e) => Position();
            MouseLeftButtonDown += (s, e) =>
            {
                last = anchor = e.GetPosition(this);
                dragged = false;
                CaptureMouse();
                e.Handled = true;
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!IsMouseCaptured)
                    return;
                var p = e.GetPosition(this);
                ReleaseMouseCapture();
                if (dragged || Pick == null || (p - anchor).Length > 4)
                    return;
                if (ProductView && PickRegion != null)
                {
                    int region = frost.ZoneHit(p);
                    if (region >= 0)
                    {
                        PickRegion(region);
                        return;
                    }
                }

                int i = HitKey(p);
                if (i >= 0)
                    Pick(i);
            };
            MouseMove += (s, e) =>
            {
                if (IsMouseCaptured)
                {
                    var p = e.GetPosition(this);
                    if (!dragged && (p - anchor).Length < 4)
                        return;
                    dragged = true;
                    View(angle + (p.X - last.X) * .28, tilt + (p.Y - last.Y) * .25, zoom);
                    last = p;
                }
            };
            MouseWheel += (s, e) =>
            {
                double s1 = Math.Max(.72, Math.Min(1.8, zoom * Math.Pow(1.1, e.Delta / 120.0)));
                if (ProductView)
                    Product(frost.CapIndex, s1);
                else
                    View(angle, tilt, s1);
                e.Handled = true;
            };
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
            FreeView();
            angle = yaw % 360;
            tilt = Math.Max(5, Math.Min(88, elevation));
            zoom = Math.Max(.72, Math.Min(1.8, scale));
            Position();
        }

        void Position()
        {
            if (keysMap == null || ProductView)
                return;
            double a = angle * Math.PI / 180, t = tilt * Math.PI / 180;
            var eye = new Vector3D(Math.Sin(a) * Math.Cos(t), -Math.Cos(a) * Math.Cos(t), Math.Sin(t));
            var right = Vector3D.CrossProduct(new Vector3D(0, 0, 1), eye);
            right.Normalize();
            var up = Vector3D.CrossProduct(eye, right);
            double aspect = Math.Max(1, ActualWidth) / Math.Max(1, ActualHeight), distance = 0;
            double tan = Math.Tan(16 * Math.PI / 180);
            for (int i = 0; i < 8; i++)
            {
                var v = scene.Transform.Transform(new Vector3D((i & 1) == 0 ? -8.36 : 8.36, (i & 2) == 0 ? -2.98 : 3.16, (i & 4) == 0 ? -.81 : .81));
                distance = Math.Max(distance, Vector3D.DotProduct(v, eye) + Math.Max(Math.Abs(Vector3D.DotProduct(v, right)), Math.Abs(Vector3D.DotProduct(v, up)) * aspect) / tan);
            }

            var center = new Point3D(0, 0, -.15);
            camera.FieldOfView = 32;
            camera.Position = center + eye * (distance * 1.027 / zoom);
            camera.LookDirection = -eye;
            camera.UpDirection = up;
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
                if (ProductView || keysMap == null)
                {
                    if (ProductView)
                        frost.Paint(colors);
                    meshDirty = true;
                }
                else
                    PaintMeshes(colors, tintLevel);
            }

            front.Dots(matrix);
            rear.Diffuser(line);
        }

        // Free rotation is the only view that consumes the two 384 by 120 maps.
        void PaintMeshes(Color[] colors, double tintLevel)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                int x = (int)Math.Round(k.X * pitch), y = (int)k.Y * pitch, w = (int)Math.Round(k.W * pitch);
                Color color = colors[i];
                int face = Rgb(color, tintLevel);
                int edge = Rgb(color, .54), top = Rgb(color, .29), hot = Rgb(color, 1), pool = Rgb(color, .54);
                for (int row = 0; row < pitch; row++)
                {
                    int at = (row + y) * width + x;
                    for (int col = 0; col < w; col++)
                    {
                        feedback.data[at + col] = face;
                        keysMap.data[at + col] = row >= 17 && row < 22 && Math.Abs(col - w / 2) < 5 ? hot : row >= 15 && Math.Abs(col - w / 2) < 8 ? pool : row < 3 || row >= pitch - 3 || col < 3 || col >= w - 3 ? edge : top;
                    }
                }
            }

            feedback.Flush();
            keysMap.Flush();
            meshDirty = false;
        }
    }
}
