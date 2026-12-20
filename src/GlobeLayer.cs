using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace Aurora
{
    // The globe's window. Drag the globe to turn it and the brass ring to move it; a double-click
    // puts either back, and another on the globe shows the sky overhead now. Pictures are only made
    // while something moves, and now and then for the time.
    sealed class GlobeLayer : DesktopLayer
    {
        static readonly string Saved = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aurora", "globe.txt");

        const double OpenSeconds = 2.2, GlideSeconds = 1.7;
        const double Friction = 2.6;        // how soon a globe let go in mid-turn comes to rest
        const int AloneMs = 25000;          // after this long it goes back to where it rests

        readonly GlobePicture picture;
        readonly Surface surface;
        readonly Rectangle screen;
        readonly Point home;
        readonly float scale;
        readonly Timer motion = new Timer(), alone = new Timer();
        readonly Stopwatch watch = Stopwatch.StartNew();

        Bitmap moon;
        byte opacity;
        Size offset;                    // from its place, while it comes in or leaves
        double spin, tilt;              // degrees turned from the sky overhead now
        double speed;                   // of the spin, when let go in mid-turn
        enum View { Hand, Rest, Triangle, Overhead }
        View view;                      // what it is held at, or on the way to; Hand: wherever it was left
        bool gliding;
        double glideFrom, glideTime, spinFrom, tiltFrom;
        double last;                    // when the motion last moved on

        string drag;                    // "turn" or "move", while the button is down
        bool moved;
        Point grabbed, anchor;
        double movedAt;

        public event Action Moved;      // to another place on the desktop

        public GlobeLayer(Rectangle screen, PointF middle, GlobePicture picture, Bitmap moon)
        {
            this.screen = screen;
            this.picture = picture;
            this.moon = moon;
            surface = new Surface(picture.Side);
            scale = picture.Scale;
            MinimumSize = new Size(1, 1);
            home = new Point((int)Math.Round(middle.X - picture.Side / 2f), (int)Math.Round(middle.Y - picture.Side / 2f));
            Place = LastPlace();
            Bounds = new Rectangle(Place, new Size(picture.Side, picture.Side));
            motion.Interval = 30;           // about 32 pictures a second
            motion.Tick += delegate { Step(); };
            alone.Interval = AloneMs;
            alone.Tick += delegate { GlideTo(View.Rest, GlideSeconds); };
        }

        protected override bool ClickThrough { get { return false; } }

        public Point Place { get; private set; }        // where it belongs
        public PointF Middle { get { return new PointF(Place.X + picture.Side / 2f, Place.Y + picture.Side / 2f); } }
        public float Reach { get { return (GlobePicture.Reach + 14) * scale; } }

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
                if (value == opacity) return;
                opacity = value;
                if (!motion.Enabled) SetOpacity(value);     // otherwise the next picture takes it along
            }
        }

        // ---- turning ----

        // Turned away from where it is going, ready to come in.
        public void Prepare(bool atTriangle)
        {
            view = atTriangle ? View.Triangle : View.Rest;
            Goal(out spin, out tilt);
            spin = Heavens.Wrap(spin - 75);
            tilt -= 14;
            Draw();
        }

        // Swings round to where it rests, or to the Triangle.
        public void Open(bool atTriangle) { GlideTo(atTriangle ? View.Triangle : View.Rest, OpenSeconds); }

        // Vega was pressed: to the Summer Triangle, or back from it.
        public void Vega() { GlideTo(view == View.Triangle ? View.Rest : View.Triangle, GlideSeconds); }

        void GlideTo(View to, double seconds)
        {
            alone.Stop();
            view = to;
            speed = 0;
            spinFrom = spin;
            tiltFrom = tilt;
            glideFrom = watch.Elapsed.TotalSeconds;
            glideTime = seconds;
            gliding = true;
            Run();
        }

        void Goal(out double toSpin, out double toTilt)
        {
            toSpin = toTilt = 0;
            if (view == View.Overhead) return;
            Heavens.Towards(view == View.Triangle ? Heavens.Triangle : Heavens.Rest, DateTime.UtcNow, out toSpin, out toTilt);
        }

        void Run()
        {
            if (motion.Enabled) return;
            last = watch.Elapsed.TotalSeconds;
            motion.Start();
        }

        void Step()
        {
            double now = watch.Elapsed.TotalSeconds, seconds = Math.Min(.1, now - last);
            last = now;
            bool more = false;          // held in the hand, it is drawn again only when the hand moves
            if (gliding)
            {
                double toSpin, toTilt, t = Math.Min(1, (now - glideFrom) / glideTime), k = 1 - Math.Pow(1 - t, 3);
                Goal(out toSpin, out toTilt);
                spin = Heavens.Wrap(spinFrom + Heavens.Wrap(toSpin - spinFrom) * k);
                tilt = tiltFrom + (toTilt - tiltFrom) * k;
                gliding = more = t < 1;
            }
            else if (drag == null && Math.Abs(speed) > .5)
            {
                spin = Heavens.Wrap(spin + speed * seconds);
                speed *= Math.Exp(-seconds * Friction);
                more = true;
            }
            if (!more) motion.Stop();
            Draw();
        }

        // The sky a little later. Held at a part of the sky, only the sun, moon and planets move, and
        // so slowly that it can wait for the moon to be drawn again.
        public void Refresh(Bitmap newMoon)
        {
            bool same = newMoon == moon;
            moon = newMoon;
            if (motion.Enabled || drag != null) return;         // it will be in the next picture
            if (same && view != View.Overhead) return;
            if (view != View.Hand) Goal(out spin, out tilt);
            Draw();
        }

        unsafe void Draw()
        {
            DateTime now = DateTime.UtcNow;
            picture.Draw((int*)surface.Pixels, Heavens.Turn(now, spin, tilt), Heavens.Wanderers(now), view == View.Overhead && !gliding, moon);
            surface.Show(this, opacity);
        }

        // ---- the mouse ----

        double FromMiddle(Point p)
        {
            double x = p.X - picture.Side / 2.0, y = p.Y - picture.Side / 2.0;
            return Math.Sqrt(x * x + y * y) / scale;
        }

        string Part(Point p) { return FromMiddle(p) <= GlobePicture.Ball ? "turn" : "move"; }

        // The mouse on the screen. While the window itself moves, where it was in the window is out of date.
        Point Hand(MouseEventArgs e) { return drag == "move" ? Cursor.Position : PointToScreen(e.Location); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !offset.IsEmpty) return;       // not while it comes in or leaves
            drag = Part(e.Location);
            moved = false;
            grabbed = Hand(e);
            anchor = Place;
            speed = 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button != MouseButtons.Left) drag = null;
            if (drag == null) { Cursor = Part(e.Location) == "turn" ? Cursors.Hand : Cursors.SizeAll; return; }
            Point now = Hand(e);
            int dx = now.X - grabbed.X, dy = now.Y - grabbed.Y;
            if (!moved && Math.Abs(dx) < 4 && Math.Abs(dy) < 4) return;       // still a click
            double time = watch.Elapsed.TotalSeconds;
            if (drag == "move")
            {
                moved = true;
                MoveTo(new Point(anchor.X + dx, anchor.Y + dy));
                return;
            }
            if (!moved)
            {
                // from here on the hand has it
                moved = true;
                gliding = false;
                view = View.Hand;
                alone.Stop();
                movedAt = time;
            }
            double degrees = 180 / Math.PI / (GlobePicture.Ball * scale);
            spin = Heavens.Wrap(spin - dx * degrees);
            tilt = Math.Max(-114, Math.Min(65, tilt + dy * degrees));       // from one pole to the other
            speed = .6 * speed - .4 * dx * degrees / Math.Max(.005, time - movedAt);
            movedAt = time;
            grabbed = now;
            Run();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            string was = drag;
            drag = null;
            if (!moved || was == null || e.Button != MouseButtons.Left) return;
            if (was == "move") { Save(); if (Moved != null) Moved(); return; }
            if (watch.Elapsed.TotalSeconds - movedAt > .08) speed = 0;      // it was held still first
            alone.Start();
            Run();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || !offset.IsEmpty) return;
            if (Part(e.Location) == "turn") { GlideTo(view == View.Rest ? View.Overhead : View.Rest, GlideSeconds); return; }
            MoveTo(home);
            Save();
            if (Moved != null) Moved();
        }

        // Its middle stays on the screen.
        Point Within(Point p)
        {
            int half = picture.Side / 2;
            return new Point(Math.Max(screen.Left - half, Math.Min(screen.Right - half, p.X)), Math.Max(screen.Top - half, Math.Min(screen.Bottom - half, p.Y)));
        }

        void MoveTo(Point p) { Location = Place = Within(p); }

        // ---- where it was left ----

        Point LastPlace()
        {
            try
            {
                string[] part = File.Exists(Saved) ? File.ReadAllText(Saved).Split(' ') : new string[0];
                int x, y;
                if (part.Length == 2 && int.TryParse(part[0], out x) && int.TryParse(part[1], out y)) return Within(new Point(x, y));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return home;
        }

        void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Saved));
                if (Place == home) File.Delete(Saved);
                else File.WriteAllText(Saved, Place.X.ToString(CultureInfo.InvariantCulture) + " " + Place.Y.ToString(CultureInfo.InvariantCulture));
            }
            catch (IOException) { }                     // it just opens where it did before
            catch (UnauthorizedAccessException) { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                motion.Dispose();
                alone.Dispose();
                surface.Dispose();
                picture.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
