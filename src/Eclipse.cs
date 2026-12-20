using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Aurora
{
    // The light/dark switch: the sun and moon glide up round the circle towards each
    // other, eclipse, cling as they pull apart and go home.
    sealed class Eclipse
    {
        public const float SunHome = -135, MoonHome = -45;     // top left and top right
        // the two are drawn in the units of the other buttons, then made this much larger
        public const float Grow = Deck.SkyRadius / Deck.OrbRadius;
        const float Travel = 2.0f;      // seconds the journey would take at approach speed
        const float Bend = 1.8f;        // how much they slow on the way to the top
        // degrees a second at which the sun leaves home and comes back to it
        public const float HomeSpeed = 45 * Bend * 2 / Travel;

        // speed along the journey, as pairs: how far through (0..1), then how fast. It is
        // slowest in the middle, where one covers the other
        static readonly float[] Pace = { 0,1,  .33f,1,  .45f,.5f,  .50f,.2f,  .555f,.2f,  .62f,.3f,  .69f,.36f,  .77f,1.35f,  .88f,1,  1,1 };

        float at = Theme.Dark ? 1 : 0;      // 0 = light, 1 = dark
        float goal = Theme.Dark ? 1 : 0;
        float glow;                         // the halo's brightness
        int heading = 1;
        bool parting;                       // past the middle and still clinging

        public bool Moving { get { return at != goal || glow > 0; } }

        // The sun button switches; the moon, which has work of its own, only takes part.
        public void Toggle()
        {
            goal = goal > .5f ? 0 : 1;
            Theme.Set(goal == 1);
        }

        // Clamp keeps a value in 0..1; Smooth also eases it at both ends.
        static float Clamp(float v) { return Math.Max(0f, Math.Min(1f, v)); }
        static float Smooth(float v) { v = Clamp(v); return v * v * (3 - 2 * v); }

        // The pace at a point of the journey, eased between the pairs above.
        static float Speed(float q)
        {
            int i = 2;
            while (i < Pace.Length - 2 && q > Pace[i]) i += 2;
            return Pace[i - 1] + (Pace[i + 1] - Pace[i - 1]) * Smooth((q - Pace[i - 2]) / (Pace[i] - Pace[i - 2]));
        }

        // Moves the switch on, and the colours with it.
        public void Step(float seconds)
        {
            parting = false;
            if (at != goal)
            {
                heading = goal > at ? 1 : -1;
                float through = heading > 0 ? at : 1 - at, move = seconds * Speed(through) / Travel;
                at = heading > 0 ? Math.Min(goal, at + move) : Math.Max(goal, at - move);
                parting = through > .5f && at != goal;
            }

            // nothing until they meet, then a slow rise and a slower fade
            float q = heading > 0 ? at : 1 - at;
            float want = at == goal ? 0 : Smooth((q - .5f) / .045f) * (1 - Smooth((q - .56f) / .085f));
            glow += (want - glow) * Math.Min(1f, seconds * 7);
            if (glow < .004f && want == 0) glow = 0;

            Theme.Night = Smooth((at - .2f) / .3f);
        }

        // How far the two have come towards each other: 0 at home, 1 met.
        float Met { get { return 1 - (float)Math.Pow(Clamp(Math.Abs(2 * at - 1)), Bend); } }

        // Their places on the circle; they meet at the top.
        public PointF SunAt() { return Deck.OnCircle(SunHome + 45 * Met, Deck.Orbit); }
        public PointF MoonAt() { return Deck.OnCircle(MoonHome - 45 * Met, Deck.Orbit); }

        // Both buttons and everything between them. In the units used here, before Grow, they
        // touch when their centres are two button radii (48) apart.
        public void Draw(Graphics g)
        {
            GraphicsState plain = g.Save();
            g.ScaleTransform(Grow, Grow);
            PointF sun = SunAt(), moon = MoonAt();
            sun = new PointF(sun.X / Grow, sun.Y / Grow);
            moon = new PointF(moon.X / Grow, moon.Y / Grow);
            PointF middle = new PointF((sun.X + moon.X) / 2, (sun.Y + moon.Y) / 2);
            float dx = moon.X - sun.X, dy = moon.Y - sun.Y;
            float apart = (float)Math.Sqrt(dx * dx + dy * dy), near = Clamp(1 - apart / 46);

            bool clinging = parting && apart < 126;
            float merge = Smooth(clinging ? (126 - apart) / 26 : (62 - apart) / 30);
            float waist = clinging ? Math.Max(.1f, 1 - Smooth((apart - 18) / 100)) : 1;
            if (merge < 1)
            {
                Deck.Knob(g, sun, Deck.OrbRadius);
                Deck.Knob(g, moon, Deck.OrbRadius);
            }
            if (merge > 0)
            {
                GraphicsState level = g.Save();
                g.TranslateTransform(middle.X, middle.Y);
                g.RotateTransform((float)(Math.Atan2(dy, dx) * 180 / Math.PI));
                Join(g, -apart / 2, apart / 2, Deck.OrbRadius + 4 * near, waist, merge);
                g.Restore(level);
            }

            float morph = Smooth((30 - apart) / 14);    // own shapes until about to touch
            Halo(g, middle.X, middle.Y, glow);
            Sun(g, sun.X, sun.Y, 1 - morph, 6 + 5 * morph);
            Moon(g, moon.X, moon.Y, morph);
            Rim(g, moon.X, moon.Y, glow);
            g.Restore(plain);
        }

        // Each button at rest, with its middle at 0,0.
        public static void SunButton(Graphics g)
        {
            g.ScaleTransform(Grow, Grow);
            Deck.Knob(g, PointF.Empty, Deck.OrbRadius);
            Sun(g, 0, 0, 1, 6);
        }

        // glow: the light round it when it has just been pressed, 0..1.
        public static void MoonButton(Graphics g, float glow)
        {
            g.ScaleTransform(Grow, Grow);
            float t = Smooth(glow);
            if (t > .004f)
            {
                const float r = Deck.OrbRadius + 11;
                using (GraphicsPath circle = new GraphicsPath())
                {
                    circle.AddEllipse(-r, -r, r * 2, r * 2);
                    using (PathGradientBrush light = new PathGradientBrush(circle))
                    {
                        ColorBlend blend = new ColorBlend();        // from the rim inwards, brightest at the button's edge
                        blend.Colors = new Color[] { Fade(Theme.MoonColour, 0), Fade(Theme.MoonColour, .28f * t), Fade(Theme.MoonColour, .85f * t), Fade(Theme.MoonColour, .85f * t) };
                        blend.Positions = new float[] { 0, .17f, 1 - Deck.OrbRadius / r, 1 };
                        light.InterpolationColors = blend;
                        g.FillPath(light, circle);
                    }
                }
            }
            Deck.Knob(g, PointF.Empty, Deck.OrbRadius);
            Moon(g, 0, 0, 0);
        }

        // The colour made more see-through: alpha 1 leaves it alone, 0 hides it.
        static Color Fade(Color colour, float alpha)
        {
            return Color.FromArgb((int)(colour.A * Clamp(alpha) + .5f), colour);
        }

        // Two glass buttons joined by a neck whose curves leave each round end along
        // its edge, so there is no corner. waist 1 = full width, near 0 = a thread.
        static GraphicsPath Neck(float x1, float x2, float y, float r, float waist)
        {
            GraphicsPath path = new GraphicsPath();
            float d = x2 - x1;
            if (d < 1) { path.AddEllipse(x1 - r, y - r, r * 2, r * 2); return path; }
            float f = (float)(Math.PI / 2 - (1 - waist) * 1.05), c = (float)Math.Cos(f), s = (float)Math.Sin(f);
            float ax = x1 + r * c, bx = x2 - r * c, top = y - r * s, bottom = y + r * s;
            float want = c > .05f ? (r * s - r * waist) / (.75f * c) : d / 3;
            float len = Math.Min(want, Math.Max(0, d / 2 - r * c * .4f) / s);
            float degrees = (float)(f * 180 / Math.PI);
            path.AddArc(x1 - r, y - r, r * 2, r * 2, degrees, 360 - 2 * degrees);
            path.AddBezier(ax, top, ax + len * s, top + len * c, bx - len * s, top + len * c, bx, top);
            path.AddArc(x2 - r, y - r, r * 2, r * 2, 180 + degrees, 360 - 2 * degrees);
            path.AddBezier(bx, bottom, bx - len * s, bottom - len * c, ax + len * s, bottom - len * c, ax, bottom);
            path.CloseFigure();
            return path;
        }

        // A button face (rim, then dish, as in Deck.Knob) in the shape of the neck.
        static void Join(Graphics g, float x1, float x2, float r, float waist, float alpha)
        {
            const float y = 0;     // drawn level, then turned to the line between the two
            using (GraphicsPath outer = Neck(x1, x2, y, r, waist))
            using (LinearGradientBrush face = new LinearGradientBrush(new PointF(0, y - r - 1), new PointF(0, y + r + 1),
                       Fade(Theme.Raised, alpha), Fade(Theme.Low, alpha)))
                g.FillPath(face, outer);
            float inner = r * .87f;
            using (GraphicsPath dish = Neck(x1, x2, y, inner, waist))
            using (LinearGradientBrush face = new LinearGradientBrush(new PointF(0, y - inner - 1), new PointF(0, y + inner + 1),
                       Fade(Theme.Dish, alpha), Fade(Theme.Raised, alpha)))
                g.FillPath(face, dish);
        }

        // The warm light round the eclipse. t: 0 = none, 1 = full.
        static void Halo(Graphics g, float x, float y, float t)
        {
            if (t <= .004f) return;
            float r = 26 + 32 * t;
            using (GraphicsPath circle = new GraphicsPath())
            {
                circle.AddEllipse(x - r, y - r, r * 2, r * 2);
                using (PathGradientBrush light = new PathGradientBrush(circle))
                {
                    ColorBlend blend = new ColorBlend();        // from the rim inwards
                    blend.Colors = new Color[] { Color.FromArgb(0, 255, 130, 30), Fade(Color.FromArgb(255, 150, 45), .3f * t),
                        Fade(Color.FromArgb(255, 201, 95), .82f * t), Fade(Color.FromArgb(255, 244, 205), t), Fade(Color.FromArgb(255, 244, 205), t) };
                    float solid = 9 / r;
                    blend.Positions = new float[] { 0, .42f, .76f, 1 - solid, 1 };
                    light.InterpolationColors = blend;
                    g.FillPath(light, circle);
                }
            }
        }

        static void Line(Graphics g, Color colour, float width, float x1, float y1, float x2, float y2)
        {
            using (Pen pen = new Pen(colour, width))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x1, y1, x2, y2);
            }
        }

        // The bright edge round the moon and the glint on it.
        static void Rim(Graphics g, float x, float y, float t)
        {
            if (t <= .004f) return;
            float[] widths = { 9, 5.5f, 3.4f * t + 1.2f };
            Color[] colours = { Fade(Color.FromArgb(255, 196, 90), .22f * t), Fade(Color.FromArgb(255, 196, 90), .4f * t), Fade(Color.FromArgb(255, 248, 222), t) };
            for (int i = 0; i < widths.Length; i++)
                using (Pen ring = new Pen(colours[i], widths[i]))
                    g.DrawEllipse(ring, x - 11.5f, y - 11.5f, 23, 23);

            float gx = x + 7.9f, gy = y - 7.9f;
            using (SolidBrush soft = new SolidBrush(Fade(Color.FromArgb(255, 210, 122), .45f * t)))
                g.FillEllipse(soft, gx - 4, gy - 4, 8, 8);
            Color white = Fade(Color.FromArgb(255, 246, 223), t);
            Line(g, white, 1, gx - 9, gy, gx + 9, gy);
            Line(g, white, 1, gx, gy - 9, gx, gy + 9);
            Line(g, white, 1, gx - 2.8f, gy - 2.8f, gx + 2.8f, gy + 2.8f);
            Line(g, white, 1, gx - 2.8f, gy + 2.8f, gx + 2.8f, gy - 2.8f);
            using (SolidBrush core = new SolidBrush(Fade(Color.White, t)))
                g.FillEllipse(core, gx - 1.8f, gy - 1.8f, 3.6f, 3.6f);
        }

        // rays: 0 = a plain disc, 1 = full rays. r: radius of the disc.
        public static void Sun(Graphics g, float x, float y, float rays, float r)
        {
            using (SolidBrush fill = new SolidBrush(Theme.SunColour))
                g.FillEllipse(fill, x - r, y - r, r * 2, r * 2);
            if (rays <= .02f) return;
            for (int i = 0; i < 8; i++)
            {
                float c = (float)Math.Cos(i * Math.PI / 4), s = (float)Math.Sin(i * Math.PI / 4);
                float near = r + 3.5f, far = near + 3.5f * rays;
                Line(g, Fade(Theme.SunColour, rays), 2.4f, x + c * near, y + s * near, x + c * far, y + s * far);
            }
        }

        // The moon as it looks tonight from the northern half of the world: lit on the right while
        // it grows, on the left while it shrinks, with the rest faint so that a new moon still shows.
        // k: 0 = tonight's moon, 1 = the full dark disc that covers the sun.
        public static void Moon(Graphics g, float x, float y, float k)
        {
            Moon(g, x, y, k, MoonPhase.At(DateTime.UtcNow));
        }

        public static void Moon(Graphics g, float x, float y, float k, double phase)
        {
            const float r = 11;
            float t = Smooth(k * 1.3f);
            // violet on the white button, light yellow on the dark one
            Color own = Theme.MoonColour;
            Color colour = Color.FromArgb((int)(own.R + (24 - own.R) * t), (int)(own.G + (20 - own.G) * t), (int)(own.B + (32 - own.B) * t));
            using (SolidBrush faint = new SolidBrush(Fade(colour, .24f)))
                g.FillEllipse(faint, x - r, y - r, r * 2, r * 2);

            // the edge of the light is half an ellipse: bulging to the lit side in a crescent, straight
            // at a quarter, and to the other side when more than half is lit
            float edge = (float)Math.Cos(phase * Math.PI / 180);
            edge += (-1 - edge) * t;
            float wide = Math.Max(.01f, r * Math.Abs(edge));
            GraphicsState plain = g.Save();
            g.TranslateTransform(x, y);
            if (phase > 180) g.ScaleTransform(-1, 1);
            using (GraphicsPath lit = new GraphicsPath())
            using (SolidBrush fill = new SolidBrush(colour))
            {
                lit.AddArc(-r, -r, r * 2, r * 2, -90, 180);
                lit.AddArc(-wide, -r, wide * 2, r * 2, 90, edge > 0 ? -180 : 180);
                lit.CloseFigure();
                g.FillPath(fill, lit);
            }
            g.Restore(plain);
        }
    }
}
