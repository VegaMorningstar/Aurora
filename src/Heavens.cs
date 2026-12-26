using System;
using CosineKitty;

namespace Aurora
{
    // Where everything in the sky is, worked out from the date with nothing to look up.
    // Directions are x, y, z among the stars (J2000): x to the spring equinox, z to the pole.
    static class Heavens
    {
        // The sky shown is the one over this place: Abu Dhabi.
        const double Latitude = 24.4539, Longitude = 54.3773, Metres = 5;
        const double HoursAhead = 4;        // its clocks, ahead of UTC all year
        static readonly Observer Here = new Observer(Latitude, Longitude, Metres);

        // Parts of the sky to have in the middle of the globe, by right ascension and declination:
        // the one it rests at, and the Summer Triangle, which Vega brings up.
        public static readonly double[] Rest = { 311.0, 21.8 }, Triangle = { 295.8, 25.6 };

        public static readonly string[] Names = { "Sun", "Moon", "Mercury", "Venus", "Mars", "Jupiter", "Saturn" };
        static readonly Body[] Bodies = { Body.Sun, Body.Moon, Body.Mercury, Body.Venus, Body.Mars, Body.Jupiter, Body.Saturn };

        static double Overhead(AstroTime time) { return Astronomy.SiderealTime(time) * 15 + Longitude; }

        // Any angle as -180..180.
        public static double Wrap(double degrees) { return ((degrees + 180) % 360 + 360) % 360 - 180; }

        // How far the globe is turned from the sky overhead to have one of those in the middle.
        public static void Towards(double[] part, DateTime utc, out double spin, out double tilt)
        {
            spin = Wrap(part[0] - Overhead(new AstroTime(utc)));
            tilt = part[1] - Latitude;
        }

        // The globe's three directions among the stars, one after the other: right (east), up (north)
        // and towards you (overhead). Turned by hand, spin goes round the pole and tilt towards it.
        public static double[] Turn(DateTime utc, double spin, double tilt)
        {
            AstroTime time = new AstroTime(utc);
            double[,] today = Astronomy.Rotation_EQJ_EQD(time).rot;     // the pole drifts over the years
            double l = (Overhead(time) + spin) * Math.PI / 180, b = (Latitude + tilt) * Math.PI / 180;
            double c = Math.Cos(l), s = Math.Sin(l), cb = Math.Cos(b), sb = Math.Sin(b);
            double[] own = { -s, c, 0, -sb * c, -sb * s, cb, cb * c, cb * s, sb };
            double[] turn = new double[9];
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 3; i++)
                    turn[row * 3 + i] = own[row * 3] * today[i, 0] + own[row * 3 + 1] * today[i, 1] + own[row * 3 + 2] * today[i, 2];
            return turn;
        }

        // The directions of those in Names, as seen from here.
        public static double[][] Wanderers(DateTime utc)
        {
            AstroTime time = new AstroTime(utc);
            double[][] at = new double[Bodies.Length][];
            for (int i = 0; i < at.Length; i++)
            {
                AstroVector v = Astronomy.Equator(Bodies[i], time, Here, EquatorEpoch.J2000, Aberration.Corrected).vec;
                at[i] = Unit(v.x, v.y, v.z);
            }
            return at;
        }

        // How far the moon is through its month: 0 new, 90 first quarter, 180 full, 270 last quarter.
        public static double Phase(DateTime utc) { return Astronomy.MoonPhase(new AstroTime(utc)); }

        // The same at one day old, two days old and so on to the end of this month. It moves unevenly,
        // so the days are not quite the same distance apart.
        public static double[] Days(DateTime utc)
        {
            AstroTime now = new AstroTime(utc), start = Astronomy.SearchMoonPhase(0, now.AddDays(-31), 32);
            AstroTime later = Astronomy.SearchMoonPhase(0, start.AddDays(1), 32);
            if (later.ut <= now.ut) start = later;
            double[] days = new double[29];
            for (int i = 0; i < days.Length; i++) days[i] = Astronomy.MoonPhase(start.AddDays(i + 1));
            return days;
        }

        // The time by the clocks there.
        public static DateTime Clocks(DateTime utc) { return utc.AddHours(HoursAhead); }

        // The day of the month of the next full moon, by the clocks there. On the day itself it is today.
        public static int FullMoonDay(DateTime utc)
        {
            DateTime today = utc.AddHours(HoursAhead).Date.AddHours(-HoursAhead);
            return Astronomy.SearchMoonPhase(180, new AstroTime(today), 40).ToUtcDateTime().AddHours(HoursAhead).Day;
        }

        // How far the moon is turned from north-up, in degrees, for someone here looking at it: up is
        // towards the sky overhead. None while it is below the horizon.
        public static double Lean(DateTime utc)
        {
            AstroTime time = new AstroTime(utc);
            if (!Risen(time)) return 0;
            AstroVector moon = Astronomy.GeoVector(Body.Moon, time, Aberration.Corrected);
            AstroVector here = Astronomy.ObserverVector(time, Here, EquatorEpoch.J2000);
            double[] near = Unit(-moon.x, -moon.y, -moon.z);
            double[] north = Upright(near, new double[] { 0, 0, 1 }), sky = Upright(near, Unit(here.x, here.y, here.z));
            return Math.Atan2(Dot(Cross(north, sky), near), Dot(north, sky)) * 180 / Math.PI;
        }

        // A direction made square to the line of sight.
        static double[] Upright(double[] near, double[] v)
        {
            double along = Dot(v, near);
            return Unit(v[0] - along * near[0], v[1] - along * near[1], v[2] - along * near[2]);
        }

        // How the moon faces us. axes: its own three axes, each as right, up, towards us. light: where
        // the sun is, the same way. Up is north, turned by lean degrees (see Lean).
        public static void MoonFace(DateTime utc, double lean, out double[][] axes, out double[] light)
        {
            AstroTime time = new AstroTime(utc);
            AstroVector moon = Astronomy.GeoVector(Body.Moon, time, Aberration.Corrected);
            AstroVector sun = Astronomy.GeoVector(Body.Sun, time, Aberration.Corrected);
            AxisInfo axis = Astronomy.RotationAxis(Body.Moon, time);

            double[] near = Unit(-moon.x, -moon.y, -moon.z);
            double[] up = Upright(near, new double[] { 0, 0, 1 }), side = Cross(near, up);
            double c = Math.Cos(lean * Math.PI / 180), s = Math.Sin(lean * Math.PI / 180);
            up = new double[] { up[0] * c + side[0] * s, up[1] * c + side[1] * s, up[2] * c + side[2] * s };
            double[][] view = { Cross(up, near), up, near };

            double[] north = Unit(axis.north.x, axis.north.y, axis.north.z);
            double[] node = Unit(-north[1], north[0], 0), ahead = Cross(north, node), face = new double[3];
            double spin = axis.spin * Math.PI / 180;
            for (int i = 0; i < 3; i++) face[i] = node[i] * Math.Cos(spin) + ahead[i] * Math.Sin(spin);

            axes = new double[][] { Seen(view, face), Seen(view, Cross(north, face)), Seen(view, north) };
            light = Seen(view, Unit(sun.x - moon.x, sun.y - moon.y, sun.z - moon.z));
        }

        // Whether the moon is above the horizon here, as the air lifts it.
        static bool Risen(AstroTime time)
        {
            Equatorial at = Astronomy.Equator(Body.Moon, time, Here, EquatorEpoch.OfDate, Aberration.Corrected);
            return Astronomy.Horizon(time, Here, at.ra, at.dec, Refraction.Normal).altitude > 0;
        }

        static double[] Seen(double[][] view, double[] v) { return new double[] { Dot(view[0], v), Dot(view[1], v), Dot(view[2], v) }; }
        static double Dot(double[] a, double[] b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }

        static double[] Unit(double x, double y, double z)
        {
            double length = Math.Sqrt(x * x + y * y + z * z);
            return new double[] { x / length, y / length, z / length };
        }

        static double[] Cross(double[] a, double[] b)
        {
            return new double[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] };
        }
    }
}
