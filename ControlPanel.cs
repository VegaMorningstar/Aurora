using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Aurora
{
    // A picture with see-through parts that is shown as a window: draw on it,
    // then hand it to Windows. Clicks on the clear parts go to whatever is behind.
    sealed class Surface : IDisposable
    {
        public readonly Graphics Canvas;
        public readonly int Side;
        readonly Bitmap picture;
        readonly IntPtr memoryDc, bitmap, previous;

        public Surface(int side)
        {
            Side = side;
            Native.BITMAPINFOHEADER header = new Native.BITMAPINFOHEADER();
            header.Size = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER));
            header.Width = side;
            header.Height = -side;      // top-down
            header.Planes = 1;
            header.BitCount = 32;
            IntPtr bits;
            memoryDc = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.CreateDIBSection(memoryDc, ref header, 0, out bits, IntPtr.Zero, 0);
            previous = Native.SelectObject(memoryDc, bitmap);
            picture = new Bitmap(side, side, side * 4, PixelFormat.Format32bppPArgb, bits);
            Canvas = Graphics.FromImage(picture);
            Canvas.SmoothingMode = SmoothingMode.AntiAlias;
            Canvas.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        // Starts a fresh drawing with 0,0 in the middle, in player units.
        public Graphics Begin(float zoom)
        {
            Canvas.ResetTransform();
            Canvas.Clear(Color.Transparent);
            Canvas.TranslateTransform(Side / 2f, Side / 2f);
            Canvas.ScaleTransform(zoom, zoom);
            return Canvas;
        }

        public void Show(Form window, byte opacity)
        {
            Canvas.Flush(FlushIntention.Sync);
            Native.POINT position = new Native.POINT { X = window.Left, Y = window.Top };
            Native.POINT origin = new Native.POINT();
            Native.SIZE size = new Native.SIZE { W = Side, H = Side };
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION { Alpha = opacity, Format = 1 };
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            Native.UpdateLayeredWindow(window.Handle, screen, ref position, ref size, memoryDc, ref origin, 0, ref blend, 2);
            Native.ReleaseDC(IntPtr.Zero, screen);
        }

        public void Dispose()
        {
            Canvas.Dispose();
            picture.Dispose();
            Native.SelectObject(memoryDc, previous);
            Native.DeleteObject(bitmap);
            Native.DeleteDC(memoryDc);
        }
    }

    // The player window (Aurora 2.0): songs plus start/stop for the visualizer, which
    // is a separate process and keeps running when this window closes. It has no frame
    // or background; drag the play button to move it, scroll over it to resize.
    sealed class ControlPanel : Form
    {
        const float Reach = 244;        // half the window in player units: the orbit and the eclipse's halo

        readonly Player player = new Player();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer();
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly Eclipse eclipse = new Eclipse();
        readonly EventWaitHandle showRequest;
        readonly float scale;

        float size = 0.65f;             // screen size of one player unit at 100% scaling
        double last;
        Surface surface;
        Library library;                // the playlist window, while it is open
        GraphicsPath name;
        string named;
        bool visualizerOn, switching, quitting;
        int shownSecond = -1;
        string drag;                    // "move", "volume", "seek" or "response" while the button is down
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
            menu.MenuItems.Add("Close", delegate { quitting = true; Close(); });
            ContextMenu = menu;

            player.SongChanged += delegate { Redraw(); };
            timer.Interval = 250;
            timer.Tick += delegate { Refresh_(); };
            motion.Interval = 15;
            motion.Tick += delegate { Animate(); };   // runs only while the theme is switching

            visualizerOn = Running();
            Build();
            ToCorner();
        }

        float Zoom { get { return size * scale; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80000;       // layered
                p.Style |= 0x20000;         // the taskbar button can still minimise it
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

        // Bottom left of the screen, just above the taskbar.
        void ToCorner()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int edge = (int)Math.Ceiling((Deck.Orbit + Deck.OrbRadius) * Zoom) + (int)(6 * scale);
            SetMiddle(new Point(area.Left + edge, area.Bottom - edge));
        }

        void SetMiddle(Point p)
        {
            Location = new Point(p.X - surface.Side / 2, p.Y - surface.Side / 2);
        }

        Point Middle { get { return new Point(Left + surface.Side / 2, Top + surface.Side / 2); } }

        // ---- drawing ----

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
            Graphics g = surface.Begin(Zoom);
            Deck.Middle(g, player.Playing, player.Loop,
                player.Length > 0 ? (float)(player.Seconds / player.Length) : 0, player.Volume, Response.Value);
            Deck.DrawName(g, name);
            DrawButtons(g);
            surface.Show(this, 255);
        }

        // The four round the outside: sun and moon above, start/stop and butterfly below.
        void DrawButtons(Graphics g)
        {
            Button(g, Deck.LampAngle, delegate { Deck.Lamp(g, visualizerOn); });
            Button(g, Deck.ButterflyAngle, delegate { Deck.Butterfly(g); });
            // during a switch the two move and join, so they are drawn together
            if (switching) eclipse.Draw(g);
            else
            {
                Button(g, Eclipse.SunHome, delegate { Deck.Knob(g, PointF.Empty, Deck.OrbRadius); Eclipse.Sun(g, 0, 0, 1, 6); });
                Button(g, Eclipse.MoonHome, delegate { Deck.Knob(g, PointF.Empty, Deck.OrbRadius); Eclipse.Moon(g, 0, 0, 0); });
            }
        }

        // Draws something with 0,0 at its place on the circle.
        static void Button(Graphics g, float angle, Action draw)
        {
            PointF at = Deck.OnCircle(angle, Deck.Orbit);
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
            eclipse.Step(seconds);
            if (!eclipse.Moving)
            {
                switching = false;
                motion.Stop();
            }
            Redraw();
        }

        void SwitchTheme()
        {
            eclipse.Toggle();
            if (switching) return;
            switching = true;
            last = watch.Elapsed.TotalSeconds;
            motion.Start();
        }

        // ---- input ----

        void ToggleVisualizer()
        {
            if (Running()) SignalStop();
            else Process.Start(Application.ExecutablePath);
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

        string Hit(PointF p)
        {
            PointF sun = switching ? eclipse.SunAt() : Deck.OnCircle(Eclipse.SunHome, Deck.Orbit);
            PointF moon = switching ? eclipse.MoonAt() : Deck.OnCircle(Eclipse.MoonHome, Deck.Orbit);
            if (Distance(p, sun) <= Deck.OrbRadius || Distance(p, moon) <= Deck.OrbRadius) return "theme";
            if (Distance(p, Deck.OnCircle(Deck.LampAngle, Deck.Orbit)) <= Deck.OrbRadius) return "visualizer";
            if (Distance(p, Deck.OnCircle(Deck.ButterflyAngle, Deck.Orbit)) <= Deck.OrbRadius) return "butterfly";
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

        // Jumps to the point of the song under the mouse; past either end of the ring it stays at that end.
        void SeekTo(PointF p)
        {
            float along = (Angle(p) - Deck.RingStart + 720) % 360;
            if (along > Deck.HalfRing) along = along < Deck.HalfRing + (360 - Deck.HalfRing) / 2 ? Deck.HalfRing : 0;
            player.Seek(Math.Min(0.995f, along / Deck.HalfRing));   // the very end would skip to the next song
            Redraw();
        }

        void SetResponse(PointF p)
        {
            // degrees anticlockwise from the end by the next button
            float along = (Deck.ResponseStart - Angle(p) + 720) % 360;
            if (along > Deck.HalfRing) along = along < Deck.HalfRing + (360 - Deck.HalfRing) / 2 ? Deck.HalfRing : 0;
            Response.Value = along / Deck.HalfRing;
            Redraw();
        }

        void SetVolume(PointF p)
        {
            player.Volume = (Angle(p) - Deck.VolumeStart) / Deck.VolumeSweep;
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
            if (part == "theme") SwitchTheme();
            else if (part == "visualizer") ToggleVisualizer();
            else if (part == "butterfly") ToggleLibrary();
            else if (part == "loop") player.Loop = !player.Loop;
            else if (part == "back") player.Previous();
            else if (part == "forward") player.Step(1);
            else if (part == "volume") { drag = part; SetVolume(p); }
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
            drag = null;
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

        static bool Running()
        {
            Mutex mutex;
            if (!Mutex.TryOpenExisting(Program.InstanceName, out mutex)) return false;
            if (Program.Stopping()) { mutex.Dispose(); return false; }     // fading out
            mutex.Dispose();
            return true;
        }

        static void SignalStop()
        {
            EventWaitHandle signal;
            if (!EventWaitHandle.TryOpenExisting(Program.StopName, out signal)) return;
            signal.Set();
            signal.Dispose();
        }

        void Refresh_()
        {
            // the desktop shortcut was opened again: come back to the front
            if (showRequest.WaitOne(0))
            {
                WindowState = FormWindowState.Normal;
                ToCorner();
                Activate();
                Redraw();
            }

            bool running = Running();
            int second = player.Playing ? (int)player.Seconds : -2;
            if (running == visualizerOn && second == shownSecond) return;
            if (WindowState == FormWindowState.Minimized) { visualizerOn = running; return; }
            visualizerOn = running;
            shownSecond = second;
            Redraw();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Normal) Redraw();    // back from the taskbar
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 while a song plays only minimises; "Close" in the menu really closes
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
