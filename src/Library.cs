using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Aurora
{
    // The window behind the treble clef button: pick the playlist that Aurora plays from.
    // It is made when opened and thrown away when closed, so it costs nothing shut.
    // What it looks like is in Library.xaml.
    sealed class Library
    {
        // One line of the song list. Its words and cover arrive after it is shown.
        public sealed class Row : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;
            public string File;
            string title, artist = "", time = "";
            ImageSource cover;
            bool now, start;        // playing at the moment; the song Aurora starts with

            void Changed(string what) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(what)); }
            public string Title { get { return title; } set { title = value; Changed("Title"); } }
            public string Artist { get { return artist; } set { artist = value; Changed("Artist"); } }
            public string Time { get { return time; } set { time = value; Changed("Time"); } }
            public ImageSource Cover { get { return cover; } set { cover = value; Changed("Cover"); } }
            public bool Now { get { return now; } set { if (now == value) return; now = value; Changed("Now"); } }
            public bool Default { get { return start; } set { if (start == value) return; start = value; Changed("Default"); } }
            public double Seconds;
        }

        // words in a folder's name and the emoji each stands for
        static readonly string[,] Emoji =
        {
            { "Autumn", "leaves" }, { "Halloween", "pumpkin" }, { "Christmas", "tree" }, { "Butterfly", "butterfly" },
            { "Cheers", "cheers" }, { "Cocktail", "cocktail" }, { "Devil", "devil" }, { "Heart", "heart" },
            { "Snowflake", "snow" }, { "Songs", "note" }, { "Sparkles", "sparkles" }, { "Moon", "moon" },
            { "Zindagi", "diving parachute ox" }
        };

        readonly Player player;
        readonly Window window;
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly Dictionary<string, List<Row>> lists = new Dictionary<string, List<Row>>();
        readonly Dictionary<string, Button> tabs = new Dictionary<string, Button>();
        readonly Random random = new Random();
        string shown;               // the playlist on screen
        bool dark, seeking;         // seeking: the song slider is being dragged
        bool filling;               // code is setting the controls, so their events are not the user
        volatile bool closed;       // also read by the thread that reads tags
        public event Action Closed;

        T Get<T>(string name) where T : class { return window.FindName(name) as T; }

        public Library(Player player, IntPtr owner)
        {
            this.player = player;
            using (Stream layout = Assembly.GetExecutingAssembly().GetManifestResourceStream("Library.xaml"))
                window = (Window)XamlReader.Load(layout);
            new System.Windows.Interop.WindowInteropHelper(window).Owner = owner;
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(window);    // typing in the search box

            Rect area = SystemParameters.WorkArea;
            window.Height = Math.Min(window.Height, area.Height - 16);
            window.Left = area.Left + (area.Width - window.Width) / 2;
            window.Top = area.Top + (area.Height - window.Height) / 2;

            dark = SystemDark();
            Paint(false);
            Wire();
            foreach (string folder in Songs.Playlists()) AddTab(folder);
            Show(tabs.ContainsKey(player.Playlist) ? player.Playlist : First());
            if (tabs.Count == 0) Get<TextBlock>("Meta").Text = Songs.Set ? "No playlist folders found" : "Set your folder in songs-folder.txt";

            player.SongChanged += SongChanged;
            SystemEvents.UserPreferenceChanged += SystemChanged;
            timer.Interval = TimeSpan.FromMilliseconds(250);
            timer.Tick += delegate { Tick(); };
            window.Closed += delegate
            {
                closed = true;
                timer.Stop();
                player.SongChanged -= SongChanged;
                SystemEvents.UserPreferenceChanged -= SystemChanged;
                if (Closed != null) Closed();
            };
            SongChanged();
            window.Show();
            window.Activate();
            timer.Start();
        }

        public void Close() { if (!closed) window.Close(); }

        string First() { foreach (string folder in tabs.Keys) return folder; return null; }

        // ---- colours ----

        static bool SystemDark()
        {
            object light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0);
            return !(light is int && (int)light == 1);      // dark unless the system asks for light
        }

        void SystemChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            window.Dispatcher.BeginInvoke(new Action(delegate
            {
                if (closed || SystemDark() == dark) return;
                dark = !dark;
                Paint(true);
            }));
        }

        // Sets the light or dark colours, fading to them if asked.
        void Paint(bool slowly)
        {
            string[] names = { "Bg", "Side", "Card", "Hover", "Ink", "Faint", "Line" };
            string[] light = { "#F4F3F9", "#EBE9F6", "#FFFFFF", "#E7E4F4", "#34285C", "#807690", "#DCD8EC" };
            string[] night = { "#2D2D31", "#262629", "#38373D", "#3F3D48", "#F0EEF8", "#A29CB4", "#44424D" };
            for (int i = 0; i < names.Length; i++)
            {
                Color to = (Color)ColorConverter.ConvertFromString(dark ? night[i] : light[i]);
                SolidColorBrush old = window.Resources[names[i]] as SolidColorBrush;
                SolidColorBrush brush = new SolidColorBrush(to);
                if (slowly && old != null)
                {
                    ColorAnimation fade = new ColorAnimation(old.Color, to, TimeSpan.FromSeconds(.9));
                    fade.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
                    brush.BeginAnimation(SolidColorBrush.ColorProperty, fade);
                }
                window.Resources[names[i]] = brush;
            }
        }

        // ---- playlists ----

        static ImageSource Picture(Stream stream, int width)
        {
            BitmapImage image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (width > 0) image.DecodePixelWidth = width;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }

        // Fills a panel with the emojis for a folder's name, at most this many.
        static void Emojis(Panel into, string folder, double size, int most)
        {
            into.Children.Clear();
            List<string> names = new List<string>();
            for (int i = 0; i < Emoji.GetLength(0); i++)
                if (folder.IndexOf(Emoji[i, 0], StringComparison.OrdinalIgnoreCase) >= 0) names.AddRange(Emoji[i, 1].Split(' '));
            if (names.Count == 0) names.Add("note");
            for (int i = 0; i < names.Count && i < most; i++)
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(names[i] + ".png"))
                    if (stream != null)
                        into.Children.Add(new Image { Source = Picture(stream, 0), Width = size, Height = size, Margin = new Thickness(0, 0, 4, 0) });
        }

        // One playlist in the rail at the left.
        void AddTab(string folder)
        {
            DockPanel line = new DockPanel { LastChildFill = false };
            StackPanel icons = new StackPanel { Orientation = Orientation.Horizontal };
            Emojis(icons, folder, 20, 9);
            TextBlock count = new TextBlock { Text = Songs.Files(folder).Count.ToString(), FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
            count.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
            DockPanel.SetDock(icons, Dock.Left);
            DockPanel.SetDock(count, Dock.Right);
            line.Children.Add(icons);
            line.Children.Add(count);
            line.Width = 172;       // the rail shows the first emoji and hides the rest
            line.HorizontalAlignment = HorizontalAlignment.Left;

            Button tab = new Button { Content = line, ToolTip = folder, Style = (Style)window.Resources["Tab"] };
            tab.Click += delegate { Show(folder); Widen(false); };
            tabs[folder] = tab;
            Get<StackPanel>("Lists").Children.Add(tab);
        }

        // Switches to a playlist, reading its folder the first time.
        void Show(string folder)
        {
            if (folder == null) return;
            shown = folder;
            foreach (KeyValuePair<string, Button> tab in tabs) tab.Value.Tag = tab.Key == folder ? "on" : null;
            Emojis(Get<StackPanel>("Title"), folder, 24, 9);
            Get<TextBox>("Find").Text = "";

            List<Row> rows;
            if (!lists.TryGetValue(folder, out rows))
            {
                rows = new List<Row>();
                foreach (string file in Songs.Files(folder)) rows.Add(new Row { File = file, Title = Songs.Name(file) });
                lists[folder] = rows;
                Fill(rows);
            }
            Header();
            Filter();
            Mark();
        }

        // Reads each song's tag and cover off the window's thread, then hands them over.
        void Fill(List<Row> rows)
        {
            Thread reader = new Thread(delegate()
            {
                foreach (Row row in rows)
                {
                    if (closed) return;
                    Row mine = row;
                    Songs.Info info = Songs.Read(mine.File);
                    ImageSource cover = null;
                    if (info.Cover != null)
                        try { using (MemoryStream stream = new MemoryStream(info.Cover)) cover = Picture(stream, 96); }
                        catch (NotSupportedException) { }       // a picture Windows cannot open
                        catch (IOException) { }
                        catch (ArgumentException) { }
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                    {
                        mine.Title = info.Title;
                        mine.Artist = info.Artist;
                        mine.Seconds = info.Seconds;
                        mine.Time = Clock(info.Seconds);
                        mine.Cover = cover;
                        if (rows == Current && (rows.IndexOf(mine) < 8 || mine == rows[rows.Count - 1])) Header();
                        if (mine.Now) Words();
                    }));
                }
            });
            reader.IsBackground = true;
            reader.Priority = ThreadPriority.BelowNormal;
            reader.Start();
        }

        List<Row> Current { get { List<Row> rows; return shown != null && lists.TryGetValue(shown, out rows) ? rows : null; } }

        static string Clock(double seconds)
        {
            int s = (int)seconds;
            return s / 60 + ":" + (s % 60).ToString("00");
        }

        // The four covers and the count.
        void Header()
        {
            List<Row> rows = Current;
            if (rows == null) return;
            double total = 0;
            UniformGrid mosaic = Get<UniformGrid>("Mosaic");
            mosaic.Children.Clear();
            foreach (Row row in rows)
            {
                total += row.Seconds;
                if (row.Cover != null && mosaic.Children.Count < 4)
                    mosaic.Children.Add(new Image { Source = row.Cover, Stretch = Stretch.UniformToFill });
            }
            Get<TextBlock>("Meta").Text = rows.Count + " songs" + (total > 0 ? " · " + Math.Round(total / 60) + " min" : "");
        }

        // Shows the songs that match the search box.
        void Filter()
        {
            List<Row> rows = Current;
            if (rows == null) return;
            string wanted = Get<TextBox>("Find").Text.Trim();
            Get<TextBlock>("Placeholder").Visibility = Get<TextBox>("Find").Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            Get<ListBox>("List").ItemsSource = wanted.Length == 0 ? rows : rows.FindAll(delegate(Row r)
            {
                return (r.Title + " " + r.Artist).IndexOf(wanted, StringComparison.CurrentCultureIgnoreCase) >= 0;
            });
        }

        // ---- playing ----

        // Hands the shown playlist to Aurora.
        void Play(int first, bool shuffle)
        {
            List<Row> rows = Current;
            if (rows == null || rows.Count == 0) return;
            List<string> files = rows.ConvertAll(delegate(Row r) { return r.File; });
            if (shuffle)
                for (int i = files.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    string keep = files[i]; files[i] = files[j]; files[j] = keep;
                }
            player.Load(shown, files, first);
        }

        // Updates which rows are the playing song and the default one.
        void Mark()
        {
            string opening = Songs.Default;
            foreach (List<Row> rows in lists.Values)
                foreach (Row row in rows)
                {
                    row.Now = row.File == player.File;
                    row.Default = string.Equals(row.File, opening, StringComparison.OrdinalIgnoreCase);
                }
        }

        void SongChanged()
        {
            Mark();
            Words();
            Tick();
        }

        // The playing song, in the strip and in the opened section.
        void Words()
        {
            string title = "Nothing playing", artist = "Pick a song";
            ImageSource cover = null;
            if (player.File != null)
            {
                title = Songs.Name(player.File);
                artist = "";
                foreach (List<Row> rows in lists.Values)
                    foreach (Row row in rows)
                        if (row.File == player.File) { title = row.Title; artist = row.Artist; cover = row.Cover; }
            }
            Get<TextBlock>("Strip").Text = title;
            Get<TextBlock>("NowTitle").Text = title;
            Get<TextBlock>("NowArtist").Text = artist;
            Get<Image>("NowCover").Source = cover;
        }

        // Keeps the buttons and sliders in step with the player.
        void Tick()
        {
            Get<System.Windows.Shapes.Path>("PlayIcon").Data = Geometry.Parse(player.Playing ? "M6,5 H10 V19 H6 Z M14,5 H18 V19 H14 Z" : "M8,5 L19,12 L8,19 Z");
            ToggleButton loop = Get<ToggleButton>("Loop");
            loop.IsChecked = player.Loop;
            Get<TextBlock>("At").Text = Clock(player.Seconds);
            Get<TextBlock>("Len").Text = Clock(player.Length);
            if (seeking) return;
            filling = true;
            Get<Slider>("Seek").Value = player.Length > 0 ? player.Seconds / player.Length : 0;
            Get<Slider>("Volume").Value = player.Volume;
            filling = false;
        }

        // ---- input ----

        // Opens or closes the rail of playlists.
        void Widen(bool wide)
        {
            Grid rail = Get<Grid>("Rail");
            DoubleAnimation slide = new DoubleAnimation(wide ? 196 : 46, TimeSpan.FromSeconds(.25));
            slide.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            rail.BeginAnimation(FrameworkElement.WidthProperty, slide);
        }

        // Connects every control to what it does.
        void Wire()
        {
            Get<Button>("Close").Click += delegate { window.Close(); };
            Get<Button>("Theme").Click += delegate { dark = !dark; Paint(true); };
            Get<Button>("More").Click += delegate { Widen(Get<Grid>("Rail").Width < 100); };
            Get<Grid>("Main").PreviewMouseDown += delegate { if (Get<Grid>("Rail").Width > 46) Widen(false); };
            Get<TextBox>("Find").TextChanged += delegate { Filter(); };

            // Play and shuffle are the choice, so the window goes; a single song leaves it open
            Get<Button>("PlayAll").Click += delegate { Play(0, false); window.Close(); };
            Get<Button>("Shuffle").Click += delegate { Play(0, true); window.Close(); };
            ListBox list = Get<ListBox>("List");
            // the rows cannot take focus, so a click never selects one: act on the click itself
            list.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                FrameworkElement at = e.OriginalSource as FrameworkElement;
                Row row = at == null ? null : at.DataContext as Row;
                if (row != null) Play(Current.IndexOf(row), false);
            };
            list.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(delegate(object sender, RoutedEventArgs e)
            {
                Button button = e.OriginalSource as Button;         // "Set as default", on the playing song
                Row row = button == null ? null : button.DataContext as Row;
                if (row == null || row.Default) return;
                if (Songs.SetDefault(row.File)) Mark();
                else button.Content = "Could not save";
            }));

            Get<Button>("Fold").Click += delegate
            {
                StackPanel deck = Get<StackPanel>("Deck");
                bool open = deck.Visibility != Visibility.Visible;
                deck.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                Get<TextBlock>("Strip").Visibility = open ? Visibility.Collapsed : Visibility.Visible;
                Get<TextBlock>("Chevron").Text = open ? "▾" : "▴";
            };
            Get<Button>("Prev").Click += delegate { player.Previous(); Tick(); };
            Get<Button>("Next").Click += delegate { player.Step(1); };
            Get<Button>("PlayPause").Click += delegate
            {
                if (player.Current < 0) Play(0, false);
                else player.Toggle();
                Tick();
            };
            Get<ToggleButton>("Loop").Click += delegate { player.Loop = Get<ToggleButton>("Loop").IsChecked == true; };

            Slider seek = Get<Slider>("Seek"), volume = Get<Slider>("Volume");
            seek.PreviewMouseDown += delegate { seeking = true; };
            seek.PreviewMouseUp += delegate { seeking = false; };
            seek.LostMouseCapture += delegate { seeking = false; };
            seek.ValueChanged += delegate { if (!filling) player.Seek(Math.Min(.995, seek.Value)); };
            volume.ValueChanged += delegate { if (!filling) player.Volume = (float)volume.Value; };

            window.MouseLeftButtonDown += delegate { if (Mouse.LeftButton == MouseButtonState.Pressed) window.DragMove(); };
            window.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) window.Close(); };
        }
    }
}
