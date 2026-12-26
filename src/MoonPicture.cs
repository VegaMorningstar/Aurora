using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;

namespace Aurora
{
    // Draws the moon as it is at a moment, from NASA's map and height measurements: the sun lights it
    // from the true side, and the craters along the dark edge catch the light.
    sealed unsafe class MoonPicture
    {
        // The map covers 100 degrees each way from the middle of the near side, which is all that is
        // ever seen. In it, one above the other: how bright the ground is, then how it slopes to the
        // east and to the north.
        const int W = 1138, H = 1024;
        const float PerRadian = 2048 / 6.2831853f;
        const float Relief = 1.9f;          // the slopes are drawn this much steeper than they are
        const int Finest = 3;               // each pixel is averaged over this many, squared
        const int Quick = 2;                // while the moon is being turned through its month

        public const float Reach = 139;     // half of the moon and its dial, in their own units
        const float Across = Inner * 2;     // the moon alone, which fills the dial

        readonly byte[] map = new byte[W * H * 3];
        Bitmap polish, teeth;               // the shine on the dial and the teeth round it, for the size last drawn

        public MoonPicture()
        {
            using (Bitmap file = Assets.Picture("moon.jpg"))
            {
                BitmapData data = file.LockBits(new Rectangle(0, 0, W, H * 3), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                for (int y = 0; y < H * 3; y++)
                {
                    byte* row = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < W; x++) map[y * W + x] = row[x * 3];
                }
                file.UnlockBits(data);
            }
        }

        static float At(byte* map, int part, float x, float y)
        {
            x = Math.Max(0, Math.Min(W - 1.01f, x));
            y = Math.Max(0, Math.Min(H - 1.01f, y));
            int ix = (int)x, iy = (int)y;
            float fx = x - ix, fy = y - iy;
            byte* p = map + (part * H + iy) * W + ix;
            return (p[0] * (1 - fx) + p[1] * fx) * (1 - fy) + (p[W] * (1 - fx) + p[W + 1] * fx) * fy;
        }

        // Just the moon, filling a square of this many pixels, turned from north-up by lean degrees.
        public Bitmap Disc(DateTime utc, int side, bool quick = false, double lean = 0)
        {
            int fine = quick ? Quick : Finest;
            double[][] axes;
            double[] sun;
            Heavens.MoonFace(utc, lean, out axes, out sun);
            float[] m = new float[9];
            for (int i = 0; i < 9; i++) m[i] = (float)axes[i / 3][i % 3];
            // the sun by the moon's own axes
            float lx = (float)(sun[0] * m[0] + sun[1] * m[1] + sun[2] * m[2]);
            float ly = (float)(sun[0] * m[3] + sun[1] * m[4] + sun[2] * m[5]);
            float lz = (float)(sun[0] * m[6] + sun[1] * m[7] + sun[2] * m[8]);

            // how much the edge darkens, so that it looks round as the globe does. Less for a thin crescent,
            // which is nothing but edge
            float round = .48f * GlobePicture.Step(.12f, .65f, (1 + (float)sun[2]) / 2);

            Bitmap picture = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            BitmapData data = picture.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.WriteOnly, picture.PixelFormat);
            byte* pixels = (byte*)data.Scan0;
            int stride = data.Stride;
            Parallel.For(0, side, delegate(int y)
            {
                fixed (byte* from = map)
                {
                    byte* to = pixels + y * stride;
                    for (int x = 0; x < side; x++, to += 4)
                    {
                        float r = 0, g = 0, b = 0;
                        int hits = 0;
                        for (int k = 0; k < fine * fine; k++)
                        {
                            float nx = (x + (k % fine + .5f) / fine) * 2 / side - 1, ny = 1 - (y + (k / fine + .5f) / fine) * 2 / side;
                            float left = 1 - nx * nx - ny * ny;
                            if (left <= 0) continue;
                            hits++;
                            float nz = (float)Math.Sqrt(left);
                            float bx = nx * m[0] + ny * m[1] + nz * m[2], by = nx * m[3] + ny * m[4] + nz * m[5], bz = nx * m[6] + ny * m[7] + nz * m[8];
                            float u = (float)Math.Atan2(by, bx) * PerRadian + W / 2f - .5f;
                            float v = (float)Math.Acos(Math.Max(-1, Math.Min(1, bz))) * PerRadian - .5f;

                            float t = (float)Math.Pow(At(from, 0, u, v) / 255, 1.25) * 1.35f;
                            // the ground's own tilt, against the direction straight up from it
                            float east = (At(from, 1, u, v) / 127.5f - 1) * .5f * Relief, north = (At(from, 2, u, v) / 127.5f - 1) * .5f * Relief;
                            float flat = Math.Max(.001f, (float)Math.Sqrt(bx * bx + by * by)), ex = -by / flat, ey = bx / flat;
                            float tx = bx - ex * east + bz * ey * north, ty = by - ey * east - bz * ex * north, tz = bz - flat * north;
                            float mu = (tx * lx + ty * ly + tz * lz) / (float)Math.Sqrt(tx * tx + ty * ty + tz * tz);

                            float day = Math.Max(0, mu);
                            float lit = t * 1.5f * GlobePicture.Step(-.02f, .07f, mu) * day / (day + nz * .55f + .06f);
                            float rim = GlobePicture.Step(.62f, 1, (float)Math.Sqrt(1 - left));
                            float ball = 1 - round * rim * rim;
                            lit *= ball;
                            float earth = (.35f + t) * .55f * ball;        // earthlight, on the dark side
                            r += Math.Min(1, (.98f + .02f * t) * lit + .10f * earth);
                            g += Math.Min(1, (.90f + .07f * t) * lit + .13f * earth);
                            b += Math.Min(1, (.74f + .14f * t) * lit + .19f * earth);
                        }
                        float part = 255f / (fine * fine);
                        to[0] = (byte)(b * part + .5f);
                        to[1] = (byte)(g * part + .5f);
                        to[2] = (byte)(r * part + .5f);
                        to[3] = (byte)(hits * part + .5f);
                    }
                }
            });
            picture.UnlockBits(data);
            return picture;
        }

        static string Roman(int n)
        {
            string[] tens = { "", "X", "XX", "XXX" }, ones = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX" };
            return tens[n / 10] + ones[n % 10];
        }

        // ---- the dial: the bezel of a diver's watch, with the moon's month going round it once ----

        public const float Inner = 117, Outer = 132;
        static readonly Color Black = Color.FromArgb(20, 22, 28), Arrow = Color.FromArgb(255, 226, 150), White = Color.FromArgb(226, 222, 211);
        // the month and the year: espresso brown on the white of the dial, gold on the black
        static readonly Color Espresso = Color.FromArgb(70, 40, 22), Gold = Color.FromArgb(236, 190, 84);

        // The moon in its dial, with 0,0 in the middle of the canvas. Black is the part of the month that
        // has gone, from the new moon at the top; white is still to come. An arrow stands between them.
        public void Draw(Graphics g, DateTime utc, float scale, bool quick = false, double lean = 0)
        {
            int side = (int)Math.Round(Across * scale);
            using (Bitmap disc = Disc(utc, side, quick, lean))
            {
                GraphicsState plain = g.Save();
                int corner = (int)Math.Round(g.Transform.OffsetX - side / 2f);
                g.ResetTransform();
                g.DrawImageUnscaled(disc, corner, corner);
                g.Restore(plain);
            }
            float gone = (float)Heavens.Phase(utc);
            Seam(g, (1 - (float)Math.Cos(gone * Math.PI / 180)) / 2);
            double[] days = Heavens.Days(utc);
            string full = Roman(Heavens.FullMoonDay(utc));
            DateTime there = Heavens.Clocks(utc);
            int whole = (int)Math.Ceiling(Reach * scale) * 2;
            if (polish == null || polish.Width != whole)
            {
                polish = Glaze(whole, scale);
                teeth = Teeth(whole, g);
            }
            Lay(g, teeth);
            Face(g, White, polish);
            Marks(g, Black, days, full, there);
            // the dial again with its colours turned round, of which only the part that has gone is used
            using (Bitmap other = new Bitmap(whole, whole, PixelFormat.Format32bppPArgb))
            using (GraphicsPath slice = new GraphicsPath())
            using (Matrix place = g.Transform)
            {
                using (Graphics o = Graphics.FromImage(other))
                {
                    o.SmoothingMode = g.SmoothingMode;
                    o.PixelOffsetMode = g.PixelOffsetMode;
                    o.Transform = place;
                    Face(o, Black, polish);
                    Marks(o, White, days, full, there);
                }
                if (gone > .1f)
                    using (TextureBrush fill = new TextureBrush(other))
                    {
                        slice.AddArc(-Outer, -Outer, Outer * 2, Outer * 2, -90, gone);
                        slice.AddArc(-Inner, -Inner, Inner * 2, Inner * 2, gone - 90, -gone);
                        slice.CloseFigure();
                        slice.Transform(place);
                        GraphicsState plain = g.Save();
                        g.ResetTransform();
                        g.FillPath(fill, slice);
                        g.Restore(plain);
                    }
            }

            using (Pen edge = new Pen(GlobePicture.Brass, 1.5f))
            {
                g.DrawEllipse(edge, -Outer, -Outer, Outer * 2, Outer * 2);
                g.DrawEllipse(edge, -Inner, -Inner, Inner * 2, Inner * 2);
            }
            Shadow(g, utc, lean);   // across the brass rim as well, which is nearest the moon
            Pointer(g, 0, 10, Outer + 1, Inner - 3, GlobePicture.Brass);
            Pip(g);
            Pointer(g, gone, 9, Outer + 1, Inner - 6, Arrow);
        }

        // The shadow where the moon meets the dial, a little deeper at the lower right. lit: how much of
        // the moon is, 0..1. A thin crescent lies right at the edge, so the shadow is fainter then.
        static void Seam(Graphics g, float lit)
        {
            using (Pen soft = new Pen(Color.FromArgb(5 + (int)(29 * GlobePicture.Step(.1f, .6f, lit)), 0, 0, 0)))
                for (int k = 1; k <= 5; k++)
                {
                    float r = Inner - k * .55f;
                    soft.Width = k * 1.1f;
                    g.DrawEllipse(soft, -r - k * .12f, -r - k * .16f, r * 2, r * 2);
                }
        }

        // The moon stands proud of the dial, so its dark side throws a shadow there, away from the sun. It
        // is longest at the quarters, when the light comes from the side, and gone at the full moon.
        static void Shadow(Graphics g, DateTime utc, double lean)
        {
            double[][] axes;
            double[] sun;
            Heavens.MoonFace(utc, lean, out axes, out sun);
            const float most = 8.5f;
            const int layers = 14;
            float x = -(float)sun[0] * most, y = (float)sun[1] * most, length = (float)Math.Sqrt(x * x + y * y);
            if (length < .3f) return;
            GraphicsState plain = g.Save();
            using (GraphicsPath dial = new GraphicsPath())
            using (SolidBrush soft = new SolidBrush(Color.FromArgb(18, 6, 8, 16)))
            {
                dial.AddEllipse(-Outer, -Outer, Outer * 2, Outer * 2);
                const float rim = Inner - 1.2f;
                dial.AddEllipse(-rim, -rim, rim * 2, rim * 2);
                g.SetClip(dial, CombineMode.Intersect);
                for (int k = 1; k <= layers; k++)
                {
                    float part = (float)k / layers, r = Inner + .5f * length * part;
                    g.FillEllipse(soft, x * part - r, y * part - r, r * 2, r * 2);
                }
            }
            g.Restore(plain);
        }

        // The dial in one colour, polished.
        static void Face(Graphics g, Color colour, Bitmap shine)
        {
            GlobePicture.Band(g, colour, Inner, Outer, 0, 360);
            Lay(g, shine);
        }

        // A picture the size of the whole canvas, laid over it.
        static void Lay(Graphics g, Bitmap picture)
        {
            GraphicsState plain = g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(picture, 0, 0);
            g.Restore(plain);
        }

        // The teeth that a diver turns the bezel by, cut into its brass edge. Each has a flat top and two
        // sloping sides, lit from the top left like the pointers.
        static Bitmap Teeth(int side, Graphics like)
        {
            const int count = 120;
            const float root = Outer - .5f, tip = Outer + 4.4f;
            Bitmap picture = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(picture))
            using (Pen cut = new Pen(Color.FromArgb(190, 22, 16, 8), 1.1f))
            {
                g.SmoothingMode = like.SmoothingMode;
                g.PixelOffsetMode = like.PixelOffsetMode;
                g.Transform = like.Transform;
                GlobePicture.Band(g, Tone(GlobePicture.Brass, .42f), root, Outer + 1.5f, 0, 360);      // the brass at the foot of them
                cut.LineJoin = LineJoin.Round;
                for (int i = 0; i < count; i++)
                {
                    float at = i * 360f / count, pitch = 360f / count;
                    PointF a = On(at - pitch * .46f, root), b = On(at - pitch * .2f, tip), c = On(at + pitch * .2f, tip), d = On(at + pitch * .46f, root);
                    PointF m = On(at - pitch * .12f, root), n = On(at + pitch * .12f, root);
                    g.DrawLines(cut, new PointF[] { a, b, c, d });
                    Facet(g, at - 62, a, b, m);
                    Facet(g, at + 62, n, c, d);
                    Facet(g, at, m, b, c, n);
                }
            }
            return picture;
        }

        // A point at an angle from the top.
        static PointF On(float angle, float radius)
        {
            return new PointF((float)Math.Sin(angle * Math.PI / 180) * radius, -(float)Math.Cos(angle * Math.PI / 180) * radius);
        }

        // One side of a tooth. facing: the way it looks, as an angle from the top.
        static void Facet(Graphics g, float facing, params PointF[] shape)
        {
            PointF way = On(facing, 1);
            using (SolidBrush fill = new SolidBrush(Tone(GlobePicture.Brass, .8f + .52f * (-.6f * way.X - .8f * way.Y)))) g.FillPolygon(fill, shape);
        }

        // The glints on the dial: how far round from the top, how wide, both in degrees, and how strong.
        static readonly float[][] Glints = {
            new float[] { 44, 13, .30f }, new float[] { 68, 3.5f, .17f }, new float[] { -40, 15, .30f }, new float[] { -64, 3.5f, .15f }, new float[] { 222, 14, .13f } };

        // The polish of ceramic, to be laid over the dial. Its face leans out a little and is rounded off
        // at both edges, so the side away from the light is a shade darker, and the glints cross it aslant.
        static Bitmap Glaze(int side, float scale)
        {
            Bitmap picture = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            BitmapData data = picture.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.WriteOnly, picture.PixelFormat);
            for (int y = 0; y < side; y++)
            {
                int* row = (int*)((byte*)data.Scan0 + y * data.Stride);
                for (int x = 0; x < side; x++)
                {
                    float px = (x + .5f - side / 2f) / scale, py = (side / 2f - y - .5f) / scale, r = (float)Math.Sqrt(px * px + py * py);
                    float u = (r - (Inner + Outer) / 2) / ((Outer - Inner) / 2);        // -1 at the inner edge, 1 at the outer
                    row[x] = 0;
                    if (u <= -1 || u >= 1) continue;
                    float lean = .12f + .75f * u * u * u * u * u, nx = px / r * lean, ny = py / r * lean, nz = 1 / (float)Math.Sqrt(1 + lean * lean);
                    nx *= nz;
                    ny *= nz;
                    float angle = (float)(Math.Atan2(px, py) * 180 / Math.PI) + u * 5, clear = 1;
                    float within = 1 - GlobePicture.Step(.55f, .9f, Math.Abs(u));
                    foreach (float[] glint in Glints)
                    {
                        float off = (float)Heavens.Wrap(angle - glint[0]) / glint[1];
                        clear *= 1 - glint[2] * within * (float)Math.Exp(-off * off);
                    }
                    // a fine bright line where the outer edge turns over, towards the light
                    clear *= 1 - .35f * (float)Math.Exp(-(u - .86f) * (u - .86f) * 160) * Math.Max(0, ny * .8f - nx * .6f) * 2;
                    float shade = Math.Max(0, Math.Min(.34f, .10f - .55f * (ny * .8f - nx * .6f) + .18f * u * u * u * u));
                    int light = (int)((1 - clear) * 255 + .5f), alpha = (int)((1 - clear * (1 - shade)) * 255 + .5f);
                    row[x] = alpha << 24 | light << 16 | light << 8 | light;
                }
            }
            picture.UnlockBits(data);
            return picture;
        }

        // there: the time shown, by the clocks in Abu Dhabi. Its year stands at the first quarter and its
        // month at the last, in place of their marks.
        static void Marks(Graphics g, Color colour, double[] days, string full, DateTime there)
        {
            float middle = (Inner + Outer) / 2, half, year, month;
            Color figure = colour == Black ? Espresso : Gold;
            using (FontFamily plain = Figures())
            {
                half = Curved(g, full, 180, middle, Assets.Capitals, FontStyle.Regular, 14, .7f, colour);
                year = Curved(g, (there.Year % 100).ToString("00"), 90, middle, plain, FontStyle.Bold, 14, 0, figure);
                month = Curved(g, there.Month.ToString(), 270, middle, plain, FontStyle.Bold, 14, 0, figure);
                for (int i = 0; i < days.Length; i++)
                {
                    int day = i + 1;
                    float at = (float)days[i];
                    if (day == 5 || day == 10 || day == 20 || day == 25) { Curved(g, day.ToString(), at, middle, plain, FontStyle.Bold, 12.5f, 0, colour); continue; }
                    // clear of the date, the year, the month and the pointer at the top
                    if (Math.Abs(at - 180) < half + 2 || Math.Abs(at - 90) < year + 2 || Math.Abs(at - 270) < month + 2 || at < 6 || at > 354) continue;
                    Bar(g, at, 1.5f, colour);
                }
            }
        }

        static void Bar(Graphics g, float at, float wide, Color colour)
        {
            GraphicsState level = g.Save();
            g.RotateTransform(at);
            using (Pen pen = new Pen(colour, wide)) g.DrawLine(pen, 0, -(Inner + 3.5f), 0, -(Outer - 3.5f));
            g.Restore(level);
        }

        // The plain figures of a watch: Bahnschrift comes with Windows 10 and later.
        static FontFamily Figures()
        {
            try { return new FontFamily("Bahnschrift"); }
            catch (ArgumentException) { return new FontFamily("Segoe UI"); }
        }

        // A marker of polished metal that points in towards the moon, with bevelled sides: each catches
        // the light, from the top left, by the way it faces. wide: half of its outer side.
        public static void Pointer(Graphics g, float at, float wide, float from, float to, Color metal)
        {
            float deep = from - to, slope = (float)Math.Sqrt(wide * wide + deep * deep);
            PointF[] rim = { new PointF(-wide, -from), new PointF(wide, -from), new PointF(0, -to) };
            // the middle that all three sides are as far from, and the flat face round it
            float inside = wide * deep / (wide + slope);
            PointF heart = new PointF(0, -from + inside);
            PointF[] face = Array.ConvertAll(rim, delegate(PointF p) { return new PointF(heart.X + (p.X - heart.X) * .52f, heart.Y + (p.Y - heart.Y) * .52f); });

            GraphicsState level = g.Save();
            g.RotateTransform(at);
            double turn = at * Math.PI / 180, sin = Math.Sin(turn), cos = Math.Cos(turn);
            // the shadow falls away from the light, whichever way the marker is turned
            float sx = (float)(.9 * cos + 1.5 * sin), sy = (float)(-.9 * sin + 1.5 * cos);
            g.TranslateTransform(sx, sy);
            for (int k = 3; k > 0; k--)
                using (Pen soft = new Pen(Color.FromArgb(46, 0, 0, 0), k * 1.3f))
                {
                    soft.LineJoin = LineJoin.Round;
                    g.DrawPolygon(soft, rim);
                }
            g.TranslateTransform(-sx, -sy);
            using (Pen line = new Pen(Color.FromArgb(210, 24, 18, 10), 1.5f))
            using (SolidBrush under = new SolidBrush(Tone(metal, .8f)))
            {
                line.LineJoin = LineJoin.Round;
                g.DrawPolygon(line, rim);
                g.FillPolygon(under, rim);      // so that nothing shows between the sides
            }
            for (int k = 0; k < 3; k++)
            {
                int next = (k + 1) % 3;
                float ox = rim[next].Y - rim[k].Y, oy = rim[k].X - rim[next].X, length = (float)Math.Sqrt(ox * ox + oy * oy);
                double wx = (ox * cos - oy * sin) / length, wy = (ox * sin + oy * cos) / length;        // the way it faces, on the screen
                using (SolidBrush side = new SolidBrush(Tone(metal, (float)(.86 + .58 * (-.6 * wx - .8 * wy)))))
                    g.FillPolygon(side, new PointF[] { rim[k], rim[next], face[next], face[k] });
            }
            using (LinearGradientBrush polish = new LinearGradientBrush(new PointF(-wide, -from), new PointF(wide * .6f, -to), Tone(metal, 1.3f), Tone(metal, .8f)))
            {
                ColorBlend sheen = new ColorBlend();
                sheen.Colors = new Color[] { Tone(metal, 1.05f), Tone(metal, 1.38f), Tone(metal, .98f), Tone(metal, .8f) };
                sheen.Positions = new float[] { 0, .38f, .6f, 1 };
                polish.InterpolationColors = sheen;
                g.FillPolygon(polish, face);
            }
            g.Restore(level);
        }

        // A colour made darker, or lighter towards white past 1.
        static Color Tone(Color c, float by)
        {
            if (by <= 1) return Color.FromArgb((int)(c.R * by), (int)(c.G * by), (int)(c.B * by));
            float white = Math.Min(1, (by - 1) * 1.7f);
            return Color.FromArgb((int)(c.R + (255 - c.R) * white), (int)(c.G + (255 - c.G) * white), (int)(c.B + (255 - c.B) * white));
        }

        // The dot of white ceramic set into the marker at the top, rounded like a bead.
        static void Pip(Graphics g)
        {
            const float r = 3.5f, y = -(Outer + 1) + 5.9f;
            using (SolidBrush seat = new SolidBrush(Color.FromArgb(200, 46, 34, 16))) g.FillEllipse(seat, -r - .9f, y - r - .9f, r * 2 + 1.8f, r * 2 + 1.8f);
            using (GraphicsPath bead = new GraphicsPath())
            {
                bead.AddEllipse(-r, y - r, r * 2, r * 2);
                using (PathGradientBrush round = new PathGradientBrush(bead))
                {
                    round.CenterPoint = new PointF(-r * .3f, y - r * .35f);
                    round.CenterColor = Color.White;
                    round.SurroundColors = new Color[] { Color.FromArgb(206, 203, 194) };
                    round.FocusScales = new PointF(.45f, .45f);
                    g.FillPath(round, bead);
                }
            }
        }

        // Words that follow the dial, letter by letter, with their middle at an angle from the top. In the
        // lower half they turn over, so as not to be upside down. Returns how far they reach to either
        // side, in degrees.
        static float Curved(Graphics g, string text, float angle, float radius, FontFamily family, FontStyle style, float size, float bold, Color colour)
        {
            bool low = angle > 90 && angle < 270;
            float[] wide = GlobePicture.Widths(text, size, family, style);
            float at = 0;
            foreach (float w in wide) at -= w / 2;
            float half = -at;
            using (SolidBrush fill = new SolidBrush(colour))
            using (Pen line = new Pen(colour, Math.Max(.1f, bold)))
                for (int i = 0; i < text.Length; i++)
                {
                    float along = (at + wide[i] / 2) / radius * 57.2958f;
                    GraphicsState level = g.Save();
                    g.RotateTransform(low ? angle - 180 - along : angle + along);
                    using (GraphicsPath path = GlobePicture.Text(text.Substring(i, 1), family, style, size))
                    {
                        RectangleF box = path.GetBounds();
                        g.TranslateTransform(-(box.Left + box.Right) / 2, (low ? radius : -radius) - (box.Top + box.Bottom) / 2);
                        g.FillPath(fill, path);
                        if (bold > 0) g.DrawPath(line, path);
                    }
                    g.Restore(level);
                    at += wide[i];
                }
            return half / radius * 57.2958f;
        }
    }
}
