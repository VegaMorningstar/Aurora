using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Aurora
{
    // The sky dashboard: tonight's moon and the celestial globe, with the edges of the desktop darkened. It is a
    // process of its own, started and stopped by the moon button, so it costs nothing while it is off.
    sealed class Dashboard : ApplicationContext
    {
        // on a 1920x1080 screen: the middle of each, and its full width with the ring
        static readonly PointF MoonAt = new PointF(219, 453), GlobeAt = new PointF(1568, 451);
        const float MoonWidth = 331, GlobeWidth = 628;

        // The moon comes in from the top left corner and the globe from the top right, and they leave
        // the same way.
        const double VeilSeconds = .9, ComeSeconds = 1.5, LeaveSeconds = .8;
        const double TurnAt = .5;       // how far through coming in the globe begins to turn: it has nearly stopped
        const int StillMs = 30000;      // between pictures while nothing moves: the sky turns half a pixel
        const int MoonMinutes = 10;

        readonly VeilLayer veil;
        readonly MoonLayer moon;
        readonly GlobeLayer globe;
        readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer(), still = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = new Stopwatch();
        readonly EventWaitHandle stop, vega, up;
        readonly RegisteredWaitHandle waitStop, waitVega;
        DateTime moonDrawn;
        readonly bool atTriangle;
        readonly Rectangle screen;
        bool leaving, turning;
        double dark, away = 1;              // how far the edges are darkened, and how far off the two still are
        double darkFrom, awayFrom;          // the same when asked to leave

        public Dashboard(EventWaitHandle stop, bool atTriangle)
        {
            this.stop = stop;
            this.atTriangle = atTriangle;
            screen = Screen.PrimaryScreen.Bounds;
            float scale = Math.Min(screen.Width / 1920f, screen.Height / 1080f);

            // the globe takes the longest to prepare, so the other two are made meanwhile
            Task<GlobePicture> picture = Task.Factory.StartNew(delegate { return new GlobePicture(scale * GlobeWidth / 2 / GlobePicture.Reach); });
            veil = new VeilLayer(screen);
            moon = new MoonLayer(Place(screen, MoonAt), scale * MoonWidth / 264);
            moon.Show();
            moon.Adopt();
            DrawMoon();
            globe = new GlobeLayer(screen, Place(screen, GlobeAt), picture.Result, moon.Picture);
            globe.Moved += delegate { DrawVeil(255); };
            globe.Show();
            globe.Adopt();
            veil.Show();
            veil.Adopt();
            DrawVeil(0);
            GC.Collect();       // the artwork as it was in the files
            globe.Prepare(atTriangle);
            Slide();            // off to the sides before either can be seen
            globe.Opacity255 = moon.Opacity255 = 255;
            DesktopLayer.Arrange(globe, moon, veil);

            // now the visualizer may put its own layers underneath
            up = new EventWaitHandle(false, EventResetMode.ManualReset, Program.DashboardUpName);
            vega = new EventWaitHandle(false, EventResetMode.AutoReset, Program.VegaName);
            waitStop = ThreadPool.RegisterWaitForSingleObject(stop, delegate { Ask(Leave); }, null, -1, true);
            waitVega = ThreadPool.RegisterWaitForSingleObject(vega, delegate { Ask(globe.Vega); }, null, -1, false);

            motion.Interval = 15;
            motion.Tick += delegate { Step(); };
            still.Interval = StillMs;
            still.Tick += delegate
            {
                if ((DateTime.UtcNow - moonDrawn).TotalMinutes >= MoonMinutes) DrawMoon();
                globe.Refresh(moon.Picture);
            };
            clock.Start();
            motion.Start();
            still.Start();
        }

        static PointF Place(Rectangle screen, PointF at)
        {
            return new PointF(screen.X + at.X * screen.Width / 1920f, screen.Y + at.Y * screen.Height / 1080f);
        }

        // From the thread that waits for the other processes to the one the windows belong to.
        void Ask(Action what)
        {
            try { globe.BeginInvoke(what); }
            catch (InvalidOperationException) { }       // already closing
        }

        void DrawVeil(byte alpha) { veil.Draw(globe.Middle, globe.Reach, alpha); }

        void DrawMoon()
        {
            moonDrawn = DateTime.UtcNow;
            moon.Refresh(moonDrawn);
        }

        static double Ease(double x)
        {
            x = Math.Max(0, Math.Min(1, x));
            return x * x * (3 - 2 * x);
        }

        void Step()
        {
            double t = clock.Elapsed.TotalSeconds;
            if (leaving)
            {
                double gone = Math.Min(1, t / LeaveSeconds);
                dark = darkFrom * (1 - Ease(gone));
                away = awayFrom + (1 - awayFrom) * gone * gone * gone;      // slow to start, then off
                if (gone == 1) { motion.Stop(); ExitThread(); return; }
            }
            else
            {
                double come = Math.Min(1, t / ComeSeconds);
                dark = Ease(t / VeilSeconds);
                away = Math.Pow(1 - come, 3);       // quick to start, then gently into place
                if (!turning && come >= TurnAt)
                {
                    turning = true;
                    globe.Open(atTriangle);
                }
                if (come == 1) motion.Stop();
            }
            veil.SetOpacity((byte)(255 * dark));
            Slide();
        }

        // Puts the two as far off as they are, from their places to just past the corners of the screen.
        void Slide()
        {
            moon.Offset = Off(screen.Left - moon.Place.X - moon.Width, screen.Top - moon.Place.Y - moon.Height);
            globe.Offset = Off(screen.Right - globe.Place.X, screen.Top - globe.Place.Y - globe.Height);
        }

        Size Off(int x, int y)
        {
            return new Size((int)Math.Round(away * x), (int)Math.Round(away * y));
        }

        void Leave()
        {
            if (leaving) return;
            leaving = true;
            up.Dispose();               // the quote may come back while this fades
            still.Stop();
            darkFrom = dark;
            awayFrom = away;
            clock.Restart();
            motion.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                waitStop.Unregister(null);
                waitVega.Unregister(null);
                motion.Dispose();
                still.Dispose();
                vega.Dispose();
                up.Dispose();
                globe.Dispose();
                moon.Dispose();
                veil.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // Darkens the edges of the desktop in an oval, leaving the middle as it is. It also carries the
    // compass lines that run out from the globe, in the three inks of the old sea charts.
    sealed class VeilLayer : DesktopLayer
    {
        static readonly Color[] Inks = { Color.FromArgb(77, GlobePicture.Brass), Color.FromArgb(54, 127, 214, 194), Color.FromArgb(38, 245, 139, 180) };

        // the oval, where 1 touches the edges of the screen and 1.41 the corners
        const float Clear = .5f, Full = 1.4f, Darkest = .55f;

        public VeilLayer(Rectangle screen)
        {
            // one row short of the screen, for the reason given in StarLayer
            Bounds = new Rectangle(screen.X, screen.Y, screen.Width, screen.Height - 1);
        }

        // globe: the middle of it on the screen. reach: from there to where the lines begin.
        public void Draw(PointF globe, float reach, byte alpha)
        {
            using (Bitmap picture = Darkness(globe, reach)) Upload(picture, alpha);
        }

        public unsafe Bitmap Darkness(PointF globe, float reach)
        {
            Bitmap picture = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            BitmapData data = picture.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, picture.PixelFormat);
            int width = Width;
            float perX = 2f / Width, perY = 2f / (Height + 1);
            Parallel.For(0, Height, delegate(int y)
            {
                int* row = (int*)((byte*)data.Scan0 + y * data.Stride);
                float dy = y * perY - 1;
                uint noise = (uint)y * 2654435761u + 12345;
                for (int x = 0; x < width; x++)
                {
                    float dx = x * perX - 1;
                    float light = 1 - Darkest * GlobePicture.Step(Clear, Full, (float)Math.Sqrt(dx * dx + dy * dy));
                    // a little noise, so that the steps from one shade to the next do not show
                    noise = noise * 1664525 + 1013904223;
                    int a = (int)((1 - light) * 255 + (noise >> 16) / 65536f);
                    row[x] = a << 24 | a * 5 / 255 << 16 | a * 9 / 255 << 8 | a * 19 / 255;
                }
            });
            picture.UnlockBits(data);

            using (Graphics g = Graphics.FromImage(picture))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float x = globe.X - Left, y = globe.Y - Top, far = Width + Height;
                for (int i = 0; i < 32; i++)
                {
                    float c = (float)Math.Cos(i * Math.PI / 16), s = (float)Math.Sin(i * Math.PI / 16);
                    using (Pen pen = new Pen(Inks[i % 4 == 0 ? 0 : i % 2 == 0 ? 1 : 2], Math.Max(1, Height / 1080f)))
                        g.DrawLine(pen, x + c * reach, y + s * reach, x + c * far, y + s * far);
                }
            }
            return picture;
        }
    }
}
