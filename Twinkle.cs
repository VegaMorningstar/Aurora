using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Aurora
{
    // A tiny click-through glow over one bright star. The picture is uploaded
    // once; twinkling only changes the window's overall opacity.
    sealed class Twinkle : DesktopLayer
    {
        const int Side = 52;    // on a 1080-line screen


        readonly double speed, phase;
        readonly int side;

        public Twinkle(PointF star, Rectangle screen, double speed, double phase)
        {
            this.speed = speed;
            this.phase = phase;
            side = Side * screen.Height / 1080;
            MinimumSize = new Size(1, 1);
            Bounds = new Rectangle(
                screen.X + (int)(star.X * screen.Width / 1920f) - side / 2,
                screen.Y + (int)(star.Y * screen.Height / 1080f) - side / 2, side, side);
        }


        public void Upload(bool pale)
        {
            using (Bitmap glow = new Bitmap(side, side, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(glow))
                using (GraphicsPath path = new GraphicsPath())
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    path.AddEllipse(0, 0, side - 1, side - 1);
                    using (PathGradientBrush brush = new PathGradientBrush(path))
                    {
                        ColorBlend blend = new ColorBlend();
                        Color edge = pale ? Color.FromArgb(215, 220, 238) : Color.FromArgb(190, 210, 255);
                        Color heart = pale ? Color.FromArgb(250, 250, 252) : Color.FromArgb(240, 246, 255);
                        blend.Colors = new Color[] { Color.FromArgb(0, edge),
                            Color.FromArgb(48, edge), Color.FromArgb(195, heart) };
                        blend.Positions = new float[] { 0f, 0.6f, 1f };
                        brush.InterpolationColors = blend;
                        g.FillPath(brush, path);
                    }
                }

                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memoryDc = Native.CreateCompatibleDC(screenDc);
                IntPtr handle = glow.GetHbitmap(Color.FromArgb(0));
                IntPtr old = Native.SelectObject(memoryDc, handle);
                Native.POINT position = new Native.POINT { X = Left, Y = Top };
                Native.POINT origin = new Native.POINT();
                Native.SIZE size = new Native.SIZE { W = side, H = side };
                Native.BLENDFUNCTION opaque = new Native.BLENDFUNCTION { Alpha = 0, Format = 1 };
                Native.UpdateLayeredWindow(Handle, screenDc, ref position, ref size, memoryDc, ref origin, 0, ref opaque, 2);
                Native.SelectObject(memoryDc, old);
                Native.DeleteObject(handle);
                Native.DeleteDC(memoryDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // Two slow waves of different length, so the shimmer never looks mechanical.
        public bool Shimmer(double seconds, double level)
        {
            double wave = 0.65 * Math.Sin(seconds * speed + phase)
                        + 0.35 * Math.Sin(seconds * speed * 2.3 + phase * 1.7);
            return SetOpacity((byte)((135 + 120 * wave) * level));
        }
    }
}
