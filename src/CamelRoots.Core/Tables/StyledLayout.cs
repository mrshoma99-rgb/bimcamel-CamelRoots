using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Tables
{
    public enum TextLineMode { Keep = 0, AllBlack = 1 }

    /// <summary>KeepGrays keeps fills whose R, G and B differ by at most 8 from each other.</summary>
    public enum BackgroundMode { Keep = 0, KeepGrays = 1, RemoveAll = 2 }

    public sealed class LayoutOptions
    {
        public TextLineMode TextLines = TextLineMode.Keep;
        public BackgroundMode Backgrounds = BackgroundMode.Keep;
        /// <summary>Draw thin lines on every cell edge when the region has no borders at all.</summary>
        public bool GridWhenNoBorders = false;
        /// <summary>Multiplies all sizes.</summary>
        public double Zoom = 1.0;
    }

    public sealed class LaidText
    {
        public int Row, Column;
        public string Text = "";
        public double Left, Top, Width, Height;
        public HAlign HAlign;
        public VAlign VAlign;
        public bool Wrap;
        public string StyleKey = "";
        public string FontName = "Calibri";
        public double SizeMm;
        public bool Bold, Italic, Underline;
        public string Color = "000000";
    }

    public sealed class LaidFill
    {
        public double Left, Top, Width, Height;
        public string Color = "FFFFFF";
    }

    public sealed class LaidLine
    {
        public double X1, Y1, X2, Y2;
        public BorderLine Line;
        public string Color = "000000";
        public string StyleKey = "";
    }

    /// <summary>A formatted worksheet region laid out in millimetres; y grows downward.</summary>
    public sealed class StyledTable
    {
        public double Width, Height;
        public List<double> ColumnWidths { get; } = new List<double>();
        public List<double> RowHeights { get; } = new List<double>();
        public List<LaidText> Texts { get; } = new List<LaidText>();
        public List<LaidFill> Fills { get; } = new List<LaidFill>();
        public List<LaidLine> Lines { get; } = new List<LaidLine>();
        public SortedSet<string> TextStyles { get; } = new SortedSet<string>(StringComparer.Ordinal);
        public SortedSet<string> LineStyles { get; } = new SortedSet<string>(StringComparer.Ordinal);

        private const double Eps = 1e-6;

        private struct Edge
        {
            public BorderLine Line;
            public string Color;
        }

        private sealed class Item
        {
            public int Row, Col, R0, C0, R1, C1;
            public StyledCell Cell = null!;
        }

        public static string TextStyleKey(string font, double sizeMm, bool bold, bool italic, bool underline, string color)
        {
            var sb = new StringBuilder();
            sb.Append(font).Append(' ')
              .Append(Math.Round(sizeMm, 2).ToString("0.##", CultureInfo.InvariantCulture)).Append("mm");
            if (bold) sb.Append(" Bold");
            if (italic) sb.Append(" Italic");
            if (underline) sb.Append(" Underline");
            if (!IsBlack(color)) sb.Append(" #").Append(color.ToUpperInvariant());
            return sb.ToString();
        }

        public static string LineStyleKey(BorderLine line, string color) =>
            IsBlack(color) ? line.ToString() : line + " #" + color.ToUpperInvariant();

        private static bool IsBlack(string? color) => string.IsNullOrEmpty(color) || string.Equals(color, "000000", StringComparison.OrdinalIgnoreCase);

        private static int Rank(BorderLine l)
        {
            switch (l)
            {
                case BorderLine.Thick: return 7;
                case BorderLine.Medium: return 6;
                case BorderLine.Double: return 5;
                case BorderLine.Thin: return 4;
                case BorderLine.Dashed: return 3;
                case BorderLine.Dotted: return 2;
                case BorderLine.Hair: return 1;
                default: return 0;
            }
        }

        private static double ColumnMm(double chars)
        {
            double px = Math.Truncate(((256 * chars + Math.Truncate(128 / 7.0)) / 256) * 7);
            return px * 25.4 / 96;
        }

        private static bool KeepFill(string color, BackgroundMode mode)
        {
            if (mode == BackgroundMode.Keep) return true;
            if (mode == BackgroundMode.RemoveAll) return false;
            if (color.Length != 6) return false;
            int r = int.Parse(color.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int g = int.Parse(color.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            int b = int.Parse(color.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) <= 8;
        }

        public static StyledTable Lay(StyledSheet sheet, CellRange region, LayoutOptions? options = null)
        {
            options ??= new LayoutOptions();
            double zoom = options.Zoom > 0 ? options.Zoom : 1.0;
            bool allBlack = options.TextLines == TextLineMode.AllBlack;
            var t = new StyledTable();

            int top = Math.Max(0, region.Top), left = Math.Max(0, region.Left);
            int bottom = region.Bottom, right = region.Right;
            var used = sheet.UsedRange;
            if (bottom >= CellRange.MaxRow) bottom = used.HasValue ? Math.Max(top, used.Value.Bottom) : top;
            if (right >= CellRange.MaxColumn) right = used.HasValue ? Math.Max(left, used.Value.Right) : left;
            if (bottom < top || right < left) return t;
            int nR = bottom - top + 1, nC = right - left + 1;

            // Visible rows and columns. Line index = number of visible rows/columns before it.
            var rowLine = new int[nR + 1];
            var rowVisible = new bool[nR];
            var ys = new List<double> { 0 };
            for (int i = 0; i < nR; i++)
            {
                int r = top + i;
                rowLine[i] = ys.Count - 1;
                if (sheet.HiddenRows.Contains(r)) continue;
                double pt = sheet.RowHeights.TryGetValue(r, out var h) ? h : sheet.DefaultRowHeight;
                double mm = pt * 25.4 / 72 * zoom;
                t.RowHeights.Add(mm);
                ys.Add(ys[ys.Count - 1] + mm);
                rowVisible[i] = true;
            }
            rowLine[nR] = ys.Count - 1;

            var colLine = new int[nC + 1];
            var colVisible = new bool[nC];
            var xs = new List<double> { 0 };
            for (int j = 0; j < nC; j++)
            {
                int c = left + j;
                colLine[j] = xs.Count - 1;
                if (sheet.HiddenColumns.Contains(c)) continue;
                double w = sheet.ColumnWidths.TryGetValue(c, out var cw) ? cw : sheet.DefaultColumnWidth;
                double mm = ColumnMm(w) * zoom;
                t.ColumnWidths.Add(mm);
                xs.Add(xs[xs.Count - 1] + mm);
                colVisible[j] = true;
            }
            colLine[nC] = xs.Count - 1;
            t.Width = xs[xs.Count - 1];
            t.Height = ys[ys.Count - 1];

            // Merges that touch the region; cellMerge maps every region cell inside one to its merge.
            var merges = new List<CellRange>();
            var cellMerge = new Dictionary<long, int>();
            foreach (var m in sheet.Merges)
            {
                int r0 = Math.Max(m.Top, top), r1 = Math.Min(m.Bottom, bottom);
                int c0 = Math.Max(m.Left, left), c1 = Math.Min(m.Right, right);
                if (r0 > r1 || c0 > c1) continue;
                int idx = merges.Count;
                merges.Add(m);
                for (int r = r0; r <= r1; r++)
                    for (int c = c0; c <= c1; c++)
                        cellMerge[((long)r << 20) | (uint)c] = idx;
            }

            // Cells to draw text and fills for.
            var items = new List<Item>();
            foreach (var kv in sheet.Cells)
            {
                int r = (int)(kv.Key >> 20), c = (int)(kv.Key & 0xFFFFF);
                if (r < top || r > bottom || c < left || c > right) continue;
                if (cellMerge.ContainsKey(kv.Key)) continue;
                items.Add(new Item { Row = r, Col = c, R0 = r, C0 = c, R1 = r, C1 = c, Cell = kv.Value });
            }
            foreach (var m in merges)
            {
                var anchor = sheet.Cell(m.Top, m.Left);
                if (anchor == null) continue;
                items.Add(new Item
                {
                    Row = m.Top, Col = m.Left, Cell = anchor,
                    R0 = Math.Max(m.Top, top), R1 = Math.Min(m.Bottom, bottom),
                    C0 = Math.Max(m.Left, left), C1 = Math.Min(m.Right, right),
                });
            }
            items.Sort((a, b) => a.Row != b.Row ? a.Row.CompareTo(b.Row) : a.Col.CompareTo(b.Col));

            var fills = new List<LaidFill>();
            foreach (var it in items)
            {
                double x = xs[colLine[it.C0 - left]], x2 = xs[colLine[it.C1 - left + 1]];
                double y = ys[rowLine[it.R0 - top]], y2 = ys[rowLine[it.R1 - top + 1]];
                double w = x2 - x, h = y2 - y;
                if (w <= Eps || h <= Eps) continue;
                var cell = it.Cell;

                if (cell.Fill != null && KeepFill(cell.Fill, options.Backgrounds))
                    fills.Add(new LaidFill { Left = x, Top = y, Width = w, Height = h, Color = cell.Fill });

                var text = cell.Text?.TrimEnd();
                if (!string.IsNullOrEmpty(text))
                {
                    var color = allBlack ? "000000" : (cell.FontColor ?? "000000");
                    double size = cell.FontSize * 25.4 / 72 * zoom;
                    var key = TextStyleKey(cell.FontName, size, cell.Bold, cell.Italic, cell.Underline, color);
                    t.Texts.Add(new LaidText
                    {
                        Row = it.Row, Column = it.Col, Text = text!,
                        Left = x, Top = y, Width = w, Height = h,
                        HAlign = cell.HAlign == HAlign.General ? (cell.IsNumber ? HAlign.Right : HAlign.Left) : cell.HAlign,
                        VAlign = cell.VAlign, Wrap = cell.Wrap, StyleKey = key,
                        FontName = cell.FontName, SizeMm = size,
                        Bold = cell.Bold, Italic = cell.Italic, Underline = cell.Underline, Color = color,
                    });
                    t.TextStyles.Add(key);
                }
            }

            // Fills: join horizontal neighbours of the same colour and height.
            fills.Sort((a, b) => a.Top != b.Top ? a.Top.CompareTo(b.Top) : a.Left.CompareTo(b.Left));
            foreach (var f in fills)
            {
                if (t.Fills.Count > 0)
                {
                    var p = t.Fills[t.Fills.Count - 1];
                    if (Math.Abs(p.Top - f.Top) < Eps && Math.Abs(p.Height - f.Height) < Eps && p.Color == f.Color
                        && Math.Abs(p.Left + p.Width - f.Left) < Eps)
                    {
                        p.Width = f.Left + f.Width - p.Left;
                        continue;
                    }
                }
                t.Fills.Add(f);
            }

            // Borders as edges on the visible grid: horizontal key = line row, column; vertical = row, line column.
            var hEdges = new Dictionary<long, Edge>();
            var vEdges = new Dictionary<long, Edge>();

            void Put(Dictionary<long, Edge> d, int a, int b, Edge e)
            {
                if (e.Line == BorderLine.None) return;
                long key = ((long)a << 20) | (uint)b;
                if (d.TryGetValue(key, out var old) && Rank(old.Line) >= Rank(e.Line)) return;
                d[key] = e;
            }

            Edge ToEdge(CellBorder b) =>
                new Edge { Line = b.Line, Color = allBlack || b.Color == null ? "000000" : b.Color };

            void Contribute(int r, int c, Edge eTop, Edge eLeft, Edge eRight, Edge eBottom)
            {
                int i = r - top, j = c - left;
                if (!rowVisible[i] || !colVisible[j]) return;
                bool inMerge = cellMerge.TryGetValue(((long)r << 20) | (uint)c, out var mi);
                var m = inMerge ? merges[mi] : default;
                int vr = rowLine[i], vc = colLine[j];
                if (!(inMerge && r > m.Top)) Put(hEdges, vr, vc, eTop);
                if (!(inMerge && r < m.Bottom)) Put(hEdges, vr + 1, vc, eBottom);
                if (!(inMerge && c > m.Left)) Put(vEdges, vr, vc, eLeft);
                if (!(inMerge && c < m.Right)) Put(vEdges, vr, vc + 1, eRight);
            }

            foreach (var kv in sheet.Cells)
            {
                int r = (int)(kv.Key >> 20), c = (int)(kv.Key & 0xFFFFF);
                if (r < top || r > bottom || c < left || c > right) continue;
                var cell = kv.Value;
                Contribute(r, c, ToEdge(cell.Top), ToEdge(cell.Left), ToEdge(cell.Right), ToEdge(cell.Bottom));
            }

            if (options.GridWhenNoBorders && hEdges.Count == 0 && vEdges.Count == 0)
            {
                var thin = new Edge { Line = BorderLine.Thin, Color = "000000" };
                for (int r = top; r <= bottom; r++)
                    for (int c = left; c <= right; c++)
                        Contribute(r, c, thin, thin, thin, thin);
            }

            EmitLines(t, hEdges, true, xs, ys);
            EmitLines(t, vEdges, false, xs, ys);
            return t;
        }

        private static void EmitLines(StyledTable t, Dictionary<long, Edge> edges, bool horizontal, List<double> xs, List<double> ys)
        {
            if (edges.Count == 0) return;
            // pos = the line's own index (across it), idx = position along it.
            var list = new List<(int Pos, int Idx, Edge E)>(edges.Count);
            foreach (var kv in edges)
            {
                int a = (int)(kv.Key >> 20), b = (int)(kv.Key & 0xFFFFF);
                list.Add(horizontal ? (a, b, kv.Value) : (b, a, kv.Value));
            }
            list.Sort((p, q) => p.Pos != q.Pos ? p.Pos.CompareTo(q.Pos) : p.Idx.CompareTo(q.Idx));

            int i = 0;
            while (i < list.Count)
            {
                int j = i;
                while (j + 1 < list.Count && list[j + 1].Pos == list[i].Pos && list[j + 1].Idx == list[j].Idx + 1
                       && list[j + 1].E.Line == list[i].E.Line && list[j + 1].E.Color == list[i].E.Color) j++;
                var e = list[i].E;
                var key = LineStyleKey(e.Line, e.Color);
                var line = new LaidLine { Line = e.Line, Color = e.Color, StyleKey = key };
                if (horizontal)
                {
                    line.X1 = xs[list[i].Idx]; line.X2 = xs[list[j].Idx + 1];
                    line.Y1 = line.Y2 = ys[list[i].Pos];
                }
                else
                {
                    line.Y1 = ys[list[i].Idx]; line.Y2 = ys[list[j].Idx + 1];
                    line.X1 = line.X2 = xs[list[i].Pos];
                }
                t.Lines.Add(line);
                t.LineStyles.Add(key);
                i = j + 1;
            }
        }
    }
}
