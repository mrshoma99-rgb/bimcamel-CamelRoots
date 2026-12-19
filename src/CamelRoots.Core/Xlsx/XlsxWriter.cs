using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace CamelRoots.Core.Xlsx
{
    /// <summary>The fixed set of cell looks a CamelRoots workbook uses.</summary>
    public enum CellStyle
    {
        Default = 0,
        /// <summary>A header cell with no meaning attached: bold on the brand blue.</summary>
        Header = 1,
        /// <summary>An instance parameter: editable, one value per element.</summary>
        Instance = 2,
        /// <summary>A type parameter: editable, shared by every element of the type.</summary>
        Type = 3,
        /// <summary>Read-only: edits here are ignored on import.</summary>
        ReadOnly = 4,
        /// <summary>The element has no such parameter.</summary>
        Missing = 5,
        /// <summary>The identity columns (element id and similar). Never edit.</summary>
        Identity = 6,
        /// <summary>Bold body text.</summary>
        Bold = 7,
        /// <summary>A header for an instance column.</summary>
        HeaderInstance = 8,
        /// <summary>A header for a type column.</summary>
        HeaderType = 9,
        /// <summary>A header for a read-only column.</summary>
        HeaderReadOnly = 10,
        /// <summary>Wrapped body text, for instructions.</summary>
        Wrap = 11,
    }

    /// <summary>One cell to write: either text or a number, with a style.</summary>
    public readonly struct XlsxCell
    {
        public XlsxCell(string? text, CellStyle style = CellStyle.Default)
        {
            Text = text;
            Number = null;
            Style = style;
        }

        public XlsxCell(double number, CellStyle style = CellStyle.Default)
        {
            Text = null;
            Number = number;
            Style = style;
        }

        public string? Text { get; }
        public double? Number { get; }
        public CellStyle Style { get; }

        public static implicit operator XlsxCell(string? text) => new XlsxCell(text);
    }

    /// <summary>Layout options for one worksheet.</summary>
    public sealed class SheetOptions
    {
        /// <summary>Rows frozen at the top (usually the header).</summary>
        public int FreezeRows { get; set; }
        /// <summary>Columns frozen at the left (usually the identity columns).</summary>
        public int FreezeColumns { get; set; }
        /// <summary>Column widths in Excel character units; missing entries use the default.</summary>
        public IReadOnlyList<double>? ColumnWidths { get; set; }
        /// <summary>Put an auto-filter on the first row across this many columns (0 = none).</summary>
        public int AutoFilterColumns { get; set; }
        /// <summary>Hide the sheet tab (it can still be unhidden in Excel).</summary>
        public bool Hidden { get; set; }
    }

    /// <summary>
    /// A streaming writer for Office Open XML workbooks (.xlsx), with no dependency beyond the
    /// framework.
    ///
    /// Rows are written straight into the zip entry as they arrive, so memory stays flat however
    /// many elements are exported; only the shared-string table is held, and it is what keeps a
    /// column of repeated category or family names small. Sheets are written one at a time:
    /// call <see cref="BeginSheet"/>, any number of <see cref="WriteRow"/>, then the next
    /// <see cref="BeginSheet"/> or <see cref="Dispose"/>.
    /// </summary>
    public sealed class XlsxWriter : IDisposable
    {
        private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string RelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        private readonly ZipArchive _zip;
        private readonly List<string> _sheetNames = new List<string>();
        private readonly List<bool> _sheetHidden = new List<bool>();
        private readonly Dictionary<string, int> _stringIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<string> _strings = new List<string>();
        private int _stringRefs;

        private XmlWriter? _sheet;
        private Stream? _sheetStream;
        private SheetOptions? _sheetOptions;
        private int _row;
        private int _maxColumns;
        private bool _disposed;

        public XlsxWriter(Stream output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            _zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: Encoding.UTF8);
        }

        /// <summary>Write a whole workbook to a file in one call.</summary>
        public static void WriteFile(string path, Action<XlsxWriter> build)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir!);
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
            using var w = new XlsxWriter(fs);
            build(w);
        }

        /// <summary>Start a new worksheet. Ends the current one, if any.</summary>
        public void BeginSheet(string name, SheetOptions? options = null)
        {
            ThrowIfDisposed();
            EndSheet();

            var clean = SheetName(name, _sheetNames);
            _sheetNames.Add(clean);
            _sheetOptions = options ?? new SheetOptions();
            _sheetHidden.Add(_sheetOptions.Hidden);
            _row = 0;
            _maxColumns = 0;

            var entry = _zip.CreateEntry("xl/worksheets/sheet" + _sheetNames.Count + ".xml", CompressionLevel.Fastest);
            _sheetStream = entry.Open();
            _sheet = XmlWriter.Create(_sheetStream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });

            var w = _sheet;
            w.WriteStartDocument(true);
            w.WriteStartElement("worksheet", MainNs);
            w.WriteAttributeString("xmlns", "r", null, RelNs);

            var o = _sheetOptions;
            if (o.FreezeRows > 0 || o.FreezeColumns > 0)
            {
                w.WriteStartElement("sheetViews", MainNs);
                w.WriteStartElement("sheetView", MainNs);
                w.WriteAttributeString("workbookViewId", "0");
                w.WriteStartElement("pane", MainNs);
                if (o.FreezeColumns > 0) w.WriteAttributeString("xSplit", o.FreezeColumns.ToString(CultureInfo.InvariantCulture));
                if (o.FreezeRows > 0) w.WriteAttributeString("ySplit", o.FreezeRows.ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("topLeftCell", CellRef(o.FreezeColumns, o.FreezeRows));
                w.WriteAttributeString("activePane", o.FreezeRows > 0 && o.FreezeColumns > 0 ? "bottomRight" : o.FreezeRows > 0 ? "bottomLeft" : "topRight");
                w.WriteAttributeString("state", "frozen");
                w.WriteEndElement();
                w.WriteEndElement();
                w.WriteEndElement();
            }

            if (o.ColumnWidths != null && o.ColumnWidths.Count > 0)
            {
                w.WriteStartElement("cols", MainNs);
                for (int c = 0; c < o.ColumnWidths.Count; c++)
                {
                    var width = o.ColumnWidths[c];
                    if (width <= 0) continue;
                    w.WriteStartElement("col", MainNs);
                    w.WriteAttributeString("min", (c + 1).ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("max", (c + 1).ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("width", width.ToString("0.##", CultureInfo.InvariantCulture));
                    w.WriteAttributeString("customWidth", "1");
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }

            w.WriteStartElement("sheetData", MainNs);
        }

        /// <summary>Append one row to the current sheet. Null text writes an empty, styled cell.</summary>
        public void WriteRow(IReadOnlyList<XlsxCell> cells)
        {
            ThrowIfDisposed();
            var w = _sheet ?? throw new InvalidOperationException("Call BeginSheet before WriteRow.");

            w.WriteStartElement("row", MainNs);
            w.WriteAttributeString("r", (_row + 1).ToString(CultureInfo.InvariantCulture));

            for (int c = 0; c < cells.Count; c++)
            {
                var cell = cells[c];
                bool hasValue = cell.Number.HasValue || !string.IsNullOrEmpty(cell.Text);
                if (!hasValue && cell.Style == CellStyle.Default) continue;

                w.WriteStartElement("c", MainNs);
                w.WriteAttributeString("r", CellRef(c, _row));
                if (cell.Style != CellStyle.Default)
                    w.WriteAttributeString("s", ((int)cell.Style).ToString(CultureInfo.InvariantCulture));

                if (cell.Number.HasValue)
                {
                    var n = cell.Number.Value;
                    if (double.IsNaN(n) || double.IsInfinity(n))
                    {
                        w.WriteAttributeString("t", "s");
                        w.WriteElementString("v", MainNs, StringRef(n.ToString(CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        w.WriteElementString("v", MainNs, n.ToString("R", CultureInfo.InvariantCulture));
                    }
                }
                else if (!string.IsNullOrEmpty(cell.Text))
                {
                    w.WriteAttributeString("t", "s");
                    w.WriteElementString("v", MainNs, StringRef(cell.Text!).ToString(CultureInfo.InvariantCulture));
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();
            if (cells.Count > _maxColumns) _maxColumns = cells.Count;
            _row++;
        }

        private void EndSheet()
        {
            if (_sheet == null) return;

            var w = _sheet;
            w.WriteEndElement(); // sheetData

            var o = _sheetOptions!;
            if (o.AutoFilterColumns > 0 && _row > 0)
            {
                w.WriteStartElement("autoFilter", MainNs);
                w.WriteAttributeString("ref", "A1:" + CellRef(o.AutoFilterColumns - 1, Math.Max(0, _row - 1)));
                w.WriteEndElement();
            }

            w.WriteEndElement(); // worksheet
            w.WriteEndDocument();
            w.Flush();
            w.Dispose();
            _sheetStream!.Dispose();
            _sheet = null;
            _sheetStream = null;
        }

        private int StringRef(string text)
        {
            _stringRefs++;
            if (_stringIndex.TryGetValue(text, out var at)) return at;
            at = _strings.Count;
            _strings.Add(text);
            _stringIndex[text] = at;
            return at;
        }

        public void Dispose()
        {
            if (_disposed) return;
            if (_sheetNames.Count == 0) BeginSheet("Sheet1");
            EndSheet();

            WriteEntry("[Content_Types].xml", w =>
            {
                const string ct = "http://schemas.openxmlformats.org/package/2006/content-types";
                w.WriteStartElement("Types", ct);
                Default(w, ct, "rels", "application/vnd.openxmlformats-package.relationships+xml");
                Default(w, ct, "xml", "application/xml");
                Override(w, ct, "/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
                Override(w, ct, "/xl/styles.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
                Override(w, ct, "/xl/sharedStrings.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml");
                for (int i = 1; i <= _sheetNames.Count; i++)
                    Override(w, ct, "/xl/worksheets/sheet" + i + ".xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");
                w.WriteEndElement();
            });

            WriteEntry("_rels/.rels", w =>
            {
                const string pr = "http://schemas.openxmlformats.org/package/2006/relationships";
                w.WriteStartElement("Relationships", pr);
                Rel(w, pr, "rId1", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "xl/workbook.xml");
                w.WriteEndElement();
            });

            WriteEntry("xl/_rels/workbook.xml.rels", w =>
            {
                const string pr = "http://schemas.openxmlformats.org/package/2006/relationships";
                w.WriteStartElement("Relationships", pr);
                for (int i = 1; i <= _sheetNames.Count; i++)
                    Rel(w, pr, "rId" + i, RelNs + "/worksheet", "worksheets/sheet" + i + ".xml");
                Rel(w, pr, "rId" + (_sheetNames.Count + 1), RelNs + "/styles", "styles.xml");
                Rel(w, pr, "rId" + (_sheetNames.Count + 2), RelNs + "/sharedStrings", "sharedStrings.xml");
                w.WriteEndElement();
            });

            WriteEntry("xl/workbook.xml", w =>
            {
                w.WriteStartElement("workbook", MainNs);
                w.WriteAttributeString("xmlns", "r", null, RelNs);
                w.WriteStartElement("sheets", MainNs);
                for (int i = 0; i < _sheetNames.Count; i++)
                {
                    w.WriteStartElement("sheet", MainNs);
                    w.WriteAttributeString("name", _sheetNames[i]);
                    w.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
                    if (_sheetHidden[i]) w.WriteAttributeString("state", "hidden");
                    w.WriteAttributeString("id", RelNs, "rId" + (i + 1));
                    w.WriteEndElement();
                }
                w.WriteEndElement();
                w.WriteEndElement();
            });

            WriteEntry("xl/styles.xml", WriteStyles);

            WriteEntry("xl/sharedStrings.xml", w =>
            {
                w.WriteStartElement("sst", MainNs);
                w.WriteAttributeString("count", _stringRefs.ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("uniqueCount", _strings.Count.ToString(CultureInfo.InvariantCulture));
                foreach (var s in _strings)
                {
                    w.WriteStartElement("si", MainNs);
                    w.WriteStartElement("t", MainNs);
                    if (s.Length > 0 && (char.IsWhiteSpace(s[0]) || char.IsWhiteSpace(s[s.Length - 1])))
                        w.WriteAttributeString("xml", "space", null, "preserve");
                    w.WriteString(XmlSafe(s));
                    w.WriteEndElement();
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            });

            _zip.Dispose();
            _disposed = true;
        }

        // Fills: 0 none, 1 gray125 (both required by Excel), then ours.
        // Index order here must match the CellStyle enum through the cellXfs list below.
        private static void WriteStyles(XmlWriter w)
        {
            w.WriteStartElement("styleSheet", MainNs);

            w.WriteStartElement("fonts", MainNs);
            w.WriteAttributeString("count", "3");
            Font(w, bold: false, color: null);
            Font(w, bold: true, color: null);
            Font(w, bold: true, color: "FFFFFFFF");
            w.WriteEndElement();

            var fills = new[] { "FF0070C0", "FFE4F6EC", "FFFFF7E6", "FFFDECEC", "FFD8DDE3", "FFEAEDF1", "FF1A8F4C", "FFB8860B", "FFB3261E" };
            w.WriteStartElement("fills", MainNs);
            w.WriteAttributeString("count", (fills.Length + 2).ToString(CultureInfo.InvariantCulture));
            w.WriteStartElement("fill", MainNs); w.WriteStartElement("patternFill", MainNs); w.WriteAttributeString("patternType", "none"); w.WriteEndElement(); w.WriteEndElement();
            w.WriteStartElement("fill", MainNs); w.WriteStartElement("patternFill", MainNs); w.WriteAttributeString("patternType", "gray125"); w.WriteEndElement(); w.WriteEndElement();
            foreach (var argb in fills)
            {
                w.WriteStartElement("fill", MainNs);
                w.WriteStartElement("patternFill", MainNs);
                w.WriteAttributeString("patternType", "solid");
                w.WriteStartElement("fgColor", MainNs); w.WriteAttributeString("rgb", argb); w.WriteEndElement();
                w.WriteStartElement("bgColor", MainNs); w.WriteAttributeString("indexed", "64"); w.WriteEndElement();
                w.WriteEndElement();
                w.WriteEndElement();
            }
            w.WriteEndElement();

            w.WriteStartElement("borders", MainNs);
            w.WriteAttributeString("count", "2");
            w.WriteStartElement("border", MainNs); w.WriteEndElement();
            w.WriteStartElement("border", MainNs);
            foreach (var side in new[] { "left", "right", "top", "bottom" })
            {
                w.WriteStartElement(side, MainNs);
                w.WriteAttributeString("style", "thin");
                w.WriteStartElement("color", MainNs); w.WriteAttributeString("rgb", "FFCDD3DA"); w.WriteEndElement();
                w.WriteEndElement();
            }
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteStartElement("cellStyleXfs", MainNs);
            w.WriteAttributeString("count", "1");
            Xf(w, 0, 0, 0, false, false);
            w.WriteEndElement();

            // (font, fill, border, wrap) in CellStyle order.
            var xfs = new (int Font, int Fill, int Border, bool Wrap)[]
            {
                (0, 0, 0, false), // Default
                (2, 2, 1, false), // Header
                (0, 3, 1, false), // Instance
                (0, 4, 1, false), // Type
                (0, 5, 1, false), // ReadOnly
                (0, 6, 1, false), // Missing
                (0, 7, 1, false), // Identity
                (1, 0, 0, false), // Bold
                (2, 8, 1, false), // HeaderInstance
                (2, 9, 1, false), // HeaderType
                (2, 10, 1, false), // HeaderReadOnly
                (0, 0, 0, true),  // Wrap
            };
            w.WriteStartElement("cellXfs", MainNs);
            w.WriteAttributeString("count", xfs.Length.ToString(CultureInfo.InvariantCulture));
            foreach (var x in xfs) Xf(w, x.Font, x.Fill, x.Border, x.Wrap, true);
            w.WriteEndElement();

            w.WriteStartElement("cellStyles", MainNs);
            w.WriteAttributeString("count", "1");
            w.WriteStartElement("cellStyle", MainNs);
            w.WriteAttributeString("name", "Normal");
            w.WriteAttributeString("xfId", "0");
            w.WriteAttributeString("builtinId", "0");
            w.WriteEndElement();
            w.WriteEndElement();

            w.WriteEndElement();
        }

        private static void Font(XmlWriter w, bool bold, string? color)
        {
            w.WriteStartElement("font", MainNs);
            if (bold) { w.WriteStartElement("b", MainNs); w.WriteEndElement(); }
            w.WriteStartElement("sz", MainNs); w.WriteAttributeString("val", "11"); w.WriteEndElement();
            if (color != null) { w.WriteStartElement("color", MainNs); w.WriteAttributeString("rgb", color); w.WriteEndElement(); }
            w.WriteStartElement("name", MainNs); w.WriteAttributeString("val", "Calibri"); w.WriteEndElement();
            w.WriteEndElement();
        }

        private static void Xf(XmlWriter w, int font, int fill, int border, bool wrap, bool isCellXf)
        {
            w.WriteStartElement("xf", MainNs);
            w.WriteAttributeString("numFmtId", "0");
            w.WriteAttributeString("fontId", font.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("fillId", fill.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("borderId", border.ToString(CultureInfo.InvariantCulture));
            if (isCellXf)
            {
                w.WriteAttributeString("xfId", "0");
                if (font != 0) w.WriteAttributeString("applyFont", "1");
                if (fill != 0) w.WriteAttributeString("applyFill", "1");
                if (border != 0) w.WriteAttributeString("applyBorder", "1");
            }
            if (wrap)
            {
                w.WriteAttributeString("applyAlignment", "1");
                w.WriteStartElement("alignment", MainNs);
                w.WriteAttributeString("wrapText", "1");
                w.WriteAttributeString("vertical", "top");
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }

        private void WriteEntry(string name, Action<XmlWriter> body)
        {
            var entry = _zip.CreateEntry(name, CompressionLevel.Fastest);
            using var s = entry.Open();
            using var w = XmlWriter.Create(s, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
            w.WriteStartDocument(true);
            body(w);
            w.WriteEndDocument();
        }

        private static void Default(XmlWriter w, string ns, string ext, string type)
        {
            w.WriteStartElement("Default", ns);
            w.WriteAttributeString("Extension", ext);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }

        private static void Override(XmlWriter w, string ns, string part, string type)
        {
            w.WriteStartElement("Override", ns);
            w.WriteAttributeString("PartName", part);
            w.WriteAttributeString("ContentType", type);
            w.WriteEndElement();
        }

        private static void Rel(XmlWriter w, string ns, string id, string type, string target)
        {
            w.WriteStartElement("Relationship", ns);
            w.WriteAttributeString("Id", id);
            w.WriteAttributeString("Type", type);
            w.WriteAttributeString("Target", target);
            w.WriteEndElement();
        }

        /// <summary>"A1"-style reference for a zero-based column and row.</summary>
        public static string CellRef(int column, int row) => ColumnName(column) + (row + 1).ToString(CultureInfo.InvariantCulture);

        /// <summary>Zero-based column index to letters: 0 = A, 25 = Z, 26 = AA.</summary>
        public static string ColumnName(int column)
        {
            if (column < 0) throw new ArgumentOutOfRangeException(nameof(column));
            var sb = new StringBuilder(3);
            int n = column + 1;
            while (n > 0)
            {
                int rem = (n - 1) % 26;
                sb.Insert(0, (char)('A' + rem));
                n = (n - 1) / 26;
            }
            return sb.ToString();
        }

        /// <summary>
        /// A legal, unique worksheet name: at most 31 characters, none of : \ / ? * [ ].
        /// </summary>
        public static string SheetName(string? name, ICollection<string> taken)
        {
            var sb = new StringBuilder();
            foreach (var ch in name ?? string.Empty)
                sb.Append(ch == ':' || ch == '\\' || ch == '/' || ch == '?' || ch == '*' || ch == '[' || ch == ']' ? '_' : ch);
            var s = sb.ToString().Trim().Trim('\'');
            if (s.Length == 0) s = "Sheet";
            if (s.Length > 31) s = s.Substring(0, 31);

            var candidate = s;
            int n = 2;
            while (ContainsIgnoreCase(taken, candidate))
            {
                var suffix = " (" + n++ + ")";
                candidate = (s.Length + suffix.Length > 31 ? s.Substring(0, 31 - suffix.Length) : s) + suffix;
            }
            return candidate;
        }

        private static bool ContainsIgnoreCase(ICollection<string> list, string value)
        {
            foreach (var s in list)
                if (string.Equals(s, value, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Drop characters XML 1.0 cannot carry (control characters other than tab/CR/LF).</summary>
        private static string XmlSafe(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (!XmlConvert.IsXmlChar(s[i]) && !(char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])))
                {
                    var sb = new StringBuilder(s.Length);
                    for (int k = 0; k < s.Length; k++)
                    {
                        if (char.IsHighSurrogate(s[k]) && k + 1 < s.Length && char.IsLowSurrogate(s[k + 1]))
                        {
                            sb.Append(s[k]).Append(s[k + 1]);
                            k++;
                        }
                        else if (XmlConvert.IsXmlChar(s[k])) sb.Append(s[k]);
                    }
                    return sb.ToString();
                }
                if (char.IsHighSurrogate(s[i])) i++;
            }
            return s;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(XlsxWriter));
        }
    }
}
