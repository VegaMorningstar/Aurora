using System;
using System.Runtime.InteropServices;

namespace Aurora
{
    // What Aurora asks of Windows directly, and the numbers Windows uses for it.
    // The sound interfaces are in Audio.cs.
    static class Native
    {
        public const int WS_EX_TRANSPARENT = 0x20;          // clicks go through
        public const int WS_EX_TOOLWINDOW = 0x80;           // not in Alt+Tab
        public const int WS_EX_LAYERED = 0x80000;           // has see-through parts
        public const int WS_EX_NOACTIVATE = 0x08000000;     // never takes focus
        public const int WS_MINIMIZEBOX = 0x20000;

        public const int WM_WINDOWPOSCHANGING = 0x46;
        public const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;
        public const int SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
        public const int GWLP_HWNDPARENT = -8;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        public const int ULW_ALPHA = 2;         // UpdateLayeredWindow: use the picture's own transparency
        const byte AC_SRC_ALPHA = 1;

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS { public IntPtr Hwnd, InsertAfter; public int X, Y, Cx, Cy, Flags; }

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER header, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("user32.dll")]
        public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screenDc, ref POINT pos, ref SIZE size,
            IntPtr sourceDc, ref POINT sourcePos, int key, ref BLENDFUNCTION blend, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, int which);
        public const int GW_HWNDPREV = 3;                   // the one above
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int max);

        // How a layered window is laid over what is behind it; alpha fades the whole window.
        public static BLENDFUNCTION Blend(byte alpha)
        {
            return new BLENDFUNCTION { Alpha = alpha, Format = AC_SRC_ALPHA };
        }

        // A 32-bit picture whose pixels can be written directly, first row at the top.
        // Free it with DeleteObject.
        public static IntPtr NewPicture(IntPtr dc, int width, int height, out IntPtr pixels)
        {
            BITMAPINFOHEADER header = new BITMAPINFOHEADER();
            header.Size = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            header.Width = width;
            header.Height = -height;        // negative means top-down
            header.Planes = 1;
            header.BitCount = 32;
            return CreateDIBSection(dc, ref header, 0, out pixels, IntPtr.Zero, 0);
        }
    }
}
