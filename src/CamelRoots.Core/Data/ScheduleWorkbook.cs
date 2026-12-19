using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Data
{
    /// <summary>
    /// Schedules as they appear in Revit, one sheet each, header row first. Numbers that read as
    /// plain numbers are written as numbers so Excel can sum them; everything else stays text.
    /// </summary>
    public static class ScheduleWorkbook
    {
        public static void Write(Stream output, IReadOnlyList<KeyValuePair<string, List<string?[]>>> schedules)
        {
            using var w = new XlsxWriter(output);
            var taken = new List<string>();
            foreach (var s in schedules)
            {
                var name = XlsxWriter.SheetName(s.Key, taken);
                taken.Add(name);
                int cols = 0;
                foreach (var r in s.Value) cols = Math.Max(cols, r.Length);
                var widths = new double[cols];
                foreach (var r in s.Value)
                    for (int c = 0; c < r.Length; c++)
                        widths[c] = Math.Max(widths[c], Math.Min(60, (r[c]?.Length ?? 0) + 3));
                for (int c = 0; c < cols; c++) widths[c] = Math.Max(8, widths[c]);
                w.BeginSheet(name, new SheetOptions { FreezeRows = 1, ColumnWidths = widths, AutoFilterColumns = cols });
                bool header = true;
                foreach (var r in s.Value)
                {
                    var cells = new XlsxCell[cols];
                    for (int c = 0; c < cols; c++)
                    {
                        var v = c < r.Length ? r[c] : null;
                        if (header) cells[c] = new XlsxCell(v, CellStyle.Header);
                        else if (IsPlainNumber(v, out var d)) cells[c] = new XlsxCell(d);
                        else cells[c] = new XlsxCell(v);
                    }
                    w.WriteRow(cells);
                    header = false;
                }
            }
        }

        /// <summary>"12", "-3.5", "0.25": yes. "007", "1e3", "12 mm", "1,200": no (kept as typed).</summary>
        public static bool IsPlainNumber(string? v, out double d)
        {
            d = 0;
            if (string.IsNullOrEmpty(v) || v!.Length > 15) return false;
            int i = v[0] == '-' ? 1 : 0;
            if (i >= v.Length) return false;
            if (v[i] == '0' && v.Length > i + 1 && v[i + 1] != '.') return false;
            bool dot = false, digit = false;
            for (; i < v.Length; i++)
            {
                char c = v[i];
                if (c >= '0' && c <= '9') digit = true;
                else if (c == '.' && !dot) dot = true;
                else return false;
            }
            return digit && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
        }

        public static void WriteFile(string path, IReadOnlyList<KeyValuePair<string, List<string?[]>>> schedules)
        {
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
            Write(fs, schedules);
        }
    }
}
