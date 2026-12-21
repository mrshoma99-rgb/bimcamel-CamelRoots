using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using CamelRoots.Core.Tables;

namespace CamelRoots.Core.Xlsx
{
    public enum BorderLine { None = 0, Thin = 1, Medium = 2, Thick = 3, Dashed = 4, Dotted = 5, Double = 6, Hair = 7 }

    public enum HAlign { General = 0, Left = 1, Center = 2, Right = 3 }

    public enum VAlign { Bottom = 0, Center = 1, Top = 2 }

    public sealed class CellBorder
    {
        public BorderLine Line;
        /// <summary>"RRGGBB", or null for automatic (black).</summary>
        public string? Color;
    }

    public sealed class StyledCell
    {
        public string? Text;
        public bool IsNumber;
        public bool Bold, Italic, Underline, Strike, Wrap;
        public string FontName = "Calibri";
        public double FontSize = 11;
        public string? FontColor;
        public string? Fill;
        public HAlign HAlign;
        public VAlign VAlign;
        public CellBorder Left = new CellBorder(), Top = new CellBorder(), Right = new CellBorder(), Bottom = new CellBorder();
    }

    public sealed class StyledSheet
    {
        public StyledSheet(string name) { Name = name; }

        public string Name { get; }

        /// <summary>Key = (long)row &lt;&lt; 20 | col, zero-based.</summary>
        public Dictionary<long, StyledCell> Cells { get; } = new Dictionary<long, StyledCell>();

        public StyledCell? Cell(int row, int col) => Cells.TryGetValue(((long)row << 20) | (uint)col, out var c) ? c : null;

        public Dictionary<int, double> ColumnWidths { get; } = new Dictionary<int, double>();
        public double DefaultColumnWidth { get; set; } = 8.43;
        public Dictionary<int, double> RowHeights { get; } = new Dictionary<int, double>();
        public double DefaultRowHeight { get; set; } = 15;
        public HashSet<int> HiddenRows { get; } = new HashSet<int>();
        public HashSet<int> HiddenColumns { get; } = new HashSet<int>();
        public List<CellRange> Merges { get; } = new List<CellRange>();

        /// <summary>Bounding box of the cells that have text, a fill or a border; null when there are none.</summary>
        public CellRange? UsedRange
        {
            get
            {
                if (Cells.Count == 0) return null;
                int t = int.MaxValue, l = int.MaxValue, b = -1, r = -1;
                foreach (var key in Cells.Keys)
                {
                    int row = (int)(key >> 20), col = (int)(key & 0xFFFFF);
                    if (row < t) t = row;
                    if (row > b) b = row;
                    if (col < l) l = col;
                    if (col > r) r = col;
                }
                return new CellRange(t, l, b, r);
            }
        }

        public CellRange? PrintArea { get; set; }
    }

    public sealed class StyledWorkbook
    {
        public List<StyledSheet> Sheets { get; } = new List<StyledSheet>();

        public Dictionary<string, (string Sheet, CellRange Range)> Names { get; } =
            new Dictionary<string, (string Sheet, CellRange Range)>(StringComparer.OrdinalIgnoreCase);

        public StyledSheet? Sheet(string name)
        {
            foreach (var s in Sheets)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
            return null;
        }

        public List<string> NamesOn(string sheet)
        {
            var list = new List<string>();
            foreach (var kv in Names)
                if (string.Equals(kv.Value.Sheet, sheet, StringComparison.OrdinalIgnoreCase)) list.Add(kv.Key);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }
    }

    /// <summary>
    /// Reads cell text together with formatting (fonts, fills, borders, alignment, merges, sizes)
    /// from an .xlsx workbook. Worksheets are streamed with XmlReader.
    /// </summary>
    public static class XlsxStyledReader
    {
        public static StyledWorkbook ReadFile(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            return Read(fs);
        }

        public static StyledWorkbook Read(Stream input)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            var strings = XlsxReader.SharedStrings(zip);
            var styles = ReadStyles(zip, ReadTheme(zip));
            var wb = new StyledWorkbook();
            foreach (var sref in XlsxReader.Sheets(zip))
            {
                var sheet = new StyledSheet(sref.Name);
                var entry = zip.GetEntry(sref.Path);
                if (entry != null) ReadSheet(entry, sheet, strings, styles);
                wb.Sheets.Add(sheet);
            }
            ReadDefinedNames(zip, wb);
            return wb;
        }

        // ---------------------------------------------------------------- colours

        private static readonly string[] DefaultTheme =
        {
            "000000", "FFFFFF", "44546A", "E7E6E6", "4472C4", "ED7D31", "A5A5A5", "FFC000", "5B9BD5", "70AD47", "0563C1", "954F72",
        };

        private static readonly string[] ThemeNames =
        {
            "dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink",
        };

        private static readonly string?[] DefaultIndexed =
        {
            "000000", "FFFFFF", "FF0000", "00FF00", "0000FF", "FFFF00", "FF00FF", "00FFFF",
            "000000", "FFFFFF", "FF0000", "00FF00", "0000FF", "FFFF00", "FF00FF", "00FFFF",
            "800000", "008000", "000080", "808000", "800080", "008080", "C0C0C0", "808080",
            "9999FF", "993366", "FFFFCC", "CCFFFF", "660066", "FF8080", "0066CC", "CCCCFF",
            "000080", "FF00FF", "FFFF00", "00FFFF", "800080", "800000", "008080", "0000FF",
            "00CCFF", "CCFFFF", "CCFFCC", "FFFF99", "99CCFF", "FF99CC", "CC99FF", "FFCC99",
            "3366FF", "33CCCC", "99CC00", "FFCC00", "FF9900", "FF6600", "666699", "969696",
            "003366", "339966", "003300", "333300", "993300", "993366", "333399", "333333",
        };

        private sealed class ColorSpec
        {
            public bool Auto;
            public string? Rgb;
            public int Indexed = -1;
            public int Theme = -1;
            public double Tint;
        }

        private static ColorSpec ReadColor(XmlReader r)
        {
            var c = new ColorSpec();
            c.Auto = r.GetAttribute("auto") == "1" || r.GetAttribute("auto") == "true";
            c.Rgb = r.GetAttribute("rgb");
            if (int.TryParse(r.GetAttribute("indexed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ix)) c.Indexed = ix;
            if (int.TryParse(r.GetAttribute("theme"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var th)) c.Theme = th;
            if (double.TryParse(r.GetAttribute("tint"), NumberStyles.Float, CultureInfo.InvariantCulture, out var tint)) c.Tint = tint;
            return c;
        }

        private static string? ResolveColor(ColorSpec? c, string[] theme, string?[] indexed)
        {
            if (c == null) return null;
            string? hex = null;
            if (c.Rgb != null)
            {
                var v = c.Rgb.Trim();
                if (v.Length == 8) v = v.Substring(2);
                if (v.Length == 6 && IsHex(v)) hex = v.ToUpperInvariant();
            }
            else if (c.Indexed >= 0)
            {
                hex = c.Indexed < indexed.Length ? indexed[c.Indexed] : null;
            }
            else if (c.Theme >= 0)
            {
                int i = c.Theme;
                // Colour references swap the first two pairs: 0 = lt1, 1 = dk1, 2 = lt2, 3 = dk2.
                int map = i == 0 ? 1 : i == 1 ? 0 : i == 2 ? 3 : i == 3 ? 2 : i;
                hex = map < theme.Length ? theme[map] : null;
            }
            if (hex == null) return null;
            if (Math.Abs(c.Tint) > 1e-9) hex = ApplyTint(hex, c.Tint);
            return hex;
        }

        private static bool IsHex(string s)
        {
            foreach (var ch in s)
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F'))) return false;
            return true;
        }

        private static string ApplyTint(string hex, double tint)
        {
            double r = int.Parse(hex.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            double g = int.Parse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            double b = int.Parse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double l = (max + min) / 2, h = 0, s = 0;
            double d = max - min;
            if (d > 1e-12)
            {
                s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
                else if (max == g) h = (b - r) / d + 2;
                else h = (r - g) / d + 4;
                h /= 6;
            }
            l = tint < 0 ? l * (1 + tint) : l * (1 - tint) + tint;
            l = Math.Max(0, Math.Min(1, l));
            double r2, g2, b2;
            if (s <= 1e-12) { r2 = g2 = b2 = l; }
            else
            {
                double q = l < 0.5 ? l * (1 + s) : l + s - l * s;
                double p = 2 * l - q;
                r2 = Hue(p, q, h + 1.0 / 3);
                g2 = Hue(p, q, h);
                b2 = Hue(p, q, h - 1.0 / 3);
            }
            return Byte(r2) + Byte(g2) + Byte(b2);
        }

        private static double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }

        private static string Byte(double v)
        {
            int n = (int)Math.Round(v * 255, MidpointRounding.AwayFromZero);
            if (n < 0) n = 0;
            if (n > 255) n = 255;
            return n.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static string[] ReadTheme(ZipArchive zip)
        {
            var theme = (string[])DefaultTheme.Clone();
            var entry = zip.GetEntry("xl/theme/theme1.xml");
            if (entry == null) return theme;
            try
            {
                using var s = entry.Open();
                using var r = XmlReader.Create(s, XlsxReader.Settings());
                bool inScheme = false;
                int slot = -1;
                while (r.Read())
                {
                    if (r.NodeType == XmlNodeType.Element)
                    {
                        if (r.LocalName == "clrScheme") { inScheme = true; continue; }
                        if (!inScheme) continue;
                        int idx = Array.IndexOf(ThemeNames, r.LocalName);
                        if (idx >= 0) { slot = idx; continue; }
                        if (slot >= 0 && r.LocalName == "srgbClr")
                        {
                            var v = r.GetAttribute("val");
                            if (v != null && v.Length == 6 && IsHex(v)) theme[slot] = v.ToUpperInvariant();
                        }
                        else if (slot >= 0 && r.LocalName == "sysClr")
                        {
                            var v = r.GetAttribute("lastClr");
                            if (v != null && v.Length == 6 && IsHex(v)) theme[slot] = v.ToUpperInvariant();
                        }
                    }
                    else if (r.NodeType == XmlNodeType.EndElement && r.LocalName == "clrScheme") break;
                }
            }
            catch (XmlException)
            {
                return (string[])DefaultTheme.Clone();
            }
            return theme;
        }

        // ---------------------------------------------------------------- styles

        private sealed class FontInfo
        {
            public bool Bold, Italic, Underline, Strike;
            public double Size = 11;
            public string Name = "Calibri";
            public ColorSpec? Color;
        }

        private sealed class BorderInfo
        {
            public BorderLine[] Line = new BorderLine[4]; // left, top, right, bottom
            public ColorSpec?[] Color = new ColorSpec?[4];
        }

        private sealed class XfInfo
        {
            public int FontId, FillId, BorderId;
            public HAlign H;
            public VAlign V;
            public bool Wrap;
            public bool HasFormat; // a fill or any border line
        }

        private sealed class Styles
        {
            public readonly List<XfInfo> Xfs = new List<XfInfo>();
            public readonly List<FontInfo> Fonts = new List<FontInfo>();
            public readonly List<string?> Fills = new List<string?>();
            public readonly List<(BorderLine Line, string? Color)[]> Borders = new List<(BorderLine Line, string? Color)[]>();
            public readonly List<string?> FontColors = new List<string?>();
        }

        private static bool Flag(XmlReader r)
        {
            var v = r.GetAttribute("val");
            return v == null || !(v == "0" || v == "false");
        }

        private static BorderLine MapBorder(string? style)
        {
            switch (style)
            {
                case "thin": return BorderLine.Thin;
                case "medium": return BorderLine.Medium;
                case "thick": return BorderLine.Thick;
                case "dashed":
                case "mediumDashed":
                case "dashDot":
                case "mediumDashDot":
                case "dashDotDot":
                case "mediumDashDotDot":
                case "slantDashDot": return BorderLine.Dashed;
                case "dotted": return BorderLine.Dotted;
                case "double": return BorderLine.Double;
                case "hair": return BorderLine.Hair;
                default: return BorderLine.None;
            }
        }

        private static HAlign MapH(string? v)
        {
            switch (v)
            {
                case "left":
                case "fill":
                case "justify":
                case "distributed": return HAlign.Left;
                case "center":
                case "centerContinuous": return HAlign.Center;
                case "right": return HAlign.Right;
                default: return HAlign.General;
            }
        }

        private static VAlign MapV(string? v)
        {
            switch (v)
            {
                case "center":
                case "distributed": return VAlign.Center;
                case "top":
                case "justify": return VAlign.Top;
                default: return VAlign.Bottom;
            }
        }

        private static Styles ReadStyles(ZipArchive zip, string[] theme)
        {
            var st = new Styles();
            var fonts = new List<FontInfo>();
            var fills = new List<ColorSpec?>();
            var borders = new List<BorderInfo>();
            var xfs = new List<XfInfo>();
            var indexed = (string?[])DefaultIndexed.Clone();

            var entry = zip.GetEntry("xl/styles.xml");
            if (entry != null)
            {
                using var s = entry.Open();
                using var r = XmlReader.Create(s, XlsxReader.Settings());
                string section = "";
                FontInfo? font = null;
                BorderInfo? border = null;
                int side = -1;
                bool solid = false;
                int colorIdx = 0;
                while (r.Read())
                {
                    if (r.NodeType == XmlNodeType.EndElement)
                    {
                        if (r.Depth == 1) section = "";
                        continue;
                    }
                    if (r.NodeType != XmlNodeType.Element) continue;
                    int depth = r.Depth;
                    string name = r.LocalName;
                    if (depth == 1)
                    {
                        section = (name == "fonts" || name == "fills" || name == "borders" || name == "cellXfs" || name == "colors") && !r.IsEmptyElement ? name : "";
                        continue;
                    }
                    switch (section)
                    {
                        case "fonts":
                            if (depth == 2 && name == "font") { font = new FontInfo(); fonts.Add(font); }
                            else if (depth == 3 && font != null)
                            {
                                if (name == "b") font.Bold = Flag(r);
                                else if (name == "i") font.Italic = Flag(r);
                                else if (name == "strike") font.Strike = Flag(r);
                                else if (name == "u") { var v = r.GetAttribute("val"); font.Underline = v == null || v != "none"; }
                                else if (name == "sz" && double.TryParse(r.GetAttribute("val"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sz)) font.Size = sz;
                                else if (name == "name") font.Name = r.GetAttribute("val") ?? font.Name;
                                else if (name == "color") font.Color = ReadColor(r);
                            }
                            break;
                        case "fills":
                            if (depth == 2 && name == "fill") { fills.Add(null); solid = false; }
                            else if (depth == 3 && name == "patternFill") solid = r.GetAttribute("patternType") == "solid";
                            else if (depth == 4 && name == "fgColor" && solid && fills.Count > 0) fills[fills.Count - 1] = ReadColor(r);
                            break;
                        case "borders":
                            if (depth == 2 && name == "border") { border = new BorderInfo(); borders.Add(border); side = -1; }
                            else if (depth == 3 && border != null)
                            {
                                side = name == "left" || name == "start" ? 0 : name == "top" ? 1 : name == "right" || name == "end" ? 2 : name == "bottom" ? 3 : -1;
                                if (side >= 0) border.Line[side] = MapBorder(r.GetAttribute("style"));
                            }
                            else if (depth == 4 && name == "color" && border != null && side >= 0) border.Color[side] = ReadColor(r);
                            break;
                        case "cellXfs":
                            if (depth == 2 && name == "xf")
                            {
                                var xf = new XfInfo();
                                xf.FontId = IntAttr(r, "fontId");
                                xf.FillId = IntAttr(r, "fillId");
                                xf.BorderId = IntAttr(r, "borderId");
                                xfs.Add(xf);
                            }
                            else if (depth == 3 && name == "alignment" && xfs.Count > 0)
                            {
                                var xf = xfs[xfs.Count - 1];
                                xf.H = MapH(r.GetAttribute("horizontal"));
                                xf.V = MapV(r.GetAttribute("vertical"));
                                var w = r.GetAttribute("wrapText");
                                xf.Wrap = w == "1" || w == "true";
                            }
                            break;
                        case "colors":
                            if (depth == 3 && name == "rgbColor")
                            {
                                var v = r.GetAttribute("rgb");
                                if (v != null && colorIdx < indexed.Length)
                                    indexed[colorIdx] = v.Length == 8 ? v.Substring(2).ToUpperInvariant() : v.ToUpperInvariant();
                                colorIdx++;
                            }
                            break;
                    }
                }
            }

            foreach (var f in fonts) st.Fonts.Add(f);
            foreach (var f in fonts) st.FontColors.Add(f.Color != null && !f.Color.Auto ? ResolveColor(f.Color, theme, indexed) : null);
            foreach (var f in fills) st.Fills.Add(ResolveColor(f, theme, indexed));
            foreach (var b in borders)
            {
                var arr = new (BorderLine Line, string? Color)[4];
                for (int i = 0; i < 4; i++)
                    arr[i] = (b.Line[i], b.Line[i] == BorderLine.None || (b.Color[i]?.Auto ?? false) ? null : ResolveColor(b.Color[i], theme, indexed));
                st.Borders.Add(arr);
            }
            if (xfs.Count == 0) xfs.Add(new XfInfo());
            foreach (var xf in xfs)
            {
                var fill = xf.FillId >= 0 && xf.FillId < st.Fills.Count ? st.Fills[xf.FillId] : null;
                bool anyBorder = false;
                if (xf.BorderId >= 0 && xf.BorderId < st.Borders.Count)
                    foreach (var b in st.Borders[xf.BorderId]) if (b.Line != BorderLine.None) anyBorder = true;
                xf.HasFormat = fill != null || anyBorder;
                st.Xfs.Add(xf);
            }
            return st;
        }

        private static int IntAttr(XmlReader r, string name) =>
            int.TryParse(r.GetAttribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

        private static StyledCell MakeCell(Styles st, int xfIndex, string? text, bool isNumber)
        {
            var c = new StyledCell { Text = text, IsNumber = isNumber };
            if (xfIndex < 0 || xfIndex >= st.Xfs.Count) xfIndex = 0;
            var xf = st.Xfs[xfIndex];
            if (xf.FontId >= 0 && xf.FontId < st.Fonts.Count)
            {
                var f = st.Fonts[xf.FontId];
                c.Bold = f.Bold; c.Italic = f.Italic; c.Underline = f.Underline; c.Strike = f.Strike;
                c.FontName = f.Name; c.FontSize = f.Size; c.FontColor = st.FontColors[xf.FontId];
            }
            if (xf.FillId >= 0 && xf.FillId < st.Fills.Count) c.Fill = st.Fills[xf.FillId];
            c.HAlign = xf.H; c.VAlign = xf.V; c.Wrap = xf.Wrap;
            if (xf.BorderId >= 0 && xf.BorderId < st.Borders.Count)
            {
                var b = st.Borders[xf.BorderId];
                c.Left.Line = b[0].Line; c.Left.Color = b[0].Color;
                c.Top.Line = b[1].Line; c.Top.Color = b[1].Color;
                c.Right.Line = b[2].Line; c.Right.Color = b[2].Color;
                c.Bottom.Line = b[3].Line; c.Bottom.Color = b[3].Color;
            }
            return c;
        }

        // ---------------------------------------------------------------- sheets

        private static double? DoubleAttr(XmlReader r, string name) =>
            double.TryParse(r.GetAttribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;

        private static void ReadSheet(ZipArchiveEntry entry, StyledSheet sheet, List<string> strings, Styles st)
        {
            using var s = entry.Open();
            using var r = XmlReader.Create(s, XlsxReader.Settings());
            int rowIndex = -1;
            int nextColumn = 0;

            while (r.Read())
            {
                if (r.NodeType != XmlNodeType.Element) continue;
                switch (r.LocalName)
                {
                    case "sheetFormatPr":
                        {
                            var dcw = DoubleAttr(r, "defaultColWidth");
                            var bcw = DoubleAttr(r, "baseColWidth");
                            if (dcw.HasValue && dcw.Value > 0) sheet.DefaultColumnWidth = dcw.Value;
                            else if (bcw.HasValue)
                                sheet.DefaultColumnWidth = Math.Floor(((bcw.Value * 7 + 5) / 7) * 256) / 256;
                            var drh = DoubleAttr(r, "defaultRowHeight");
                            if (drh.HasValue && drh.Value > 0) sheet.DefaultRowHeight = drh.Value;
                            break;
                        }
                    case "col":
                        {
                            int min = IntAttr(r, "min"), max = IntAttr(r, "max");
                            if (min < 1) break;
                            if (max < min) max = min;
                            if (max > 16384) max = 16384;
                            var w = DoubleAttr(r, "width");
                            var hid = r.GetAttribute("hidden");
                            bool hidden = hid == "1" || hid == "true";
                            for (int c = min; c <= max; c++)
                            {
                                if (w.HasValue) sheet.ColumnWidths[c - 1] = w.Value;
                                if (hidden) sheet.HiddenColumns.Add(c - 1);
                            }
                            break;
                        }
                    case "mergeCell":
                        {
                            var rf = r.GetAttribute("ref");
                            if (CellRange.TryParse(rf, out var mr, out _) && (mr.Rows > 1 || mr.Columns > 1)) sheet.Merges.Add(mr);
                            break;
                        }
                    case "row":
                        {
                            var rAttr = r.GetAttribute("r");
                            rowIndex = rAttr != null && int.TryParse(rAttr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rr) ? rr - 1 : rowIndex + 1;
                            nextColumn = 0;
                            var ht = DoubleAttr(r, "ht");
                            if (ht.HasValue) sheet.RowHeights[rowIndex] = ht.Value;
                            var hid = r.GetAttribute("hidden");
                            if (hid == "1" || hid == "true") sheet.HiddenRows.Add(rowIndex);
                            break;
                        }
                    case "c":
                        {
                            var refAttr = r.GetAttribute("r");
                            int col = refAttr != null ? XlsxReader.ColumnIndex(refAttr) : nextColumn;
                            if (col < 0) col = nextColumn;
                            nextColumn = col + 1;
                            var type = r.GetAttribute("t");
                            int xfIndex = IntAttr(r, "s");

                            string? value = null;
                            if (!r.IsEmptyElement)
                            {
                                int depth = r.Depth;
                                string? raw = null;
                                StringBuilder? inline = null;
                                r.Read();
                                while (!r.EOF && !(r.NodeType == XmlNodeType.EndElement && r.Depth == depth))
                                {
                                    if (r.NodeType == XmlNodeType.Element && !r.IsEmptyElement)
                                    {
                                        if (r.LocalName == "v") { raw = r.ReadElementContentAsString(); continue; }
                                        if (r.LocalName == "t") { (inline ??= new StringBuilder()).Append(r.ReadElementContentAsString()); continue; }
                                    }
                                    r.Read();
                                }
                                value = XlsxReader.Interpret(type, raw, inline?.ToString(), strings);
                            }
                            if (value != null && value.Length == 0) value = null;

                            int xi = xfIndex >= 0 && xfIndex < st.Xfs.Count ? xfIndex : 0;
                            if (value != null || st.Xfs[xi].HasFormat)
                            {
                                bool isNumber = value != null && (type == null || type == "n");
                                sheet.Cells[((long)rowIndex << 20) | (uint)col] = MakeCell(st, xi, value, isNumber);
                            }
                            break;
                        }
                }
            }
        }

        // ---------------------------------------------------------------- defined names

        private static List<string> SplitAreas(string text)
        {
            var parts = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            foreach (var ch in text)
            {
                if (ch == '\'') quoted = !quoted;
                if (ch == ',' && !quoted) { parts.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(ch);
            }
            parts.Add(sb.ToString());
            return parts;
        }

        private static void ReadDefinedNames(ZipArchive zip, StyledWorkbook wb)
        {
            var entry = zip.GetEntry("xl/workbook.xml");
            if (entry == null) return;
            var global = new List<(string Name, string Text)>();
            var local = new List<(string Name, string Text)>();
            using (var s = entry.Open())
            using (var r = XmlReader.Create(s, XlsxReader.Settings()))
            {
                r.Read();
                while (!r.EOF)
                {
                    if (r.NodeType == XmlNodeType.Element && r.LocalName == "definedName" && !r.IsEmptyElement)
                    {
                        var name = r.GetAttribute("name");
                        var lid = r.GetAttribute("localSheetId");
                        var text = r.ReadElementContentAsString();
                        if (name == null) continue;
                        if (name.StartsWith("_xlnm.", StringComparison.OrdinalIgnoreCase))
                        {
                            if (string.Equals(name, "_xlnm.Print_Area", StringComparison.OrdinalIgnoreCase)
                                && int.TryParse(lid, NumberStyles.Integer, CultureInfo.InvariantCulture, out var idx)
                                && idx >= 0 && idx < wb.Sheets.Count)
                            {
                                var areas = SplitAreas(text);
                                if (areas.Count > 0 && CellRange.TryParse(areas[0], out var pa, out _)) wb.Sheets[idx].PrintArea = pa;
                            }
                            continue;
                        }
                        (lid == null ? global : local).Add((name, text));
                        continue;
                    }
                    r.Read();
                }
            }

            foreach (var list in new[] { global, local })
                foreach (var (name, text) in list)
                {
                    if (wb.Names.ContainsKey(name)) continue;
                    var areas = SplitAreas(text);
                    if (areas.Count != 1) continue;
                    if (!CellRange.TryParse(areas[0], out var range, out var sheetName) || sheetName == null) continue;
                    var sheet = wb.Sheet(sheetName);
                    wb.Names[name] = (sheet?.Name ?? sheetName, range);
                }
        }
    }
}
