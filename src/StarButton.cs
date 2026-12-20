using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Aurora
{
    // Makes one of the bright stars something to press. Nothing shows until the mouse is over it.
    sealed class StarButton : DesktopLayer
    {
        const int Side = 64;        // on a 1080-line screen

        readonly Action pressed;

        public StarButton(PointF star, Rectangle screen, Action pressed)
        {
            this.pressed = pressed;
            int side = Side * screen.Height / 1080;
            MinimumSize = new Size(1, 1);
            Cursor = Cursors.Hand;
            Bounds = new Rectangle(
                screen.X + (int)(star.X * screen.Width / 1920f) - side / 2,
                screen.Y + (int)(star.Y * screen.Height / 1080f) - side / 2, side, side);
        }

        protected override bool ClickThrough { get { return false; } }

        // Windows gives clicks to a window only where it is not quite clear, so the circle always has
        // a trace of black in it.
        public void Draw(bool lit)
        {
            using (Bitmap picture = new Bitmap(Width, Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(picture))
                using (GraphicsPath circle = new GraphicsPath())
                using (SolidBrush trace = new SolidBrush(Color.FromArgb(2, 0, 0, 0)))
                {
                    circle.AddEllipse(0, 0, Width - 1, Height - 1);
                    g.FillPath(trace, circle);
                    if (lit)
                        using (PathGradientBrush light = new PathGradientBrush(circle))
                        {
                            ColorBlend blend = new ColorBlend();        // from the rim inwards
                            blend.Colors = new Color[] { Color.FromArgb(0, 140, 160, 255), Color.FromArgb(71, 140, 160, 255), Color.FromArgb(191, 190, 205, 255) };
                            blend.Positions = new float[] { 0, .5f, 1 };
                            light.InterpolationColors = blend;
                            g.FillPath(light, circle);
                        }
                }
                Upload(picture, 255);
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Draw(true);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Draw(false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) pressed();
        }
    }
}
