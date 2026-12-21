using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Data
{
    /// <summary>
    /// Bulk Edit: apply one <see cref="ValueEdit"/> to a column of a table read from the model,
    /// and hand the result to <see cref="TableDiff"/>, so a bulk edit goes through exactly the
    /// same checks, type merging and review as a spreadsheet import.
    /// </summary>
    public static class BulkEdit
    {
        /// <summary>The edited copy of <paramref name="current"/>, and why rows were left alone.</summary>
        public static ParamTable Edit(ParamTable current, string targetKey, string? sourceKey, ValueEdit edit, List<ImportNote> notes, ISet<long>? only = null)
        {
            int target = current.IndexOfKey(targetKey);
            if (target < 0) throw new ArgumentException("The table has no column " + targetKey, nameof(targetKey));
            int source = sourceKey == null ? -1 : current.IndexOfKey(sourceKey);

            var edited = new ParamTable(current.Name);
            edited.Columns.AddRange(current.Columns);
            // Formula tokens, by column header, resolved once for the table.
            Dictionary<string, int>? byName = null;
            if (edit.Op == EditOp.Formula)
            {
                byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int c = 0; c < current.Columns.Count; c++)
                    if (!byName.ContainsKey(current.Columns[c].Name)) byName[current.Columns[c].Name] = c;
                foreach (var t in Tokens(edit.Text))
                    if (!byName.ContainsKey(t) && !IsBuiltIn(t))
                        notes.Add(new ImportNote(Severity.Warning, current.Name, 0, t, "No parameter called '" + t + "' was read, so {" + t + "} stays as typed."));
            }

            int row = 0;
            foreach (var r in current.Rows)
            {
                row++;
                var values = (string?[])r.Values.Clone();
                if (only == null || only.Contains(r.ElementId))
                {
                    var cur = r[target];
                    if (cur == null)
                        notes.Add(new ImportNote(Severity.Info, current.Name, row, current.Columns[target].Name, "This element has no such parameter."));
                    else if (byName != null)
                        values[target] = Fill(edit.Text, cur, row, r, byName);
                    else
                    {
                        var next = edit.Apply(cur, source < 0 ? null : r[source], out var why);
                        if (next == null) notes.Add(new ImportNote(Severity.Warning, current.Name, row, current.Columns[target].Name, why ?? "The edit does not apply."));
                        else values[target] = next;
                    }
                }
                edited.Rows.Add(new ParamRow(r.ElementId, r.TypeId, values, row));
            }
            return edited;
        }

        /// <summary>The parameter names a formula refers to, in order, without the built-in {value} and {n}.</summary>
        public static List<string> Tokens(string? formula)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(formula)) return list;
            for (int i = formula!.IndexOf('{'); i >= 0; i = formula.IndexOf('{', i + 1))
            {
                int end = formula.IndexOf('}', i + 1);
                if (end < 0) break;
                var key = formula.Substring(i + 1, end - i - 1).Trim();
                if (key.Length > 0 && !IsBuiltIn(key) && !list.Exists(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase))) list.Add(key);
                i = end;
            }
            return list;
        }

        private static bool IsBuiltIn(string key) => string.Equals(key, "value", StringComparison.OrdinalIgnoreCase) || (key.Length <= 4 && key.Trim('n').Length == 0);

        private static string Fill(string formula, string current, int position, ParamRow r, Dictionary<string, int> byName)
        {
            var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["value"] = current };
            foreach (var kv in byName) if (!tokens.ContainsKey(kv.Key)) tokens[kv.Key] = r[kv.Value] ?? string.Empty;
            return Text.NamePattern.Format(formula, tokens, position).Trim();
        }

        /// <summary>Edit and compare in one step.</summary>
        public static ChangeSet Changes(ParamTable current, string targetKey, string? sourceKey, ValueEdit edit, ISet<long>? only = null)
        {
            var notes = new List<ImportNote>();
            var edited = Edit(current, targetKey, sourceKey, edit, notes, only);
            var set = new ChangeSet();
            TableDiff.Compute(current, edited, set);
            set.Notes.InsertRange(0, notes);
            return set;
        }
    }
}
