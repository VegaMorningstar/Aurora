using System;

namespace Aurora
{
    // Where the moon is in its month, worked out from the date, with nothing to look up.
    static class MoonPhase
    {
        // Degrees the moon has moved on from the sun: 0 new, 90 first quarter, 180 full, 270 last
        // quarter. The main terms of Meeus, "Astronomical Algorithms", chapter 48: good to well
        // under a degree, where counting days from a known new moon can be out by half a day.
        public static double At(DateTime utc)
        {
            double days = (utc - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays;
            double d = 297.8502 + 12.19074912 * days;       // the moon from the sun, on average
            double sun = 357.5291 + 0.98560028 * days;      // how far each is round its uneven orbit
            double moon = 134.9634 + 13.06499295 * days;
            double angle = d + 6.289 * Sin(moon) - 2.100 * Sin(sun) + 1.274 * Sin(2 * d - moon)
                + 0.658 * Sin(2 * d) + 0.214 * Sin(2 * moon) + 0.110 * Sin(d);
            return (angle % 360 + 360) % 360;
        }

        static double Sin(double degrees) { return Math.Sin(degrees * Math.PI / 180); }
    }
}
