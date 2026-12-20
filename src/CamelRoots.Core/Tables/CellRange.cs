using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CamelRoots.Core.Tables
{
    /// <summary>A rectangle of worksheet cells, zero-based and inclusive on all four sides.</summary>
    public readonly struct CellRange
    {
        internal const int MaxRow = 1048575;
        internal const int MaxColumn = 16383;

        public CellRange(int top, int left, int bottom, int right)
        {
            Top = top;
            Left = left;
            Bottom = bottom;
            Right = right;
        }

        public int Top { get; }
        public int Left { get; }
        public int Bottom { get; }
        public int Right { get; }

        public int Rows => Bottom - Top + 1;
        public int Columns => Right - Left + 1;

        public bool Contains(int row, int col) => row >= Top && row <= Bottom && col >= Left && col <= Right;

        /// <summary>
        /// Parse "A1:D20", "$A$1:$D$20", "B3", "'My Sheet'!$A$1:$C$4", "Sheet1!A:C" (whole columns)
        /// or "2:5" (whole rows). The sheet part, when there is one, comes back unquoted.
        /// </summary>
        public static bool TryParse(string? a1, out CellRange range, out string? sheet)
        {
            range = default;
            sheet = null;
            if (a1 == null) return false;
            var s = a1.Trim();
            if (s.Length == 0) return false;

            string? sheetName = null;
            string part = s;
            if (s[0] == '\'')
            {
                var sb = new StringBuilder();
                int i = 1;
                bool closed = false;
                for (; i < s.Length; i++)
                {
                    if (s[i] == '\'')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '\'') { sb.Append('\''); i++; }
                        else { closed = true; break; }
                    }
                    else sb.Append(s[i]);
                }
                if (!closed || i + 1 >= s.Length || s[i + 1] != '!') return false;
                sheetName = sb.ToString();
                part = s.Substring(i + 2);
            }
            else
            {
                int bang = s.LastIndexOf('!');
                if (bang >= 0)
                {
                    sheetName = s.Substring(0, bang);
                    part = s.Substring(bang + 1);
                    if (sheetName.Length == 0) return false;
                }
            }

            part = part.Replace("$", "").Trim();
            if (part.Length == 0) return false;
            var pieces = part.Split(':');
            if (pieces.Length > 2) return false;

            if (!ParseRef(pieces[0], out var c1, out var r1)) return false;
            if (pieces.Length == 1)
            {
                if (c1 < 0 || r1 < 0) return false;
                range = new CellRange(r1, c1, r1, c1);
                sheet = sheetName;
                return true;
            }

            if (!ParseRef(pieces[1], out var c2, out var r2)) return false;
            if (c1 >= 0 && r1 >= 0 && c2 >= 0 && r2 >= 0)
                range = new CellRange(Math.Min(r1, r2), Math.Min(c1, c2), Math.Max(r1, r2), Math.Max(c1, c2));
            else if (c1 >= 0 && r1 < 0 && c2 >= 0 && r2 < 0)
                range = new CellRange(0, Math.Min(c1, c2), MaxRow, Math.Max(c1, c2));
            else if (c1 < 0 && r1 >= 0 && c2 < 0 && r2 >= 0)
                range = new CellRange(Math.Min(r1, r2), 0, Math.Max(r1, r2), MaxColumn);
            else return false;
            sheet = sheetName;
            return true;
        }

        // col / row are -1 when absent.
        private static bool ParseRef(string p, out int col, out int row)
        {
            col = -1;
            row = -1;
            int i = 0;
            int c = 0;
            while (i < p.Length && ((p[i] >= 'A' && p[i] <= 'Z') || (p[i] >= 'a' && p[i] <= 'z')))
            {
                if (i >= 3) return false;
                c = c * 26 + (char.ToUpperInvariant(p[i]) - 'A' + 1);
                i++;
            }
            if (i > 0)
            {
                if (c - 1 > MaxColumn) return false;
                col = c - 1;
            }
            if (i < p.Length)
            {
                var digits = p.Substring(i);
                if (digits.Length > 7) return false;
                foreach (var ch in digits) if (ch < '0' || ch > '9') return false;
                if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var rn)) return false;
                if (rn < 1 || rn - 1 > MaxRow) return false;
                row = rn - 1;
            }
            return col >= 0 || row >= 0;
        }

        private static string ColumnName(int index)
        {
            var sb = new StringBuilder();
            for (int n = index + 1; n > 0; n = (n - 1) / 26) sb.Insert(0, (char)('A' + (n - 1) % 26));
            return sb.ToString();
        }

        /// <summary>"A1:D20", or "B3" for a single cell.</summary>
        public override string ToString()
        {
            var a = ColumnName(Left) + (Top + 1).ToString(CultureInfo.InvariantCulture);
            if (Top == Bottom && Left == Right) return a;
            return a + ":" + ColumnName(Right) + (Bottom + 1).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>Which part of a sheet a table is made from.</summary>
    public enum RegionKind { UsedRange = 0, PrintArea = 1, Named = 2, Custom = 3 }

    public static class PageList
    {
        /// <summary>
        /// "1, 3, 5-7" to the 1-based sorted distinct pages. Empty or null text means every page.
        /// False for an invalid token or a page outside 1..pageCount.
        /// </summary>
        public static bool TryParse(string? text, int pageCount, out List<int> pages)
        {
            pages = new List<int>();
            if (text == null || text.Trim().Length == 0)
            {
                for (int i = 1; i <= pageCount; i++) pages.Add(i);
                return true;
            }

            var set = new SortedSet<int>();
            foreach (var raw in text.Split(','))
            {
                var tok = raw.Trim();
                if (tok.Length == 0) { pages = new List<int>(); return false; }
                int dash = tok.IndexOf('-');
                int a, b;
                if (dash < 0)
                {
                    if (!Num(tok, out a)) { pages = new List<int>(); return false; }
                    b = a;
                }
                else
                {
                    if (!Num(tok.Substring(0, dash).Trim(), out a) || !Num(tok.Substring(dash + 1).Trim(), out b) || a > b)
                    {
                        pages = new List<int>();
                        return false;
                    }
                }
                if (a < 1 || b > pageCount) { pages = new List<int>(); return false; }
                for (int p = a; p <= b; p++) set.Add(p);
            }
            pages = new List<int>(set);
            return true;
        }

        private static bool Num(string s, out int n)
        {
            n = 0;
            if (s.Length == 0 || s.Length > 9) return false;
            foreach (var c in s) if (c < '0' || c > '9') return false;
            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        }
    }
}
