using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Aurora
{
    // The globe's window. Drag the globe to turn it and the brass ring to move it; a double-click
    // puts either back, and another on the globe shows the sky overhead now. N, E, S and W on the
    // ring are buttons. Pictures are only made
    // while something moves, and now and then for the time.
    sealed class GlobeLayer : PlacedLayer
    {
        public const float Across = GlobePicture.Reach * 2;
        public const string Title = "Aurora globe";     // never seen: the visualizer finds the window by it
        const float Least = 260, Most = 1060;
        const double OpenSeconds = 4.5, GlideSeconds = 1.7;
        const double Friction = 2.6;        // how soon a globe let go in mid-turn comes to rest
        const int AloneMs = 25000;          // after this long it goes back to where it rests

        GlobePicture picture;
        Surface surface;                // what the picture is drawn on
        Surface stretched;              // that, at another size, until a picture of that size is ready
        readonly Timer motion = new Timer(), alone = new Timer();
        readonly Stopwatch watch = Stopwatch.StartNew();

        Bitmap moon;
        double spin, tilt;              // degrees turned from the sky overhead now
        double speed;                   // of the spin, when let go in mid-turn
        enum View { Hand, Rest, Triangle, Overhead }
        View view;                      // what it is held at, or on the way to; Hand: wherever it was left
        bool gliding, opening;
        double glideFrom, glideTime, spinFrom, tiltFrom;
        double last;                    // when the motion last moved on

        bool held, turned;              // pressed on the globe, and turned since
        int over = -1, down = -1;       // the letter, N E S or W, under the pointer and the one pressed
        Point grabbed;
        double turnedAt;

        // picture: made for the size in the spot.
        public GlobeLayer(Rectangle screen, Spot spot, GlobePicture picture, Bitmap moon)
            : base(screen, spot, Across, Least, Most)
        {
            this.picture = picture;
            this.moon = moon;
            surface = new Surface(picture.Side);
            Text = Title;
            Bounds = new Rectangle(Place, new Size(Side, Side));
            motion.Interval = 30;           // about 32 pictures a second
            motion.Tick += delegate { Step(); };
            alone.Interval = AloneMs;
            alone.Tick += delegate { GlideTo(View.Rest, GlideSeconds); };
        }

        // The size a picture must be made for, before there is a window.
        public static float ScaleFor(Rectangle screen, Spot spot)
        {
            return Zoom(screen) * Math.Max(Least, Math.Min(Most, spot.Width)) / Across;
        }

        public float Reach { get { return (GlobePicture.Reach + 14) * Scaling; } }
        protected override int Side { get { return GlobePicture.SideFor(Scaling); } }

        // ---- another size ----

        // A picture of a new size takes a moment, so until the wheel rests the old one is stretched.
        protected override void Resized()
        {
            Surface old = stretched;
            stretched = new Surface(Side);
            stretched.Canvas.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            stretched.Canvas.DrawImage(surface.Picture, 0, 0, Side, Side);
            Put(stretched);
            if (old != null) old.Dispose();
        }

        protected override void Settled()
        {
            if (stretched == null) return;
            float size = Scaling;
            Task.Factory.StartNew(delegate { return new GlobePicture(size); }).ContinueWith(delegate(Task<GlobePicture> made)
            {
                if (made.IsFaulted) throw made.Exception;
                try { BeginInvoke((Action)delegate { Take(made.Result, size); }); }
                catch (InvalidOperationException) { made.Result.Dispose(); }       // already closed
            });
        }

        void Take(GlobePicture made, float size)
        {
            if (IsDisposed || stretched == null || size != Scaling) { made.Dispose(); return; }    // it has changed again
            picture.Dispose();
            surface.Dispose();
            stretched.Dispose();
            picture = made;
            surface = new Surface(made.Side);
            stretched = null;
            Draw();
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
        public void Open(bool atTriangle)
        {
            GlideTo(atTriangle ? View.Triangle : View.Rest, OpenSeconds);
            opening = true;
        }

        // Vega was pressed: to the Summer Triangle, or back from it.
        public void Vega() { GlideTo(view == View.Triangle ? View.Rest : View.Triangle, GlideSeconds); }

        void GlideTo(View to, double seconds)
        {
            alone.Stop();
            view = to;
            speed = 0;
            opening = false;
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
                double toSpin, toTilt, t = Math.Min(1, (now - glideFrom) / glideTime);
                double k = opening ? t * t * (3 - 2 * t) : 1 - Math.Pow(1 - t, 3);       // coming in, it also starts gently
                Goal(out toSpin, out toTilt);
                spin = Heavens.Wrap(spinFrom + Heavens.Wrap(toSpin - spinFrom) * k);
                tilt = tiltFrom + (toTilt - tiltFrom) * k;
                gliding = more = t < 1;
            }
            else if (!held && Math.Abs(speed) > .5)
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
            if (motion.Enabled || held) return;         // it will be in the next picture
            if (same && view != View.Overhead) return;
            if (view != View.Hand) Goal(out spin, out tilt);
            Draw();
        }

        unsafe void Draw()
        {
            if (stretched != null) return;      // the picture is for another size; there will soon be a new one
            DateTime now = DateTime.UtcNow;
            picture.Draw((int*)surface.Pixels, Heavens.Turn(now, spin, tilt), Heavens.Wanderers(now), view == View.Overhead && !gliding, moon);
            if (over >= 0) Glow(over, down == over);
            Put(surface);
        }

        // ---- N, E, S and W ----

        static readonly string[] WindNames = { "N", "E", "S", "W" };

        // The letter at a point of the window, 0 to 3 for N, E, S and W, or -1.
        int WindAt(Point p)
        {
            for (int i = 0; i < 4; i++)
            {
                double x = (p.X - Side / 2.0) / Scaling - picture.Winds[i].X, y = (p.Y - Side / 2.0) / Scaling - picture.Winds[i].Y;
                if (x * x + y * y <= GlobePicture.WindReach * GlobePicture.WindReach) return i;
            }
            return -1;
        }

        // A soft warm light over the letter under the pointer, brighter while it is pressed.
        void Glow(int wind, bool pressed)
        {
            Graphics g = surface.Canvas;
            g.ResetTransform();
            float r = GlobePicture.WindReach * Scaling, x = Side / 2f + picture.Winds[wind].X * Scaling, y = Side / 2f + picture.Winds[wind].Y * Scaling;
            using (System.Drawing.Drawing2D.GraphicsPath round = new System.Drawing.Drawing2D.GraphicsPath())
            {
                round.AddEllipse(x - r, y - r, r * 2, r * 2);
                using (System.Drawing.Drawing2D.PathGradientBrush light = new System.Drawing.Drawing2D.PathGradientBrush(round))
                {
                    light.CenterColor = Color.FromArgb(pressed ? 120 : 64, 255, 226, 160);
                    light.SurroundColors = new Color[] { Color.FromArgb(0, 255, 226, 160) };
                    g.FillPath(light, round);
                }
            }
        }

        void Hover(int wind)
        {
            if (wind == over) return;
            over = wind;
            if (!motion.Enabled) Draw();        // otherwise the next picture shows it
        }

        // N, E, S or W was clicked. Nothing is given to them yet.
        void WindPressed(string wind) { }

        // ---- the mouse ----

        bool OnBall(Point p) { return FromMiddle(p) <= GlobePicture.Ball; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Ready) return;
            down = WindAt(e.Location);
            if (down >= 0) { Hover(down); Draw(); return; }
            speed = 0;
            turned = false;
            held = OnBall(e.Location);
            grabbed = e.Location;
            if (!held) Grab();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (down >= 0)
            {
                if (e.Button != MouseButtons.Left) down = -1;
                else { Hover(WindAt(e.Location) == down ? down : -1); return; }
            }
            if (e.Button != MouseButtons.Left)
            {
                held = false;
                int wind = Ready ? WindAt(e.Location) : -1;
                Hover(wind);
                Cursor = wind >= 0 || OnBall(e.Location) ? Cursors.Hand : Cursors.SizeAll;
            }
            if (!held) return;
            int dx = e.X - grabbed.X, dy = e.Y - grabbed.Y;
            if (!turned && Math.Abs(dx) < 4 && Math.Abs(dy) < 4) return;       // still a click
            double time = watch.Elapsed.TotalSeconds;
            if (!turned)
            {
                // from here on the hand has it
                turned = true;
                gliding = false;
                view = View.Hand;
                alone.Stop();
                turnedAt = time;
            }
            double degrees = 180 / Math.PI / (GlobePicture.Ball * Scaling);
            spin = Heavens.Wrap(spin - dx * degrees);
            tilt = Math.Max(-114, Math.Min(65, tilt + dy * degrees));       // from one pole to the other
            speed = .6 * speed - .4 * dx * degrees / Math.Max(.005, time - turnedAt);
            turnedAt = time;
            grabbed = e.Location;
            Run();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (down >= 0 && e.Button == MouseButtons.Left)
            {
                int was = down;
                down = -1;
                if (WindAt(e.Location) == was) { Hover(was); WindPressed(WindNames[was]); }
                if (!motion.Enabled) Draw();
                return;
            }
            bool let = held && turned && e.Button == MouseButtons.Left;
            held = false;
            if (!let) return;
            if (watch.Elapsed.TotalSeconds - turnedAt > .08) speed = 0;      // it was held still first
            alone.Start();
            Run();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left || !Ready || WindAt(e.Location) >= 0) return;      // a letter is a button
            if (OnBall(e.Location)) GlideTo(view == View.Rest ? View.Overhead : View.Rest, GlideSeconds);
            else PutBack();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (down < 0) Hover(-1);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                motion.Dispose();
                alone.Dispose();
                surface.Dispose();
                if (stretched != null) stretched.Dispose();
                picture.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
