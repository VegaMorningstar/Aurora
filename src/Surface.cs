using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Aurora
{
    // A picture with see-through parts that is shown as a window: draw on it,
    // then hand it to Windows. Clicks on the clear parts go to whatever is behind.
    sealed class Surface : IDisposable
    {
        public readonly Graphics Canvas;
        public readonly int Side;
        public readonly IntPtr Pixels;      // to write to directly, four bytes each
        readonly Bitmap picture;
        readonly IntPtr memoryDc, bitmap, previous;

        public Surface(int side)
        {
            Side = side;
            IntPtr bits;
            memoryDc = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.NewPicture(memoryDc, side, side, out bits);
            previous = Native.SelectObject(memoryDc, bitmap);
            Pixels = bits;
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

        // Puts the drawing on screen at the window's place.
        public void Show(Form window, byte opacity)
        {
            Canvas.Flush(FlushIntention.Sync);
            Native.POINT position = new Native.POINT { X = window.Left, Y = window.Top };
            Native.POINT origin = new Native.POINT();
            Native.SIZE size = new Native.SIZE { W = Side, H = Side };
            Native.BLENDFUNCTION blend = Native.Blend(opacity);
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            Native.UpdateLayeredWindow(window.Handle, screen, ref position, ref size, memoryDc, ref origin, 0, ref blend, Native.ULW_ALPHA);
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
}
