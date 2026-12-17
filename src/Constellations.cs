using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Aurora
{
    // Lyra, Cygnus and Aquila (the Summer Triangle) around the mountain.
    // It never moves, so it is drawn once and costs nothing afterwards.
    static class Constellations
    {
        // Positions are taken from a 1280x720 star chart, then rotated and scaled
        // so that Deneb and Altair land either side of the peak on a 1920x1080 screen.
        static readonly PointF ChartDeneb = new PointF(367, 342), ChartAltair = new PointF(1046, 633);
        static readonly PointF Deneb = new PointF(500, 640), Altair = new PointF(1387, 640);

        // places in the list below: Lyra is the first five, Vega the very first
        const int LyraStars = 5, DenebStar = 5, AltairStar = 15;

        // Edgar Allan Poe, "The System of Doctor Tarr and Professor Fether" (1845)
        const string Quote = "Believe nothing you hear,\nand only one-half that you see.";
        const float QuoteSize = 18, QuoteRight = 1890, QuoteBottom = 996;      // the bottom stays clear of the taskbar

        // x, y, radius
        static readonly float[][] Stars = {
            // Lyra: Vega and the parallelogram
            new float[] {710,57,5.5f}, new float[] {718,93,2.2f}, new float[] {713,131,2.2f},
            new float[] {779,147,2.2f}, new float[] {773,183,2.2f},
            // Cygnus
            new float[] {367,342,4.6f}, new float[] {483,357,3.2f}, new float[] {617,344,2.4f},
            new float[] {781,337,2.6f}, new float[] {491,202,2.6f}, new float[] {426,124,2},
            new float[] {412,91,2}, new float[] {403,42,2}, new float[] {508,502,2.6f}, new float[] {478,634,2},
            // Aquila
            new float[] {1046,633,5}, new float[] {1029,592,2.8f}, new float[] {1081,388,2.4f},
            new float[] {1074,352,1.8f}, new float[] {1237,604,2.6f}, new float[] {1080,686,2},
            new float[] {1180,718,2} };

        // Where the three main stars are: Vega, Deneb, Altair.
        public static PointF[] Twinklers()
        {
            return new PointF[] { Place(Stars[0][0], Stars[0][1]), Deneb, Altair };
        }

        // From the chart to a 1920x1080 screen.
        static PointF Place(float x, float y)
        {
            double ax = ChartAltair.X - ChartDeneb.X, ay = ChartAltair.Y - ChartDeneb.Y;
            double bx = Altair.X - Deneb.X, by = Altair.Y - Deneb.Y;
            double turn = Math.Atan2(by, bx) - Math.Atan2(ay, ax);
            double zoom = Math.Sqrt((bx * bx + by * by) / (ax * ax + ay * ay));
            double dx = x - ChartDeneb.X, dy = y - ChartDeneb.Y;
            return new PointF(
                (float)(Deneb.X + zoom * (dx * Math.Cos(turn) - dy * Math.Sin(turn))),
                (float)(Deneb.Y + zoom * (dx * Math.Sin(turn) + dy * Math.Cos(turn))));
        }

        // A round spot, brightest in the middle. strength: 0..255.
        static void Glow(Graphics g, PointF at, float radius, Color colour, int strength)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(at.X - radius, at.Y - radius, radius * 2, radius * 2);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = Color.FromArgb(strength, colour);
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, colour) };
                    g.FillPath(brush, path);
                }
            }
        }

        // Lets everything be drawn in 1920x1080 units whatever the screen.
        static Graphics Canvas(Bitmap layer)
        {
            Graphics g = Graphics.FromImage(layer);
            g.ScaleTransform(layer.Width / 1920f, layer.Height / 1080f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            return g;
        }

        // No hard edges: a wide faint haze and a soft point that melts into it,
        // like the out-of-focus stars in the wallpaper.
        static void Star(Graphics g, float[] star)
        {
            PointF at = Place(star[0], star[1]);
            float r = star[2] * 0.75f;
            bool vega = star[2] > 5.2f;
            Glow(g, at, r * 5.5f, Color.FromArgb(150, 165, 255), vega ? 90 : 60);
            Glow(g, at, r * 2.2f, Color.FromArgb(215, 222, 255), vega ? 245 : 190);
            if (vega) Glow(g, at, r * 1.3f, Color.White, 255);
        }

        // A small crisp centre, to set Lyra's other stars apart from the soft ones.
        static void Point(Graphics g, PointF at)
        {
            Glow(g, at, 2.6f, Color.White, 255);
            using (SolidBrush white = new SolidBrush(Color.White))
                g.FillEllipse(white, at.X - 1.15f, at.Y - 1.15f, 2.3f, 2.3f);
        }

        // The three main stars: white core, blue haze and four short soft rays, like a star in a photo.
        static void Sparkle(Graphics g, PointF at, bool pale)
        {
            // pale keeps only a hint of blue
            Color haze = pale ? Color.FromArgb(180, 190, 220) : Color.FromArgb(95, 150, 255);
            Color beam = pale ? Color.FromArgb(235, 238, 248) : Color.FromArgb(185, 215, 255);
            Glow(g, at, 26f, haze, 170);
            foreach (float turn in new float[] { 0f, 90f })
            {
                GraphicsState state = g.Save();
                g.TranslateTransform(at.X, at.Y);
                g.RotateTransform(turn - 8f);
                float length = turn == 0f ? 21f : 17f;
                g.ScaleTransform(1f, 0.24f);
                Glow(g, PointF.Empty, length, beam, 215);
                g.Restore(state);
            }
            Glow(g, at, 13f, beam, 255);
            Glow(g, at, 6.5f, Color.White, 255);
            using (SolidBrush white = new SolidBrush(Color.White))
                g.FillEllipse(white, at.X - 3.4f, at.Y - 3.4f, 6.8f, 6.8f);
        }

        // Box blur whose radius grows towards the top of the screen, like the photo.
        // The gain keeps small stars visible once spread out.
        static unsafe void Defocus(Bitmap layer, int maxRadius, float gain)
        {
            int width = layer.Width, height = layer.Height;
            BitmapData data = layer.LockBits(new Rectangle(0, 0, width, height),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            byte[] source = new byte[data.Stride * height];
            Marshal.Copy(data.Scan0, source, 0, source.Length);

            // running totals of every channel, for a fast blur of any size
            int across = width + 1;
            int[] total = new int[across * (height + 1) * 4];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int i = ((y + 1) * across + x + 1) * 4 + c;
                        total[i] = source[y * data.Stride + x * 4 + c]
                                 + total[i - 4] + total[i - across * 4] - total[i - across * 4 - 4];
                    }

            for (int y = 0; y < height; y++)
            {
                float at = y * 1080f / height;
                float focus = Math.Max(0f, Math.Min(1f, (at - Renderer.SoftAbove) / (Renderer.SharpBelow - Renderer.SoftAbove)));
                focus = focus * focus * (3 - 2 * focus);
                int radius = (int)((1 - focus) * maxRadius * height / 1080f + 0.5f);
                if (radius == 0) continue;
                int top = Math.Max(0, y - radius), bottom = Math.Min(height, y + radius + 1);
                float scale = (1 + (gain - 1) * (1 - focus)) / ((2 * radius + 1) * (2 * radius + 1));
                byte* row = (byte*)data.Scan0 + (long)y * data.Stride;
                for (int x = 0; x < width; x++)
                {
                    int left = Math.Max(0, x - radius), right = Math.Min(width, x + radius + 1);
                    for (int c = 0; c < 4; c++)
                    {
                        int sum = total[(bottom * across + right) * 4 + c] - total[(top * across + right) * 4 + c]
                                - total[(bottom * across + left) * 4 + c] + total[(top * across + left) * 4 + c];
                        row[x * 4 + c] = (byte)Math.Min(255f, sum * scale);
                    }
                }
            }
            layer.UnlockBits(data);
        }

        // The line in the bottom right corner, lettered like the song name on the player.
        static void Motto(Graphics g)
        {
            using (FontFamily family = Deck.Family())
            using (GraphicsPath words = new GraphicsPath())
            using (Matrix place = new Matrix())
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.Alignment = StringAlignment.Far;      // both lines end at the right
                words.AddString(Quote, family, (int)FontStyle.Bold, QuoteSize, PointF.Empty, format);
                RectangleF box = words.GetBounds();
                place.Translate(QuoteRight - box.Right, QuoteBottom - box.Bottom);
                words.Transform(place);
                Deck.DrawName(g, words);
            }
        }

        // The whole picture: the stars, cut off at the ridge, and a shade over the foreground.
        public static unsafe Bitmap Render(int screenWidth, int screenHeight)
        {
            Bitmap bitmap = new Bitmap(screenWidth, screenHeight, PixelFormat.Format32bppArgb);
            using (Bitmap figures = new Bitmap(screenWidth, screenHeight, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Canvas(figures))
                {
                    for (int i = LyraStars; i < Stars.Length; i++) Star(g, Stars[i]);
                }
                Defocus(figures, 6, 2.2f);
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.DrawImageUnscaled(figures, 0, 0);
                }
            }
            using (Graphics g = Canvas(bitmap))
            {
                // Lyra is drawn after the blur, so it stays sharp
                for (int i = 1; i < LyraStars; i++)
                {
                    Star(g, new float[] { Stars[i][0], Stars[i][1], Stars[i][2] * 0.72f });
                    Point(g, Place(Stars[i][0], Stars[i][1]));
                }
                Sparkle(g, Place(Stars[0][0], Stars[0][1]), false);
            }

            // Deneb and Altair take the same shape as Vega
            using (Graphics g = Canvas(bitmap))
                foreach (int main in new int[] { DenebStar, AltairStar })
                    Sparkle(g, Place(Stars[main][0], Stars[main][1]), true);

            // the mountain hides whatever is below its ridge
            int[] ridge = Renderer.Skyline(screenWidth, screenHeight);
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, screenWidth, screenHeight),
                ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            for (int x = 0; x < screenWidth; x++)
                for (int y = Math.Max(0, ridge[x]); y < screenHeight; y++)
                {
                    byte* alpha = (byte*)data.Scan0 + (long)y * data.Stride + x * 4 + 3;
                    *alpha = 0;
                }
            bitmap.UnlockBits(data);

            // a soft shade over the foreground: clear at 70% down, darkest at the bottom
            int from = screenHeight * 70 / 100;
            using (Graphics g = Graphics.FromImage(bitmap))
            using (LinearGradientBrush shade = new LinearGradientBrush(new Rectangle(0, from - 1, screenWidth, screenHeight - from + 1),
                       Color.FromArgb(0, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), LinearGradientMode.Vertical))
                g.FillRectangle(shade, 0, from, screenWidth, screenHeight - from);
            using (Graphics g = Canvas(bitmap)) Motto(g);
            return bitmap;
        }
    }
}
