using System;
using System.Collections.Generic;
using System.Globalization;

namespace CamelRoots.Core.Data
{
    /// <summary>How serious an import note is.</summary>
    public enum Severity
    {
        Info = 0,
        Warning = 1,
        Error = 2,
    }

    /// <summary>One value to write: a parameter on an element (instance) or on a type.</summary>
    public sealed class CellChange
    {
        public CellChange(string table, long targetId, bool isType, ParamColumn column, string? oldValue, string newValue, int sourceRow, int rowsAffected)
        {
            Table = table;
            TargetId = targetId;
            IsType = isType;
            Column = column;
            OldValue = oldValue;
            NewValue = newValue;
            SourceRow = sourceRow;
            RowsAffected = rowsAffected;
        }

        public string Table { get; }

        /// <summary>The element id to write to: the element itself, or its type for a type parameter.</summary>
        public long TargetId { get; }

        public bool IsType { get; }
        public ParamColumn Column { get; }
        public string? OldValue { get; }

        /// <summary>The value to write. Empty clears the parameter.</summary>
        public string NewValue { get; }

        /// <summary>The first spreadsheet row the change came from.</summary>
        public int SourceRow { get; }

        /// <summary>How many elements see the change (more than one for a type parameter).</summary>
        public int RowsAffected { get; }
    }

    /// <summary>Something about the import the user should know, tied to a place in the workbook.</summary>
    public sealed class ImportNote
    {
        public ImportNote(Severity severity, string table, int row, string? column, string message)
        {
            Severity = severity;
            Table = table;
            Row = row;
            Column = column;
            Message = message;
        }

        public Severity Severity { get; }
        public string Table { get; }
        public int Row { get; }
        public string? Column { get; }
        public string Message { get; }

        public override string ToString() =>
            Table + (Row > 0 ? " row " + Row.ToString(CultureInfo.InvariantCulture) : "") + (Column != null ? " [" + Column + "]" : "") + ": " + Message;
    }

    /// <summary>The outcome of comparing an edited workbook with the model: what to write and what to tell.</summary>
    public sealed class ChangeSet
    {
        public List<CellChange> Changes { get; } = new List<CellChange>();
        public List<ImportNote> Notes { get; } = new List<ImportNote>();

        public int Errors => Count(Severity.Error);
        public int Warnings => Count(Severity.Warning);

        private int Count(Severity s)
        {
            int n = 0;
            foreach (var note in Notes) if (note.Severity == s) n++;
            return n;
        }
    }

    /// <summary>
    /// Compares tables read back from a workbook with the same tables read fresh from the model,
    /// and produces only what changed.
    ///
    /// Comparing against the live model, rather than against what was exported, is deliberate:
    /// a value someone else changed in Revit since the export is not overwritten unless the
    /// spreadsheet actually changed that cell to something different.
    /// </summary>
    public static class TableDiff
    {
        public static ChangeSet Compute(IReadOnlyList<ParamTable> current, IReadOnlyList<ParamTable> edited)
        {
            var set = new ChangeSet();
            var byName = new Dictionary<string, ParamTable>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in current) byName[t.Name] = t;

            foreach (var e in edited)
            {
                if (!byName.TryGetValue(e.Name, out var c))
                {
                    set.Notes.Add(new ImportNote(Severity.Warning, e.Name, 0, null, "No such table was read from the model, so this sheet was skipped."));
                    continue;
                }
                Compute(c, e, set);
            }

            return set;
        }

        public static void Compute(ParamTable current, ParamTable edited, ChangeSet set)
        {
            var table = current.Name;

            // edited column -> current column
            var map = new int[edited.Columns.Count];
            for (int ec = 0; ec < edited.Columns.Count; ec++)
            {
                var col = edited.Columns[ec];
                int at = current.IndexOfKey(col.Key);
                if (at < 0)
                {
                    for (int cc = 0; cc < current.Columns.Count && at < 0; cc++)
                        if (string.Equals(current.Columns[cc].Name, col.Name, StringComparison.OrdinalIgnoreCase)) at = cc;
                }
                map[ec] = at;
                if (at < 0 && col.Key != TableWorkbook.IdColumnKey)
                    set.Notes.Add(new ImportNote(Severity.Warning, table, 0, col.Name, "This column does not match any parameter read from the model. It was ignored."));
            }

            var rowsById = new Dictionary<long, ParamRow>(current.Rows.Count);
            var typeMembers = new Dictionary<long, int>();
            foreach (var r in current.Rows)
            {
                rowsById[r.ElementId] = r;
                if (r.TypeId >= 0)
                {
                    typeMembers.TryGetValue(r.TypeId, out var n);
                    typeMembers[r.TypeId] = n + 1;
                }
            }

            // (type id, current column) -> the pending type change, so rows of one type are merged.
            var pendingType = new Dictionary<(long, int), (string Value, int Row, string? Old)>();
            var conflicted = new HashSet<(long, int)>();
            var seenIds = new HashSet<long>();

            foreach (var er in edited.Rows)
            {
                if (!seenIds.Add(er.ElementId))
                {
                    set.Notes.Add(new ImportNote(Severity.Warning, table, er.SourceRow, null, "Element " + er.ElementId.ToString(CultureInfo.InvariantCulture) + " appears more than once. Only its first row was used."));
                    continue;
                }

                if (!rowsById.TryGetValue(er.ElementId, out var cr))
                {
                    set.Notes.Add(new ImportNote(Severity.Warning, table, er.SourceRow, null, "Element " + er.ElementId.ToString(CultureInfo.InvariantCulture) + " is not in the model any more, or not in this table. The row was skipped."));
                    continue;
                }

                for (int ec = 0; ec < edited.Columns.Count; ec++)
                {
                    int cc = map[ec];
                    if (cc < 0) continue;
                    var col = current.Columns[cc];
                    if (col.Key == TableWorkbook.IdColumnKey) continue;

                    var oldValue = cr[cc];
                    var newValue = ec < er.Values.Length ? er.Values[ec] : null;
                    if (Same(oldValue, newValue, col.ValueKind)) continue;

                    if (!col.IsEditable)
                    {
                        set.Notes.Add(new ImportNote(Severity.Info, table, er.SourceRow, col.Name, "This column is read-only, so the edit was ignored."));
                        continue;
                    }

                    if (oldValue == null)
                    {
                        if (!string.IsNullOrEmpty(newValue))
                            set.Notes.Add(new ImportNote(Severity.Warning, table, er.SourceRow, col.Name, "This element has no such parameter, so '" + newValue + "' cannot be written."));
                        continue;
                    }

                    var value = newValue ?? string.Empty;
                    if (!TryNormalise(value, col.ValueKind, out var normalised, out var why))
                    {
                        set.Notes.Add(new ImportNote(Severity.Error, table, er.SourceRow, col.Name, why));
                        continue;
                    }

                    if (col.Kind == ColumnKind.Type && cr.TypeId >= 0)
                    {
                        var key = (cr.TypeId, cc);
                        if (conflicted.Contains(key)) continue;
                        if (pendingType.TryGetValue(key, out var pending))
                        {
                            if (!string.Equals(pending.Value, normalised, StringComparison.Ordinal))
                            {
                                conflicted.Add(key);
                                pendingType.Remove(key);
                                set.Notes.Add(new ImportNote(Severity.Error, table, er.SourceRow, col.Name,
                                    "Rows of the same type disagree ('" + pending.Value + "' on row " + pending.Row.ToString(CultureInfo.InvariantCulture) + ", '" + normalised + "' here). A type has one value, so neither was written."));
                            }
                            continue;
                        }
                        pendingType[key] = (normalised, er.SourceRow, oldValue);
                        continue;
                    }

                    set.Changes.Add(new CellChange(table, cr.ElementId, false, col, oldValue, normalised, er.SourceRow, 1));
                }
            }

            foreach (var kv in pendingType)
            {
                var (typeId, cc) = kv.Key;
                typeMembers.TryGetValue(typeId, out var members);
                set.Changes.Add(new CellChange(table, typeId, true, current.Columns[cc], kv.Value.Old, kv.Value.Value, kv.Value.Row, Math.Max(1, members)));
            }

            set.Changes.Sort((a, b) => a.SourceRow != b.SourceRow ? a.SourceRow.CompareTo(b.SourceRow) : string.CompareOrdinal(a.Column.Name, b.Column.Name));
        }

        /// <summary>Whether an edit leaves the value as it was, allowing for what Excel does to text.</summary>
        public static bool Same(string? oldValue, string? newValue, ValueKind kind)
        {
            var a = (oldValue ?? string.Empty).Trim();
            var b = (newValue ?? string.Empty).Trim();
            if (string.Equals(a, b, StringComparison.Ordinal)) return true;

            switch (kind)
            {
                case ValueKind.YesNo:
                    return ParseYesNo(a, out var ya) && ParseYesNo(b, out var yb) && ya == yb;
                case ValueKind.Integer:
                case ValueKind.ElementId:
                    return TableWorkbook.TryParseId(a, out var ia) && TableWorkbook.TryParseId(b, out var ib) && ia == ib;
                case ValueKind.Number:
                    // "3000" and "3000.0" are the same; "3000 mm" vs "3000" is left to Revit.
                    return double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var da)
                        && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var db)
                        && Math.Abs(da - db) <= 1e-9 * Math.Max(1, Math.Abs(da));
                default:
                    return false;
            }
        }

        /// <summary>Check a value against its storage and put it in the form the adapter writes.</summary>
        public static bool TryNormalise(string value, ValueKind kind, out string normalised, out string why)
        {
            var v = value.Trim();
            why = string.Empty;
            normalised = v;

            switch (kind)
            {
                case ValueKind.Text:
                    normalised = value; // text keeps its spaces
                    return true;
                case ValueKind.YesNo:
                    if (v.Length == 0) return true;
                    if (ParseYesNo(v, out var yes)) { normalised = yes ? "Yes" : "No"; return true; }
                    why = "'" + value + "' is not Yes or No.";
                    return false;
                case ValueKind.Integer:
                    if (v.Length == 0) return true;
                    if (TableWorkbook.TryParseId(v, out var i)) { normalised = i.ToString(CultureInfo.InvariantCulture); return true; }
                    why = "'" + value + "' is not a whole number.";
                    return false;
                case ValueKind.ElementId:
                    why = "Element references cannot be edited from a spreadsheet yet.";
                    return false;
                default:
                    return true; // measured values are parsed by Revit with the project units
            }
        }

        public static bool ParseYesNo(string text, out bool value)
        {
            switch (text.Trim().ToUpperInvariant())
            {
                case "YES": case "Y": case "TRUE": case "1": case "X": case "ON":
                    value = true; return true;
                case "NO": case "N": case "FALSE": case "0": case "OFF": case "":
                    value = false; return true;
                default:
                    value = false; return false;
            }
        }
    }
}
