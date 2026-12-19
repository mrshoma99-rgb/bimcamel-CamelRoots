using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CamelRoots.Core.Points
{
    public enum LengthUnit { Millimetres, Metres, Feet }

    /// <summary>A named point, in the units of the file it came from.</summary>
    public sealed class SurveyPoint
    {
        public SurveyPoint(string name, double x, double y, double z, int line) { Name = name; X = x; Y = y; Z = z; Line = line; }
        public string Name { get; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public int Line { get; }
        public string? Problem { get; set; }
    }

    public static class Coordinates
    {
        public const double FeetPerMetre = 1 / 0.3048;

        public static double ToFeet(double v, LengthUnit u) => u switch
        {
            LengthUnit.Millimetres => v / 304.8,
            LengthUnit.Metres => v / 0.3048,
            _ => v,
        };

        public static double FromFeet(double feet, LengthUnit u) => u switch
        {
            LengthUnit.Millimetres => feet * 304.8,
            LengthUnit.Metres => feet * 0.3048,
            _ => feet,
        };

        /// <summary>
        /// Parse "name, x, y, z" lines (tab, semicolon or comma separated; a header row is skipped,
        /// z is optional). Decimal commas are accepted when the separator is not a comma.
        /// </summary>
        public static List<SurveyPoint> Parse(string? text)
        {
            var result = new List<SurveyPoint>();
            if (string.IsNullOrEmpty(text)) return result;
            var lines = text!.Replace("\r\n", "\n").Split('\n');
            int auto = 1;
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                char sep = line.IndexOf('\t') >= 0 ? '\t' : line.IndexOf(';') >= 0 ? ';' : ',';
                var f = line.Split(sep).Select(s => s.Trim()).ToList();
                // With no name column the first field is a number.
                if ((f.Count == 2 || f.Count == 3) && f.All(x => Num(x, sep, out _))) f.Insert(0, "P" + (auto++).ToString(CultureInfo.InvariantCulture));
                if (f.Count < 3) { result.Add(new SurveyPoint(f[0], 0, 0, 0, i + 1) { Problem = "Needs at least a name, X and Y." }); continue; }
                bool okX = Num(f[1], sep, out var x), okY = Num(f[2], sep, out var y);
                double z = 0;
                bool okZ = f.Count < 4 || f[3].Length == 0 || Num(f[3], sep, out z);
                if (!okX || !okY || !okZ)
                {
                    if (result.Count == 0 && i == FirstContent(lines)) continue; // a header row
                    result.Add(new SurveyPoint(f[0], 0, 0, 0, i + 1) { Problem = "X, Y and Z must be numbers." });
                    continue;
                }
                result.Add(new SurveyPoint(f[0], x, y, z, i + 1));
            }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in result) if (p.Problem == null && !names.Add(p.Name)) p.Problem = "'" + p.Name + "' is listed twice.";
            return result;
        }

        private static int FirstContent(string[] lines)
        {
            for (int i = 0; i < lines.Length; i++) if (lines[i].Trim().Length > 0) return i;
            return 0;
        }

        private static bool Num(string s, char sep, out double v)
        {
            if (sep != ',') s = s.Replace(',', '.');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        /// <summary>
        /// Survey (shared) coordinates to the project's internal ones, given the survey point's
        /// shared position of the internal origin and the angle to true north (radians, positive
        /// counter-clockwise). Feet in, feet out.
        /// </summary>
        public static (double X, double Y, double Z) SharedToInternal(double x, double y, double z, double originEast, double originNorth, double originElevation, double angle)
        {
            double dx = x - originEast, dy = y - originNorth;
            double c = Math.Cos(-angle), s = Math.Sin(-angle);
            return (dx * c - dy * s, dx * s + dy * c, z - originElevation);
        }

        public static (double X, double Y, double Z) InternalToShared(double x, double y, double z, double originEast, double originNorth, double originElevation, double angle)
        {
            double c = Math.Cos(angle), s = Math.Sin(angle);
            return (x * c - y * s + originEast, x * s + y * c + originNorth, z + originElevation);
        }

        public static string Csv(IEnumerable<(string Name, double X, double Y, double Z)> points, LengthUnit unit, int decimals = 3)
        {
            var sb = new System.Text.StringBuilder();
            var f = "F" + decimals.ToString(CultureInfo.InvariantCulture);
            sb.Append("Name,X,Y,Z\r\n");
            foreach (var p in points)
                sb.Append(Quote(p.Name)).Append(',')
                  .Append(FromFeet(p.X, unit).ToString(f, CultureInfo.InvariantCulture)).Append(',')
                  .Append(FromFeet(p.Y, unit).ToString(f, CultureInfo.InvariantCulture)).Append(',')
                  .Append(FromFeet(p.Z, unit).ToString(f, CultureInfo.InvariantCulture)).Append("\r\n");
            return sb.ToString();
        }

        private static string Quote(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }
}
