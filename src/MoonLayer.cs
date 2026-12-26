using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Aurora
{
    // The large moon in its dial. Drag the arrow round to see the moon at another time of its month;
    // past the top it goes on into the next month, or the one before. The marker at the top brings back
    // now. Drag the moon itself to move it; a double-click puts it back.
    sealed class MoonLayer : PlacedLayer
    {
        public const float Across = MoonPicture.Outer * 2;
        const float Least = 140, Most = 760;
        const double PerDay = 360 / 29.530589;      // degrees of the month in a day, on average
        const double BackSeconds = 1.1;
        const int AloneMs = 25000;                  // after this long it goes back to now

        readonly MoonPicture source = new MoonPicture();
        Surface surface;
        readonly Timer motion = new Timer(), alone = new Timer();
        readonly Stopwatch watch = new Stopwatch();
        bool turning, returning, stale;     // stale: the picture is behind the hand
        bool onTop;                         // the marker at the top is pressed
        Point pressed;
        TimeSpan away, awayFrom;            // how far from now the moon shown is

        public Bitmap Picture { get; private set; }     // a small one as it is now, for the globe

        public MoonLayer(Rectangle screen, Spot spot)
            : base(screen, spot, Across, Least, Most)
        {
            Bounds = new Rectangle(Place, new Size(Side, Side));
            motion.Interval = 30;
            motion.Tick += delegate { Step(); };
            alone.Interval = AloneMs;
            alone.Tick += delegate { Return(); };
        }

        protected override int Side { get { return (int)Math.Ceiling(MoonPicture.Reach * Scaling) * 2; } }

        protected override void Resized()
        {
            stale = true;
            motion.Start();
        }

        // The moon a little later.
        public void Refresh(DateTime utc)
        {
            Bitmap old = Picture;
            Picture = source.Disc(utc, 64);
            if (old != null) old.Dispose();
            if (!motion.Enabled) Draw(false);
        }

        void Draw(bool quick)
        {
            Surface old = surface;
            if (surface == null || surface.Side != Side) surface = new Surface(Side);
            DateTime now = DateTime.UtcNow;
            source.Draw(surface.Begin(Scaling), now + away, Scaling, quick, Heavens.Lean(now));      // turned as the moon stands tonight, even at another time of the month
            Put(surface);
            if (old != null && old != surface) old.Dispose();
        }

        // ---- turning it through the month ----

        // The time nearest the one shown when the moon is this far through its month.
        void TurnTo(double phase)
        {
            DateTime now = DateTime.UtcNow;
            for (int i = 0; i < 5; i++)
                away += TimeSpan.FromDays(Heavens.Wrap(phase - Heavens.Phase(now + away)) / PerDay);
            stale = true;
            motion.Start();
        }

        // Back through the days to now.
        void Return()
        {
            alone.Stop();
            if (away == TimeSpan.Zero) return;
            awayFrom = away;
            returning = true;
            watch.Restart();
            motion.Start();
        }

        void Step()
        {
            if (returning)
            {
                double t = Math.Min(1, watch.Elapsed.TotalSeconds / BackSeconds), left = 1 - t * t * (3 - 2 * t);
                away = TimeSpan.FromTicks((long)(awayFrom.Ticks * left));
                returning = t < 1;
                Draw(returning);
                if (!returning) motion.Stop();
            }
            else if (stale)
            {
                stale = false;
                Draw(true);
            }
            else if (!turning)
            {
                motion.Stop();
                Draw(false);            // let go: once more, at its best
            }
            else motion.Stop();         // held still
        }

        // ---- the mouse ----

        // Degrees round the dial from the top.
        double Angle(Point p) { return Math.Atan2(p.X - Side / 2.0, Side / 2.0 - p.Y) * 180 / Math.PI; }

        bool OnDial(Point p) { return FromMiddle(p) >= MoonPicture.Inner - 6; }

        bool OnTop(Point p) { return OnDial(p) && Math.Abs(Angle(p)) < 6; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || e.Clicks > 1 || !Ready) return;
            if (!OnDial(e.Location)) { Grab(); return; }
            pressed = e.Location;
            onTop = OnTop(pressed);         // a click there, unless the hand moves off with the arrow
            if (!onTop) Take(pressed);
        }

        // The arrow comes to the hand from anywhere on the dial.
        void Take(Point p)
        {
            alone.Stop();
            returning = onTop = false;
            turning = true;
            TurnTo(Angle(p));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button != MouseButtons.Left)
            {
                onTop = false;
                if (turning) LetGo();
            }
            if (onTop && Math.Abs(e.X - pressed.X) + Math.Abs(e.Y - pressed.Y) > 5) Take(e.Location);
            if (turning) TurnTo(Angle(e.Location));
            else Cursor = OnDial(e.Location) ? Cursors.Hand : Cursors.SizeAll;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (turning) LetGo();
            else if (onTop) Return();
            onTop = false;
        }

        void LetGo()
        {
            turning = false;
            alone.Start();
            motion.Start();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && Ready && !OnDial(e.Location)) PutBack();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                motion.Dispose();
                alone.Dispose();
                if (surface != null) surface.Dispose();
                if (Picture != null) Picture.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
