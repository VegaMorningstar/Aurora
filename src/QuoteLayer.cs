using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Aurora
{
    // The words in the bottom right corner. The player's next button changes them: one fades out,
    // the next fades in. Each is drawn once, when its turn comes; a fade only changes the window's opacity.
    // The words are set on each computer, in quotes.txt beside the app.
    sealed class QuoteLayer : DesktopLayer
    {
        public static readonly string[] Quotes = Load();

        const double FadeSeconds = 1.2;

        // on a 1920x1080 screen; the bottom stays clear of the taskbar
        const float LetterSize = 18, WordsRight = 1890, WordsBottom = 996;
        static readonly Rectangle Area = new Rectangle(1440, 846, 460, 160);

        readonly Rectangle screen;
        readonly Timer motion = new Timer();        // runs only during a change
        int current;
        bool leaving;               // fading out, to make way for the next
        double shown = 1;           // how far faded in, 0..1
        double sky;                 // how far the sky itself is faded in, 0..1
        DateTime last;

        public QuoteLayer(Rectangle bounds)
        {
            screen = bounds;
            MinimumSize = new Size(1, 1);
            float x = bounds.Width / 1920f, y = bounds.Height / 1080f;
            Bounds = new Rectangle(bounds.X + (int)(Area.X * x), bounds.Y + (int)(Area.Y * y),
                (int)(Area.Width * x), (int)(Area.Height * y));
            motion.Interval = 30;
            motion.Tick += delegate { Change(); };
        }

        // Reads quotes.txt: an empty line between quotes, and lines starting with # left out.
        // No file, no quotes.
        static string[] Load()
        {
            try
            {
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", "quotes.txt");
                if (!File.Exists(file)) return new string[0];
                var found = new System.Collections.Generic.List<string>();
                string quote = "";
                foreach (string raw in File.ReadAllLines(file))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("#")) continue;
                    if (line.Length > 0) { quote += (quote.Length > 0 ? "\n" : "") + line; continue; }
                    if (quote.Length > 0) found.Add(quote);
                    quote = "";
                }
                if (quote.Length > 0) found.Add(quote);
                return found.ToArray();
            }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        // Draws the current quote, unseen until its opacity is set.
        public void Draw()
        {
            if (Quotes.Length == 0) return;
            using (Bitmap picture = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(picture))
                {
                    g.TranslateTransform(screen.X - Left, screen.Y - Top);
                    g.ScaleTransform(screen.Width / 1920f, screen.Height / 1080f);
                    Write(g, Quotes[current]);
                }
                Upload(picture);
            }
        }

        // Fades along with the rest of the sky.
        public void Follow(double level)
        {
            sky = level;
            Fade();
        }

        public void Next()
        {
            if (Quotes.Length < 2) return;
            leaving = true;
            last = DateTime.UtcNow;
            motion.Start();
        }

        void Change()
        {
            DateTime now = DateTime.UtcNow;
            double step = Math.Min(.1, (now - last).TotalSeconds) / FadeSeconds;
            last = now;
            shown = Math.Max(0, Math.Min(1, shown + (leaving ? -step : step)));
            if (leaving && shown == 0)
            {
                leaving = false;
                current = (current + 1) % Quotes.Length;
                Draw();
            }
            else if (shown == 1) motion.Stop();
            Fade();
        }

        void Fade() { SetOpacity((byte)(255 * sky * shown * shown * (3 - 2 * shown))); }

        // The words in their corner of a 1920x1080 canvas, lettered like the song name on the player.
        public static void Write(Graphics g, string quote)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (FontFamily family = Deck.Family())
            using (GraphicsPath words = new GraphicsPath())
            using (Matrix place = new Matrix())
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.Alignment = StringAlignment.Far;      // every line ends at the right
                words.AddString(quote, family, (int)FontStyle.Bold, LetterSize, PointF.Empty, format);
                RectangleF box = words.GetBounds();
                place.Translate(WordsRight - box.Right, WordsBottom - box.Bottom);
                words.Transform(place);
                Deck.DrawName(g, words);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) motion.Dispose();
            base.Dispose(disposing);
        }
    }
}
