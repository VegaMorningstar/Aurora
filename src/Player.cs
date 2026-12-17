using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

namespace Aurora
{
    // Plays one playlist. The visualizer needs no connection to this: it listens to
    // everything the laptop plays, these songs included.
    sealed class Player
    {
        readonly MediaPlayer media = new MediaPlayer();
        List<string> files;
        int failures;               // songs in a row that would not open
        readonly int start;          // where the first press of play begins

        public string Playlist { get; private set; }
        public int Current = -1;     // place of the loaded song in the list; -1 before the first
        public bool Playing { get; private set; }
        public bool Loop;            // repeat the current song when it ends
        public string Problem { get; private set; }     // shown in place of the song name
        public event Action SongChanged;

        public Player()
        {
            // the default song, inside its own playlist; without one, the playlist picked last time
            string opening = Songs.Default;
            Playlist = opening != null ? Path.GetFileName(Path.GetDirectoryName(opening)) : Songs.Chosen;
            files = Songs.Files(Playlist);
            if (opening != null)
                start = Math.Max(0, files.FindIndex(delegate(string f) { return string.Equals(Path.GetFileName(f), Path.GetFileName(opening), StringComparison.OrdinalIgnoreCase); }));
            if (files.Count == 0) Problem = Songs.Set ? "No songs found" : "Set your songs folder";
            media.Volume = 0.8;
            media.MediaOpened += delegate { failures = 0; };
            media.MediaEnded += delegate
            {
                if (!Loop) { Step(1); return; }
                media.Position = TimeSpan.Zero;
                media.Play();
            };
            media.MediaFailed += delegate
            {
                Problem = "Could not play that song";
                // skip on, but give up if nothing in the list will open
                if (++failures < files.Count) Step(1);
                else Playing = false;
            };
        }

        // Takes a playlist, in the order given, and starts at one of its songs.
        public void Load(string playlist, List<string> order, int first)
        {
            if (order.Count == 0) return;
            Playlist = playlist;
            Songs.Chosen = playlist;
            files = new List<string>(order);
            failures = 0;
            Play(first);
        }

        // The file now loaded, or null.
        public string File { get { return Current < 0 ? null : files[Current]; } }

        public string Title(int index) { return Songs.Name(files[index]); }

        public void Play(int index)
        {
            if (files.Count == 0) return;
            Current = (index % files.Count + files.Count) % files.Count;
            Problem = null;
            Playing = true;
            media.Open(new Uri(files[Current]));
            media.Play();
            if (SongChanged != null) SongChanged();
        }

        public void Toggle()
        {
            if (Current < 0) { Play(start); return; }
            Playing = !Playing;
            if (Playing) media.Play();
            else media.Pause();
        }

        public void Step(int by)
        {
            Play(Current < 0 ? start : Current + by);
        }

        // Back restarts the song first, like most players.
        public void Previous()
        {
            if (Current >= 0 && media.Position.TotalSeconds > 3) media.Position = TimeSpan.Zero;
            else Step(-1);
        }

        public double Seconds { get { return Current < 0 ? 0 : media.Position.TotalSeconds; } }

        public double Length
        {
            get { return Current >= 0 && media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan.TotalSeconds : 0; }
        }

        public void Seek(double fraction)
        {
            if (Length > 0) media.Position = TimeSpan.FromSeconds(Length * fraction);
        }

        public float Volume
        {
            get { return (float)media.Volume; }
            set { media.Volume = Math.Max(0f, Math.Min(1f, value)); }
        }

        public void Close() { media.Close(); }
    }
}
