using System;
using System.Drawing;
using System.IO;

namespace Aurora
{
    // The player's light and dark colours. Violet is the accent in both.
    static class Theme
    {
        static readonly string Saved = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aurora", "theme.txt");

        public static bool Dark = Load();
        public static float Night = Dark ? 1 : 0;      // part-way while the switch is in motion

        public static readonly Color Violet = Color.FromArgb(124, 77, 232);
        public static readonly Color Pink = Color.FromArgb(238, 92, 148);

        // The colour between light and dark that fits how far the switch has got.
        static Color Pick(Color light, Color dark) { return Mix(light, dark, Night); }

        static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t + .5f), (int)(a.R + (b.R - a.R) * t + .5f),
                (int)(a.G + (b.G - a.G) * t + .5f), (int)(a.B + (b.B - a.B) * t + .5f));
        }

        // the icons on the four small buttons are deeper on white
        public static Color SunColour { get { return Pick(Rgb(228, 108, 0), Rgb(255, 146, 36)); } }
        public static Color MoonColour { get { return Pick(Violet, Rgb(255, 230, 145)); } }
        public static Color LampOn { get { return Pick(Rgb(92, 46, 190), Violet); } }
        public static Color LampOff { get { return Pick(Rgb(190, 32, 44), Rgb(232, 64, 72)); } }
        public static Color Cross { get { return Pick(Rgb(214, 24, 38), Rgb(255, 59, 66)); } }
        public static Color Dash { get { return Pick(Color.Black, Color.White); } }
        public static Color Next { get { return Pick(Rgb(92, 46, 190), Rgb(150, 108, 255)); } }
        public static Color Clef { get { return Pick(Rgb(184, 22, 92), Rgb(222, 48, 122)); } }

        // words cross over faster than surfaces, so they are rarely lost against them
        static Color Words(Color light, Color dark)
        {
            float t = Math.Max(0f, Math.Min(1f, (Night - .3f) / .4f));
            return Mix(light, dark, t * t * (3 - 2 * t));
        }
        static Color Rgb(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static Color Raised { get { return Pick(Color.White, Rgb(74, 73, 80)); } }       // lit side of a button
        public static Color Low { get { return Pick(Rgb(226, 223, 240), Rgb(52, 51, 57)); } }  // shaded side
        public static Color Dish { get { return Pick(Rgb(235, 233, 246), Rgb(56, 55, 61)); } }
        public static Color Shadow { get { return Pick(Color.FromArgb(11, 80, 70, 130), Color.FromArgb(22, 0, 0, 0)); } }
        public static Color Track { get { return Pick(Rgb(214, 210, 230), Rgb(72, 70, 80)); } }
        public static Color Groove { get { return Pick(Color.White, Rgb(112, 108, 124)); } }
        public static Color Ink { get { return Words(Rgb(92, 82, 124), Rgb(218, 214, 232)); } }
        public static Color Title { get { return Words(Rgb(52, 40, 92), Rgb(240, 238, 248)); } }

        static bool Load()
        {
            try { return File.Exists(Saved) && File.ReadAllText(Saved).Trim() == "dark"; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        // Remembered for next time; if it cannot be written the choice just lasts until closing.
        public static void Set(bool dark)
        {
            if (Dark == dark) return;
            Dark = dark;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Saved));
                File.WriteAllText(Saved, Dark ? "dark" : "light");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
