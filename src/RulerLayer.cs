using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Windows.Forms;

namespace Aurora
{
    // One of the two rulers, up the left edge of the screen or along the bottom, in true millimetres.
    // Two markers can be dragged along it. The distances between them, of both rulers, are written at the
    // right-hand end of the lower one. Everywhere else the mouse goes through.
    sealed class RulerLayer : DesktopLayer
    {
        const int Deep = 34, WithReadings = 100;    // of the window, out from the edge, on a 1080-line screen
        const float Back = 2, Tip = 25;     // a marker stands on the marks, its back to the edge
        const float Half = 9;               // half the width of one
        const float Foot = 58, Row = 25;    // the lower reading, up from the bottom, and the upper one above it
        const float FadeSeconds = .6f;
        static readonly Color Bright = Color.FromArgb(255, 226, 150);

        readonly bool upright;
        readonly RulerLayer other;          // the upright one, for the one along the bottom
        event Action Measured;              // a marker has moved
        readonly float perMillimetre, size;
        readonly float[] marks;             // in millimetres from zero
        readonly Timer fade = new Timer();

        Surface surface;                    // there only while the ruler can be seen
        Bitmap scale;                       // the marks, which never change
        bool on;
        float shown;                        // how far faded in, 0..1
        int held = -1;                      // the marker in the hand
        float grip;                         // how far from its middle it was taken, in pixels

        // within: the part of the screen clear of the taskbar.
        // other: none for the ruler up the left edge; that one, for the ruler along the bottom, which writes
        // the readings of both.
        public RulerLayer(Rectangle within, float perMillimetre, float size, RulerLayer other)
        {
            upright = other == null;
            this.other = other;
            if (!upright) other.Measured += delegate { if (surface != null) Draw(); };
            marks = upright ? new float[] { 57.96f, 106.34f } : new float[] { 30.1f, 284.16f };
            this.perMillimetre = perMillimetre;
            this.size = size;
            int deep = (int)Math.Ceiling((upright ? Deep : WithReadings) * size);
            MinimumSize = new Size(1, 1);
            Bounds = upright ? new Rectangle(within.X, within.Y, deep, within.Height) : new Rectangle(within.X, within.Bottom - deep, within.Width, deep);
            for (int i = 0; i < 2 && perMillimetre > 0; i++) marks[i] = Math.Min(marks[i], (Length - 1) / perMillimetre);       // on a smaller screen
            fade.Interval = 15;
            fade.Tick += delegate { Fade(); };
        }

        protected override bool ClickThrough { get { return false; } }

        float Length { get { return upright ? Height : Width; } }

        // Shows it, or makes it vanish.
        public bool On
        {
            get { return on; }
            set
            {
                if (value == on || perMillimetre <= 0) return;      // a screen of unknown size cannot be measured
                on = value;
                held = -1;
                if (on && surface == null)
                {
                    surface = new Surface(Width, Height);
                    if (scale == null)
                    {
                        scale = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(scale)) Ruler.Draw(g, upright, perMillimetre, Length, Height, size);
                    }
                    Draw();
                }
                fade.Start();
            }
        }

        void Fade()
        {
            shown = Math.Max(0, Math.Min(1, shown + (on ? 1 : -1) * fade.Interval / 1000f / FadeSeconds));
            if (shown == (on ? 1 : 0)) fade.Stop();
            SetOpacity(Level);
            if (shown > 0 || on) return;
            // nothing is left there for the mouse to meet
            surface.Canvas.Clear(Color.Transparent);
            surface.Show(this, 0);
            surface.Dispose();
            surface = null;
        }

        byte Level { get { return (byte)(255 * shown * shown * (3 - 2 * shown)); } }

        // ---- drawing ----

        // Pixels along the ruler from its zero.
        float Along(int mark) { return marks[mark] * perMillimetre; }

        void Draw()
        {
            Graphics g = surface.Canvas;
            g.ResetTransform();
            g.Clear(Color.Transparent);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImageUnscaled(scale, 0, 0);
            g.CompositingMode = CompositingMode.SourceOver;

            for (int i = 0; i < 2; i++) Marker(g, i);
            if (!upright)
            {
                Reading(g, other, Foot + Row);
                Reading(g, this, Foot);
            }
            surface.Show(this, Level);
        }

        void Marker(Graphics g, int mark)
        {
            GraphicsState plain = g.Save();
            if (upright) g.TranslateTransform(0, Height - Along(mark));
            else g.TranslateTransform(Along(mark), Height);
            g.ScaleTransform(size, size);
            float round = Half + 5;
            using (SolidBrush trace = new SolidBrush(Color.FromArgb(2, 0, 0, 0)))       // Windows gives clicks only where it is not quite clear
                if (upright) g.FillRectangle(trace, 0, -round, Tip + 5, round * 2);
                else g.FillRectangle(trace, -round, -Tip - 5, round * 2, Tip + 5);
            MoonPicture.Pointer(g, upright ? 270 : 180, Half, -Back, -Tip, Bright);     // turned about, so measured the other way
            g.Restore(plain);
        }

        // The distance between a ruler's markers, after a small arrow that shows which way it was measured.
        void Reading(Graphics g, RulerLayer of, float up)
        {
            Color cream = Color.FromArgb(255, 248, 226);
            string words = string.Format(CultureInfo.InvariantCulture, "{0:0.00} cm", Math.Abs(of.marks[0] - of.marks[1]) / 10);
            GraphicsState plain = g.Save();
            g.TranslateTransform(Width, Height);        // everything is placed from the right
            g.ScaleTransform(size, size);
            using (FontFamily letters = new FontFamily("Times New Roman"))
            using (GraphicsPath text = GlobePicture.Text(words, letters, FontStyle.Regular, 21))
            using (GraphicsPath arrow = new GraphicsPath())
            using (Matrix place = new Matrix())
            using (Pen dark = new Pen(Color.FromArgb(190, 0, 0, 0), 3.4f))
            using (Pen bold = new Pen(cream, .7f))
            using (SolidBrush ink = new SolidBrush(cream))
            {
                dark.LineJoin = LineJoin.Round;
                arrow.AddPolygon(new PointF[] { new PointF(-7.5f, 0), new PointF(-2.5f, -3.6f), new PointF(-2.5f, -.8f), new PointF(2.5f, -.8f), new PointF(2.5f, -3.6f),
                    new PointF(7.5f, 0), new PointF(2.5f, 3.6f), new PointF(2.5f, .8f), new PointF(-2.5f, .8f), new PointF(-2.5f, 3.6f) });
                place.Translate(-128, -up);
                if (of.upright) place.Rotate(90);
                arrow.Transform(place);
                place.Reset();
                place.Translate(-26 - text.GetBounds().Right, -up + 7);
                text.Transform(place);
                foreach (GraphicsPath path in new GraphicsPath[] { arrow, text })
                {
                    g.DrawPath(dark, path);
                    g.FillPath(ink, path);
                    if (path == text) g.DrawPath(bold, path);
                }
            }
            g.Restore(plain);
        }

        // ---- the mouse ----

        float Along(Point p) { return upright ? Height - p.Y : p.X; }

        // The marker at a point, the nearer if both are, or -1.
        int Hit(Point p)
        {
            float along = Along(p), first = Math.Abs(along - Along(0)), second = Math.Abs(along - Along(1));
            int near = first <= second ? 0 : 1;
            return Math.Min(first, second) <= (Half + 5) * size ? near : -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !on) return;
            held = Hit(e.Location);
            if (held >= 0) grip = Along(e.Location) - Along(held);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button != MouseButtons.Left) held = -1;
            Cursor = held >= 0 || Hit(e.Location) >= 0 ? upright ? Cursors.SizeNS : Cursors.SizeWE : Cursors.Default;
            if (held < 0 || !on) return;
            float to = Math.Max(0, Math.Min(Length - 1, Along(e.Location) - grip)) / perMillimetre;
            if (to == marks[held]) return;
            marks[held] = to;
            Draw();
            if (Measured != null) Measured();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            held = -1;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                fade.Dispose();
                if (surface != null) surface.Dispose();
                if (scale != null) scale.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
