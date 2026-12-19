using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CamelRoots.Core.Text
{
    /// <summary>
    /// Lengths typed the way Revit takes them: "300", "300 mm", "0.3m", "1'", "1' 6\"", "18 in".
    /// A value without a unit uses the project's unit.
    /// </summary>
    public static class LengthText
    {
        private static readonly Regex FeetInches = new Regex(@"^\s*(-?\d+(?:[.,]\d+)?)\s*'\s*(?:-?\s*(\d+(?:[.,]\d+)?)\s*(?:""|in)?)?\s*$", RegexOptions.IgnoreCase);
        private static readonly Regex WithUnit = new Regex(@"^\s*(-?\d+(?:[.,]\d+)?)\s*(mm|cm|m|ft|feet|in|inch|inches|""|')?\s*$", RegexOptions.IgnoreCase);

        public static double MmPer(string unit)
        {
            switch ((unit ?? "").Trim().ToLowerInvariant())
            {
                case "cm": return 10;
                case "m": return 1000;
                case "ft": case "feet": case "'": return 304.8;
                case "in": case "inch": case "inches": case "\"": return 25.4;
                default: return 1;
            }
        }

        /// <summary>The length in millimetres, or null when the text is not a length.</summary>
        public static double? ToMm(string text, string projectUnit)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var fi = FeetInches.Match(text);
            if (fi.Success)
            {
                double ft = Num(fi.Groups[1].Value);
                double inch = fi.Groups[2].Success && fi.Groups[2].Value.Length > 0 ? Num(fi.Groups[2].Value) : 0;
                return (Math.Abs(ft) * 12 + inch) * 25.4 * Math.Sign(ft == 0 ? 1 : ft);
            }
            var m = WithUnit.Match(text);
            if (!m.Success) return null;
            string unit = m.Groups[2].Success && m.Groups[2].Value.Length > 0 ? m.Groups[2].Value : projectUnit;
            return Num(m.Groups[1].Value) * MmPer(unit);
        }

        /// <summary>A length in the project's unit, for showing back in a field.</summary>
        public static string Show(double mm, string projectUnit)
        {
            double v = mm / MmPer(projectUnit);
            return v.ToString("0.###", CultureInfo.InvariantCulture) + " " + (projectUnit == "\"" ? "in" : projectUnit == "'" ? "ft" : projectUnit);
        }

        private static double Num(string s) => double.Parse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
