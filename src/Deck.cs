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
        public const float Orbit = 182;             // the circle the small outer buttons sit on
        public const float LampAngle = 135, ClefAngle = 45;    // bottom left and bottom right
        public const float OrbRadius = 24;
        public const float SkyRadius = 28;          // of the sun and moon; much larger and the sun meets minimise at its lowest
        public const float EarRadius = 15;          // of minimise, close, mute and next quote
        const float ClefHeight = 34;
        public const float RingRadius = 85, DiscRadius = 66, SideRadius = 32, LoopRadius = 22;
        public const float NameRadius = 138;        // the song name curves along this
        const float NameLength = 186;               // up to the mouse's ear: longer names get smaller letters, then are cut short
        const float NameSize = 18, SmallestName = 15;
        public const float RingStart = 174;           // the song runs from previous up to loop
        public const float VolumeStart = 114, VolumeSweep = -48;    // left to right along the bottom
        public const float Gap = 18, HalfRing = 270 - Gap - RingStart;     // degrees either side of the top
        // the orange slider mirrors it, filling from next up to loop (anticlockwise).
        // It stops 4 degrees sooner, so that its dot never covers the loop button
        public const float ResponseStart = 270 + Gap + HalfRing, ResponseSweep = 4 - HalfRing;

        // loop, previous and next sit on the ring, a third of a turn apart
        public static readonly PointF LoopAt = new PointF(0, -RingRadius);
        public static readonly PointF Back = new PointF(-73.61f, 42.5f), Forward = new PointF(73.61f, 42.5f);

        // minimise and close are the ears of a mouse whose face is the start/stop button
        const float EarOut = 24.5f;                 // how far each is across and up from the middle of the face
        static readonly PointF Face = OnCircle(LampAngle, Orbit);
        public static readonly PointF MinimiseAt = new PointF(Face.X - EarOut, Face.Y - EarOut);
        public static readonly PointF CloseAt = new PointF(Face.X + EarOut, Face.Y - EarOut);
        // mute and next quote are the ears of the playlist button
        public static readonly PointF ClefAt = OnCircle(ClefAngle, Orbit);
        public static readonly PointF MuteAt = new PointF(ClefAt.X - EarOut, ClefAt.Y - EarOut);
        public static readonly PointF QuoteAt = new PointF(ClefAt.X + EarOut, ClefAt.Y - EarOut);

        // the computer's volume runs anticlockwise round the playlist button, from its left ear to its right one
        public const float BandRadius = 31, BandReach = 7;          // reach: how far either side of it can be pressed
        public const float BandStart = 190, BandSweep = -200;
        public const float SunDrop = 65;            // degrees the sun travels down the orbit, from full brightness to none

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
            float size = FitName(name);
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

        // The letter size at which a name fits, within limits.
        static float FitName(string name)
        {
            using (FontFamily family = Family())
            using (Font font = new Font(family, NameSize, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Bitmap scratch = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(scratch))
            {
                float width = g.MeasureString(name, font, PointF.Empty, StringFormat.GenericTypographic).Width;
                return width <= NameLength ? NameSize : Math.Max(SmallestName, NameSize * NameLength / width);
            }
        }

        // Handwriting for the song name, or the plain Windows font where it is missing.
        public static FontFamily Family()
        {
            try { return new FontFamily("Segoe Script"); }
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

        // A bold dash, black in the light theme and white in the dark one.
        public static void Minimise(Graphics g)
        {
            Knob(g, PointF.Empty, EarRadius);
            g.TranslateTransform(-1.5f, -1.5f);     // the face covers the inner edge of the ear
            Stroke(g, Theme.Dash, 4, -5, 0, 5, 0);
        }

        // A bold red cross.
        public static void Close(Graphics g)
        {
            Knob(g, PointF.Empty, EarRadius);
            g.TranslateTransform(1.5f, -1.5f);
            Stroke(g, Theme.Cross, 4, -4.5f, -4.5f, 4.5f, 4.5f);
            Stroke(g, Theme.Cross, 4, -4.5f, 4.5f, 4.5f, -4.5f);
        }

        static void Stroke(Graphics g, Color colour, float width, float x1, float y1, float x2, float y2)
        {
            using (Pen pen = new Pen(colour, width))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x1, y1, x2, y2);
            }
        }

        // The thin pink band, drawn with 0,0 in the middle of the playlist button. The track runs
        // on a little at both ends, to tuck in behind the ears.
        public static void Band(Graphics g, float level)
        {
            Arc(g, Theme.Track, 4, BandRadius, BandStart + 8, BandSweep - 16);
            Arc(g, Theme.Pink, 4, BandRadius, BandStart + 8, BandSweep * level - 8);
            PointF handle = OnCircle(BandStart + BandSweep * level, BandRadius);
            using (SolidBrush pink = new SolidBrush(Theme.Pink))
                g.FillEllipse(pink, handle.X - 4.5f, handle.Y - 4.5f, 9, 9);
        }

        // A speaker, the size of minimise and close: red while the computer is muted or its volume
        // is at 0, otherwise white in the dark theme and black in the light one.
        public static void Speaker(Graphics g, bool silent)
        {
            Knob(g, PointF.Empty, EarRadius);
            g.TranslateTransform(-1.5f, -1.5f);
            g.ScaleTransform(.72f, .72f);
            Color colour = silent ? Theme.Cross : Theme.Dash;
            using (GraphicsPath box = new GraphicsPath())
            using (SolidBrush ink = new SolidBrush(colour))
            using (Pen pen = new Pen(colour, 2.4f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                box.AddPolygon(new PointF[] { new PointF(-11, -3.5f), new PointF(-6.5f, -3.5f), new PointF(-.5f, -8.5f),
                    new PointF(-.5f, 8.5f), new PointF(-6.5f, 3.5f), new PointF(-11, 3.5f) });
                g.FillPath(ink, box);
                g.DrawPath(pen, box);       // rounds its corners
                g.DrawArc(pen, -5, -5, 10, 10, -45, 90);
                g.DrawArc(pen, -10, -10, 20, 20, -45, 90);
            }
        }

        // Next, in violet: the same sign as the next song's.
        public static void NextQuote(Graphics g)
        {
            Knob(g, PointF.Empty, EarRadius);
            g.TranslateTransform(1.5f, -1.5f);
            using (SolidBrush violet = new SolidBrush(Theme.Next))
            using (Pen pen = new Pen(Theme.Next, 1.6f))
            {
                pen.LineJoin = LineJoin.Round;
                PointF[] arrow = { new PointF(-5.5f, -5), new PointF(2.5f, 0), new PointF(-5.5f, 5) };
                g.FillPolygon(violet, arrow);
                g.DrawPolygon(pen, arrow);      // rounds its corners
            }
            Stroke(g, Theme.Next, 3, 5.5f, -4.5f, 5.5f, 4.5f);
        }

        // A treble clef, from the symbol font that comes with Windows.
        public static void Clef(Graphics g)
        {
            Knob(g, PointF.Empty, OrbRadius);
            using (GraphicsPath sign = new GraphicsPath())
            using (Matrix place = new Matrix())
            using (SolidBrush pink = new SolidBrush(Theme.Clef))
            {
                using (FontFamily family = Symbols())
                    sign.AddString("\U0001D11E", family, (int)FontStyle.Regular, 100, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF box = sign.GetBounds();
                if (box.Height <= 0) return;
                place.Scale(ClefHeight / box.Height, ClefHeight / box.Height);
                place.Translate(-box.X - box.Width / 2, -box.Y - box.Height / 2);
                sign.Transform(place);
                using (Pen thicker = new Pen(Theme.Clef, 1.1f)) g.DrawPath(thicker, sign);     // its lines are fine ones
                g.FillPath(pink, sign);
            }
        }

        static FontFamily Symbols()
        {
            try { return new FontFamily("Segoe UI Symbol"); }
            catch (ArgumentException) { return new FontFamily("Segoe UI"); }
        }
    }
}
