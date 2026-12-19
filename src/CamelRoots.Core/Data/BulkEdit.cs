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
