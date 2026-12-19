using System;

namespace CamelRoots.Core.Text
{
    /// <summary>
    /// Names a sheet's paper from its title block size, so Batch Export can show and use
    /// the paper each sheet needs. Matching ignores orientation and allows a few millimetres,
    /// because title block families are often drawn a little off the nominal size.
    /// </summary>
    public static class PaperSizes
    {
        private static readonly (string Name, double W, double H)[] Known =
        {
            ("A0", 1189, 841), ("A1", 841, 594), ("A2", 594, 420), ("A3", 420, 297), ("A4", 297, 210),
            ("B1", 1000, 707), ("B2", 707, 500),
            ("ANSI A", 279.4, 215.9), ("ANSI B", 431.8, 279.4), ("ANSI C", 558.8, 431.8),
            ("ANSI D", 863.6, 558.8), ("ANSI E", 1117.6, 863.6),
            ("ARCH C", 609.6, 457.2), ("ARCH D", 914.4, 609.6), ("ARCH E1", 1066.8, 762), ("ARCH E", 1219.2, 914.4),
        };

        /// <summary>
        /// The paper name for a sheet of the given size in millimetres, such as "A1" or "ANSI D",
        /// with " portrait" added when taller than wide. Unknown sizes come back as "841 × 594 mm".
        /// Empty when there is no size (a sheet without a title block).
        /// </summary>
        public static string Name(double widthMm, double heightMm, double toleranceMm = 3)
        {
            if (!(widthMm > 1) || !(heightMm > 1)) return "";
            double lo = Math.Min(widthMm, heightMm), hi = Math.Max(widthMm, heightMm);
            string suffix = heightMm > widthMm + toleranceMm ? " portrait" : "";
            foreach (var (name, w, h) in Known)
                if (Math.Abs(hi - w) <= toleranceMm && Math.Abs(lo - h) <= toleranceMm) return name + suffix;
            return Math.Round(widthMm).ToString(System.Globalization.CultureInfo.InvariantCulture) + " × "
                 + Math.Round(heightMm).ToString(System.Globalization.CultureInfo.InvariantCulture) + " mm";
        }
    }
}
