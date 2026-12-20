using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace Aurora
{
    // The words in the bottom right corner. The first types itself when the sky has come out. The
    // player's next button changes them: one fades out, the next fades in, which only changes the
    // window's opacity.
    // The words are set on each computer, in quotes.txt beside the app.
    sealed class QuoteLayer : DesktopLayer
    {
        public static readonly string[] Quotes = Load();

        const double FadeSeconds = 1.2;
        const int FadeMs = 30;
        const int LetterMs = 60, CommaMs = 260, StopMs = 420;      // the typing, with a rest after each phrase

        // on a 1920x1080 screen; the bottom stays clear of the taskbar
        const float LetterSize = 18, WordsRight = 1890, WordsBottom = 996;
        static readonly Rectangle Area = new Rectangle(1440, 846, 460, 160);

        readonly Rectangle screen;
        readonly Timer motion = new Timer();        // runs only while typing or during a change
        int current;
        int typed;                  // how many of its characters are on screen
        bool begun, typing;
        Bitmap page;                // the picture being typed on
        PointF[] at;                // the outlines of the whole quote, in reading order
        byte[] kinds;               // what each of those points is; 0 starts a shape
        int inked;                  // how many of them are on the page
        bool leaving;               // fading out, to make way for the next
        double shown = 1;           // how far faded in, 0..1
        double sky;                 // how far the sky itself is faded in, 0..1
        readonly Timer making = new Timer();        // runs only while making way for the dashboard, or coming back
        bool aside;
        double room = 1;            // how far it has made way: 1 in full view, 0 gone
        DateTime last;

        public QuoteLayer(Rectangle bounds)
        {
            screen = bounds;
            MinimumSize = new Size(1, 1);
            float x = bounds.Width / 1920f, y = bounds.Height / 1080f;
            Bounds = new Rectangle(bounds.X + (int)(Area.X * x), bounds.Y + (int)(Area.Y * y),
                (int)(Area.Width * x), (int)(Area.Height * y));
            motion.Tick += delegate { if (typing) Type(); else Change(); };
            making.Interval = FadeMs;
            making.Tick += delegate
            {
                room = Math.Max(0, Math.Min(1, room + (aside ? -1 : 1) * FadeMs / 800.0));
                if (room == (aside ? 0 : 1)) making.Stop();
                Fade();
            };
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

        // Draws the current quote whole, or nothing until the typing begins.
        public void Draw()
        {
            if (Quotes.Length == 0) return;
            using (Bitmap picture = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                if (begun)
                    using (Graphics g = Canvas(picture)) Write(g, Quotes[current]);
                Upload(picture, Opaque);
            }
        }

        // A picture of this window, to be drawn on in the units of a 1920x1080 screen.
        Graphics Canvas(Bitmap picture)
        {
            Graphics g = Graphics.FromImage(picture);
            g.TranslateTransform(screen.X - Left, screen.Y - Top);
            g.ScaleTransform(screen.Width / 1920f, screen.Height / 1080f);
            return g;
        }

        // Fades along with the rest of the sky.
        public void Follow(double level)
        {
            sky = level;
            Fade();
        }

        // Out of the way while the dashboard is up.
        public bool Aside
        {
            set
            {
                aside = value;
                making.Start();
            }
        }

        // Starts typing the first quote. Only the first call does anything.
        public void Begin()
        {
            if (begun || Quotes.Length == 0) return;
            begun = typing = true;
            page = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (GraphicsPath words = Outlines(Quotes[current]))
            {
                at = words.PointCount > 0 ? words.PathPoints : new PointF[0];
                kinds = words.PointCount > 0 ? words.PathTypes : new byte[0];
            }
            motion.Interval = LetterMs;
            motion.Start();
        }

        // One more character, then a wait for the next.
        void Type()
        {
            string quote = Quotes[current];
            char c = quote[typed++];
            if (char.IsHighSurrogate(c) && typed < quote.Length) typed++;      // an emoji is two
            int end = kinds.Length;
            if (typed < quote.Length)
            {
                // counted over all that is typed: the font joins some pairs, such as "ps", into one shape
                int left = Shapes(quote.Substring(0, typed));
                for (end = 0; end < kinds.Length; end++)
                    if (kinds[end] == 0 && left-- == 0) break;
            }
            if (end > inked)
            {
                Ink(end);
                Upload(page, Opaque);
            }
            if (typed >= quote.Length)
            {
                motion.Stop();
                PutAway();
                return;
            }
            motion.Interval = ".!?".IndexOf(c) >= 0 ? StopMs : ",;:\n".IndexOf(c) >= 0 ? CommaMs : LetterMs;
        }

        // Adds the outlines up to a point. Only the patch round them is drawn again, with whatever
        // else reaches into it, since drawing every letter each time would hold up the aurora.
        void Ink(int end)
        {
            RectangleF patch = Around(inked, end);
            inked = end;
            System.Collections.Generic.List<PointF> points = new System.Collections.Generic.List<PointF>();
            System.Collections.Generic.List<byte> types = new System.Collections.Generic.List<byte>();
            for (int start = 0, stop; start < end; start = stop)
            {
                for (stop = start + 1; stop < end && kinds[stop] != 0; ) stop++;
                if (!Around(start, stop).IntersectsWith(patch)) continue;
                for (int i = start; i < stop; i++) { points.Add(at[i]); types.Add(kinds[i]); }
            }
            using (Graphics g = Canvas(page))
            using (GraphicsPath near = new GraphicsPath(points.ToArray(), types.ToArray()))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.SetClip(patch);
                g.Clear(Color.Transparent);
                Deck.DrawName(g, near);
            }
        }

        // The space some of the points take up, with room for the dark edge.
        RectangleF Around(int start, int stop)
        {
            float left = at[start].X, right = left, top = at[start].Y, bottom = top;
            for (int i = start + 1; i < stop; i++)
            {
                left = Math.Min(left, at[i].X);
                right = Math.Max(right, at[i].X);
                top = Math.Min(top, at[i].Y);
                bottom = Math.Max(bottom, at[i].Y);
            }
            return RectangleF.FromLTRB(left - 4, top - 4, right + 4, bottom + 4);
        }

        // Typing is over: the window has its picture, so the page can go.
        void PutAway()
        {
            typing = false;
            if (page != null) page.Dispose();
            page = null;
            at = null;
            kinds = null;
        }

        // Also cuts the typing short: what is there fades out.
        public void Next()
        {
            if (Quotes.Length < 2) return;
            begun = true;
            PutAway();
            motion.Interval = FadeMs;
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

        byte Opaque { get { return (byte)(255 * sky * room * shown * shown * (3 - 2 * shown)); } }

        void Fade() { SetOpacity(Opaque); }

        // The words in their corner of a 1920x1080 canvas, lettered like the song name on the player.
        public static void Write(Graphics g, string quote)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath words = Outlines(quote)) Deck.DrawName(g, words);
        }

        static GraphicsPath Outlines(string quote)
        {
            GraphicsPath words = new GraphicsPath();
            using (Matrix place = new Matrix())
            {
                Add(words, quote);
                RectangleF box = words.GetBounds();
                place.Translate(WordsRight - box.Right, WordsBottom - box.Bottom);
                words.Transform(place);
            }
            return words;
        }

        static void Add(GraphicsPath into, string text)
        {
            using (FontFamily family = Deck.Family())
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.Alignment = StringAlignment.Far;      // every line ends at the right
                into.AddString(text, family, (int)FontStyle.Bold, LetterSize, PointF.Empty, format);
            }
        }

        // How many separate shapes some words are made of: two for an i or an o, none for a space.
        static int Shapes(string words)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                Add(path, words);
                return path.PointCount == 0 ? 0 : Array.FindAll(path.PathTypes, delegate(byte kind) { return kind == 0; }).Length;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                motion.Dispose();
                making.Dispose();
                PutAway();
            }
            base.Dispose(disposing);
        }
    }
}
