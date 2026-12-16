using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Aurora
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS { public IntPtr Hwnd, InsertAfter; public int X, Y, Cx, Cy, Flags; }

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER header, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("user32.dll")]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screenDc, ref POINT pos, ref SIZE size,
            IntPtr sourceDc, ref POINT sourcePos, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] public static extern IntPtr BeginDeferWindowPos(int count);
        [DllImport("user32.dll")] public static extern IntPtr DeferWindowPos(IntPtr batch, IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] public static extern bool EndDeferWindowPos(IntPtr batch);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);
    }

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

        public void Paint_()
        {
            using (Bitmap picture = Constellations.Render(screen.Width, screen.Height))
            {
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memoryDc = Native.CreateCompatibleDC(screenDc);
                IntPtr handle = picture.GetHbitmap(Color.FromArgb(0));
                IntPtr old = Native.SelectObject(memoryDc, handle);
                Native.POINT position = new Native.POINT { X = screen.X, Y = screen.Y };
                Native.POINT origin = new Native.POINT();
                Native.SIZE size = new Native.SIZE { W = screen.Width, H = screen.Height - 1 };
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION { Alpha = 0, Format = 1 };      // faded in by the overlay
                Native.UpdateLayeredWindow(Handle, screenDc, ref position, ref size, memoryDc, ref origin, 0, ref blend, 2);
                Native.SelectObject(memoryDc, old);
                Native.DeleteObject(handle);
                Native.DeleteDC(memoryDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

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
        Twinkle[] twinkles;
        readonly System.Windows.Forms.Timer twinkleTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Rectangle screen;
        IntPtr memoryDc, bitmap, oldBitmap, bits;
        float time;
        double lastTick;
        DateTime lastSound = DateTime.MinValue;
        bool idleDrawn, paused;

        // Start: the stars come out first and the aurora follows them in.
        const double StarSeconds = 2.6, AuroraDelay = 0.8, AuroraSeconds = 3.4;
        double riseFrom = -1;       // when the sky began to appear, or -1 once it is all there
        const double FadeSeconds = 3;
        double fadeFrom = -1;       // when Stop was pressed, or -1
        byte opacity;               // of the aurora
        double starLevel;           // of the stars, 0..1
        double auroraAtStop, starsAtStop;

        readonly EventWaitHandle stopRequest;
        public static bool Demo, DemoQuiet;

        public Overlay(EventWaitHandle stop)
        {
            stopRequest = stop;
            screen = Screen.PrimaryScreen.Bounds;
            renderer = new Renderer(screen.Width, screen.Height);
            Bounds = new Rectangle(screen.X, screen.Y + renderer.Top, renderer.Width, renderer.Height);

            Native.BITMAPINFOHEADER header = new Native.BITMAPINFOHEADER();
            header.Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            header.Width = renderer.Width;
            header.Height = -renderer.Height;   // top-down
            header.Planes = 1;
            header.BitCount = 32;
            memoryDc = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.CreateDIBSection(memoryDc, ref header, 0, out bits, IntPtr.Zero, 0);
            oldBitmap = Native.SelectObject(memoryDc, bitmap);

            ContextMenu menu = new ContextMenu();
            MenuItem pause = new MenuItem("Pause");
            pause.Click += delegate
            {
                paused = !paused;
                pause.Checked = paused;
                Visible = !paused;
                stars.Visible = !paused;
                foreach (Twinkle twinkle in twinkles) twinkle.Visible = !paused;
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
            stars.Paint_();
            GC.Collect();           // drop the large temporary buffers used to draw the stars
            StartTwinkling();
            Arrange();
            lastTick = riseFrom = clock.Elapsed.TotalSeconds;
            Draw();
            timer.Start();
        }

        // Bottom of the screen stack, lowest first: aurora, stars, twinkles.
        void Arrange()
        {
            DesktopLayer.Arrange(twinkles[0], twinkles[1], twinkles[2], stars, this);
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
                twinkles[i].Upload(i > 0);      // only Vega, the first, stays blue
            }
            twinkleTimer.Interval = 120;
            twinkleTimer.Tick += delegate
            {
                if (paused || (!Demo && Covered())) return;
                foreach (Twinkle twinkle in twinkles) twinkle.Shimmer(clock.Elapsed.TotalSeconds, starLevel);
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
            foreach (Twinkle twinkle in twinkles) twinkle.Shimmer(now, starsAtStop * level);
        }

        void SetRate(int ms)
        {
            if (timer.Interval != ms) timer.Interval = ms;
        }

        unsafe void Draw()
        {
            renderer.Render(spectrum, time, (byte*)bits);
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            Native.POINT position = new Native.POINT { X = screen.X, Y = screen.Y + renderer.Top };
            Native.POINT origin = new Native.POINT();
            Native.SIZE size = new Native.SIZE { W = renderer.Width, H = renderer.Height };
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION { Alpha = opacity, Format = 1 };
            Native.UpdateLayeredWindow(Handle, screenDc, ref position, ref size, memoryDc, ref origin, 0, ref blend, 2);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            twinkleTimer.Stop();
            tray.Dispose();
            audio.Dispose();
            Native.SelectObject(memoryDc, oldBitmap);
            Native.DeleteObject(bitmap);
            Native.DeleteDC(memoryDc);
            base.OnFormClosed(e);
        }
    }

    static class Program
    {
        // Renders one frame with made-up audio to a PNG, for checking the look.
        static unsafe void Preview(string path, string mood, string wallpaper)
        {
            Renderer renderer = new Renderer(1920, 1080);
            Spectrum spectrum = new Spectrum();
            for (int i = 0; i < Spectrum.Bands; i++)
                spectrum.Level[i] = (float)(0.35 + 0.35 * Math.Sin(i * 0.55)) * (mood == "quiet" ? 0f : 1f);
            spectrum.Bass = spectrum.Level[2];
            spectrum.Overall = mood == "quiet" ? 0f : 0.35f;

            using (Bitmap layer = new Bitmap(renderer.Width, renderer.Height, PixelFormat.Format32bppPArgb))
            using (Bitmap full = new Bitmap(1920, 1080))
            {
                BitmapData data = layer.LockBits(new Rectangle(0, 0, layer.Width, layer.Height), ImageLockMode.WriteOnly, layer.PixelFormat);
                renderer.Render(spectrum, 12f, (byte*)data.Scan0);
                layer.UnlockBits(data);
                using (Graphics g = Graphics.FromImage(full))
                {
                    g.Clear(Color.FromArgb(28, 30, 62));
                    if (wallpaper != null)
                        using (Image photo = Image.FromFile(wallpaper))
                        {
                            // same cover-and-centre fit as Windows "Fill"
                            float zoom = Math.Max(1920f / photo.Width, 1080f / photo.Height);
                            float w = photo.Width * zoom, h = photo.Height * zoom;
                            g.DrawImage(photo, (1920 - w) / 2, (1080 - h) / 2, w, h);
                        }
                    g.DrawImageUnscaled(layer, 0, renderer.Top);
                    using (Bitmap stars = Constellations.Render(1920, 1080)) g.DrawImageUnscaled(stars, 0, 0);
                }
                full.Save(path, ImageFormat.Png);
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--preview")
            {
                Preview(args[1], args.Length > 2 ? args[2] : "loud", args.Length > 3 ? args[3] : null);
                return;
            }

            Overlay.Demo = args.Length >= 1 && args[0] == "--demo";
            Overlay.DemoQuiet = args.Length == 2 && args[1] == "quiet";
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            if (args.Length == 1 && args[0] == "--control")
            {
                bool only;
                using (Mutex panel = new Mutex(true, InstanceName + ".Panel", out only))
                using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".ShowPanel"))
                {
                    if (only) Application.Run(new ControlPanel(show));
                    else show.Set();
                }
                return;
            }

            // give way to whatever else the laptop is doing
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;

            bool first;
            using (Mutex mutex = new Mutex(true, InstanceName, out first))
            {
                if (!first && !TakeOver(mutex)) return;
                using (EventWaitHandle stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName))
                    Application.Run(new Overlay(stop));
            }
        }

        // True while a running visualizer is on its way out.
        public static bool Stopping()
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(StopName, out signal)) return false;
            using (signal) return signal.WaitOne(0);
        }

        static bool TakeOver(Mutex mutex)
        {
            if (!Stopping()) return false;          // one is already running
            try { return mutex.WaitOne(8000); }
            catch (AbandonedMutexException) { return true; }
        }

        public const string InstanceName = "AuroraVisualizer";
        public const string StopName = "AuroraVisualizer.Stop";
    }
}
