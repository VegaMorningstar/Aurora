using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Aurora
{
    // The files in the globe folder, which the build puts inside the app.
    static class Assets
    {
        static PrivateFontCollection italic, capitals;

        static Stream Open(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

        public static Bitmap Picture(string name) { return new Bitmap(Open(name)); }

        public static string[] Lines(string name)
        {
            using (StreamReader reader = new StreamReader(Open(name)))
                return reader.ReadToEnd().Split(new char[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        }

        // IM Fell English, a typeface from the 1600s.
        public static FontFamily Italic { get { return Family(ref italic, "IMFeENit28P.ttf"); } }
        public static FontFamily Capitals { get { return Family(ref capitals, "IMFeENsc28P.ttf"); } }

        static FontFamily Family(ref PrivateFontCollection fonts, string name)
        {
            lock (typeof(Assets))
            if (fonts == null)
            {
                byte[] file;
                using (Stream from = Open(name))
                using (MemoryStream all = new MemoryStream()) { from.CopyTo(all); file = all.ToArray(); }
                IntPtr copy = Marshal.AllocCoTaskMem(file.Length);      // must stay for as long as the font is used
                Marshal.Copy(file, 0, copy, file.Length);
                fonts = new PrivateFontCollection();
                fonts.AddMemoryFont(copy, file.Length);
            }
            return fonts.Families[0];
        }
    }
}
