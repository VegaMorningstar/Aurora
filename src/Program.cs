using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;

namespace Aurora
{
    // Starts one of the parts of Aurora, which run as separate processes:
    //   (nothing)    the player; --control does the same
    //   --sky        the visualizer, which is how the player starts it
    //   --dashboard  the moon and the globe, which is how the moon button starts them; add "vega"
    //                to begin at the Summer Triangle, or "deneb" to begin with the rulers
    //   --demo       the visualizer with made-up sound, or "--demo quiet" for silence
    //   --preview    one picture of the sky: --preview out.png [loud|quiet] [wallpaper.jpg]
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
                    if (QuoteLayer.Quotes.Length > 0) QuoteLayer.Write(g, QuoteLayer.Quotes[0]);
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

            string mode = args.Length > 0 ? args[0] : "--control";
            Overlay.Demo = mode == "--demo";
            Overlay.DemoQuiet = args.Length == 2 && args[1] == "quiet";
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            if (mode == "--sky" || mode == "--demo") RunVisualizer();
            else if (mode == "--dashboard") RunDashboard(args.Length > 1 ? args[1] : "");
            else RunPlayer();
        }

        // One player at a time: opening it again brings the first one forward.
        static void RunPlayer()
        {
            bool only;
            using (Mutex panel = new Mutex(true, InstanceName + ".Panel", out only))
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".ShowPanel"))
            {
                if (only) Application.Run(new ControlPanel(show));
                else show.Set();
            }
        }

        // One sky at a time. A new one waits for the last to finish fading out.
        static void RunVisualizer()
        {
            // give way to whatever else the laptop is doing
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;

            bool first;
            using (Mutex mutex = new Mutex(true, InstanceName, out first))
            {
                if (!first && !TakeOver(mutex, StopName)) return;
                using (EventWaitHandle stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName))
                {
                    stop.Reset();       // it may be the last one's, still set, if somebody was just looking at it
                    Application.Run(new Overlay(stop));
                }
            }
        }

        // One dashboard at a time, in the same way.
        static void RunDashboard(string begin)
        {
            Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
            bool first;
            using (Mutex mutex = new Mutex(true, DashboardName, out first))
            {
                if (!first && !TakeOver(mutex, DashboardStopName))
                {
                    // one is up after all, perhaps only just: do with it what the press was meant for
                    Signal(begin == "vega" ? VegaName : begin == "deneb" ? DenebName : DashboardStopName);
                    return;
                }
                using (EventWaitHandle stop = new EventWaitHandle(false, EventResetMode.ManualReset, DashboardStopName))
                {
                    stop.Reset();
                    using (Dashboard dashboard = new Dashboard(stop, begin == "vega", begin == "deneb")) Application.Run(dashboard);
                }
            }
        }

        // True while one of the two is on its way out, having been asked to stop.
        static bool Stopping(string stopName)
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(stopName, out signal)) return false;
            using (signal) return signal.WaitOne(0);
        }

        static bool Running(string name, string stopName)
        {
            Mutex mutex;
            if (!Mutex.TryOpenExisting(name, out mutex)) return false;
            mutex.Dispose();
            return !Stopping(stopName);     // fading out counts as gone
        }

        public static bool SkyRunning { get { return Running(InstanceName, StopName); } }
        public static bool DashboardRunning { get { return Running(DashboardName, DashboardStopName); } }

        // True while the dashboard's layers are in place.
        public static bool DashboardUp
        {
            get
            {
                EventWaitHandle signal;
                if (!EventWaitHandle.TryOpenExisting(DashboardUpName, out signal)) return false;
                signal.Dispose();
                return true;
            }
        }

        // Asks something of another part of Aurora. If it is not running there is nobody to ask.
        public static void Signal(string name)
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(name, out signal)) return;
            signal.Set();
            signal.Dispose();
        }

        public static void ToggleDashboard()
        {
            if (DashboardRunning) Signal(DashboardStopName);
            else Process.Start(Application.ExecutablePath, "--dashboard");
        }

        // Vega was pressed.
        public static void ShowTriangle()
        {
            if (DashboardRunning) Signal(VegaName);
            else Process.Start(Application.ExecutablePath, "--dashboard vega");
        }

        // Deneb was pressed.
        public static void ToggleRulers()
        {
            if (DashboardRunning) Signal(DenebName);
            else Process.Start(Application.ExecutablePath, "--dashboard deneb");
        }

        static bool TakeOver(Mutex mutex, string stopName)
        {
            if (!Stopping(stopName)) return false;          // one is already running
            try { return mutex.WaitOne(8000); }
            catch (AbandonedMutexException) { return true; }
        }

        // Names the processes share: the visualizer holds the first while it runs, and
        // the player sets the others to ask it to stop, or to show its next quote.
        public const string InstanceName = "AuroraVisualizer";
        public const string StopName = "AuroraVisualizer.Stop";
        public const string QuoteName = "AuroraVisualizer.NextQuote";

        // The same for the dashboard. Up exists from when its layers are in place until they leave.
        const string DashboardName = "AuroraVisualizer.Dashboard";
        public const string DashboardStopName = "AuroraVisualizer.Dashboard.Stop";
        public const string DashboardUpName = "AuroraVisualizer.Dashboard.Up";
        public const string VegaName = "AuroraVisualizer.Dashboard.Vega";
        public const string DenebName = "AuroraVisualizer.Dashboard.Deneb";
    }
}
