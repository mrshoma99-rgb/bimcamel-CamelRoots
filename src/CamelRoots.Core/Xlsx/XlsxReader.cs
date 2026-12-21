using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace CamelRoots.Core.Xlsx
{
    /// <summary>One worksheet's cell text, dense by row and column.</summary>
    public sealed class XlsxSheetData
    {
        public XlsxSheetData(string name, List<string?[]> rows)
        {
            Name = name;
            Rows = rows;
        }

        public string Name { get; }

        /// <summary>Rows in sheet order. A missing row is an empty array; a missing cell is null.</summary>
        public List<string?[]> Rows { get; }

        public string? this[int row, int column] =>
            row >= 0 && row < Rows.Count && column >= 0 && column < Rows[row].Length ? Rows[row][column] : null;
    }

    /// <summary>
    /// Reads cell text out of an .xlsx workbook with no dependency beyond the framework.
    ///
    /// Values come back as text, the way the cell holds them: shared and inline strings verbatim,
    /// numbers normalised to the shortest round-trip form ("0.3" rather than
    /// "0.29999999999999999", which is how Excel stores it), booleans as TRUE/FALSE. Cached
    /// formula results are read; formulas themselves are not evaluated.
    /// </summary>
    public static class XlsxReader
    {
        private const string MainNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private const string OfficeRelNs = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string StrictMainNs = "http://purl.oclc.org/ooxml/spreadsheetml/main";

        /// <summary>The worksheet names, in workbook order.</summary>
        public static List<string> SheetNames(Stream input)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            var names = new List<string>();
            foreach (var s in Sheets(zip)) names.Add(s.Name);
            return names;
        }

        /// <summary>Read every worksheet.</summary>
        public static List<XlsxSheetData> ReadAll(Stream input)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            var strings = SharedStrings(zip);
            var result = new List<XlsxSheetData>();
            foreach (var s in Sheets(zip))
            {
                var entry = zip.GetEntry(s.Path);
                result.Add(new XlsxSheetData(s.Name, entry == null ? new List<string?[]>() : ReadSheet(entry, strings)));
            }
            return result;
        }

        /// <summary>Read one worksheet by name (case-insensitive), or the first sheet when name is null.</summary>
        public static XlsxSheetData? Read(Stream input, string? sheetName = null)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
            foreach (var s in Sheets(zip))
            {
                if (sheetName != null && !string.Equals(s.Name, sheetName, StringComparison.OrdinalIgnoreCase)) continue;
                var entry = zip.GetEntry(s.Path);
                var strings = SharedStrings(zip);
                return new XlsxSheetData(s.Name, entry == null ? new List<string?[]>() : ReadSheet(entry, strings));
            }
            return null;
        }

        public static List<XlsxSheetData> ReadAllFile(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            return ReadAll(fs);
        }

        internal struct SheetRef
        {
            public string Name;
            public string Path;
        }

        internal static List<SheetRef> Sheets(ZipArchive zip)
        {
            var rels = new Dictionary<string, string>(StringComparer.Ordinal);
            var relsEntry = zip.GetEntry("xl/_rels/workbook.xml.rels");
            if (relsEntry != null)
            {
                using var s = relsEntry.Open();
                using var r = XmlReader.Create(s, Settings());
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element || r.LocalName != "Relationship") continue;
                    var id = r.GetAttribute("Id");
                    var target = r.GetAttribute("Target");
                    if (id == null || target == null) continue;
                    target = target.Replace('\\', '/');
                    rels[id] = target.StartsWith("/", StringComparison.Ordinal) ? target.TrimStart('/') : "xl/" + target;
                }
            }

            var result = new List<SheetRef>();
            var wb = zip.GetEntry("xl/workbook.xml") ?? throw new InvalidDataException("This file is not an Excel workbook (xl/workbook.xml is missing).");
            using (var s = wb.Open())
            using (var r = XmlReader.Create(s, Settings()))
            {
                int n = 0;
                while (r.Read())
                {
                    if (r.NodeType != XmlNodeType.Element || r.LocalName != "sheet") continue;
                    n++;
                    var name = r.GetAttribute("name") ?? ("Sheet" + n);
                    var rid = r.GetAttribute("id", OfficeRelNs) ?? r.GetAttribute("r:id");
                    if (rid == null)
                    {
                        // Strict OOXML uses a different relationships namespace.
                        for (int a = 0; a < r.AttributeCount; a++)
                        {
                            r.MoveToAttribute(a);
                            if (r.LocalName == "id") rid = r.Value;
                        }
                        r.MoveToElement();
                    }
                    string? path = null;
                    if (rid != null) rels.TryGetValue(rid, out path);
                    result.Add(new SheetRef { Name = name, Path = Normalise(path ?? ("xl/worksheets/sheet" + n + ".xml")) });
                }
            }
            return result;
        }

        internal static string Normalise(string path)
        {
            var parts = new List<string>();
            foreach (var p in path.Split('/'))
            {
                if (p == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
                else if (p.Length > 0 && p != ".") parts.Add(p);
            }
            return string.Join("/", parts);
        }

        internal static List<string> SharedStrings(ZipArchive zip)
        {
            var list = new List<string>();
            var entry = zip.GetEntry("xl/sharedStrings.xml");
            if (entry == null) return list;

            using var s = entry.Open();
            using var r = XmlReader.Create(s, Settings());
            var sb = new StringBuilder();
            bool inSi = false;
            int phoneticDepth = -1;

            r.Read();
            while (!r.EOF)
            {
                if (r.NodeType == XmlNodeType.Element)
                {
                    if (r.LocalName == "si") { inSi = true; sb.Clear(); if (r.IsEmptyElement) { list.Add(string.Empty); inSi = false; } }
                    else if (r.LocalName == "rPh") { if (!r.IsEmptyElement) phoneticDepth = r.Depth; }
                    else if (r.LocalName == "t" && inSi && phoneticDepth < 0 && !r.IsEmptyElement)
                    {
                        // ReadElementContentAsString leaves the reader on the next node already.
                        sb.Append(r.ReadElementContentAsString());
                        continue;
                    }
                }
                else if (r.NodeType == XmlNodeType.EndElement)
                {
                    if (r.LocalName == "rPh" && r.Depth == phoneticDepth) phoneticDepth = -1;
                    else if (r.LocalName == "si" && inSi) { list.Add(sb.ToString()); inSi = false; }
                }
                r.Read();
            }
            return list;
        }

        private static List<string?[]> ReadSheet(ZipArchiveEntry entry, List<string> strings)
        {
            var rows = new List<string?[]>();
            using var s = entry.Open();
            using var r = XmlReader.Create(s, Settings());

            var current = new List<string?>();
            int rowIndex = -1;
            int nextColumn = 0;

            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.Element && r.LocalName == "row")
                {
                    var rAttr = r.GetAttribute("r");
                    int target = rAttr != null && int.TryParse(rAttr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rr) ? rr - 1 : rowIndex + 1;
                    while (rows.Count < target) rows.Add(new string?[0]);
                    rowIndex = target;
                    current.Clear();
                    nextColumn = 0;

                    if (r.IsEmptyElement) rows.Add(new string?[0]);
                }
                else if (r.NodeType == XmlNodeType.EndElement && r.LocalName == "row")
                {
                    int last = current.Count - 1;
                    while (last >= 0 && current[last] == null) last--;
                    var arr = new string?[last + 1];
                    for (int i = 0; i <= last; i++) arr[i] = current[i];
                    rows.Add(arr);
                }
                else if (r.NodeType == XmlNodeType.Element && r.LocalName == "c")
                {
                    var refAttr = r.GetAttribute("r");
                    int col = refAttr != null ? ColumnIndex(refAttr) : nextColumn;
                    if (col < 0) col = nextColumn;
                    nextColumn = col + 1;
                    var type = r.GetAttribute("t");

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
                        value = Interpret(type, raw, inline?.ToString(), strings);
                    }

                    while (current.Count <= col) current.Add(null);
                    current[col] = value;
                }
            }
            return rows;
        }

        internal static string? Interpret(string? type, string? raw, string? inline, List<string> strings)
        {
            switch (type)
            {
                case "s":
                    return raw != null && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) && i >= 0 && i < strings.Count ? strings[i] : null;
                case "inlineStr":
                    return inline ?? raw;
                case "str":
                case "e":
                    return raw;
                case "b":
                    return raw == "1" ? "TRUE" : raw == "0" ? "FALSE" : raw;
                default:
                    if (raw == null) return inline;
                    if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                        return FormatNumber(d);
                    return raw;
            }
        }

        /// <summary>
        /// The shortest text that is the same number to 15 significant digits, which is the
        /// precision Excel itself displays and edits at.
        /// </summary>
        public static string FormatNumber(double d)
        {
            var g = d.ToString("G15", CultureInfo.InvariantCulture);
            if (g.IndexOf('E') >= 0 && Math.Abs(d) >= 1e-6 && Math.Abs(d) < 1e15)
                g = d.ToString("0.###############", CultureInfo.InvariantCulture);
            return g;
        }

        /// <summary>Zero-based column index from a reference like "AB12". -1 when there are no letters.</summary>
        public static int ColumnIndex(string cellRef)
        {
            int col = 0, i = 0;
            for (; i < cellRef.Length; i++)
            {
                char c = cellRef[i];
                if (c >= 'A' && c <= 'Z') col = col * 26 + (c - 'A' + 1);
                else if (c >= 'a' && c <= 'z') col = col * 26 + (c - 'a' + 1);
                else break;
            }
            return i == 0 ? -1 : col - 1;
        }

        internal static XmlReaderSettings Settings() => new XmlReaderSettings
        {
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = false,
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
    }
}
