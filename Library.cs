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
    // The window behind the butterfly: pick the playlist that Aurora plays from.
    // It is made when opened and thrown away when closed, so it costs nothing shut.
    sealed class Library
    {
        // One line of the song list. Its words and cover arrive after it is shown.
        public sealed class Row : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;
            public string File;
            string title, artist = "", time = "";
            ImageSource cover;
            bool now;

            void Changed(string what) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(what)); }
            public string Title { get { return title; } set { title = value; Changed("Title"); } }
            public string Artist { get { return artist; } set { artist = value; Changed("Artist"); } }
            public string Time { get { return time; } set { time = value; Changed("Time"); } }
            public ImageSource Cover { get { return cover; } set { cover = value; Changed("Cover"); } }
            public bool Now { get { return now; } set { if (now == value) return; now = value; Changed("Now"); } }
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
        string shown;
        bool dark, seeking, filling;
        volatile bool closed;
        public event Action Closed;

        T Get<T>(string name) where T : class { return window.FindName(name) as T; }

        public Library(Player player, IntPtr owner)
        {
            this.player = player;
            window = (Window)XamlReader.Parse(Xaml);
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

        void Filter()
        {
            List<Row> rows = Current;
            if (rows == null) return;
            string wanted = Get<TextBox>("Find").Text.Trim();
            Get<TextBlock>("Placeholder").Visibility = Get<TextBox>("Find").Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            filling = true;
            Get<ListBox>("List").ItemsSource = wanted.Length == 0 ? rows : rows.FindAll(delegate(Row r)
            {
                return (r.Title + " " + r.Artist).IndexOf(wanted, StringComparison.CurrentCultureIgnoreCase) >= 0;
            });
            filling = false;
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

        void Mark()
        {
            foreach (List<Row> rows in lists.Values)
                foreach (Row row in rows) row.Now = row.File == player.File;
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

        void Widen(bool wide)
        {
            Grid rail = Get<Grid>("Rail");
            DoubleAnimation slide = new DoubleAnimation(wide ? 196 : 46, TimeSpan.FromSeconds(.25));
            slide.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
            rail.BeginAnimation(FrameworkElement.WidthProperty, slide);
        }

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
            list.SelectionChanged += delegate
            {
                Row row = list.SelectedItem as Row;
                if (filling || row == null) return;
                Play(Current.IndexOf(row), false);
                list.SelectedItem = null;
            };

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

        // ---- layout ----

        const string Xaml = @"
<Window xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Title='Aurora playlists' Width='310' Height='580' WindowStyle='None' AllowsTransparency='True' Background='Transparent'
        ResizeMode='NoResize' ShowInTaskbar='False' WindowStartupLocation='Manual' FontFamily='Bahnschrift, Segoe UI' UseLayoutRounding='True'>
  <Window.Resources>
    <Style x:Key='Plain' TargetType='ButtonBase'>
      <Setter Property='Foreground' Value='{DynamicResource Ink}'/><Setter Property='Background' Value='Transparent'/>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'>
        <Border x:Name='b' Background='{TemplateBinding Background}' CornerRadius='14' Padding='{TemplateBinding Padding}'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
        <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='.75'/></Trigger></ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <ControlTemplate x:Key='Disc' TargetType='Button'><Grid><Ellipse Fill='{TemplateBinding Background}'/>
      <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid></ControlTemplate>
    <Style x:Key='Tab' TargetType='Button'>
      <Setter Property='Height' Value='36'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='b' CornerRadius='10' Background='Transparent' BorderThickness='3,0,0,0' BorderBrush='Transparent' Padding='5,0,4,0' ClipToBounds='True'>
          <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Left'/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <Trigger Property='Tag' Value='on'><Setter TargetName='b' Property='Background' Value='{DynamicResource Card}'/>
            <Setter TargetName='b' Property='BorderBrush' Value='#7C4DE8'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='Slider'>
      <Setter Property='Focusable' Value='False'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Maximum' Value='1'/>
      <Setter Property='IsMoveToPointEnabled' Value='True'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
        <Grid Height='16' Background='Transparent'>
          <Border Height='5' CornerRadius='2.5' Background='{DynamicResource Line}'/>
          <Track x:Name='PART_Track'>
            <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'>
              <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Height='5' CornerRadius='2.5' Background='#7C4DE8'/></ControlTemplate></RepeatButton.Template>
            </RepeatButton></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'>
              <RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template>
            </RepeatButton></Track.IncreaseRepeatButton>
            <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
              <Ellipse Width='12' Height='12' Fill='#7C4DE8'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Item' TargetType='ListBoxItem'>
      <Setter Property='Focusable' Value='False'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
        <Border x:Name='b' Background='Transparent' Padding='9,4'><ContentPresenter/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Hover}'/></Trigger>
          <DataTrigger Binding='{Binding Now}' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Card}'/></DataTrigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
  </Window.Resources>

  <Border x:Name='Shell' CornerRadius='22' Background='{DynamicResource Bg}'>
    <Grid>
      <Grid.OpacityMask><VisualBrush><VisualBrush.Visual>
        <Border Background='Black' CornerRadius='22' Width='{Binding ActualWidth, ElementName=Shell}' Height='{Binding ActualHeight, ElementName=Shell}'/>
      </VisualBrush.Visual></VisualBrush></Grid.OpacityMask>
      <Grid.RowDefinitions><RowDefinition Height='*'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>

      <Grid x:Name='Main' Margin='46,0,0,0' Background='{DynamicResource Bg}'>
        <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/><RowDefinition Height='*'/></Grid.RowDefinitions>
        <DockPanel Margin='10,10,10,0'>
          <Button x:Name='Close' DockPanel.Dock='Right' Style='{StaticResource Plain}' Width='28' Height='28' Content='✕' ToolTip='Close'/>
          <Button x:Name='Theme' DockPanel.Dock='Right' Style='{StaticResource Plain}' Width='28' Height='28' Content='◐' FontSize='15' ToolTip='Light / dark' Margin='4,0,2,0'/>
          <Border CornerRadius='14' Background='{DynamicResource Card}' BorderBrush='{DynamicResource Line}' BorderThickness='1' Height='27'>
            <Grid Margin='11,0'>
              <TextBlock x:Name='Placeholder' Text='Search songs or artists' FontSize='12' Foreground='{DynamicResource Faint}' VerticalAlignment='Center' IsHitTestVisible='False'/>
              <TextBox x:Name='Find' Background='Transparent' BorderThickness='0' FontSize='12' Foreground='{DynamicResource Ink}' CaretBrush='{DynamicResource Ink}' VerticalAlignment='Center'/>
            </Grid>
          </Border>
        </DockPanel>
        <DockPanel Grid.Row='1' Margin='10,10,10,10'>
          <Border Width='66' Height='66' CornerRadius='9' Background='{DynamicResource Hover}' DockPanel.Dock='Left' Margin='0,0,10,0'>
            <UniformGrid x:Name='Mosaic' Rows='2' Columns='2'>
              <UniformGrid.Clip><RectangleGeometry Rect='0,0,66,66' RadiusX='9' RadiusY='9'/></UniformGrid.Clip>
            </UniformGrid>
          </Border>
          <StackPanel VerticalAlignment='Center'>
            <StackPanel x:Name='Title' Orientation='Horizontal' Height='24'/>
            <TextBlock x:Name='Meta' FontSize='11' Foreground='{DynamicResource Faint}' Margin='0,2,0,5'/>
            <StackPanel Orientation='Horizontal'>
              <Button x:Name='PlayAll' Style='{StaticResource Plain}' Background='#7C4DE8' Foreground='White' Padding='12,4' FontSize='12' Content='▶ Play'/>
              <Button x:Name='Shuffle' Style='{StaticResource Plain}' Background='{DynamicResource Card}' Padding='11,3' Margin='5,0,0,0' Content='⇄' ToolTip='Shuffle'/>
            </StackPanel>
          </StackPanel>
        </DockPanel>
        <ListBox x:Name='List' Grid.Row='2' Background='Transparent' BorderThickness='0' Padding='0' ItemContainerStyle='{StaticResource Item}'
                 HorizontalContentAlignment='Stretch' ScrollViewer.HorizontalScrollBarVisibility='Disabled' ScrollViewer.VerticalScrollBarVisibility='Hidden'
                 VirtualizingPanel.ScrollUnit='Pixel'>
          <ListBox.ItemTemplate><DataTemplate>
            <DockPanel>
              <Border DockPanel.Dock='Left' Width='34' Height='34' CornerRadius='5' Margin='0,0,8,0' Background='{DynamicResource Hover}'>
                <Grid>
                  <Border CornerRadius='5'><Border.Background><ImageBrush ImageSource='{Binding Cover}' Stretch='UniformToFill'/></Border.Background></Border>
                  <Border x:Name='mark' CornerRadius='5' Background='#80000000' Visibility='Collapsed'>
                    <TextBlock Text='▶' Foreground='White' FontSize='12' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
                </Grid>
              </Border>
              <TextBlock DockPanel.Dock='Right' Text='{Binding Time}' FontSize='11' Foreground='{DynamicResource Faint}' VerticalAlignment='Center' Margin='8,0,0,0'/>
              <StackPanel VerticalAlignment='Center'>
                <TextBlock x:Name='name' Text='{Binding Title}' FontSize='12.5' Foreground='{DynamicResource Ink}' TextTrimming='CharacterEllipsis'/>
                <TextBlock Text='{Binding Artist}' FontSize='11' Foreground='{DynamicResource Faint}' TextTrimming='CharacterEllipsis'/>
              </StackPanel>
            </DockPanel>
            <DataTemplate.Triggers><DataTrigger Binding='{Binding Now}' Value='True'>
              <Setter TargetName='name' Property='Foreground' Value='#7C4DE8'/><Setter TargetName='mark' Property='Visibility' Value='Visible'/>
            </DataTrigger></DataTemplate.Triggers>
          </DataTemplate></ListBox.ItemTemplate>
        </ListBox>
      </Grid>

      <Grid x:Name='Rail' Width='46' HorizontalAlignment='Left' Background='{DynamicResource Side}' ClipToBounds='True'>
        <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='*'/></Grid.RowDefinitions>
        <Button x:Name='More' Style='{StaticResource Plain}' Width='38' Height='34' Margin='4,8,0,8' HorizontalAlignment='Left' ToolTip='Show playlists'>
          <Path Data='M3,6 H21 V8 H3 Z M3,11 H21 V13 H3 Z M3,16 H21 V18 H3 Z' Fill='{DynamicResource Ink}' Width='17' Height='17' Stretch='Uniform'/>
        </Button>
        <ScrollViewer Grid.Row='1' VerticalScrollBarVisibility='Hidden' HorizontalScrollBarVisibility='Disabled' Focusable='False'>
          <StackPanel x:Name='Lists' Margin='4,0'/>
        </ScrollViewer>
      </Grid>

      <Border Grid.Row='1' Background='{DynamicResource Card}' BorderBrush='{DynamicResource Line}' BorderThickness='0,1,0,0'>
        <StackPanel>
          <Button x:Name='Fold' Style='{StaticResource Plain}' Height='28' HorizontalContentAlignment='Center'>
            <StackPanel Orientation='Horizontal'>
              <TextBlock x:Name='Strip' FontSize='11.5' Foreground='{DynamicResource Faint}' MaxWidth='240' TextTrimming='CharacterEllipsis' Margin='0,0,8,0'/>
              <TextBlock x:Name='Chevron' Text='▴' FontSize='11' Foreground='{DynamicResource Faint}'/>
            </StackPanel>
          </Button>
          <StackPanel x:Name='Deck' Visibility='Collapsed' Margin='12,0,12,10'>
            <DockPanel>
              <Border DockPanel.Dock='Left' Width='36' Height='36' Margin='0,0,9,0' Background='{DynamicResource Hover}' CornerRadius='6'>
                <Image x:Name='NowCover' Stretch='UniformToFill'/></Border>
              <StackPanel VerticalAlignment='Center'>
                <TextBlock x:Name='NowTitle' FontSize='12.5' FontWeight='Bold' Foreground='{DynamicResource Ink}' TextTrimming='CharacterEllipsis'/>
                <TextBlock x:Name='NowArtist' FontSize='11' Foreground='{DynamicResource Faint}' TextTrimming='CharacterEllipsis'/>
              </StackPanel>
            </DockPanel>
            <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' Margin='0,5,0,3'>
              <Button x:Name='Prev' Style='{StaticResource Plain}' Width='32' Height='30'><Path Data='M6,6 H8 V18 H6 Z M9.5,12 L18,18 V6 Z' Width='12' Height='12' Stretch='Uniform' Fill='{DynamicResource Ink}'/></Button>
              <Button x:Name='PlayPause' Style='{StaticResource Plain}' Width='34' Height='34' Background='#7C4DE8' Margin='8,0' Template='{StaticResource Disc}'>
                <Path x:Name='PlayIcon' Data='M8,5 L19,12 L8,19 Z' Fill='White' Width='13' Height='13' Stretch='Uniform' HorizontalAlignment='Center' VerticalAlignment='Center'/></Button>
              <Button x:Name='Next' Style='{StaticResource Plain}' Width='32' Height='30'><Path Data='M16,6 H18 V18 H16 Z M6,18 L14.5,12 L6,6 Z' Width='12' Height='12' Stretch='Uniform' Fill='{DynamicResource Ink}'/></Button>
              <ToggleButton x:Name='Loop' Width='32' Height='30' Cursor='Hand' Focusable='False' ToolTip='Loop song'>
                <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
                  <Border Background='Transparent'>
                    <Path x:Name='p' Data='M7,7 H17 V10 L21,6 L17,2 V5 H5 V11 H7 Z M17,17 H7 V14 L3,18 L7,22 V19 H19 V13 H17 Z'
                          Fill='{DynamicResource Ink}' HorizontalAlignment='Center' VerticalAlignment='Center' Width='17' Height='17' Stretch='Uniform'/></Border>
                  <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='p' Property='Fill' Value='#7C4DE8'/></Trigger></ControlTemplate.Triggers>
                </ControlTemplate></ToggleButton.Template>
              </ToggleButton>
            </StackPanel>
            <DockPanel>
              <TextBlock x:Name='At' DockPanel.Dock='Left' FontSize='10' Foreground='{DynamicResource Faint}' VerticalAlignment='Center' Margin='0,0,7,0'/>
              <TextBlock x:Name='Len' DockPanel.Dock='Right' FontSize='10' Foreground='{DynamicResource Faint}' VerticalAlignment='Center' Margin='7,0,0,0'/>
              <Slider x:Name='Seek'/>
            </DockPanel>
            <Slider x:Name='Volume' Width='140' Margin='0,4,0,0' ToolTip='Volume'/>
          </StackPanel>
        </StackPanel>
      </Border>
    </Grid>
  </Border>
</Window>";
    }
}
