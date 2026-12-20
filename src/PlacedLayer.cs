using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Aurora
{
    // Where something stands on a 1920x1080 screen: its middle, and its full width. Each is kept in a
    // small file of its own, so that it is found where it was left.
    sealed class Spot
    {
        public PointF Middle;
        public float Width;
        readonly string file;
        readonly PointF home;
        readonly float homeWidth;

        public Spot(string name, PointF middle, float width)
        {
            file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aurora", name + ".txt");
            home = Middle = middle;
            homeWidth = Width = width;
            try
            {
                string[] part = File.Exists(file) ? File.ReadAllText(file).Split(' ') : new string[0];
                float x, y, wide;
                if (part.Length != 3 || !Read(part[0], out x) || !Read(part[1], out y) || !Read(part[2], out wide)) return;
                Middle = new PointF(x, y);
                Width = wide;
            }
            catch (IOException) { }                     // it stands where it did at first
            catch (UnauthorizedAccessException) { }
        }

        static bool Read(string text, out float number)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && !float.IsNaN(number) && !float.IsInfinity(number);
        }

        public void Reset()
        {
            Middle = home;
            Width = homeWidth;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                if (Middle == home && Width == homeWidth) File.Delete(file);
                else File.WriteAllText(file, string.Format(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2:0.##}", Middle.X, Middle.Y, Width));
            }
            catch (IOException) { }                     // only this time, then
            catch (UnauthorizedAccessException) { }
        }
    }

    // Base of the moon's window and the globe's: something round that is dragged to another place and
    // scrolled over to change its size, and that comes in from off the screen.
    abstract class PlacedLayer : DesktopLayer
    {
        const float Notch = 1.06f;          // how much one click of the wheel changes the size
        const int SettleMs = 250;           // without another, the size is settled

        readonly Spot spot;
        readonly Rectangle screen;
        readonly float across, least, most;
        readonly Timer settle = new Timer();
        Size offset;                        // from its place, while it comes in or leaves
        bool moving;
        Point grabbed;
        PointF anchor;

        protected byte Level { get; private set; }      // of opacity
        protected bool Carried { get; private set; }    // the press under way has moved it
        public event Action Placed;                     // it has another place or size

        // across: its full width in its own units. least, most: widths it can have.
        protected PlacedLayer(Rectangle screen, Spot spot, float across, float least, float most)
        {
            this.screen = screen;
            this.spot = spot;
            this.across = across;
            this.least = least;
            this.most = most;
            MinimumSize = new Size(1, 1);
            Keep();
            settle.Interval = SettleMs;
            settle.Tick += delegate
            {
                settle.Stop();
                spot.Save();
                Settled();
                if (Placed != null) Placed();
            };
        }

        protected override bool ClickThrough { get { return false; } }

        protected static float Zoom(Rectangle screen) { return Math.Min(screen.Width / 1920f, screen.Height / 1080f); }

        // Screen pixels to one of its own units.
        protected float Scaling { get { return Zoom(screen) * spot.Width / across; } }

        // Pixels along each side of the window, at the size it has now.
        protected abstract int Side { get; }

        // The size has changed and more may follow, so quickly; then it is settled.
        protected abstract void Resized();
        protected virtual void Settled() { }

        public PointF Middle
        {
            get { return new PointF(screen.X + spot.Middle.X * screen.Width / 1920f, screen.Y + spot.Middle.Y * screen.Height / 1080f); }
        }

        // Where its window belongs.
        public Point Place { get { return new Point((int)Math.Round(Middle.X - Side / 2f), (int)Math.Round(Middle.Y - Side / 2f)); } }

        // Its middle stays on the screen, and its size within reason.
        void Keep()
        {
            spot.Middle = new PointF(Math.Max(0, Math.Min(1920, spot.Middle.X)), Math.Max(0, Math.Min(1080, spot.Middle.Y)));
            spot.Width = Math.Max(least, Math.Min(most, spot.Width));
        }

        public Size Offset
        {
            set
            {
                offset = value;
                Location = Place + value;
            }
        }

        public byte Opacity255
        {
            set
            {
                if (value == Level) return;
                Level = value;
                SetOpacity(value);
            }
        }

        // Puts a picture in the window, which takes its place and size with it.
        protected void Put(Surface picture)
        {
            picture.Show(this, Level, Place + offset);
            if (Width != picture.Side || Location != Place + offset) UpdateBounds();        // Windows changed these; the form must hear of it
        }

        // ---- the mouse ----

        protected bool Ready { get { return offset.IsEmpty; } }         // not coming in or leaving

        // How far a point of the window is from the middle, in its own units.
        protected double FromMiddle(Point p)
        {
            double x = p.X - Side / 2.0, y = p.Y - Side / 2.0;
            return Math.Sqrt(x * x + y * y) / Scaling;
        }

        // Pressed on a part that carries it.
        protected void Grab()
        {
            moving = true;
            Carried = false;
            grabbed = Cursor.Position;
            anchor = spot.Middle;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!moving) return;
            if (e.Button != MouseButtons.Left) { Drop(); return; }
            Point now = Cursor.Position;
            int dx = now.X - grabbed.X, dy = now.Y - grabbed.Y;
            if (!Carried && Math.Abs(dx) < 4 && Math.Abs(dy) < 4) return;       // still a click
            Carried = true;
            MoveTo(new PointF(anchor.X + dx * 1920f / screen.Width, anchor.Y + dy * 1080f / screen.Height));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (moving && e.Button == MouseButtons.Left) Drop();
        }

        void Drop()
        {
            moving = false;
            if (!Carried) return;
            spot.Save();
            if (Placed != null) Placed();
        }

        void MoveTo(PointF middle)
        {
            spot.Middle = middle;
            Keep();
            Location = Place;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Ready || moving || e.Delta == 0) return;
            float was = spot.Width;
            spot.Width *= (float)Math.Pow(Notch, e.Delta / 120.0);      // a touchpad sends parts of a click
            Keep();
            if (spot.Width != was) Sized();
        }

        void Sized()
        {
            Resized();
            settle.Stop();
            settle.Start();
        }

        // Back to the place and size it had at first.
        protected void PutBack()
        {
            spot.Reset();
            Sized();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (settle.Enabled) spot.Save();        // closed in the moment before it settled
                settle.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
