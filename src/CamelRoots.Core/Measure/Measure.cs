#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Measure
{
    /// <summary>A 3D point in millimetres.</summary>
    public readonly struct Point3
    {
        public Point3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
    }

    public sealed class MeasureResult
    {
        public Point3 Pt1 { get; set; }
        public Point3? Pt2 { get; set; }
        /// <summary>Length of a picked edge (no points needed).</summary>
        public double? EdgeLength { get; set; }
    }

    public enum LengthUnit { Millimeters, Centimeters, Meters, Feet, Inches }

    public static class MeasureCalc
    {
        public static double? Length(MeasureResult r)
        {
            if (r.Pt2.HasValue)
            {
                var d = Delta(r)!.Value;
                return Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
            }
            return r.EdgeLength;
        }

        /// <summary>Pt2 − Pt1, or null when there is no second point.</summary>
        public static Point3? Delta(MeasureResult r)
            => r.Pt2.HasValue ? new Point3(r.Pt2.Value.X - r.Pt1.X, r.Pt2.Value.Y - r.Pt1.Y, r.Pt2.Value.Z - r.Pt1.Z) : (Point3?)null;

        /// <summary>Millimetres per one unit.</summary>
        public static double MmPerUnit(LengthUnit u)
        {
            switch (u)
            {
                case LengthUnit.Centimeters: return 10.0;
                case LengthUnit.Meters: return 1000.0;
                case LengthUnit.Feet: return 304.8;
                case LengthUnit.Inches: return 25.4;
                default: return 1.0;
            }
        }

        public static double FromMillimeters(double mm, LengthUnit unit) => mm / MmPerUnit(unit);

        public static string UnitName(LengthUnit u)
        {
            switch (u)
            {
                case LengthUnit.Centimeters: return "centimeters";
                case LengthUnit.Meters: return "meters";
                case LengthUnit.Feet: return "feet";
                case LengthUnit.Inches: return "inches";
                default: return "millimeters";
            }
        }

        public static string Num(double v, int decimals)
        {
            if (decimals < 0) decimals = 0;
            var s = Math.Round(v, Math.Min(decimals, 15)).ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture);
            if (s.EndsWith(".", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
            return s == "-0" ? "0" : s;
        }

        /// <summary>
        /// Lines such as "Length = 3303 millimeters", "Δx = 0 Δy = 0 Δz = -3303", "Pt1x = … Pt1y = … Pt1z = …".
        /// Values are in the result's millimetres, converted when a unit is given by name.
        /// </summary>
        public static string ClipboardText(MeasureResult r, string unitName = "millimeters", int decimals = 0)
        {
            double k = 1.0;
            foreach (LengthUnit u in Enum.GetValues(typeof(LengthUnit)))
                if (string.Equals(UnitName(u), unitName, StringComparison.OrdinalIgnoreCase)) k = 1.0 / MmPerUnit(u);
            string N(double v) => Num(v * k, decimals);
            var lines = new List<string>();
            var len = Length(r);
            if (len.HasValue) lines.Add("Length = " + N(len.Value) + " " + unitName);
            var d = Delta(r);
            if (d.HasValue) lines.Add("Δx = " + N(d.Value.X) + " Δy = " + N(d.Value.Y) + " Δz = " + N(d.Value.Z));
            if (HasPt1(r))
                lines.Add("Pt1x = " + N(r.Pt1.X) + " Pt1y = " + N(r.Pt1.Y) + " Pt1z = " + N(r.Pt1.Z));
            if (r.Pt2.HasValue)
                lines.Add("Pt2x = " + N(r.Pt2.Value.X) + " Pt2y = " + N(r.Pt2.Value.Y) + " Pt2z = " + N(r.Pt2.Value.Z));
            return string.Join("\r\n", lines);
        }

        /// <summary>An edge-only result has no meaningful points.</summary>
        private static bool HasPt1(MeasureResult r) => r.Pt2.HasValue || !r.EdgeLength.HasValue;

        public static readonly string[] Header = { "Length", "DelX", "DelY", "DelZ", "Pt1X", "Pt1Y", "Pt1Z", "Pt2X", "Pt2Y", "Pt2Z" };

        /// <summary>Header row followed by one row per result; cells are numbers or empty strings.</summary>
        public static List<string[]> Rows(IEnumerable<MeasureResult> results)
        {
            var rows = new List<string[]> { (string[])Header.Clone() };
            foreach (var r in results)
            {
                var row = new string[10];
                for (int i = 0; i < 10; i++) row[i] = "";
                var len = Length(r);
                if (len.HasValue) row[0] = Inv(len.Value);
                var d = Delta(r);
                if (d.HasValue) { row[1] = Inv(d.Value.X); row[2] = Inv(d.Value.Y); row[3] = Inv(d.Value.Z); }
                if (HasPt1(r))
                {
                    row[4] = Inv(r.Pt1.X); row[5] = Inv(r.Pt1.Y); row[6] = Inv(r.Pt1.Z);
                }
                if (r.Pt2.HasValue) { row[7] = Inv(r.Pt2.Value.X); row[8] = Inv(r.Pt2.Value.Y); row[9] = Inv(r.Pt2.Value.Z); }
                rows.Add(row);
            }
            return rows;
        }

        private static string Inv(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        public static void SaveXlsx(string path, IReadOnlyList<string[]> rows, string sheetName = "Lengths (millimeters)")
        {
            XlsxWriter.WriteFile(path, w =>
            {
                w.BeginSheet(sheetName, new SheetOptions { FreezeRows = 1, AutoFilterColumns = 10 });
                for (int i = 0; i < rows.Count; i++)
                {
                    var cells = new List<XlsxCell>();
                    foreach (var c in rows[i])
                    {
                        if (i > 0 && c.Length > 0 && double.TryParse(c, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                            cells.Add(new XlsxCell(d));
                        else cells.Add(new XlsxCell(c, i == 0 ? CellStyle.Header : CellStyle.Default));
                    }
                    w.WriteRow(cells);
                }
            });
        }
    }
}
