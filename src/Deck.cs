using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Aurora
{
    // How the player looks. Everything is measured from the centre of the play
    // button, in units that the window multiplies up to screen pixels. Angles are in
    // degrees clockwise from the right: 90 is the bottom, 180 the left, 270 the top.
    static class Deck
    {
        public const float Orbit = 182;             // the circle the four small buttons sit on
        public const float LampAngle = 135, ButterflyAngle = 45;    // bottom left and bottom right
        public const float OrbRadius = 24;
        public const float MinimiseAngle = 180, CloseAngle = 0;     // middle left and middle right
        public const float SmallRadius = 16;        // of those two
        public const float RingRadius = 85, DiscRadius = 66, SideRadius = 32, LoopRadius = 22;
        public const float NameRadius = 138;        // the song name curves along this
        const float NameLength = 270;               // longer names are cut short
        public const float RingStart = 174;           // the song runs from previous up to loop
        public const float VolumeStart = 114, VolumeSweep = -48;    // left to right along the bottom
        public const float Gap = 18, HalfRing = 270 - Gap - RingStart;     // degrees either side of the top
        // the orange slider mirrors it, filling from next up to loop (anticlockwise)
        public const float ResponseStart = 270 + Gap + HalfRing, ResponseSweep = -HalfRing;

        // loop, previous and next sit on the ring, a third of a turn apart
        public static readonly PointF LoopAt = new PointF(0, -RingRadius);
        public static readonly PointF Back = new PointF(-73.61f, 42.5f), Forward = new PointF(73.61f, 42.5f);

        public static readonly Color Orange = Color.FromArgb(255, 146, 36);

        // The point at an angle on a circle round the play button.
        public static PointF OnCircle(float degrees, float radius)
        {
            double a = degrees * Math.PI / 180;
            return new PointF(radius * (float)Math.Cos(a), radius * (float)Math.Sin(a));
        }

        // A rim lit from above with a slightly dished face. Every button is one.
        public static void Knob(Graphics g, PointF at, float radius)
        {
            RectangleF r = new RectangleF(at.X - radius, at.Y - radius, radius * 2, radius * 2);
            using (LinearGradientBrush face = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1),
                       Theme.Raised, Theme.Low, LinearGradientMode.Vertical))
                g.FillEllipse(face, r);
            r.Inflate(-radius * 0.13f, -radius * 0.13f);
            using (LinearGradientBrush face = new LinearGradientBrush(RectangleF.Inflate(r, 1, 1),
                       Theme.Dish, Theme.Raised, LinearGradientMode.Vertical))
                g.FillEllipse(face, r);
        }

        // A thick line with round ends along a circle.
        static void Arc(Graphics g, Color colour, float width, float radius, float start, float sweep)
        {
            if (Math.Abs(sweep) < 0.5f) return;
            using (Pen pen = new Pen(colour, width))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawArc(pen, -radius, -radius, radius * 2, radius * 2, start, sweep);
            }
        }

        // The ring, the two sliders and the four middle buttons.
        public static void Middle(Graphics g, bool playing, bool loop, float done, float volume, float response)
        {
            using (SolidBrush ring = new SolidBrush(Color.FromArgb(90, Theme.Track)))
                g.FillEllipse(ring, -94, -94, 188, 188);
            // song position on the left, response on the right, volume at the bottom
            Arc(g, Theme.Track, 12, RingRadius, RingStart, HalfRing);
            Arc(g, Theme.Violet, 12, RingRadius, RingStart, HalfRing * Math.Min(1f, done));
            Arc(g, Theme.Track, 12, RingRadius, 270 + Gap, HalfRing);
            Arc(g, Orange, 12, RingRadius, ResponseStart, ResponseSweep * response);

            Arc(g, Theme.Track, 22, RingRadius, 66, 48);
            Arc(g, Theme.Groove, 5, RingRadius, VolumeStart, VolumeSweep);
            Arc(g, Theme.Violet, 5, RingRadius, VolumeStart, VolumeSweep * volume);

            Knob(g, PointF.Empty, DiscRadius);
            Knob(g, Back, SideRadius);
            Knob(g, Forward, SideRadius);
            Knob(g, LoopAt, LoopRadius);

            // the round handles of the volume and response sliders
            PointF handle = OnCircle(VolumeStart + VolumeSweep * volume, RingRadius);
            PointF lively = OnCircle(ResponseStart + ResponseSweep * response, RingRadius);
            using (SolidBrush orange = new SolidBrush(Orange))
                g.FillEllipse(orange, lively.X - 8, lively.Y - 8, 16, 16);
            using (SolidBrush white = new SolidBrush(Color.White))
                g.FillEllipse(white, lively.X - 2.5f, lively.Y - 2.5f, 5, 5);
            using (SolidBrush violet = new SolidBrush(Theme.Violet))
            {
                g.FillEllipse(violet, handle.X - 7, handle.Y - 7, 14, 14);
                if (loop) g.FillEllipse(violet, LoopAt.X - 19, LoopAt.Y - 19, 38, 38);
            }
            LoopIcon(g, loop ? Color.White : Theme.Ink);

            using (SolidBrush ink = new SolidBrush(Theme.Ink))
            {
                // play or pause, then previous and next
                const float s = .88f;
                if (playing)
                {
                    g.FillRectangle(ink, -14 * s, -19 * s, 10 * s, 38 * s);
                    g.FillRectangle(ink, 4 * s, -19 * s, 10 * s, 38 * s);
                }
                else g.FillPolygon(ink, new PointF[] { new PointF(-12 * s, -20 * s), new PointF(22 * s, 0), new PointF(-12 * s, 20 * s) });

                g.FillRectangle(ink, Back.X - 10, Back.Y - 7, 3.5f, 14);
                g.FillPolygon(ink, new PointF[] { new PointF(Back.X + 8, Back.Y - 7.5f), new PointF(Back.X - 6, Back.Y), new PointF(Back.X + 8, Back.Y + 7.5f) });
                g.FillRectangle(ink, Forward.X + 6.5f, Forward.Y - 7, 3.5f, 14);
                g.FillPolygon(ink, new PointF[] { new PointF(Forward.X - 8, Forward.Y - 7.5f), new PointF(Forward.X + 6, Forward.Y), new PointF(Forward.X - 8, Forward.Y + 7.5f) });
            }
        }

        // Two rounded halves, each ending in an open arrowhead.
        static void LoopIcon(Graphics g, Color colour)
        {
            GraphicsState plain = g.Save();
            g.TranslateTransform(LoopAt.X - 11.4f, LoopAt.Y - 11.4f);
            g.ScaleTransform(.95f, .95f);
            using (Pen pen = new Pen(colour, 2.3f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new PointF[] { new PointF(17, 2.5f), new PointF(20.5f, 6), new PointF(17, 9.5f) });
                g.DrawLines(pen, new PointF[] { new PointF(7, 21.5f), new PointF(3.5f, 18), new PointF(7, 14.5f) });
                using (GraphicsPath top = new GraphicsPath())
                {
                    top.AddLine(3.5f, 11.5f, 3.5f, 10);
                    top.AddArc(3.5f, 6, 8, 8, 180, 90);
                    top.AddLine(7.5f, 6, 20, 6);
                    g.DrawPath(pen, top);
                }
                using (GraphicsPath bottom = new GraphicsPath())
                {
                    bottom.AddLine(20.5f, 12.5f, 20.5f, 14);
                    bottom.AddArc(12.5f, 10, 8, 8, 0, 90);
                    bottom.AddLine(16.5f, 18, 4, 18);
                    g.DrawPath(pen, bottom);
                }
            }
            g.Restore(plain);
        }

        // The name as outlines, each letter turned to follow the circle under the player.
        public static GraphicsPath Name(string name)
        {
            const float size = 18;
            GraphicsPath all = new GraphicsPath();
            using (FontFamily family = Family())
            using (Font font = new Font(family, size, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Bitmap scratch = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(scratch))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                Func<string, float> width = s => g.MeasureString(s, font, PointF.Empty, format).Width;

                string shown = name;
                for (int n = name.Length; n > 4 && width(shown) > NameLength; )
                    shown = name.Substring(0, --n).TrimEnd() + "…";

                float total = 0, x = 0;
                foreach (char c in shown) total += width(c.ToString());
                float ascent = size * family.GetCellAscent(FontStyle.Regular) / family.GetEmHeight(FontStyle.Regular);
                foreach (char c in shown)
                {
                    string s = c.ToString();
                    float step = width(s);
                    if (c != ' ')
                        using (GraphicsPath letter = new GraphicsPath())
                        using (Matrix place = new Matrix())
                        {
                            letter.AddString(s, family, 0, size, new PointF(-step / 2, -ascent), format);
                            float degrees = 90 + (float)((total / 2 - x - step / 2) / NameRadius * 180 / Math.PI);
                            PointF at = OnCircle(degrees, NameRadius);
                            place.Translate(at.X, at.Y);
                            place.Rotate(degrees - 90);
                            letter.Transform(place);
                            all.AddPath(letter, false);
                        }
                    x += step;
                }
            }
            return all;
        }

        static FontFamily Family()
        {
            try { return new FontFamily("Bahnschrift"); }
            catch (ArgumentException) { return new FontFamily("Segoe UI"); }
        }

        // White with a dark edge, so it reads on any part of the wallpaper.
        public static void DrawName(Graphics g, GraphicsPath name)
        {
            using (Pen edge = new Pen(Color.FromArgb(150, 10, 8, 24), 3))
            {
                edge.LineJoin = LineJoin.Round;
                g.DrawPath(edge, name);
            }
            using (SolidBrush white = new SolidBrush(Color.FromArgb(240, 238, 248)))
                g.FillPath(white, name);
        }

        // Starts and stops the sky: violet while it runs, red while it does not.
        public static void Lamp(Graphics g, bool on)
        {
            Knob(g, PointF.Empty, OrbRadius);
            using (SolidBrush lamp = new SolidBrush(on ? Theme.LampOn : Theme.LampOff))
                g.FillEllipse(lamp, -10, -10, 20, 20);
        }

        // A bold white dash. In the light theme, where the button is white too, it sits on a dark disc.
        public static void Minimise(Graphics g)
        {
            Knob(g, PointF.Empty, SmallRadius);
            using (SolidBrush disc = new SolidBrush(Theme.DashDisc))
                g.FillEllipse(disc, -11, -11, 22, 22);
            Stroke(g, Color.White, 4, -6, 0, 6, 0);
        }

        // A bold red cross.
        public static void Close(Graphics g)
        {
            Knob(g, PointF.Empty, SmallRadius);
            Stroke(g, Theme.Cross, 4, -5, -5, 5, 5);
            Stroke(g, Theme.Cross, 4, -5, 5, 5, -5);
        }

        static void Stroke(Graphics g, Color colour, float width, float x1, float y1, float x2, float y2)
        {
            using (Pen pen = new Pen(colour, width))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x1, y1, x2, y2);
            }
        }

        public static void Butterfly(Graphics g)
        {
            Knob(g, PointF.Empty, OrbRadius);
            GraphicsState plain = g.Save();
            g.ScaleTransform(.092f, .092f);
            g.TranslateTransform(-257, -248);
            using (GraphicsPath wings = new GraphicsPath())
            {
                wings.AddBezier(238, 302, 195, 275, 172, 226, 172, 175);      // large wing
                wings.AddBezier(172, 175, 172, 135, 192, 108, 220, 108);
                wings.AddBezier(220, 108, 258, 108, 283, 155, 283, 202);
                wings.AddBezier(283, 202, 283, 300, 236, 388, 186, 388);      // down to the lower lobe
                wings.AddBezier(186, 388, 165, 388, 153, 374, 153, 355);
                wings.AddBezier(153, 355, 153, 325, 172, 300, 198, 284);
                wings.AddBezier(198, 284, 210, 291, 224, 297, 238, 302);
                wings.CloseFigure();
                wings.AddBezier(350, 186, 358, 185, 361, 191, 361, 201);      // small wing
                wings.AddBezier(361, 201, 361, 232, 332, 268, 307, 300);
                wings.AddBezier(307, 300, 308, 335, 287, 378, 267, 378);
                wings.AddBezier(267, 378, 258, 378, 255, 372, 255, 362);
                wings.AddBezier(255, 362, 255, 338, 272, 302, 286, 270);
                wings.AddBezier(286, 270, 305, 225, 325, 188, 350, 186);
                wings.CloseFigure();
                using (SolidBrush blue = new SolidBrush(Theme.Wings))
                    g.FillPath(blue, wings);
            }
            g.Restore(plain);
        }
    }
}
