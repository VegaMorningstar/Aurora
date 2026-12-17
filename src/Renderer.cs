using System;

namespace Aurora
{
    // Draws the aurora on a quarter-resolution grid, then stretches it into a
    // premultiplied BGRA buffer. The softness of the upscale suits an aurora.
    public sealed class Renderer
    {
        const int Scale = 4;            // screen pixels per grid cell
        const float Opacity = 0.80f;    // of the brightest parts

        // Mountain ridge of the wallpaper, as x,y pairs on a 1920x1080 screen, traced
        // from the photo to within a pixel or so.
        // The aurora is hidden below this line so it rises from behind the peaks.
        static readonly int[] Ridge = {
            0,610, 39,610, 41,608, 54,607, 92,607, 98,611, 106,612, 121,620, 131,622, 137,626, 149,627,
            151,629, 159,631, 163,635, 195,637, 214,647, 223,648, 234,656, 248,659, 302,660, 312,657,
            318,651, 322,649, 383,648, 430,665, 456,665, 478,674, 505,675, 522,682, 579,682, 595,690,
            621,693, 626,696, 674,697, 688,695, 701,690, 758,692, 766,689, 782,689, 789,688, 792,685,
            800,685, 805,679, 813,678, 821,672, 824,663, 826,660, 827,656, 829,642, 830,640, 835,636,
            836,629, 845,623, 852,605, 862,595, 864,590, 871,585, 872,578, 873,575, 876,574, 877,567,
            878,564, 880,562, 881,554, 882,550, 890,550, 891,544, 895,544, 897,530, 898,525, 902,517,
            906,512, 909,511, 921,511, 925,515, 926,518, 930,520, 934,524, 936,528, 946,537, 961,558,
            970,573, 973,595, 975,595, 976,599, 986,612, 992,613, 994,615, 1004,615, 1020,631, 1077,665,
            1096,681, 1126,712, 1137,721, 1147,726, 1164,741, 1168,742, 1173,736, 1239,736, 1277,744,
            1338,743, 1341,742, 1351,732, 1358,732, 1364,726, 1401,726, 1406,729, 1424,732, 1445,732,
            1492,724, 1551,724, 1554,727, 1557,727, 1562,723, 1566,723, 1569,719, 1575,706, 1585,699,
            1607,699, 1610,697, 1648,695, 1667,690, 1675,686, 1686,677, 1701,669, 1734,668, 1740,663,
            1756,661, 1772,653, 1778,648, 1784,648, 1791,645, 1794,642, 1796,637, 1798,635, 1805,634,
            1810,628, 1816,626, 1821,620, 1826,620, 1836,613, 1847,610, 1858,602, 1865,599, 1877,600,
            1884,605, 1896,608, 1903,615, 1914,615, 1916,618, 1919,618
            };

        // The wallpaper has a tilt-shift look: soft sky at the top, sharp around the
        // peak. Heights are on a 1080-line screen.
        public const float SoftAbove = 160f, SharpBelow = 470f;
        const int MaxBlur = 9;          // grid cells, about 36 screen pixels

        public readonly int Width, Height, Top;     // the strip of screen drawn on; below it is only mountain
        readonly float[] focus;         // per grid row: 0 = fully soft, 1 = sharp
        readonly float[] line;          // a copy of one grid row, for blurring
        readonly int gw, gh;            // grid size
        readonly float[] grid;          // premultiplied b,g,r,a
        readonly int[] skyline;         // per screen column, relative to Top
        readonly float[] noise = new float[1024];
        readonly bool[] lit;            // grid rows holding any light; the rest are skipped

        public Renderer(int screenWidth, int screenHeight)
        {
            Width = screenWidth;
            Top = screenHeight * 8 / 100;
            Height = screenHeight * 70 / 100 - Top;
            gw = Width / Scale + 2;
            gh = Height / Scale + 2;
            grid = new float[gw * gh * 4];
            line = new float[gw * 4];
            lit = new bool[gh];
            focus = new float[gh];
            for (int gy = 0; gy < gh; gy++)
            {
                float y = (Top + gy * Scale) * 1080f / screenHeight;
                float f = Math.Max(0f, Math.Min(1f, (y - SoftAbove) / (SharpBelow - SoftAbove)));
                focus[gy] = f * f * (3 - 2 * f);
            }

            skyline = Skyline(screenWidth, screenHeight);
            for (int x = 0; x < Width; x++) skyline[x] -= Top;

            Random random = new Random(7);
            for (int i = 0; i < noise.Length; i++) noise[i] = (float)random.NextDouble();
        }

        // Screen row of the mountain ridge for every screen column.
        public static int[] Skyline(int screenWidth, int screenHeight)
        {
            int[] rows = new int[screenWidth];
            int segment = 0;
            for (int x = 0; x < screenWidth; x++)
            {
                float rx = x * 1920f / screenWidth;
                while (segment + 4 < Ridge.Length && rx > Ridge[segment + 2]) segment += 2;
                float f = (rx - Ridge[segment]) / (Ridge[segment + 2] - Ridge[segment]);
                float ry = Ridge[segment + 1] + f * (Ridge[segment + 3] - Ridge[segment + 1]);
                rows[x] = (int)(ry * screenHeight / 1080f);
            }
            return rows;
        }

        // Smooth random hills, 0..1, always the same for the same x.
        float Noise(float x)
        {
            int i = (int)Math.Floor(x);
            float f = x - i;
            f = f * f * (3 - 2 * f);
            float a = noise[i & 1023], b = noise[(i + 1) & 1023];
            return a + (b - a) * f;
        }

        // Band energy at a horizontal position: bass in the middle, highs at the edges.
        static float BandAt(Spectrum s, float u, float shift)
        {
            float p = Math.Abs(u + shift - 0.5f) * 2f;
            p = Math.Min(0.999f, p) * (Spectrum.Bands - 1);
            int i = (int)p;
            float f = p - i;
            return s.Level[i] + (s.Level[Math.Min(i + 1, Spectrum.Bands - 1)] - s.Level[i]) * f;
        }

        // each band mixes two colours side by side: r,g,b then r,g,b
        static readonly float[][] Curtains = {
            new float[] {  30, 215, 200,  150, 70, 225 },   // high: teal and purple
            new float[] { 240, 95, 180,   55, 130, 255 },   // middle: pink and blue
            new float[] { 255, 140, 40,   255, 165, 55 } }; // low: orange, on the horizon
        static readonly float[] Base = { 0.37f, 0.58f, 0.80f };   // lower edge, fraction of Height
        static readonly float[] Reach = { 0.30f, 0.34f, 0.19f };  // ray length, fraction of Height

        // Adds up the light of the three curtains in every grid cell.
        // s: the sound. t: how far the waves have drifted.
        void DrawGrid(Spectrum s, float t)
        {
            Array.Clear(grid, 0, grid.Length);
            Array.Clear(lit, 0, lit.Length);
            foreach (int c in new int[] { 2, 0, 1 })
            {
                float[] col = Curtains[c];
                for (int gx = 0; gx < gw; gx++)
                {
                    float u = (float)gx / gw;
                    float band = BandAt(s, u, (c - 1) * 0.13f);     // each curtain hears slightly different notes
                    // the soft upper curtain moves more: its own notes plus the beat
                    float lift = 1f;
                    if (c == 0)
                    {
                        band = Math.Min(1f, band * 0.9f + s.Bass * 0.5f + s.Overall * 0.2f);
                        lift = 1.5f;
                    }

                    float wave = (float)(Math.Sin(u * (5.0 + c * 1.7) + t * (0.35 + c * 0.11) + c * 2.1) * 0.105
                                       + Math.Sin(u * (13.0 - c * 2.0) - t * (0.55 - c * 0.08)) * 0.050
                                       + Math.Sin(u * 8.2 - t * 0.21 + c * 0.7) * 0.075);   // long swell shared by all bands
                    // the curtain's lower edge, as a grid row; music lifts it
                    float edge = (Base[c] + wave - band * 0.17f * lift - s.Bass * 0.04f) * gh;
                    if (c == 2)
                    {
                        // the orange rests on the horizon: it follows the ridge through the orange sky
                        float horizon = skyline[Math.Min(Width - 1, gx * Scale)] / (float)Scale + 3;
                        edge = Math.Max(0.82f * gh, Math.Min(0.97f * gh, horizon))
                             + (wave * 0.12f - band * 0.07f - s.Bass * 0.02f) * gh;
                    }
                    float reach = Reach[c] * gh * (0.55f + band * 1.25f * lift);

                    // vertical striations drifting sideways
                    float rays = Noise(gx * 0.16f + t * (0.8f + c * 0.3f) + c * 97) * 0.65f
                               + Noise(gx * 0.47f - t * 1.3f + c * 31) * 0.35f;
                    float fine = Noise(gx * 0.9f + t * (1.1f + c * 0.4f) + c * 53) - 0.5f;
                    float patch = Noise(u * 6f + t * 0.12f + c * 13);
                    float strength = (0.22f + band * 0.85f * lift + s.Overall * 0.25f)
                                   * (0.35f + rays) * (0.45f + patch * 0.8f);

                    // patches of the two colours drift sideways, so both get equal room
                    float shade = Math.Max(0f, Math.Min(1f, (Noise(u * 7f - t * 0.14f + c * 17 + 3) - 0.5f) * 3.5f + 0.5f));

                    // yellow glints in the brightest rays of the orange curtain
                    float gold = c == 2 ? Math.Max(0f, Math.Min(1f, (rays + fine * 0.5f - 0.45f) * 2.5f)) * 0.65f : 0f;

                    // fixed down the whole column, so worked out once
                    float red = col[0] + (col[3] - col[0]) * shade;
                    float green = col[1] + (col[4] - col[1]) * shade;
                    float blue = col[2] + (col[5] - col[2]) * shade;
                    if (c == 1)
                    {
                        // some of the middle pink drifts into turquoise
                        float teal = Math.Max(0f, Math.Min(1f, (Noise(u * 9f + t * 0.10f + 211) - 0.48f) * 4f + 0.5f)) * (1f - shade);
                        red += (35 - col[0]) * teal;
                        green += (215 - col[1]) * teal;
                        blue += (205 - col[2]) * teal;
                    }

                    int top = Math.Max(0, (int)(edge - reach * 2.2f));
                    float skirt = gh * (c == 2 ? 0.09f : 0.05f);   // softness of the lower edge
                    int bottom = Math.Min(gh - 1, (int)(edge + skirt) + 1);
                    for (int gy = top; gy <= bottom; gy++)
                    {
                        // d: rows above the lower edge. h: 0 at the edge, 1 at the tip. i: the light here
                        float d = edge - gy, i, h = 0;
                        if (d >= 0)
                        {
                            h = d / (reach * 2.2f);
                            float k = 1 - h;
                            i = k * k * Math.Min(1f, 0.55f + d / skirt);
                        }
                        else
                        {
                            float k = 1 + d / skirt;
                            if (k <= 0) continue;
                            i = 0.55f * k * k;
                        }
                        i *= c == 2 ? strength * 1.2f : strength * (1f + fine * 0.9f * focus[gy]);
                        if (h < 0) h = 0;
                        int o = (gy * gw + gx) * 4;
                        float yellow = gold * Math.Max(0f, 1f - h * 1.6f);   // lower part only
                        float b = blue + (90 - blue) * yellow;
                        float g = green + (225 - green) * yellow;
                        float r = red + (255 - red) * yellow;
                        if (c == 2)
                        {
                            // the top of the orange turns pink, to sit in the sky behind it
                            float pink = Math.Min(1f, h * 3f) * 0.85f;
                            r += (245 - r) * pink;
                            g += (105 - g) * pink;
                            b += (165 - b) * pink;
                        }
                        grid[o] += b * i;
                        grid[o + 1] += g * i;
                        grid[o + 2] += r * i;
                        grid[o + 3] += i;
                        lit[gy] = true;
                    }
                }
                // cloudy, not streaked: soften the orange band by itself
                if (c == 2)
                    for (int gy = 0; gy < gh; gy++) BlurRow(gy, 5);
            }

            // convert summed light into premultiplied colour + alpha
            for (int o = 0; o < grid.Length; o += 4)
            {
                float sum = grid[o + 3];
                if (sum <= 0) continue;
                // thin out towards the top so tall rays never end in a hard edge
                float topFade = Math.Min(1f, (o / 4 / gw) / (gh * 0.3f));
                float alpha = Math.Min(1f, sum) * Opacity * topFade;
                float k = alpha / sum;
                grid[o] *= k;
                grid[o + 1] *= k;
                grid[o + 2] *= k;
                grid[o + 3] = alpha * 255f;
            }
        }

        // Horizontal blur that widens towards the top, matching the photo's focus.
        void Defocus()
        {
            for (int gy = 0; gy < gh; gy++)
                BlurRow(gy, (int)((1f - focus[gy]) * MaxBlur + 0.5f));
        }

        // Box blur run twice, all four channels in one pass.
        unsafe void BlurRow(int gy, int radius)
        {
            if (radius == 0 || !lit[gy]) return;
            int start = gy * gw * 4, last = (gw - 1) * 4;
            float size = 2 * radius + 1;
            fixed (float* all = grid, copy = line)
            {
                float* row = all + start;
                for (int pass = 0; pass < 2; pass++)
                {
                    Array.Copy(grid, start, line, 0, line.Length);
                    float s0 = 0, s1 = 0, s2 = 0, s3 = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        float* p = copy + Math.Max(0, Math.Min(gw - 1, k)) * 4;
                        s0 += p[0]; s1 += p[1]; s2 += p[2]; s3 += p[3];
                    }
                    int enter = (radius + 1) * 4, leave = -radius * 4;
                    for (int o = 0; o <= last; o += 4, enter += 4, leave += 4)
                    {
                        float v0 = s0 / size, v1 = s1 / size, v2 = s2 / size, v3 = s3 / size;
                        row[o] = v0 > 0f ? v0 : 0f;
                        row[o + 1] = v1 > 0f ? v1 : 0f;
                        row[o + 2] = v2 > 0f ? v2 : 0f;
                        row[o + 3] = v3 > 0f ? v3 : 0f;
                        float* a = copy + (enter < last ? enter : last);
                        float* b = copy + (leave > 0 ? leave : 0);
                        s0 += a[0] - b[0]; s1 += a[1] - b[1]; s2 += a[2] - b[2]; s3 += a[3] - b[3];
                    }
                }
            }
        }

        // Draws a frame into Width x Height pixels of 4 bytes each (premultiplied BGRA).
        public unsafe void Render(Spectrum s, float time, byte* pixels)
        {
            DrawGrid(s, time);
            Defocus();
            const int fade = 6;          // the ridge is in focus, so keep its edge crisp
            fixed (float* g = grid)
            {
                for (int y = 0; y < Height; y++)
                {
                    int gy = y / Scale;
                    float fy = (y % Scale) / (float)Scale;
                    float* r0 = g + gy * gw * 4;
                    float* r1 = r0 + gw * 4;
                    byte* row = pixels + (long)y * Width * 4;
                    if ((y & 1) == 1)
                    {
                        // odd rows repeat the one above: half the work, same look
                        Buffer.MemoryCopy(row - Width * 4, row, Width * 4, Width * 4);
                        continue;
                    }
                    if (!lit[gy] && !lit[gy + 1])
                    {
                        // nothing in this part of the sky
                        for (int i = 0; i < Width; i++) ((uint*)row)[i] = 0;
                        continue;
                    }
                    int x = 0;
                    for (int gx = 0; x < Width; gx++)
                    {
                        float* a = r0 + gx * 4;
                        float* b = r1 + gx * 4;
                        float b0 = a[0] + (b[0] - a[0]) * fy, g0 = a[1] + (b[1] - a[1]) * fy;
                        float c0 = a[2] + (b[2] - a[2]) * fy, a0 = a[3] + (b[3] - a[3]) * fy;
                        float db = (a[4] + (b[4] - a[4]) * fy - b0) / Scale;
                        float dg = (a[5] + (b[5] - a[5]) * fy - g0) / Scale;
                        float dc = (a[6] + (b[6] - a[6]) * fy - c0) / Scale;
                        float da = (a[7] + (b[7] - a[7]) * fy - a0) / Scale;
                        for (int n = 0; n < Scale && x < Width; n += 2, x += 2)
                        {
                            int above = skyline[x] - y;
                            uint value = 0;
                            if (above > 0 && a0 >= 1f)
                            {
                                float m = above >= fade ? 1f : above / (float)fade;
                                value = (uint)(b0 * m) | ((uint)(g0 * m) << 8)
                                      | ((uint)(c0 * m) << 16) | ((uint)(a0 * m) << 24);
                            }
                            ((uint*)row)[x] = value;
                            if (x + 1 < Width) ((uint*)row)[x + 1] = above > fade ? value : (skyline[x + 1] > y ? value : 0);
                            b0 += db * 2; g0 += dg * 2; c0 += dc * 2; a0 += da * 2;
                        }
                    }
                }
            }
        }
    }
}
