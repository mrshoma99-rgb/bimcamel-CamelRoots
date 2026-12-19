using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Data
{
    /// <summary>
    /// The round-trip workbook: parameter tables out to .xlsx and back.
    ///
    /// Layout:
    /// <list type="bullet">
    /// <item>"Read me" first: what the colours mean and what is written back.</item>
    /// <item>One sheet per table. Row 1 is the header; column A is the element id.</item>
    /// <item>A hidden "_camelroots" sheet recording each column's key and kind, so a header that
    /// is renamed in Excel, or columns that are reordered or deleted, still map back correctly.</item>
    /// </list>
    /// A workbook without the hidden sheet (data pasted into a new file) is still read: any sheet
    /// whose A1 says "Element Id" is a table, and its headers are matched to parameters by name.
    /// </summary>
    public static class TableWorkbook
    {
        public const string IdColumnKey = "@id";
        public const string IdHeader = "Element Id";
        public const string MetaSheet = "_camelroots";
        public const string ReadMeSheet = "Read me";
        private const string Format = "camelroots-datalink";
        private const string FormatVersion = "1";

        public static ParamColumn IdColumn() => new ParamColumn(IdColumnKey, IdHeader, ColumnKind.Identity, ValueKind.ElementId);

        public static void Write(Stream output, IReadOnlyList<ParamTable> tables)
        {
            using var w = new XlsxWriter(output);
            var taken = new List<string> { ReadMeSheet, MetaSheet };
            var sheetNames = new List<string>();
            foreach (var t in tables)
            {
                var name = XlsxWriter.SheetName(t.Name, taken);
                taken.Add(name);
                sheetNames.Add(name);
            }

            WriteReadMe(w, tables, sheetNames);

            for (int t = 0; t < tables.Count; t++)
            {
                var table = tables[t];
                EnsureIdColumn(table);
                table.MakeHeadersUnique();

                var widths = new double[table.Columns.Count];
                for (int c = 0; c < widths.Length; c++)
                    widths[c] = Math.Max(10, Math.Min(48, table.Columns[c].Name.Length + 4));

                int identityCount = 0;
                while (identityCount < table.Columns.Count && table.Columns[identityCount].Kind == ColumnKind.Identity) identityCount++;

                w.BeginSheet(sheetNames[t], new SheetOptions
                {
                    FreezeRows = 1,
                    FreezeColumns = Math.Min(identityCount, 4),
                    ColumnWidths = widths,
                    AutoFilterColumns = table.Columns.Count,
                });

                var header = new XlsxCell[table.Columns.Count];
                for (int c = 0; c < header.Length; c++)
                    header[c] = new XlsxCell(table.Columns[c].Name, HeaderStyle(table.Columns[c].Kind));
                w.WriteRow(header);

                var cells = new XlsxCell[table.Columns.Count];
                foreach (var row in table.Rows)
                {
                    cells[0] = new XlsxCell(row.ElementId, CellStyle.Identity);
                    for (int c = 1; c < cells.Length; c++)
                    {
                        var col = table.Columns[c];
                        var v = row[c];
                        cells[c] = v == null
                            ? new XlsxCell((string?)null, CellStyle.Missing)
                            : new XlsxCell(v, BodyStyle(col.Kind));
                    }
                    w.WriteRow(cells);
                }
            }

            w.BeginSheet(MetaSheet, new SheetOptions { Hidden = true });
            w.WriteRow(new XlsxCell[] { "format", Format, FormatVersion });
            for (int t = 0; t < tables.Count; t++)
            {
                w.WriteRow(tables[t].Source == null
                    ? new XlsxCell[] { "table", sheetNames[t], tables[t].Name }
                    : new XlsxCell[] { "table", sheetNames[t], tables[t].Name, tables[t].Source! });
                foreach (var c in tables[t].Columns)
                    w.WriteRow(new XlsxCell[] { "column", sheetNames[t], c.Name, c.Key, c.Kind.ToString(), c.ValueKind.ToString() });
            }
        }

        public static void WriteFile(string path, IReadOnlyList<ParamTable> tables)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir!);
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
            Write(fs, tables);
        }

        /// <summary>Read the tables back. Problems that do not stop the read are added to <paramref name="notes"/>.</summary>
        public static List<ParamTable> Read(Stream input, List<string>? notes = null)
        {
            var sheets = XlsxReader.ReadAll(input);
            var meta = sheets.Find(s => string.Equals(s.Name, MetaSheet, StringComparison.OrdinalIgnoreCase));

            // sheet name -> (table name, header -> column)
            var known = new Dictionary<string, (string TableName, string? Source, Dictionary<string, ParamColumn> Columns)>(StringComparer.OrdinalIgnoreCase);
            if (meta != null)
            {
                foreach (var r in meta.Rows)
                {
                    if (r.Length >= 3 && r[0] == "table" && r[1] != null)
                        known[r[1]!] = (r[2] ?? r[1]!, r.Length > 3 && !string.IsNullOrEmpty(r[3]) ? r[3] : null, new Dictionary<string, ParamColumn>(StringComparer.OrdinalIgnoreCase));
                    else if (r.Length >= 4 && r[0] == "column" && r[1] != null && r[2] != null && r[3] != null && known.TryGetValue(r[1]!, out var entry))
                    {
                        var kind = r.Length > 4 && Enum.TryParse<ColumnKind>(r[4], out var k) ? k : ColumnKind.Instance;
                        var vk = r.Length > 5 && Enum.TryParse<ValueKind>(r[5], out var v) ? v : ValueKind.Text;
                        entry.Columns[r[2]!] = new ParamColumn(r[3]!, r[2]!, kind, vk);
                    }
                }
            }

            var result = new List<ParamTable>();
            foreach (var sheet in sheets)
            {
                if (ReferenceEquals(sheet, meta) || string.Equals(sheet.Name, ReadMeSheet, StringComparison.OrdinalIgnoreCase)) continue;
                if (sheet.Rows.Count == 0) continue;

                var header = sheet.Rows[0];
                bool isKnown = known.TryGetValue(sheet.Name, out var info);
                if (!isKnown && !(header.Length > 0 && string.Equals(header[0]?.Trim(), IdHeader, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var table = new ParamTable(isKnown ? info.TableName : sheet.Name) { Source = isKnown ? info.Source : null };
                var map = new int[header.Length];
                int idAt = -1;
                for (int c = 0; c < header.Length; c++)
                {
                    map[c] = -1;
                    var h = header[c]?.Trim();
                    if (string.IsNullOrEmpty(h)) continue;

                    ParamColumn col;
                    if (isKnown && info.Columns.TryGetValue(h!, out var described)) col = described;
                    else if (string.Equals(h, IdHeader, StringComparison.OrdinalIgnoreCase)) col = IdColumn();
                    else
                    {
                        // A header the export did not write: matched by name later.
                        col = new ParamColumn("name:" + h, h!, ColumnKind.Instance);
                    }

                    if (col.Key == IdColumnKey)
                    {
                        if (idAt >= 0) continue;
                        idAt = c;
                    }
                    else if (table.IndexOfKey(col.Key) >= 0)
                    {
                        notes?.Add("Sheet '" + sheet.Name + "': the column '" + h + "' appears twice; only the first is read.");
                        continue;
                    }

                    map[c] = table.Columns.Count;
                    table.Columns.Add(col);
                }

                if (idAt < 0)
                {
                    notes?.Add("Sheet '" + sheet.Name + "' has no '" + IdHeader + "' column, so its rows cannot be matched to elements. It was skipped.");
                    continue;
                }

                for (int r = 1; r < sheet.Rows.Count; r++)
                {
                    var src = sheet.Rows[r];
                    if (src.Length == 0) continue;
                    var idText = idAt < src.Length ? src[idAt] : null;
                    if (string.IsNullOrWhiteSpace(idText)) continue;
                    if (!TryParseId(idText!, out var id))
                    {
                        notes?.Add("Sheet '" + sheet.Name + "', row " + (r + 1) + ": '" + idText + "' is not an element id. The row was skipped.");
                        continue;
                    }

                    var values = new string?[table.Columns.Count];
                    for (int c = 0; c < src.Length && c < map.Length; c++)
                        if (map[c] >= 0) values[map[c]] = src[c];
                    values[map[idAt]] = id.ToString(CultureInfo.InvariantCulture);
                    table.Rows.Add(new ParamRow(id, -1, values, r + 1));
                }

                result.Add(table);
            }

            return result;
        }

        public static List<ParamTable> ReadFile(string path, List<string>? notes = null)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
            return Read(fs, notes);
        }

        /// <summary>Ids come back as "123", "123.0" or "1.23E+5" depending on what Excel did to the cell.</summary>
        public static bool TryParseId(string text, out long id)
        {
            text = text.Trim();
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) return true;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d == Math.Floor(d) && Math.Abs(d) < 9e15)
            {
                id = (long)d;
                return true;
            }
            id = 0;
            return false;
        }

        private static void EnsureIdColumn(ParamTable table)
        {
            if (table.Columns.Count > 0 && table.Columns[0].Key == IdColumnKey) return;
            throw new InvalidOperationException("Table '" + table.Name + "' must start with the element id column (TableWorkbook.IdColumn()).");
        }

        private static CellStyle HeaderStyle(ColumnKind kind) => kind switch
        {
            ColumnKind.Instance => CellStyle.HeaderInstance,
            ColumnKind.Type => CellStyle.HeaderType,
            ColumnKind.ReadOnly => CellStyle.HeaderReadOnly,
            _ => CellStyle.Header,
        };

        private static CellStyle BodyStyle(ColumnKind kind) => kind switch
        {
            ColumnKind.Type => CellStyle.Type,
            ColumnKind.ReadOnly => CellStyle.ReadOnly,
            ColumnKind.Identity => CellStyle.Identity,
            _ => CellStyle.Default,
        };

        private static void WriteReadMe(XlsxWriter w, IReadOnlyList<ParamTable> tables, List<string> sheetNames)
        {
            w.BeginSheet(ReadMeSheet, new SheetOptions { ColumnWidths = new double[] { 26, 90 } });
            w.WriteRow(new[] { new XlsxCell("CamelRoots Data Link", CellStyle.Bold), new XlsxCell("A BIMCamel tool. https://bimcamel.com") });
            w.WriteRow(new XlsxCell[0]);
            var source = tables.Select(t => t.Source).FirstOrDefault(x => x != null);
            if (source != null)
            {
                w.WriteRow(new[] { new XlsxCell("Linked model", CellStyle.Bold), new XlsxCell("Read from the link " + source + ". A linked model is read only, so this workbook cannot be imported.", CellStyle.Wrap) });
                w.WriteRow(new XlsxCell[0]);
            }
            w.WriteRow(new[] { new XlsxCell("How to use", CellStyle.Bold) });
            w.WriteRow(new XlsxCell[] { "1", new XlsxCell("Edit values on the category sheets. Keep the Element Id column as it is.", CellStyle.Wrap) });
            w.WriteRow(new XlsxCell[] { "2", new XlsxCell("Save the file, then in Revit open Data Link and choose Import. You see every change before anything is written.", CellStyle.Wrap) });
            w.WriteRow(new XlsxCell[] { "3", new XlsxCell("Rows and columns can be sorted, filtered, reordered or deleted. Only changed cells are written back.", CellStyle.Wrap) });
            w.WriteRow(new XlsxCell[0]);
            w.WriteRow(new[] { new XlsxCell("Colours", CellStyle.Bold) });
            w.WriteRow(new[] { new XlsxCell("Instance", CellStyle.HeaderInstance), new XlsxCell("Instance parameter. One value per element.") });
            w.WriteRow(new[] { new XlsxCell("Type", CellStyle.HeaderType), new XlsxCell("Type parameter. Every element of the type shares it: rows of one type must agree.") });
            w.WriteRow(new[] { new XlsxCell("Read-only", CellStyle.HeaderReadOnly), new XlsxCell("Computed or locked by Revit. Edits are ignored.") });
            w.WriteRow(new[] { new XlsxCell("", CellStyle.Missing), new XlsxCell("Grey cell: the element has no such parameter.") });
            w.WriteRow(new[] { new XlsxCell("", CellStyle.Identity), new XlsxCell("Identity columns. Do not edit.") });
            w.WriteRow(new XlsxCell[0]);
            w.WriteRow(new[] { new XlsxCell("Sheets", CellStyle.Bold) });
            for (int t = 0; t < tables.Count; t++)
                w.WriteRow(new XlsxCell[] { sheetNames[t], tables[t].Rows.Count.ToString(CultureInfo.InvariantCulture) + " rows, " + tables[t].Columns.Count.ToString(CultureInfo.InvariantCulture) + " columns" });
        }
    }
}
