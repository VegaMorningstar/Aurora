using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;

namespace Aurora
{
    // Starts one of the two halves of Aurora, which run as separate processes:
    //   (nothing)    the player; --control does the same
    //   --sky        the visualizer, which is how the player starts it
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

        // Names the two processes share: the visualizer holds the first while it runs, and
        // the player sets the others to ask it to stop, or to show its next quote.
        public const string InstanceName = "AuroraVisualizer";
        public const string StopName = "AuroraVisualizer.Stop";
        public const string QuoteName = "AuroraVisualizer.NextQuote";
    }
}
