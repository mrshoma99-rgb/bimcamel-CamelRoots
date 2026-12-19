using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Tables
{
    /// <summary>A text placed in a table cell, in millimetres from the table's top-left corner (y down).</summary>
    public readonly struct CellText
    {
        public CellText(int row, int column, string text, double x, double y) { Row = row; Column = column; Text = text; X = x; Y = y; }
        public int Row { get; }
        public int Column { get; }
        public string Text { get; }
        public double X { get; }
        public double Y { get; }
    }

    /// <summary>A grid line of the table, in millimetres (y down).</summary>
    public readonly struct GridLine
    {
        public GridLine(double x1, double y1, double x2, double y2) { X1 = x1; Y1 = y1; X2 = x2; Y2 = y2; }
        public double X1 { get; }
        public double Y1 { get; }
        public double X2 { get; }
        public double Y2 { get; }
    }

    /// <summary>
    /// Lays a spreadsheet range out as a drafting table: column widths from the longest text in
    /// each column, a fixed row height, one text per non-empty cell and the grid lines around them.
    /// Units are paper millimetres; the Revit side scales by the view scale.
    /// </summary>
    public sealed class TableLayout
    {
        public List<double> ColumnWidths { get; } = new List<double>();
        public double RowHeight { get; private set; }
        public int Rows { get; private set; }
        public List<CellText> Texts { get; } = new List<CellText>();
        public List<GridLine> Lines { get; } = new List<GridLine>();
        public double Width { get; private set; }
        public double Height { get; private set; }

        /// <param name="textHeight">Text size on paper, mm (2.5 is typical).</param>
        /// <param name="charWidth">Average character width as a fraction of text height (0.6 suits Arial).</param>
        public static TableLayout Compute(IReadOnlyList<string?[]> rows, double textHeight = 2.5, double charWidth = 0.6, double padding = 1.5, double minColumn = 8, double maxColumn = 120)
        {
            var t = new TableLayout { RowHeight = textHeight + 2 * padding + 1, Rows = rows.Count };
            int cols = 0;
            foreach (var r in rows) cols = Math.Max(cols, r.Length);
            // Trailing columns that are empty in every row are dropped.
            while (cols > 0)
            {
                bool any = false;
                foreach (var r in rows) if (r.Length >= cols && !string.IsNullOrWhiteSpace(r[cols - 1])) { any = true; break; }
                if (any) break;
                cols--;
            }
            for (int c = 0; c < cols; c++)
            {
                int longest = 0;
                foreach (var r in rows) if (c < r.Length && r[c] != null) longest = Math.Max(longest, r[c]!.Length);
                t.ColumnWidths.Add(Math.Max(minColumn, Math.Min(maxColumn, longest * textHeight * charWidth + 2 * padding)));
            }

            double x = 0;
            var lefts = new double[cols];
            for (int c = 0; c < cols; c++) { lefts[c] = x; x += t.ColumnWidths[c]; }
            t.Width = x;
            t.Height = rows.Count * t.RowHeight;

            for (int r = 0; r < rows.Count; r++)
                for (int c = 0; c < cols && c < rows[r].Length; c++)
                {
                    var s = rows[r][c];
                    if (string.IsNullOrWhiteSpace(s)) continue;
                    t.Texts.Add(new CellText(r, c, s!.Trim(), lefts[c] + padding, r * t.RowHeight + padding));
                }

            if (cols == 0 || rows.Count == 0) return t;
            for (int r = 0; r <= rows.Count; r++) t.Lines.Add(new GridLine(0, r * t.RowHeight, t.Width, r * t.RowHeight));
            for (int c = 0; c <= cols; c++)
            {
                double lx = c == cols ? t.Width : lefts[c];
                t.Lines.Add(new GridLine(lx, 0, lx, t.Height));
            }
            return t;
        }
    }
}
