using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Aurora
{
    // The marks of a ruler in true millimetres: lay a real one against it and the two agree. The size of
    // the screen comes from the screen itself.
    static class Ruler
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Device
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string device, int index, ref Device found, int flags);
        const int Active = 1, AsPath = 1;

        // Screen pixels to a millimetre, or 0 when the screen does not say how large it is.
        public static float PerMillimetre(string screen, Size pixels)
        {
            byte[] says = Description(screen);
            if (says == null || says.Length < 128) return 0;
            // the first of its detailed timings gives both sides in whole millimetres
            float wide = says[66] | (says[68] >> 4) << 8, high = says[67] | (says[68] & 15) << 8;
            if (wide < 60 || high < 60) { wide = says[21] * 10; high = says[22] * 10; }        // or else in centimetres
            if (wide < 60 || high < 60) return 0;
            if (pixels.Height > pixels.Width != high > wide) { float other = wide; wide = high; high = other; }      // turned on its side
            float across = pixels.Width / wide, down = pixels.Height / high;
            if (Math.Abs(across / down - 1) > .03f) return 0;       // stretched, or with black bars: no telling
            return Math.Max(wide, high) == wide ? across : down;    // the longer side loses least to rounding
        }

        // What the screen tells the computer about itself (its EDID), as Windows keeps it.
        static byte[] Description(string screen)
        {
            for (int i = 0; ; i++)
            {
                Device monitor = new Device { Size = Marshal.SizeOf(typeof(Device)) };
                if (!EnumDisplayDevices(screen, i, ref monitor, AsPath)) return null;
                string[] part = (monitor.Id ?? "").Split('#');       // \\?\DISPLAY#model#which one#{...}
                if ((monitor.Flags & Active) == 0 || part.Length < 3) continue;
                try
                {
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\" + part[1] + "\\" + part[2] + @"\Device Parameters"))
                        return key == null ? null : key.GetValue("EDID") as byte[];
                }
                catch (System.Security.SecurityException) { return null; }
            }
        }

        // Up the left edge from zero at the bottom, or along the bottom from zero at the left. length: how
        // far it runs, high: the height of the picture, both in pixels. size: 1 on a 1080-line screen.
        public static void Draw(Graphics g, bool upright, float perMillimetre, float length, float high, float size)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;        // so that a mark stands exactly where it is put
            using (Pen dark = new Pen(Color.FromArgb(110, 0, 0, 0), 2.8f * size))
            using (Pen fine = new Pen(Color.FromArgb(215, GlobePicture.Brass), size))
            using (Pen bold = new Pen(Color.FromArgb(255, 236, 211, 152), 1.7f * size))
                for (int mm = 0; mm * perMillimetre < length - 1; mm++)
                {
                    float at = mm * perMillimetre, reach = (mm % 10 == 0 ? 22 : mm % 5 == 0 ? 15 : 9) * size;
                    if (mm > 0) reach = Math.Min(reach, at);        // the two rulers meet in the corner without crossing
                    PointF from = upright ? new PointF(0, high - at) : new PointF(at, high), to = upright ? new PointF(reach, high - at) : new PointF(at, high - reach);
                    g.DrawLine(dark, from, to);
                    g.DrawLine(mm % 10 == 0 ? bold : fine, from, to);
                }
        }
    }
}
