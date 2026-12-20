using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

namespace Aurora
{
    // The player window (Aurora 2.0): songs plus start/stop for the visualizer, which
    // is a separate process, as are the moon and globe. The red cross closes them all. It has no frame
    // or background; drag the play button to move it, scroll over it to resize.
    sealed class ControlPanel : Form
    {
        const float Reach = 252;        // half the window in player units: the orbit and the eclipse's halo

        readonly Player player = new Player();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer();
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly Eclipse eclipse = new Eclipse();
        readonly EventWaitHandle showRequest;
        readonly float scale;

        const float FirstSize = 0.55f;
        float size = FirstSize;         // screen size of one player unit at 100% scaling
        double last;                    // when the theme switch last moved
        Surface surface;
        Library library;                // the playlist window, while it is open
        GraphicsPath name;              // the song name as outlines, kept until it changes
        string named;                   // the words those outlines spell
        bool visualizerOn, muted, quitting;
        const float GlowSeconds = 1.5f;
        float moonGlow;                 // round the moon once it is pressed, 1 fading to 0
        bool switching, waiting;        // the eclipse is under way; it waits for the sun to come back up
        float level;                    // the computer's volume, as last drawn
        float shine;                    // the screen's brightness, or -1 where it cannot be set
        double shineSet = -9;           // when the sun last changed it
        float lowered;                  // how far down the orbit the sun is, 0..1
        float offset;                   // degrees from the mouse to the middle of the sun, when pressed
        int shownSecond = -1;
        int shownHour = -1;             // when the moon was last drawn
        string drag;                    // what is being dragged or pressed, as named by Hit, or "move"
        Point grabbed, anchor;
        bool moved;

        public ControlPanel(EventWaitHandle show)
        {
            showRequest = show;
            Response.Value = 0.5f;      // every fresh start begins in the middle
            using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f;

            Text = "Aurora";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(1, 1);
            KeyPreview = true;

            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("Minimise", delegate { WindowState = FormWindowState.Minimized; });
            menu.MenuItems.Add("Close", delegate { Quit(); });
            ContextMenu = menu;

            player.SongChanged += delegate { Redraw(); };
            timer.Interval = 250;
            timer.Tick += delegate { Poll(); };
            motion.Interval = 15;
            motion.Tick += delegate { Animate(); };   // runs only while the sun or moon is moving, or the moon glows

            visualizerOn = Program.SkyRunning;
            muted = SystemSound.Muted;
            level = SystemSound.Level;
            shine = Brightness.Level;
            lowered = Rest;
            Build();
            ToCorner();
        }

        float Zoom { get { return size * scale; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= Native.WS_EX_LAYERED;
                p.Style |= Native.WS_MINIMIZEBOX;     // the taskbar button can still minimise it
                return p;
            }
        }

        // The picture is made again whenever the size changes.
        void Build()
        {
            if (surface != null) surface.Dispose();
            int side = (int)Math.Ceiling(Reach * 2 * Zoom);
            surface = new Surface(side);
            Size = new Size(side, side);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Redraw();
            timer.Start();
            Activate();
        }

        // Bottom left of the screen, above the taskbar and under the moon.
        void ToCorner()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            const float across = 132.8f / FirstSize, up = 130.4f / FirstSize;      // of the middle, from the corner, in player units
            SetMiddle(new Point(area.Left + (int)Math.Round(across * Zoom), area.Bottom - (int)Math.Round(up * Zoom)));
        }

        void SetMiddle(Point p)
        {
            Location = new Point(p.X - surface.Side / 2, p.Y - surface.Side / 2);
        }

        Point Middle { get { return new Point(Left + surface.Side / 2, Top + surface.Side / 2); } }

        // ---- drawing ----

        // Draws the whole player. Called when something changes, not continuously.
        void Redraw()
        {
            if (surface == null || !IsHandleCreated || WindowState == FormWindowState.Minimized) return;
            string title = player.Problem ?? (player.Current < 0 ? "Press play" : player.Title(player.Current));
            if (title != named)
            {
                if (name != null) name.Dispose();
                name = Deck.Name(title);
                named = title;
            }
            shownHour = DateTime.UtcNow.Hour;
            Graphics g = surface.Begin(Zoom);
            Deck.Middle(g, player.Playing, player.Loop,
                player.Length > 0 ? (float)(player.Seconds / player.Length) : 0, player.Volume, Response.Value);
            Deck.DrawName(g, name);
            DrawButtons(g);
            surface.Show(this, 255);
        }

        // Those round the outside: sun and moon above, start/stop and playlists below. The ears
        // go first, so that those two sit in front of them.
        void DrawButtons(Graphics g)
        {
            Button(g, Deck.MinimiseAt, delegate { Deck.Minimise(g); });
            Button(g, Deck.CloseAt, delegate { Deck.Close(g); });
            Button(g, Deck.ClefAt, delegate { Deck.Band(g, level); });
            Button(g, Deck.MuteAt, delegate { Deck.Speaker(g, muted || level < .005f); });
            Button(g, Deck.QuoteAt, delegate { Deck.NextQuote(g); });
            Button(g, Deck.LampAngle, delegate { Deck.Lamp(g, visualizerOn); });
            Button(g, Deck.ClefAngle, delegate { Deck.Clef(g); });
            // during a switch the two move and join, so they are drawn together
            if (switching) eclipse.Draw(g);
            else
            {
                Button(g, SunAt, delegate { Eclipse.SunButton(g); });
                Button(g, Eclipse.MoonHome, delegate { Eclipse.MoonButton(g, moonGlow); });
            }
        }

        // Draws something with 0,0 at its place on the circle.
        static void Button(Graphics g, float angle, Action draw) { Button(g, Deck.OnCircle(angle, Deck.Orbit), draw); }

        static void Button(Graphics g, PointF at, Action draw)
        {
            GraphicsState plain = g.Save();
            g.TranslateTransform(at.X, at.Y);
            draw();
            g.Restore(plain);
        }

        // ---- motion ----

        void Animate()
        {
            double now = watch.Elapsed.TotalSeconds;
            float seconds = (float)Math.Min(.05, now - last);
            last = now;
            moonGlow = Math.Max(0, moonGlow - seconds / GlowSeconds);
            if (switching)
            {
                eclipse.Step(seconds);
                if (!eclipse.Moving) switching = false;
            }
            else if (waiting)
            {
                Glide(0, seconds, false);
                if (lowered == 0)
                {
                    waiting = false;
                    switching = true;
                    eclipse.Toggle();
                }
            }
            else
            {
                Glide(Rest, seconds, true);       // back down to where the brightness puts it
                if (lowered == Rest && moonGlow == 0) motion.Stop();
            }
            Redraw();
        }

        // The sun first returns to the top, then the eclipse begins.
        void SwitchTheme()
        {
            if (switching) eclipse.Toggle();
            else waiting = !waiting;        // pressed again on the way up: never mind
            StartMotion();
        }

        void StartMotion()
        {
            if (motion.Enabled) return;
            last = watch.Elapsed.TotalSeconds;
            motion.Start();
        }

        // Where the sun belongs: at the top for full brightness, lower as the screen dims.
        float Rest { get { return shine < 0 ? 0 : 1 - shine; } }

        // Down the left side of the orbit, where the eclipse takes it up and over.
        float SunAngle { get { return Eclipse.SunHome - Deck.SunDrop * lowered; } }
        PointF SunAt { get { return Deck.OnCircle(SunAngle, Deck.Orbit); } }

        // Moves the sun along the orbit at the pace it has in the eclipse, so that the two run
        // together as one movement. Settling slows it at the end.
        void Glide(float to, float seconds, bool settling)
        {
            float left = Math.Abs(to - lowered), pace = Eclipse.HomeSpeed / Deck.SunDrop;
            if (settling) pace = Math.Min(pace, Math.Max(left * 5, .1f));
            lowered = left <= pace * seconds ? to : lowered + Math.Sign(to - lowered) * pace * seconds;
        }

        // ---- input ----

        void ToggleVisualizer()
        {
            if (Program.SkyRunning) Program.Signal(Program.StopName);
            else Process.Start(Application.ExecutablePath, "--sky");
        }

        void ToggleMute()
        {
            SystemSound.Toggle();
            muted = SystemSound.Muted;
        }

        void ToggleLibrary()
        {
            if (library != null) { library.Close(); return; }
            library = new Library(player, Handle);
            library.Closed += delegate { library = null; Redraw(); };
        }

        PointF ToUnits(Point p)
        {
            return new PointF((p.X - surface.Side / 2f) / Zoom, (p.Y - surface.Side / 2f) / Zoom);
        }

        static float Distance(PointF a, PointF b)
        {
            float x = a.X - b.X, y = a.Y - b.Y;
            return (float)Math.Sqrt(x * x + y * y);
        }

        static float Angle(PointF p) { return (float)(Math.Atan2(p.Y, p.X) * 180 / Math.PI); }

        // Which control is under a point, or null. The moon can be pressed while it is at home.
        // The ring's parts are told apart by angle.
        string Hit(PointF p)
        {
            PointF sun = switching ? eclipse.SunAt() : SunAt;
            if (Distance(p, sun) <= Deck.SkyRadius) return switching || waiting ? "theme" : "sun";
            if (!switching && Distance(p, Deck.OnCircle(Eclipse.MoonHome, Deck.Orbit)) <= Deck.SkyRadius) return "moon";
            if (Distance(p, Deck.OnCircle(Deck.LampAngle, Deck.Orbit)) <= Deck.OrbRadius) return "visualizer";
            if (Distance(p, Deck.OnCircle(Deck.ClefAngle, Deck.Orbit)) <= Deck.OrbRadius) return "playlists";
            if (Distance(p, Deck.MinimiseAt) <= Deck.EarRadius) return "minimise";
            if (Distance(p, Deck.CloseAt) <= Deck.EarRadius) return "close";
            if (Distance(p, Deck.MuteAt) <= Deck.EarRadius) return "mute";
            if (Distance(p, Deck.QuoteAt) <= Deck.EarRadius) return "quote";
            if (Math.Abs(Distance(p, Deck.ClefAt) - Deck.BandRadius) <= Deck.BandReach) return "band";
            if (Distance(p, Deck.LoopAt) <= Deck.LoopRadius) return "loop";
            if (Distance(p, Deck.Back) <= Deck.SideRadius) return "back";
            if (Distance(p, Deck.Forward) <= Deck.SideRadius) return "forward";
            float d = Distance(p, PointF.Empty);
            if (d <= Deck.DiscRadius) return "play";
            if (d >= 70 && d <= Deck.RingRadius + 14)
            {
                float angle = Angle(p);
                if (angle >= 62 && angle <= 118) return "volume";
                if ((angle - Deck.RingStart + 360) % 360 <= Deck.HalfRing) return "seek";
                if ((angle - 270 - Deck.Gap + 720) % 360 <= Deck.HalfRing) return "response";
            }
            return null;
        }

        // Degrees from the start of one of the two upper sliders, as 0..1. Past either end it stays at that end.
        static float Along(float degrees)
        {
            degrees = (degrees + 720) % 360;
            if (degrees > Deck.HalfRing) degrees = degrees < Deck.HalfRing + (360 - Deck.HalfRing) / 2 ? Deck.HalfRing : 0;
            return degrees / Deck.HalfRing;
        }

        // Jumps to the point of the song under the mouse.
        void SeekTo(PointF p)
        {
            player.Seek(Math.Min(0.995f, Along(Angle(p) - Deck.RingStart)));   // the very end would skip to the next song
            Redraw();
        }

        void SetResponse(PointF p)
        {
            // anticlockwise, from the next button up; full a little before the end of the track
            Response.Value = Math.Min(1, Along(Deck.ResponseStart - Angle(p)) * Deck.HalfRing / -Deck.ResponseSweep);
            Redraw();
        }

        void SetVolume(PointF p)
        {
            player.Volume = (Angle(p) - Deck.VolumeStart) / Deck.VolumeSweep;
            Redraw();
        }

        // The computer's volume. In the gap behind the ears it stays at the nearer end, and a drag
        // across the gap is ignored, so quiet can never jump straight to full.
        void SetLevel(PointF p, bool dragging)
        {
            float degrees = Deck.BandStart - Angle(new PointF(p.X - Deck.ClefAt.X, p.Y - Deck.ClefAt.Y)), full = -Deck.BandSweep;
            degrees = (degrees + 720) % 360;
            if (degrees > full) degrees = degrees < (full + 360) / 2 ? full : 0;
            float wanted = degrees / full;
            if (dragging && Math.Abs(wanted - level) > .5f) return;
            SystemSound.Level = wanted;
            level = SystemSound.Level;
            Redraw();
        }

        // The screen's brightness: the sun follows the mouse round the orbit. Beyond either end
        // it stays at the nearer one.
        void SetShine(PointF p)
        {
            if (shine < 0) return;          // no screen to dim
            float down = (Eclipse.SunHome - Angle(p) - offset + 720) % 360;
            if (down > Deck.SunDrop) down = down < (Deck.SunDrop + 360) / 2 ? Deck.SunDrop : 0;
            float wanted = (float)Math.Round(1 - down / Deck.SunDrop, 2);
            if (wanted == shine) return;
            Brightness.Level = shine = wanted;
            shineSet = watch.Elapsed.TotalSeconds;
            lowered = Rest;
            Redraw();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            PointF p = ToUnits(e.Location);
            string part = Hit(p);
            if (part == "play")
            {
                // a press that does not move is play/pause; a drag moves the window
                drag = "move";
                moved = false;
                grabbed = Cursor.Position;
                anchor = Middle;
                return;
            }
            if (part == "sun")
            {
                // a press that does not move switches the theme; a drag slides it along the orbit
                drag = part;
                moved = false;
                grabbed = Cursor.Position;
                offset = SunAngle - Angle(p);
                return;
            }
            if (part == "theme") SwitchTheme();
            else if (part == "visualizer") ToggleVisualizer();
            else if (part == "moon")
            {
                moonGlow = 1;           // an answer at once, as the moon itself takes a moment
                StartMotion();
                Program.ToggleDashboard();
            }
            else if (part == "mute") ToggleMute();
            else if (part == "quote") Program.Signal(Program.QuoteName);
            else if (part == "playlists") ToggleLibrary();
            else if (part == "loop") player.Loop = !player.Loop;
            else if (part == "back") player.Previous();
            else if (part == "forward") player.Step(1);
            else if (part == "minimise" || part == "close") drag = part;    // done on release, so sliding off cancels
            else if (part == "volume") { drag = part; SetVolume(p); }
            else if (part == "band") { drag = part; SetLevel(p, false); }
            else if (part == "seek") { drag = part; SeekTo(p); }
            else if (part == "response") { drag = part; SetResponse(p); }
            Redraw();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = ToUnits(e.Location);
            if (e.Button != MouseButtons.Left) drag = null;
            if (drag == "move")
            {
                Point now = Cursor.Position;
                int dx = now.X - grabbed.X, dy = now.Y - grabbed.Y;
                if (Math.Abs(dx) > 6 || Math.Abs(dy) > 6) moved = true;
                if (moved) SetMiddle(new Point(anchor.X + dx, anchor.Y + dy));
            }
            else if (drag == "volume") SetVolume(p);
            else if (drag == "band") SetLevel(p, true);
            else if (drag == "sun")
            {
                Point now = Cursor.Position;
                if (Math.Abs(now.X - grabbed.X) > 6 || Math.Abs(now.Y - grabbed.Y) > 6) moved = true;
                if (moved) SetShine(p);
            }
            else if (drag == "seek") SeekTo(p);
            else if (drag == "response") SetResponse(p);
            else Cursor = Hit(p) != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag == "move" && !moved && e.Button == MouseButtons.Left)
            {
                player.Toggle();
                Redraw();
            }
            if (drag == "sun" && !moved && e.Button == MouseButtons.Left) SwitchTheme();
            string pressed = drag;
            drag = null;
            if (e.Button != MouseButtons.Left || pressed != Hit(ToUnits(e.Location))) return;
            if (pressed == "minimise") WindowState = FormWindowState.Minimized;
            else if (pressed == "close") Quit();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float wanted = Math.Max(0.5f, Math.Min(1.1f, size + (e.Delta > 0 ? 0.05f : -0.05f)));
            if (wanted == size) return;
            Point c = Middle;
            size = wanted;
            Build();
            SetMiddle(c);
            Redraw();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Space) player.Toggle();
            else if (key == Keys.Left) player.Previous();
            else if (key == Keys.Right) player.Step(1);
            else if (key == Keys.L) player.Loop = !player.Loop;
            else if (key == Keys.Escape) WindowState = FormWindowState.Minimized;
            else return base.ProcessCmdKey(ref msg, key);
            Redraw();
            return true;
        }

        // ---- state ----

        // Four times a second: has the sky started or stopped, has the song
        // moved on, has the computer's sound or brightness been changed somewhere else?
        void Poll()
        {
            // the desktop shortcut was opened again: come back to the front
            if (showRequest.WaitOne(0))
            {
                WindowState = FormWindowState.Normal;
                ToCorner();
                Activate();
                Redraw();
            }

            bool running = Program.SkyRunning, silent = SystemSound.Muted;
            float loud = SystemSound.Level;
            // the screen eases to a new brightness and reports old ones on the way: let it settle
            float bright = watch.Elapsed.TotalSeconds - shineSet < 1.5 ? shine : Brightness.Level;
            int second = player.Playing ? (int)player.Seconds : -2;
            if (running == visualizerOn && silent == muted && loud == level && bright == shine && second == shownSecond
                && shownHour == DateTime.UtcNow.Hour) return;        // the moon changes a little every hour
            visualizerOn = running;
            muted = silent;
            level = loud;
            if (shine != bright)
            {
                shine = bright;
                StartMotion();              // the sun glides to its new place
            }
            if (WindowState == FormWindowState.Minimized) return;
            shownSecond = second;
            Redraw();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Normal) Redraw();    // back from the taskbar
        }

        // Really closes, even while a song plays, and takes the sky, the moon and the globe with it.
        void Quit()
        {
            Program.Signal(Program.StopName);
            Program.Signal(Program.DashboardStopName);
            quitting = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 while a song plays only minimises; the red cross and "Close" in the menu really close
            if (e.CloseReason == CloseReason.UserClosing && player.Playing && !quitting)
            {
                e.Cancel = true;
                WindowState = FormWindowState.Minimized;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Response.Value = 0.5f;      // a running visualizer goes back to normal too
            if (library != null) library.Close();
            timer.Dispose();
            motion.Dispose();
            player.Close();
            base.OnFormClosed(e);
        }
    }
}
