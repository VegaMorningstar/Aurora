using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Aurora
{
    // Draws the celestial globe, seen from outside as a real one is: the painted sky wrapped round a
    // ball, then the lines, stars and names, then the sun, moon and planets, inside a brass horizon.
    // Nearly all of it is written straight into the pixels, so a turn takes only milliseconds.
    sealed unsafe class GlobePicture : IDisposable
    {
        // in globe units, before the scale: the ball, and all of it with the ring
        public const float Ball = 330, Reach = 378;
        public static readonly Color Brass = Color.FromArgb(217, 189, 128), Ink = Color.FromArgb(242, 230, 203);
        public static readonly Color Smoke = Color.FromArgb(128, 5, 7, 13);     // behind the marks on both rings
        const float TurnedAway = .9f;      // the ring's strength while it does not show the true horizon

        public readonly int Side;
        public static int SideFor(float scale) { return (int)Math.Ceiling((Reach + 4) * scale) * 2; }
        readonly float scale, middle, radius;
        // The middles of the four large letters, N, E, S and W, from the middle of the picture in its
        // own units: they are buttons.
        public readonly PointF[] Winds = new PointF[4];
        public const float WindReach = 19;      // how far from its middle a letter takes a press
        readonly int count;                 // pixels in the whole picture

        // more than three at once gain little time and cost a good deal more work
        static readonly ParallelOptions Share = new ParallelOptions { MaxDegreeOfParallelism = 3 };

        // The painted sky on the six sides of a cube, each this many pixels wide.
        const int Sheet = 1024;             // as they are in the file
        readonly int face;
        readonly int[] sky;

        // For each pixel of the ball, worked out once: the depth, the shading, the shine and the edge.
        readonly float[] depth, shade, shine, edge;
        readonly int[] ring;                // the horizon, drawn once
        readonly int[] ringNow;             // the same at the strength it has now
        float ringShown = -1;

        struct Star { public float X, Y, Z, R, A; public int Kind; }
        sealed class Word { public string Text; public double[] At, East; public float Size, Strength; public float[] Wide; }
        sealed class Stamp { public int Side; public int[] Pixels; public RectangleF Used; }      // Used: from the middle

        Star[] stars;
        readonly List<float[]> lines = new List<float[]>();     // x, y, z after one another
        readonly List<Word> words = new List<Word>();
        readonly float[] ecliptic = new float[121 * 3], equator = new float[121 * 3];
        readonly Dictionary<string, Stamp> stamps = new Dictionary<string, Stamp>();
        readonly int[][] glow = new int[4][];
        readonly byte[] cover;              // how much of each pixel the lines being drawn cover
        readonly Dictionary<string, GraphicsPath> captions = new Dictionary<string, GraphicsPath>();

        public GlobePicture(float scale)
        {
            this.scale = scale;
            radius = Ball * scale;
            Side = SideFor(scale);
            middle = Side / 2f;
            count = Side * Side;
            depth = new float[count];
            shade = new float[count];
            shine = new float[count];
            edge = new float[count];
            cover = new byte[count];
            ring = new int[count];
            ringNow = new int[count];
            face = Math.Min(Sheet, (int)(radius * 2.8f));
            sky = new int[face * face * 6];

            Parallel.Invoke(LoadSky, Shade, LoadStars);
            DrawRing();
        }

        // ---- made once ----

        void LoadSky()
        {
            using (Bitmap colours = Assets.Picture("sky.jpg"))
            using (Bitmap solid = Assets.Picture("skyalpha.jpg"))
            using (Bitmap sheet = new Bitmap(Sheet * 3, Sheet * 2, PixelFormat.Format32bppPArgb))
            {
                Rectangle all = new Rectangle(0, 0, sheet.Width, sheet.Height);
                BitmapData c = colours.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                BitmapData s = solid.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                BitmapData to = sheet.LockBits(all, ImageLockMode.WriteOnly, sheet.PixelFormat);
                Parallel.For(0, all.Height, delegate(int y)
                {
                    byte* cp = (byte*)c.Scan0 + y * c.Stride, sp = (byte*)s.Scan0 + y * s.Stride;
                    int* o = (int*)((byte*)to.Scan0 + y * to.Stride);
                    for (int x = 0; x < all.Width; x++, cp += 3, sp += 3)
                    {
                        int a = sp[0];
                        o[x] = a << 24 | (cp[2] * a + 127) / 255 << 16 | (cp[1] * a + 127) / 255 << 8 | (cp[0] * a + 127) / 255;
                    }
                });
                colours.UnlockBits(c);
                solid.UnlockBits(s);
                sheet.UnlockBits(to);

                // brought near the size they are seen at, which is smoother than shrinking them every time
                using (Bitmap one = new Bitmap(face, face, PixelFormat.Format32bppPArgb))
                using (ImageAttributes mirror = new ImageAttributes())
                {
                    mirror.SetWrapMode(WrapMode.TileFlipXY);        // keeps the edges solid
                    for (int i = 0; i < 6; i++)
                    {
                        using (Bitmap part = sheet.Clone(new Rectangle(i % 3 * Sheet, i / 3 * Sheet, Sheet, Sheet), sheet.PixelFormat))
                        using (Graphics g = Graphics.FromImage(one))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(part, new Rectangle(0, 0, face, face), 0, 0, Sheet, Sheet, GraphicsUnit.Pixel, mirror);
                        }
                        Copy(one, sky, i * face * face);
                    }
                }
            }
        }

        static void Copy(Bitmap from, int[] to, int at)
        {
            BitmapData data = from.LockBits(new Rectangle(0, 0, from.Width, from.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < from.Height; y++)
                Marshal.Copy(new IntPtr((byte*)data.Scan0 + y * data.Stride), to, at + y * from.Width, from.Width);
            from.UnlockBits(data);
        }

        // 0 up to one value and 1 past another, eased between.
        public static float Step(float from, float to, float v)
        {
            v = Math.Max(0, Math.Min(1, (v - from) / (to - from)));
            return v * v * (3 - 2 * v);
        }

        static float Facing(float x, float y, float z, float lx, float ly, float lz)
        {
            return Math.Max(0, (x * lx + y * ly + z * lz) / (float)Math.Sqrt(lx * lx + ly * ly + lz * lz));
        }

        // The ball is lit from the top left, darkens towards its rim and has a faint varnish.
        void Shade()
        {
            for (int i = 0; i < count; i++)
            {
                float x = (i % Side + .5f - middle) / radius, y = (middle - i / Side - .5f) / radius;
                float r = (float)Math.Sqrt(x * x + y * y);
                edge[i] = 1 - Step(1 - 1.5f / radius, 1, r);
                if (edge[i] <= 0) continue;
                float z = (float)Math.Sqrt(Math.Max(0, 1 - r * r)), rim = Step(.8f, 1, r);
                depth[i] = z;
                shade[i] = 1.42f * (.62f + .5f * Facing(x, y, z, -.45f, .55f, .75f)) * (1 - .55f * rim * rim);
                shine[i] = 255 * .085f * (float)Math.Pow(Facing(x, y, z, -.36f, .46f, .81f), 26);
            }
        }

        static double[] Direction(double ra, double dec)
        {
            ra *= Math.PI / 180;
            dec *= Math.PI / 180;
            return new double[] { Math.Cos(dec) * Math.Cos(ra), Math.Cos(dec) * Math.Sin(ra), Math.Sin(dec) };
        }

        void LoadStars()
        {
            List<Star> found = new List<Star>();
            foreach (string line in Assets.Lines("stars.txt"))
            {
                string[] part = line.Split(' ');
                if (part[0] == "star")
                {
                    double[] v = Direction(Number(part[1]), Number(part[2]));
                    float bright = (float)Number(part[3]), colour = (float)Number(part[4]);
                    found.Add(new Star { X = (float)v[0], Y = (float)v[1], Z = (float)v[2],
                        R = Math.Max(.62f, 3.5f - .56f * bright), A = Math.Min(1, 1.25f - .17f * bright),
                        Kind = colour < .1f ? 0 : colour < .7f ? 1 : colour < 1.2f ? 2 : 3 });
                }
                else if (part[0] == "line") lines.Add(Curve(part));
                else if (part[0] == "name")
                {
                    double ra = Number(part[1]);
                    int rank = int.Parse(part[3], CultureInfo.InvariantCulture);
                    words.Add(new Word { Text = string.Join(" ", part, 4, part.Length - 4).ToUpperInvariant(), At = Direction(ra, Number(part[2])),
                        East = Direction(ra + 90, 0), Size = rank == 1 ? 16.5f : rank == 2 ? 13 : 10.5f, Strength = rank == 1 ? 1 : rank == 2 ? .9f : .75f });
                }
            }
            stars = found.ToArray();

            const double tilt = 23.4393 * Math.PI / 180;        // of the Earth, between the two great circles
            for (int i = 0; i <= 120; i++)
            {
                double a = i * Math.PI / 60;
                ecliptic[i * 3] = equator[i * 3] = (float)Math.Cos(a);
                equator[i * 3 + 1] = (float)Math.Sin(a);
                ecliptic[i * 3 + 1] = (float)(Math.Sin(a) * Math.Cos(tilt));
                ecliptic[i * 3 + 2] = (float)(Math.Sin(a) * Math.Sin(tilt));
            }

            // how a star's light falls off from its middle, in each of four colours
            int[] hues = { 0xcfe0ff, 0xfff6e2, 0xffe0a8, 0xffb98a };
            for (int k = 0; k < 4; k++)
            {
                glow[k] = new int[256];
                for (int i = 0; i < 256; i++)
                {
                    float t = i / 256f, white = Math.Max(0, 1 - t / .2f);
                    float a = t < .2f ? 1 : t < .3f ? 1 - (t - .2f) * 4.67f : t < .5f ? .533f - (t - .3f) * 2 : .133f * (1 - (t - .5f) * 2);
                    int c = (int)(a * 255) << 24;
                    for (int shift = 0; shift <= 16; shift += 8)
                    {
                        float own = hues[k] >> shift & 255;
                        c |= (int)((own + (255 - own) * white) * a) << shift;
                    }
                    glow[k][i] = c;
                }
            }
        }

        static double Number(string text) { return double.Parse(text, CultureInfo.InvariantCulture); }

        // Points five degrees apart at most along a constellation's line, so that it follows the ball.
        static float[] Curve(string[] part)
        {
            List<float> all = new List<float>();
            double[] from = null;
            for (int i = 1; i + 1 < part.Length; i += 2)
            {
                double[] to = Direction(Number(part[i]), Number(part[i + 1]));
                if (from != null)
                {
                    double wide = Math.Acos(Math.Min(1, from[0] * to[0] + from[1] * to[1] + from[2] * to[2]));
                    int steps = (int)Math.Ceiling(wide / (5 * Math.PI / 180));
                    for (int k = 1; k < steps; k++)
                    {
                        double a = Math.Sin(wide * (steps - k) / steps) / Math.Sin(wide), b = Math.Sin(wide * k / steps) / Math.Sin(wide);
                        for (int j = 0; j < 3; j++) all.Add((float)(from[j] * a + to[j] * b));
                    }
                }
                for (int j = 0; j < 3; j++) all.Add((float)to[j]);
                from = to;
            }
            return all.ToArray();
        }

        // The horizon: degrees round the edge, as on the border of an old map.
        void DrawRing()
        {
            using (Bitmap picture = new Bitmap(Side, Side, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(picture))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.TranslateTransform(middle, middle);
                    g.ScaleTransform(scale, scale);
                    Band(g, Smoke, Ball + 3, Ball + 44, 0, 360);
                    Circle(g, 255, Ball + 3, 2.2f);
                    Circle(g, 255, Ball + 11, 1);
                    Circle(g, 255, Ball + 18, 1);
                    Circle(g, 255, Ball + 44, 1.8f);
                    Circle(g, 204, Reach, .8f);
                    for (int i = 0; i < 72; i += 2) Band(g, Color.FromArgb(235, Brass), Ball + 11, Ball + 18, i * 5, 5);
                    using (Pen tick = new Pen(Color.FromArgb(204, Brass), 1))
                        for (int d = 0; d < 360; d += 5)
                        {
                            if (d % 90 == 0) continue;          // room for the four large letters
                            float x = (float)Math.Sin(d * Math.PI / 180), y = -(float)Math.Cos(d * Math.PI / 180), far = Ball + (d % 10 == 0 ? 24 : 21);
                            g.DrawLine(tick, x * (Ball + 18), y * (Ball + 18), x * far, y * far);
                        }
                    string[] winds = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
                    for (int d = 0; d < 360; d += 15)
                    {
                        bool wind = d % 45 == 0, main = d % 90 == 0;        // N, E, S and W stand out
                        string text = wind ? winds[d / 45] : d + "\u00b0";
                        float size = !wind ? 13 : main ? 29 : 17, drop = !wind ? 4 : main ? 9 : 5;
                        GraphicsState plain = g.Save();
                        g.RotateTransform(d);
                        g.TranslateTransform(0, -(Ball + 33));
                        if (d > 90 && d < 270) g.RotateTransform(180);      // never upside down
                        using (GraphicsPath path = wind ? Text(text, Assets.Capitals, FontStyle.Regular, size) : Text(text, Assets.Italic, FontStyle.Italic, size))
                        using (SolidBrush fill = new SolidBrush(main ? Color.FromArgb(255, 248, 226) : wind ? Ink : Brass))
                        using (Pen bold = new Pen(fill.Color, 1.1f))
                        {
                            RectangleF box = path.GetBounds();
                            g.TranslateTransform(-(box.Left + box.Right) / 2, drop);
                            if (main)
                            {
                                PointF[] at = { new PointF((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2) };
                                g.Transform.TransformPoints(at);
                                Winds[d / 90] = new PointF((at[0].X - middle) / scale, (at[0].Y - middle) / scale);
                            }
                            g.FillPath(fill, path);
                            if (main) g.DrawPath(bold, path);
                        }
                        g.Restore(plain);
                    }
                }
                Copy(picture, ring, 0);
            }
        }

        static void Circle(Graphics g, int alpha, float r, float width)
        {
            using (Pen pen = new Pen(Color.FromArgb(alpha, Brass), width)) g.DrawEllipse(pen, -r, -r, r * 2, r * 2);
        }

        // Part of a ring, or all of it.
        public static void Band(Graphics g, Color colour, float inner, float outer, float from, float sweep)
        {
            using (SolidBrush fill = new SolidBrush(colour))
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(-outer, -outer, outer * 2, outer * 2, from, sweep);
                if (sweep >= 360) path.CloseFigure();
                path.AddArc(-inner, -inner, inner * 2, inner * 2, from + sweep, -sweep);
                path.CloseFigure();
                g.FillPath(fill, path);
            }
        }

        // Two pictures may be in the making at once, and a typeface can only be used by one at a time.
        static readonly object typeface = new object();

        // Words as outlines, starting at 0 and standing on 0.
        public static GraphicsPath Text(string text, FontFamily family, FontStyle style, float size)
        {
            GraphicsPath path = new GraphicsPath();
            lock (typeface)
            {
                float rise = size * family.GetCellAscent(style) / family.GetEmHeight(style);
                using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
                    path.AddString(text, family, (int)style, size, new PointF(0, -rise), format);
            }
            return path;
        }

        // ---- drawn each time ----

        // pixels: Side x Side of them. turn: from Heavens.Turn. home: it is
        // the true sky, so the horizon counts. moon: a small picture of the moon as it is.
        public void Draw(int* pixels, double[] turn, double[][] wanderers, bool home, Bitmap moon)
        {
            Horizon(pixels, home ? 1 : TurnedAway);
            Wrap(pixels, turn);
            float[] m = Array.ConvertAll(turn, delegate(double v) { return (float)v; });
            fixed (byte* mask = cover)
            {
                Trace(mask, m, ecliptic, 1.3f, true);
                Lay(pixels, mask, Color.FromArgb(238, 92, 148), .34f);
                Trace(mask, m, equator, 1, false);
                Lay(pixels, mask, Color.FromArgb(231, 211, 164), .2f);
                foreach (float[] line in lines) Trace(mask, m, line, 1.05f, false);
                Lay(pixels, mask, Color.FromArgb(243, 230, 198), .62f);
            }
            Stars(pixels, m);
            Label(pixels, turn, wanderers);
            using (Bitmap picture = new Bitmap(Side, Side, Side * 4, PixelFormat.Format32bppPArgb, new IntPtr(pixels)))
            using (Graphics g = Graphics.FromImage(picture))
                Wander(g, turn, wanderers, moon);
        }

        // Starts the picture with the ring. This also clears what the last one had outside the ball:
        // a planet's name at the rim reaches past it.
        void Horizon(int* pixels, float strength)
        {
            if (strength != ringShown)
            {
                ringShown = strength;
                int part = (int)(strength * 256);
                for (int i = 0; i < count; i++) ringNow[i] = Dim(ring[i], part);
            }
            Marshal.Copy(ringNow, 0, new IntPtr(pixels), count);
        }

        // All four parts of a colour, times part/256.
        static int Dim(int c, int part)
        {
            uint low = ((uint)c & 0xff00ff) * (uint)part, high = ((uint)c >> 8 & 0xff00ff) * (uint)part;
            return (int)((low >> 8 & 0xff00ff) | (high & 0xff00ff00));
        }

        // This is most of the work, so it is written for speed: everything is at hand as a local, and
        // Math.Min and the like, which are slow here, are spelled out.
        void Wrap(int* pixels, double[] turn)
        {
            float rx = (float)turn[0], ry = (float)turn[1], rz = (float)turn[2], ux = (float)turn[3], uy = (float)turn[4], uz = (float)turn[5];
            float ox = (float)turn[6], oy = (float)turn[7], oz = (float)turn[8];
            float centre = middle, unit = 1 / radius;
            int side = Side, wide = face;
            int first = (int)(middle - radius), last = (int)Math.Ceiling(middle + radius), band = (last - first + 15) / 16;
            Parallel.For(0, 16, Share, delegate(int part)
            {
                fixed (int* from = sky)
                fixed (float* depths = depth, shades = shade, shines = shine, edges = edge)
                    for (int y = first + part * band; y < last && y < first + (part + 1) * band; y++)
                    {
                        float ny = (centre - y - .5f) * unit;
                        int half = (int)(Math.Sqrt(Math.Max(0, 1 - ny * ny)) * radius) + 2, left = Math.Max(0, (int)centre - half), right = Math.Min(side, (int)centre + half);
                        float bx = ny * ux, by = ny * uy, bz = ny * uz;
                        for (int x = left, i = y * side + left; x < right; x++, i++)
                        {
                            float e = edges[i];
                            if (e <= 0) continue;
                            float nx = (x + .5f - centre) * unit, z = depths[i], light = shades[i], gloss = shines[i];
                            float a, r, g, b;
                            if (z > .6f)
                            {
                                uint c = (uint)Sky(from, wide, nx * rx + bx + z * ox, nx * ry + by + z * oy, nx * rz + bz + z * oz);
                                a = c >> 24;
                                r = (c >> 16 & 255) * light;
                                g = (c >> 8 & 255) * light;
                                b = (c & 255) * light;
                            }
                            else
                            {
                                // near the rim one pixel covers a long stretch of sky, so it is averaged
                                int n = z > .35f ? 2 : z > .2f ? 4 : 6;
                                uint sa = 0, sr = 0, sg = 0, sb = 0;
                                for (int k = 0; k < n; k++)
                                {
                                    float along = 1 + ((k + .5f) / n - .5f) * unit, px = nx * along, py = along, under = 1 - px * px - ny * ny * along * along;
                                    float pz = under > 0 ? (float)Math.Sqrt(under) : 0;
                                    uint c = (uint)Sky(from, wide, px * rx + py * bx + pz * ox, px * ry + py * by + pz * oy, px * rz + py * bz + pz * oz);
                                    sa += c >> 24;
                                    sr += c >> 16 & 255;
                                    sg += c >> 8 & 255;
                                    sb += c & 255;
                                }
                                light /= n;
                                a = (float)sa / n + 51 * Step(.8f, 1, (float)Math.Sqrt(1 - z * z));
                                if (a > 255) a = 255;
                                r = sr * light;
                                g = sg * light;
                                b = sb * light;
                            }
                            r += gloss;
                            g += gloss * .93f;
                            b += gloss * .78f;
                            if (r > a) r = a;           // no colour may be brighter than its own alpha
                            if (g > a) g = a;
                            if (b > a) b = a;
                            pixels[i] = (int)(a * e + .5f) << 24 | (int)(r * e + .5f) << 16 | (int)(g * e + .5f) << 8 | (int)(b * e + .5f);
                        }
                    }
            });
        }

        // The painted sky in one direction. wide: of each side of the cube.
        static int Sky(int* from, int wide, float x, float y, float z)
        {
            float ax = x < 0 ? -x : x, ay = y < 0 ? -y : y, az = z < 0 ? -z : z, s, t, far;
            int side;
            if (ax >= ay && ax >= az) { far = ax; side = x > 0 ? 0 : 1; s = x > 0 ? -z : z; t = -y; }
            else if (ay >= az) { far = ay; side = y > 0 ? 2 : 3; s = x; t = y > 0 ? z : -z; }
            else { far = az; side = z > 0 ? 4 : 5; s = z > 0 ? x : -x; t = -y; }
            float half = wide * .5f, most = wide - 1.001f, per = half / far;
            float u = s * per + half - .5f, v = t * per + half - .5f;
            if (u < 0) u = 0; else if (u > most) u = most;
            if (v < 0) v = 0; else if (v > most) v = most;
            int iu = (int)u, iv = (int)v;
            return Blend(from + (side * wide + iv) * wide + iu, wide, (int)((u - iu) * 256), (int)((v - iv) * 256));
        }

        // The colour between four neighbours; row is how far apart the upper and lower ones are.
        static int Blend(int* p, int row, int fx, int fy)
        {
            int w11 = fx * fy >> 8, w01 = fx - w11, w10 = fy - w11, w00 = 256 - fx - fy + w11;
            uint a = (uint)p[0], b = (uint)p[1], c = (uint)p[row], d = (uint)p[row + 1];
            uint low = (a & 0xff00ff) * (uint)w00 + (b & 0xff00ff) * (uint)w01 + (c & 0xff00ff) * (uint)w10 + (d & 0xff00ff) * (uint)w11;
            uint high = (a >> 8 & 0xff00ff) * (uint)w00 + (b >> 8 & 0xff00ff) * (uint)w01 + (c >> 8 & 0xff00ff) * (uint)w10 + (d >> 8 & 0xff00ff) * (uint)w11;
            return (int)((low >> 8 & 0xff00ff) | (high & 0xff00ff00));
        }

        // Lays a colour, already times its own alpha, over a pixel. strength: 0..256.
        static void Over(int* pixel, int colour, int strength)
        {
            int c = Dim(colour, strength), alpha = c >> 24 & 255;
            *pixel = c + Dim(*pixel, 256 - alpha - (alpha >> 7));
        }

        // Adds a run of points to the cover. Where lines cross or join, the cover is no heavier.
        void Trace(byte* mask, float[] m, float[] points, float width, bool dashed)
        {
            width *= scale;
            float px = 0, py = 0, walked = 0;
            bool on = false;
            for (int i = 0; i < points.Length; i += 3)
            {
                float x = points[i], y = points[i + 1], z = points[i + 2];
                if (m[6] * x + m[7] * y + m[8] * z < .03f) { on = false; continue; }      // round the back
                float sx = middle + (m[0] * x + m[1] * y + m[2] * z) * radius, sy = middle - (m[3] * x + m[4] * y + m[5] * z) * radius;
                if (on && !dashed) Segment(mask, px, py, sx, sy, width);
                else if (on)
                {
                    float dx = sx - px, dy = sy - py, length = (float)Math.Sqrt(dx * dx + dy * dy), dash = 7 * scale, whole = 12 * scale;
                    for (float at = 0; at < length; )
                    {
                        float place = (walked + at) % whole, next = Math.Min(length, at + (place < dash ? dash - place : whole - place) + .01f);
                        if (place < dash) Segment(mask, px + dx * at / length, py + dy * at / length, px + dx * next / length, py + dy * next / length, width);
                        at = next;
                    }
                    walked += length;
                }
                px = sx;
                py = sy;
                on = true;
            }
        }

        void Segment(byte* mask, float x1, float y1, float x2, float y2, float width)
        {
            float half = width / 2, dx = x2 - x1, dy = y2 - y1, square = Math.Max(.0001f, dx * dx + dy * dy);
            int left = Math.Max(0, (int)(Math.Min(x1, x2) - half - 1)), right = Math.Min(Side - 1, (int)(Math.Max(x1, x2) + half + 1));
            int top = Math.Max(0, (int)(Math.Min(y1, y2) - half - 1)), bottom = Math.Min(Side - 1, (int)(Math.Max(y1, y2) + half + 1));
            for (int y = top; y <= bottom; y++)
                for (int x = left; x <= right; x++)
                {
                    float cx = x + .5f - x1, cy = y + .5f - y1, t = (cx * dx + cy * dy) / square;
                    t = t < 0 ? 0 : t > 1 ? 1 : t;
                    cx -= dx * t;
                    cy -= dy * t;
                    float into = half + .5f - (float)Math.Sqrt(cx * cx + cy * cy);
                    if (into <= 0) continue;
                    byte c = (byte)(255 * Math.Min(into, Math.Min(1, width)));
                    if (mask[y * Side + x] < c) mask[y * Side + x] = c;
                }
        }

        // Colours everything in the cover, and clears it for the next.
        void Lay(int* pixels, byte* mask, Color colour, float strength)
        {
            int part = (int)(strength * 257), c = colour.ToArgb();
            for (int i = 0; i < count; i++)
                if (mask[i] != 0)
                {
                    Over(pixels + i, c, mask[i] * part >> 8);
                    mask[i] = 0;
                }
        }

        void Stars(int* pixels, float[] m)
        {
            foreach (Star star in stars)
            {
                float z = m[6] * star.X + m[7] * star.Y + m[8] * star.Z;
                if (z < .02f) continue;
                float x = middle + (m[0] * star.X + m[1] * star.Y + m[2] * star.Z) * radius, y = middle - (m[3] * star.X + m[4] * star.Y + m[5] * star.Z) * radius;
                float r = star.R * scale * 3.1f * (.6f + .4f * z);
                int strength = (int)(256 * star.A * Math.Min(1, z * 4));
                float steps = 255.9f / r;
                int[] light = glow[star.Kind];
                int left = Math.Max(0, (int)(x - r)), right = Math.Min(Side - 1, (int)(x + r)), top = Math.Max(0, (int)(y - r)), bottom = Math.Min(Side - 1, (int)(y + r));
                for (int py = top; py <= bottom; py++)
                    for (int px = left; px <= right; px++)
                    {
                        // averaged over four points, as the heart of a small star is less than a pixel
                        int a = 0, red = 0, g = 0, b = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            float dx = px + (k & 1) * .5f + .25f - x, dy = py + (k >> 1) * .5f + .25f - y;
                            float d = dx * dx + dy * dy;
                            if (d >= r * r) continue;
                            int c = light[(int)((float)Math.Sqrt(d) * steps)];
                            a += c >> 24 & 255;
                            red += c >> 16 & 255;
                            g += c >> 8 & 255;
                            b += c & 255;
                        }
                        if (a > 3) Over(pixels + py * Side + px, a >> 2 << 24 | red >> 2 << 16 | g >> 2 << 8 | b >> 2, strength);
                    }
            }
        }

        // ---- names ----

        // How far a direction goes along one of the globe's own: 0 right, 1 up, 2 towards you.
        static double Along(double[] turn, int row, double[] v) { return turn[row * 3] * v[0] + turn[row * 3 + 1] * v[1] + turn[row * 3 + 2] * v[2]; }

        // The constellations' names, printed on the ball letter by letter.
        void Label(int* pixels, double[] turn, double[][] wanderers)
        {
            foreach (Word word in words)
            {
                if (Along(turn, 2, word.At) < .2) continue;
                double[] at = MakeWay(word.At, turn, wanderers), east = word.East;
                double z = Along(turn, 2, at), flip = Along(turn, 0, east) < 0 ? -1 : 1;       // never upside down, past the pole
                int strength = (int)(256 * Math.Min(1, Math.Max(0, (z - .2) / .3)) * word.Strength);
                if (strength <= 0) continue;

                double[] up = { at[1] * east[2] - at[2] * east[1], at[2] * east[0] - at[0] * east[2], at[0] * east[1] - at[1] * east[0] };
                double ex = Along(turn, 0, east) * flip, ey = Along(turn, 1, east) * flip, ax = Along(turn, 0, at), ay = Along(turn, 1, at);
                float nx = (float)(Along(turn, 0, up) * flip), ny = (float)(Along(turn, 1, up) * flip);

                if (word.Wide == null) word.Wide = Widths(word.Text, word.Size * scale);
                float gone = 0;
                foreach (float wide in word.Wide) gone -= wide / 2;
                for (int i = 0; i < word.Text.Length; i++)
                {
                    double t = (gone + word.Wide[i] / 2) / radius, c = Math.Cos(t), s = Math.Sin(t);
                    gone += word.Wide[i];
                    if (word.Text[i] == ' ') continue;
                    Print(pixels, StampOf(word.Text[i], word.Size), strength,
                        middle + (float)(ax * c + ex * s) * radius, middle - (float)(ay * c + ey * s) * radius,
                        (float)(ex * c - ax * s), -(float)(ey * c - ay * s), -nx, ny);
                }
            }
        }

        // The place for a name, moved up or down when a planet's name would be in the way.
        double[] MakeWay(double[] at, double[] turn, double[][] wanderers)
        {
            double x = Along(turn, 0, at) * radius, y = Along(turn, 1, at) * radius;
            foreach (double[] other in wanderers)
            {
                if (Along(turn, 2, other) <= .04) continue;
                double ox = Along(turn, 0, other) * radius + 25 * scale, oy = Along(turn, 1, other) * radius;
                if (Math.Abs(ox - x) >= 80 * scale || Math.Abs(oy - y) >= 20 * scale) continue;
                double move = (y >= oy ? 24 : -24) * scale / radius, length = 0;
                double[] moved = new double[3];
                for (int i = 0; i < 3; i++) { moved[i] = at[i] + turn[3 + i] * move; length += moved[i] * moved[i]; }
                for (int i = 0; i < 3; i++) moved[i] /= Math.Sqrt(length);
                return moved;
            }
            return at;
        }

        // How far each letter moves the next along, with a little space between.
        static float[] Widths(string text, float size) { return Widths(text, size, Assets.Capitals, FontStyle.Regular, .2f); }

        public static float[] Widths(string text, float size, FontFamily family, FontStyle style, float space = .08f)
        {
            float[] wide = new float[text.Length];
            lock (typeface)
            using (Bitmap any = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(any))
            using (Font font = new Font(family, 200, style, GraphicsUnit.Pixel))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                for (int i = 0; i < wide.Length; i++) wide[i] = (g.MeasureString(text.Substring(i, 1), font, 9999, format).Width / 200 + space) * size;
            }
            return wide;
        }

        // Each letter is drawn once, at twice its size and with a dark edge. After that it is copied.
        Stamp StampOf(char letter, float size)
        {
            string key = letter + size.ToString(CultureInfo.InvariantCulture);
            Stamp stamp;
            if (stamps.TryGetValue(key, out stamp)) return stamp;
            float big = size * scale * 2;
            stamp = new Stamp { Side = (int)Math.Ceiling(big * 1.7f) + 2 };
            stamp.Pixels = new int[stamp.Side * stamp.Side];
            using (Bitmap picture = new Bitmap(stamp.Side, stamp.Side, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(picture))
                using (GraphicsPath path = Text(letter.ToString(), Assets.Capitals, FontStyle.Regular, big))
                using (Pen dark = new Pen(Color.FromArgb(158, 10, 16, 24), 5.2f * scale))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(246, 234, 208)))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    dark.LineJoin = LineJoin.Round;
                    float wide = Widths(letter.ToString(), big)[0] - big * .2f;
                    g.TranslateTransform(stamp.Side / 2f - wide / 2, stamp.Side / 2f + big * .32f);
                    g.DrawPath(dark, path);
                    g.FillPath(fill, path);
                    RectangleF box = path.GetBounds();
                    box.Offset(-wide / 2, big * .32f);
                    box.Inflate(2.6f * scale + 1, 2.6f * scale + 1);
                    stamp.Used = box;
                }
                Copy(picture, stamp.Pixels, 0);
            }
            return stamps[key] = stamp;
        }

        // One letter with its middle at x, y. a is the way it runs and b the way it stands, downwards;
        // both are shorter where the ball curves away.
        void Print(int* pixels, Stamp stamp, int strength, float x, float y, float ax, float ay, float bx, float by)
        {
            float area = ax * by - ay * bx;
            if (Math.Abs(area) < .05f) return;
            // the space it takes up: the corners of what is used of the stamp, which is at twice the size
            float l = stamp.Used.Left / 2, r = stamp.Used.Right / 2, t = stamp.Used.Top / 2, b = stamp.Used.Bottom / 2;
            int left = Math.Max(0, (int)(x + Math.Min(l * ax, r * ax) + Math.Min(t * bx, b * bx))), right = Math.Min(Side - 1, (int)(x + Math.Max(l * ax, r * ax) + Math.Max(t * bx, b * bx)));
            int top = Math.Max(0, (int)(y + Math.Min(l * ay, r * ay) + Math.Min(t * by, b * by))), bottom = Math.Min(Side - 1, (int)(y + Math.Max(l * ay, r * ay) + Math.Max(t * by, b * by)));
            float ux = by / area * 2, uy = -bx / area * 2, vx = -ay / area * 2, vy = ax / area * 2, centre = stamp.Side / 2f - .5f, most = stamp.Side - 1.001f;
            fixed (int* from = stamp.Pixels)
                for (int py = top; py <= bottom; py++)
                    for (int px = left; px <= right; px++)
                    {
                        // a quarter of each of four points, two of the colour's parts at a time
                        int even = 0, odd = 0;
                        for (int k = 0; k < 4; k++)
                        {
                            float dx = px + (k & 1) * .5f + .25f - x, dy = py + (k >> 1) * .5f + .25f - y;
                            float u = dx * ux + dy * uy + centre, v = dx * vx + dy * vy + centre;
                            if (u < 0 || v < 0 || u >= most || v >= most) continue;
                            int iu = (int)u, iv = (int)v, c = Blend(from + iv * stamp.Side + iu, stamp.Side, (int)((u - iu) * 256), (int)((v - iv) * 256));
                            even += c >> 2 & 0x3f003f;
                            odd += c >> 10 & 0x3f003f;
                        }
                        if (odd > 0xffff) Over(pixels + py * Side + px, even | odd << 8, strength);
                    }
        }

        // ---- sun, moon and planets ----

        // in the order of Heavens.Names
        static readonly int[] Colours = { 0xffb347, 0xf4e8c8, 0xcbbfae, 0xfff3d6, 0xff7a52, 0xffd9a0, 0xe8cf8e };

        void Wander(Graphics g, double[] turn, double[][] wanderers, Bitmap moon)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TranslateTransform(middle, middle);
            g.ScaleTransform(scale, scale);

            List<RectangleF> taken = new List<RectangleF>();        // what the names must keep clear of
            PointF[] at = new PointF[wanderers.Length];
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = new PointF((float)Along(turn, 0, wanderers[i]) * Ball, -(float)Along(turn, 1, wanderers[i]) * Ball);
                if (Along(turn, 2, wanderers[i]) >= .04) taken.Add(new RectangleF(at[i].X - 8, at[i].Y - 8, 16, 16));
            }
            for (int i = 0; i < at.Length; i++)
            {
                double z = Along(turn, 2, wanderers[i]);
                if (z < .04) continue;
                int alpha = (int)(255 * Math.Min(1, z * 5));
                string name = Heavens.Names[i];
                float x = at[i].X, y = at[i].Y, r = i < 2 ? 9 : name == "Mercury" ? 3.6f : 4.8f;
                Color colour = Color.FromArgb(alpha, Color.FromArgb(Colours[i]));
                using (SolidBrush dark = new SolidBrush(Color.FromArgb(alpha * 140 / 255, 8, 12, 20))) g.FillEllipse(dark, x - r - 3, y - r - 3, r * 2 + 6, r * 2 + 6);
                if (name == "Sun")
                    using (Pen ray = new Pen(colour, 1.5f))
                        for (int k = 0; k < 16; k++)
                        {
                            float c = (float)Math.Cos(k * Math.PI / 8), s = (float)Math.Sin(k * Math.PI / 8), far = k % 2 == 0 ? 18 : 14;
                            g.DrawLine(ray, x + c * 11, y + s * 11, x + c * far, y + s * far);
                        }
                if (name == "Moon") g.DrawImage(moon, x - r * 1.15f, y - r * 1.15f, r * 2.3f, r * 2.3f);
                else
                    using (SolidBrush fill = new SolidBrush(colour)) g.FillEllipse(fill, x - r, y - r, r * 2, r * 2);
                if (name == "Saturn")
                {
                    GraphicsState plain = g.Save();
                    g.TranslateTransform(x, y);
                    g.RotateTransform(-23);
                    using (Pen pen = new Pen(colour, 1.3f)) g.DrawEllipse(pen, -r * 1.9f, -r * .6f, r * 3.8f, r * 1.2f);
                    g.Restore(plain);
                }
                if (name != "Sun")
                    using (Pen round = new Pen(Color.FromArgb(alpha * 7 / 10, colour), 1)) g.DrawEllipse(round, x - r - 3, y - r - 3, r * 2 + 6, r * 2 + 6);
                Caption(g, name, x, y, r + (name == "Sun" ? 13 : 8), x > Ball * .6f, alpha, name == "Sun" ? Color.FromArgb(255, 208, 137) : Color.FromArgb(255, 244, 218), taken);
            }
        }

        // A planet's name beside it, where nothing else is written.
        void Caption(Graphics g, string name, float x, float y, float away, bool toLeft, int alpha, Color colour, List<RectangleF> taken)
        {
            GraphicsPath path;
            if (!captions.TryGetValue(name, out path)) captions[name] = path = Text(name, Assets.Italic, FontStyle.Italic, 17);
            RectangleF box = path.GetBounds(), best = RectangleF.Empty;
            for (int k = 0; k < 6; k++)
            {
                bool left = toLeft ^ k % 2 == 1;
                float down = k < 2 ? 5 : k < 4 ? 20 : -10;
                RectangleF spot = new RectangleF(left ? x - away - box.Width : x + away, y + down - 12, box.Width, 15);
                bool free = !taken.Exists(delegate(RectangleF other) { return other.IntersectsWith(spot); });
                if (k == 0 || free) best = spot;
                if (free) break;
            }
            taken.Add(best);
            GraphicsState plain = g.Save();
            g.TranslateTransform(best.X - box.X, best.Y + 12);
            using (Pen dark = new Pen(Color.FromArgb(alpha * 4 / 5, 8, 12, 20), 3.4f))
            using (SolidBrush fill = new SolidBrush(Color.FromArgb(alpha, colour)))
            {
                dark.LineJoin = LineJoin.Round;
                g.DrawPath(dark, path);
                g.FillPath(fill, path);
            }
            g.Restore(plain);
        }

        public void Dispose()
        {
            foreach (GraphicsPath path in captions.Values) path.Dispose();
        }
    }
}
