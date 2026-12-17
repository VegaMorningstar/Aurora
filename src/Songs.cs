using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Aurora
{
    // What is in the songs folder: each sub-folder is a playlist of MP3s.
    static class Songs
    {
        // Where the songs are is set on each computer, in songs-folder.txt beside the app.
        const string Settings = "songs-folder.txt";
        static readonly List<string> Skipped = new List<string>();   // files whose names hold one of these are left out
        static string wanted = "";     // the "default:" line, as playlist\file name
        public static string Root = Load();

        public static bool Set { get { return Directory.Exists(Root); } }

        // Reads songs-folder.txt: the folder, and any "skip:" and "default:" lines.
        static string Load()
        {
            string root = "";
            try
            {
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", Settings);
                if (File.Exists(file))
                    foreach (string line in File.ReadAllLines(file))
                    {
                        string text = line.Trim().Trim('"');
                        if (text.Length == 0 || text.StartsWith("#")) continue;
                        if (text.StartsWith("skip:", StringComparison.OrdinalIgnoreCase))
                        {
                            if (text.Substring(5).Trim().Length > 0) Skipped.Add(text.Substring(5).Trim());
                        }
                        else if (text.StartsWith("default:", StringComparison.OrdinalIgnoreCase)) wanted = text.Substring(8).Trim();
                        else if (root.Length == 0) root = Environment.ExpandEnvironmentVariables(text);
                    }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return Full(root);
        }

        // A path such as ..\Playlists starts from the app's own folder, so the two can move together.
        static string Full(string root)
        {
            if (root.Length == 0) return root;
            try { return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", root)); }
            catch (ArgumentException) { return ""; }        // not a path: the player asks for one
            catch (NotSupportedException) { return ""; }
        }

        // The playlist used when none has been picked.
        static string First()
        {
            string[] all = Playlists();
            return all.Length > 0 ? all[0] : "";
        }

        static readonly string Saved = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aurora", "playlist.txt");

        public sealed class Info
        {
            public string Title, Artist;
            public double Seconds;
            public byte[] Cover;        // the picture inside the file, if it has one
        }

        public static string[] Playlists()
        {
            if (!Directory.Exists(Root)) return new string[0];
            string[] folders = Directory.GetDirectories(Root);
            for (int i = 0; i < folders.Length; i++) folders[i] = Path.GetFileName(folders[i]);
            Array.Sort(folders, StringComparer.OrdinalIgnoreCase);
            return folders;
        }

        public static List<string> Files(string playlist)
        {
            List<string> files = new List<string>();
            string folder = Path.Combine(Root, playlist);
            if (!Directory.Exists(folder)) return files;
            foreach (string file in Directory.GetFiles(folder, "*.mp3"))
                if (!Skipped.Exists(delegate(string part) { return Path.GetFileName(file).IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }))
                    files.Add(file);
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }

        // File name without the leading "001 - ".
        public static string Name(string file)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            int dash = name.IndexOf(" - ", StringComparison.Ordinal);
            int number;
            return dash > 0 && int.TryParse(name.Substring(0, dash), out number) ? name.Substring(dash + 3) : name;
        }

        // The song to start with each time Aurora opens, or null if none is set or it is gone.
        public static string Default
        {
            get
            {
                try
                {
                    string file = wanted.Length > 0 && Set ? Path.Combine(Root, wanted) : "";
                    return File.Exists(file) ? file : null;
                }
                catch (ArgumentException) { return null; }      // not a usable path
            }
        }

        // Writes the song into songs-folder.txt, leaving its other lines alone. False if it cannot.
        public static bool SetDefault(string song)
        {
            string name = Path.Combine(Path.GetFileName(Path.GetDirectoryName(song)), Path.GetFileName(song));
            try
            {
                string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", Settings);
                List<string> lines = new List<string>(File.ReadAllLines(file));
                Predicate<string> old = delegate(string line) { return line.Trim().Trim('"').StartsWith("default:", StringComparison.OrdinalIgnoreCase); };
                int at = lines.FindIndex(old);
                lines.RemoveAll(old);
                lines.Insert(at < 0 ? lines.Count : at, "default: " + name);
                File.WriteAllLines(file, lines.ToArray());
                wanted = name;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // The playlist picked last time.
        public static string Chosen
        {
            get
            {
                try
                {
                    string name = File.Exists(Saved) ? File.ReadAllText(Saved).Trim() : "";
                    return name.Length > 0 && Set && Directory.Exists(Path.Combine(Root, name)) ? name : First();
                }
                catch (IOException) { return First(); }
                catch (UnauthorizedAccessException) { return First(); }
            }
            set
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Saved));
                    File.WriteAllText(Saved, value);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // ---- what a file says about itself ----

        public static Info Read(string file)
        {
            Info info = new Info { Title = Name(file), Artist = "" };
            try
            {
                using (FileStream stream = File.OpenRead(file))
                {
                    long audio = Tags(stream, info);
                    info.Seconds = Length(stream, audio);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }       // a damaged tag: keep what was read
            catch (IndexOutOfRangeException) { }
            return info;
        }

        static int Big(byte[] b, int at, int bytes, int bits)
        {
            int value = 0;
            for (int i = 0; i < bytes; i++) value = (value << bits) | b[at + i];
            return value;
        }

        static bool Fill(Stream stream, byte[] into)
        {
            for (int done = 0, n; done < into.Length; done += n)
                if ((n = stream.Read(into, done, into.Length - done)) <= 0) return false;
            return true;
        }

        // Reads the ID3 tag at the front; returns where the sound starts.
        static long Tags(Stream stream, Info info)
        {
            byte[] head = new byte[10];
            if (!Fill(stream, head) || head[0] != 'I' || head[1] != 'D' || head[2] != '3') return 0;
            int version = head[3], size = Big(head, 6, 4, 7);
            if (size <= 0 || size > stream.Length) return 0;
            byte[] tag = new byte[size];
            if (!Fill(stream, tag)) return 0;

            int frame = version == 2 ? 6 : 10, letters = version == 2 ? 3 : 4;
            for (int at = 0; at + frame <= size && tag[at] != 0; )
            {
                string id = Encoding.ASCII.GetString(tag, at, letters);
                int length = version == 2 ? Big(tag, at + 3, 3, 8) : Big(tag, at + 4, 4, version == 4 ? 7 : 8);
                int data = at + frame;
                if (length <= 0 || length > size - data) break;
                if (id == "TIT2" || id == "TT2") info.Title = Words(tag, data, length, info.Title);
                else if (id == "TPE1" || id == "TP1") info.Artist = Words(tag, data, length, "");
                else if ((id == "APIC" || id == "PIC") && info.Cover == null) info.Cover = Picture(tag, data, length);
                at = data + length;
            }
            return 10 + size;
        }

        static string Words(byte[] b, int at, int length, string otherwise)
        {
            int kind = b[at++];
            length--;
            Encoding encoding = kind == 3 ? Encoding.UTF8 : kind == 2 ? Encoding.BigEndianUnicode : Encoding.GetEncoding(28591);
            if (kind == 1 && length >= 2)
            {
                encoding = b[at] == 0xFE ? Encoding.BigEndianUnicode : Encoding.Unicode;
                at += 2;
                length -= 2;
            }
            string text = encoding.GetString(b, at, Math.Max(0, length));
            int end = text.IndexOf('\0');
            if (end >= 0) text = text.Substring(0, end);
            text = text.Trim();
            return text.Length > 0 ? text : otherwise;
        }

        // The picture starts at the first JPEG or PNG signature in the frame.
        static byte[] Picture(byte[] b, int at, int length)
        {
            for (int i = at; i + 4 < at + length && i < at + 300; i++)
                if ((b[i] == 0xFF && b[i + 1] == 0xD8 && b[i + 2] == 0xFF) || (b[i] == 0x89 && b[i + 1] == 'P' && b[i + 2] == 'N' && b[i + 3] == 'G'))
                {
                    byte[] picture = new byte[at + length - i];
                    Array.Copy(b, i, picture, 0, picture.Length);
                    return picture;
                }
            return null;
        }

        // Seconds, from the first MP3 frame: the frame count if it is written there, else size over bit rate.
        static double Length(Stream stream, long from)
        {
            stream.Position = from;
            byte[] b = new byte[4096];
            int got = stream.Read(b, 0, b.Length);
            int[] one = { 0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320 };
            int[] two = { 0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160 };
            for (int i = 0; i + 4 < got; i++)
            {
                if (b[i] != 0xFF || (b[i + 1] & 0xE0) != 0xE0) continue;
                int version = (b[i + 1] >> 3) & 3, layer = (b[i + 1] >> 1) & 3, bits = b[i + 2] >> 4, rate = (b[i + 2] >> 2) & 3;
                if (version == 1 || layer != 1 || bits == 0 || bits == 15 || rate == 3) continue;
                bool full = version == 3;
                int hertz = new int[] { 44100, 48000, 32000 }[rate] / (full ? 1 : version == 2 ? 2 : 4);
                bool mono = (b[i + 3] >> 6) == 3;
                int xing = i + 4 + (full ? (mono ? 17 : 32) : (mono ? 9 : 17));
                if (xing + 12 < got)
                {
                    string mark = Encoding.ASCII.GetString(b, xing, 4);
                    if ((mark == "Xing" || mark == "Info") && (b[xing + 7] & 1) != 0)
                        return Big(b, xing + 8, 4, 8) * (full ? 1152.0 : 576.0) / hertz;
                }
                return (stream.Length - from - i) * 8.0 / ((full ? one : two)[bits] * 1000);
            }
            return 0;
        }
    }
}
