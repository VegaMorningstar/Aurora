using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace Aurora
{
    // Still, click-through window holding the constellations.
    sealed class StarLayer : DesktopLayer
    {
        readonly Rectangle screen;

        public StarLayer(Rectangle bounds)
        {
            screen = bounds;
            // one row short of the screen: a window covering all of it counts as a full-screen app,
            // and Windows then switches Do Not Disturb on
            Bounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height - 1);
        }

        // Draws the stars, unseen until the overlay fades them in.
        public void Draw()
        {
            using (Bitmap picture = Constellations.Render(screen.Width, screen.Height)) Upload(picture);
        }
    }

    // The visualizer: the window the aurora is drawn in, and the conductor of the others
    // (stars, twinkles and quote). It listens to the sound, decides how often to draw, fades the
    // sky in at the start and out when asked to stop.
    sealed class Overlay : DesktopLayer
    {
        // Timer steps are ~15.6 ms, so these give about 21 fps on mains and 16 on battery.
        static int ActiveMs
        {
            get { return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline ? 60 : 45; }
        }
        const int IdleMs = 250;     // just listening; nothing is redrawn

        readonly LoopbackAudio audio = new LoopbackAudio();
        readonly Spectrum spectrum = new Spectrum();
        readonly Renderer renderer;
        StarLayer stars;
        QuoteLayer quote;
        Twinkle[] twinkles;
        StarButton vega, deneb;
        RulerLayer upright, level;  // called up by Deneb
        bool dashboard;             // the moon and globe are up
        readonly System.Windows.Forms.Timer twinkleTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Rectangle screen;
        IntPtr memoryDc, bitmap, oldBitmap, bits;       // the aurora's picture; bits are its pixels
        float time;                 // how far the waves have drifted; runs faster when louder
        double lastTick;
        DateTime lastSound = DateTime.MinValue;
        bool idleDrawn, paused;     // idleDrawn: the still picture for silence is on screen

        // Start: the stars come out first and the aurora follows them in.
        const double StarSeconds = 2.6, AuroraDelay = 0.8, AuroraSeconds = 3.4;
        double riseFrom = -1;       // when the sky began to appear, or -1 once it is all there
        const double FadeSeconds = 3;
        double fadeFrom = -1;       // when Stop was pressed, or -1
        byte opacity;               // of the aurora
        double starLevel;           // of the stars, 0..1
        double auroraAtStop, starsAtStop;

        readonly EventWaitHandle stopRequest;       // set by the player's start/stop button
        readonly EventWaitHandle quoteRequest =      // set by its next button
            new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuoteName);

        // Demo: made-up sound, drawn even when covered, for measuring compute. DemoQuiet: silence instead.
        public static bool Demo, DemoQuiet;

        public Overlay(EventWaitHandle stop)
        {
            stopRequest = stop;
            screen = Screen.PrimaryScreen.Bounds;
            renderer = new Renderer(screen.Width, screen.Height);
            Bounds = new Rectangle(screen.X, screen.Y + renderer.Top, renderer.Width, renderer.Height);

            memoryDc = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.NewPicture(memoryDc, renderer.Width, renderer.Height, out bits);
            oldBitmap = Native.SelectObject(memoryDc, bitmap);

            ContextMenu menu = new ContextMenu();
            MenuItem pause = new MenuItem("Pause");
            pause.Click += delegate
            {
                paused = !paused;
                pause.Checked = paused;
                Visible = !paused;
                stars.Visible = !paused;
                quote.Visible = !paused;
                foreach (Twinkle twinkle in twinkles) twinkle.Visible = !paused;
                vega.Visible = deneb.Visible = upright.Visible = level.Visible = !paused;
                if (!paused) Arrange();
                idleDrawn = false;
            };
            menu.MenuItems.Add(pause);
            menu.MenuItems.Add("Exit", delegate { FadeOut(); });
            tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.Text = "Aurora";
            tray.ContextMenu = menu;
            tray.Visible = true;

            timer.Interval = ActiveMs;
            timer.Tick += delegate { Tick(); };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Adopt();
            stars = new StarLayer(screen);
            stars.Show();
            stars.Adopt();
            stars.Draw();
            quote = new QuoteLayer(screen);
            quote.Show();
            quote.Adopt();
            quote.Draw();
            GC.Collect();           // drop the large temporary buffers used to draw the stars
            StartTwinkling();
            vega = new StarButton(Constellations.Twinklers()[0], screen, Program.ShowTriangle);
            deneb = new StarButton(Constellations.Twinklers()[1], screen, ToggleRulers);
            foreach (StarButton star in new StarButton[] { vega, deneb })
            {
                star.Show();
                star.Adopt();
                star.Draw(false);
            }
            Rectangle clear = Screen.PrimaryScreen.WorkingArea;
            float perMillimetre = Ruler.PerMillimetre(Screen.PrimaryScreen.DeviceName, screen.Size);
            level = new RulerLayer(clear, perMillimetre, screen.Height / 1080f, null);
            upright = new RulerLayer(clear, perMillimetre, screen.Height / 1080f, level);
            foreach (RulerLayer ruler in new RulerLayer[] { upright, level })
            {
                ruler.Show();
                ruler.Adopt();
            }
            DesktopLayer.Arrange(upright, level, quote);
            Arrange();
            lastTick = riseFrom = clock.Elapsed.TotalSeconds;
            Draw();
            timer.Start();
        }

        // Shows both rulers, or puts them away. The moon and the globe are no part of it.
        void ToggleRulers()
        {
            if (fadeFrom >= 0) return;
            upright.On = level.On = !upright.On;
            if (upright.On) OverDashboard();
        }

        // The words and the rulers go over the moon and the globe, when those are up, so as not to be
        // darkened with the rest of the desktop.
        void OverDashboard()
        {
            IntPtr globe = Program.DashboardUp ? Native.FindWindow(null, GlobeLayer.Title) : IntPtr.Zero;
            if (globe != IntPtr.Zero) DesktopLayer.Raise(globe, quote, upright, level);
        }

        // Bottom of the screen stack, lowest first: aurora, stars, twinkles, and the place to
        // press on Vega and Deneb. The dashboard, when it is up, goes over them all,
        // and the quote and the rulers over that: they are left where they are.
        void Arrange()
        {
            DesktopLayer.Arrange(vega, deneb, twinkles[0], twinkles[1], twinkles[2], stars, this);
        }

        void StartTwinkling()
        {
            PointF[] at = Constellations.Twinklers();
            twinkles = new Twinkle[at.Length];
            for (int i = 0; i < at.Length; i++)
            {
                twinkles[i] = new Twinkle(at[i], screen, 2.2 + i * 0.45, i * 2.1);
                twinkles[i].Show();
                twinkles[i].Adopt();
                twinkles[i].Draw(i > 0);      // only Vega, the first, stays blue
            }
            twinkleTimer.Interval = 120;
            twinkleTimer.Tick += delegate
            {
                if (Program.DashboardUp != dashboard)
                {
                    dashboard = !dashboard;
                    if (dashboard)
                    {
                        Arrange();          // it came in at the bottom, so get under it
                        OverDashboard();
                    }
                }
                if (paused || (!Demo && Covered())) return;
                foreach (Twinkle twinkle in twinkles) twinkle.Shimmer(clock.Elapsed.TotalSeconds, starLevel);
                if (quoteRequest.WaitOne(0)) quote.Next();
                if (starLevel >= 1) quote.Begin();      // in a clear sky, with the desktop in view
            };
            twinkleTimer.Start();
        }

        // True when a maximised or full-screen app hides the desktop.
        bool Covered()
        {
            IntPtr window = Native.GetForegroundWindow();
            if (window == IntPtr.Zero || window == Handle) return false;
            System.Text.StringBuilder name = new System.Text.StringBuilder(64);
            Native.GetClassName(window, name, name.Capacity);
            string cls = name.ToString();
            if (cls == "Progman" || cls == "WorkerW") return false;
            Native.RECT r;
            if (!Native.GetWindowRect(window, out r)) return false;
            if (!screen.Contains((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2)) return false;
            if (Native.IsZoomed(window)) return true;
            return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
        }

        // One step: look after fades, listen, then draw only if there is something to see.
        void Tick()
        {
            // the control window's Stop button
            if (fadeFrom < 0 && stopRequest.WaitOne(0)) FadeOut();
            if (fadeFrom >= 0) { FadeStep(); return; }

            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)Math.Min(0.1, now - lastTick);
            lastTick = now;
            bool rising = riseFrom >= 0;
            if (rising) RiseStep(now);      // runs even when covered, so nothing is left half faded

            bool playing = audio.Poll();
            spectrum.Gain = Response.Gain;
            if (paused || (!Demo && Covered())) { SetRate(IdleMs); return; }

            if (Demo && !DemoQuiet) spectrum.Demo(now);
            else if (playing && !DemoQuiet) spectrum.Analyze(audio);
            else spectrum.Silence();
            if (spectrum.Overall > 0.01f) lastSound = DateTime.UtcNow;

            if ((DateTime.UtcNow - lastSound).TotalSeconds > 2)
            {
                if (rising)
                {
                    // no music yet: keep the waves drifting while they appear
                    idleDrawn = false;
                    SetRate(ActiveMs);
                    time += dt * 0.6f;
                    Draw();
                    return;
                }

                // quiet: leave a still, faint aurora on screen and stop drawing
                if (!idleDrawn) { Draw(); idleDrawn = true; }
                SetRate(IdleMs);
                return;
            }

            idleDrawn = false;
            SetRate(ActiveMs);
            time += dt * (0.6f + spectrum.Overall * 1.6f);
            Draw();
        }

        // 0..1 in, 0..1 out.
        static double Ease(double x)
        {
            x = Math.Max(0, Math.Min(1, x));
            return x * x * x * (x * (x * 6 - 15) + 10);     // very soft at both ends
        }

        void RiseStep(double now)
        {
            double t = now - riseFrom;
            starLevel = Ease(t / StarSeconds);
            opacity = (byte)(255 * Ease((t - AuroraDelay) / AuroraSeconds));
            stars.SetOpacity((byte)(255 * starLevel));
            quote.Follow(starLevel);
            foreach (Twinkle twinkle in twinkles) twinkle.Shimmer(now, starLevel);
            if (t >= AuroraDelay + AuroraSeconds) riseFrom = -1;
        }

        // Stop: let the sky settle and dim, then close. Nothing to watch means no wait.
        void FadeOut()
        {
            if (fadeFrom >= 0) return;
            if (paused || Covered()) { Close(); return; }
            fadeFrom = clock.Elapsed.TotalSeconds;
            auroraAtStop = opacity;         // stopping mid-appearance fades from where it got to
            starsAtStop = starLevel;
            riseFrom = -1;
            vega.Hide();
            deneb.Hide();
            upright.On = level.On = false;
            twinkleTimer.Stop();
            timer.Interval = ActiveMs;
            timer.Start();
        }

        void FadeStep()
        {
            double now = clock.Elapsed.TotalSeconds;
            double left = 1 - (now - fadeFrom) / FadeSeconds;
            if (left <= 0) { Close(); return; }
            double level = left * left * (3 - 2 * left);      // eases in and out
            opacity = (byte)(auroraAtStop * level);

            spectrum.Silence();                             // the waves calm as after a song
            time += (float)Math.Min(0.1, now - lastTick) * 0.6f;
            lastTick = now;
            Draw();
            stars.SetOpacity((byte)(255 * starsAtStop * level));
            quote.Follow(starsAtStop * level);
            foreach (Twinkle twinkle in twinkles) twinkle.Shimmer(now, starsAtStop * level);
        }

        void SetRate(int ms)
        {
            if (timer.Interval != ms) timer.Interval = ms;
        }

        // Works out the aurora and hands the picture to Windows.
        unsafe void Draw()
        {
            renderer.Render(spectrum, time, (byte*)bits);
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            Native.POINT position = new Native.POINT { X = screen.X, Y = screen.Y + renderer.Top };
            Native.POINT origin = new Native.POINT();
            Native.SIZE size = new Native.SIZE { W = renderer.Width, H = renderer.Height };
            Native.BLENDFUNCTION blend = Native.Blend(opacity);
            Native.UpdateLayeredWindow(Handle, screenDc, ref position, ref size, memoryDc, ref origin, 0, ref blend, Native.ULW_ALPHA);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            twinkleTimer.Stop();
            tray.Dispose();
            audio.Dispose();
            quoteRequest.Dispose();
            Native.SelectObject(memoryDc, oldBitmap);
            Native.DeleteObject(bitmap);
            Native.DeleteDC(memoryDc);
            base.OnFormClosed(e);
        }
    }
}
