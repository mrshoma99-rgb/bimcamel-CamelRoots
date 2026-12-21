using System;
using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Tables
{
    /// <summary>One row of a key schedule to add or update.</summary>
    public sealed class KeyRow
    {
        public KeyRow(int line, string key, bool isNew)
        {
            Line = line; Key = key; IsNew = isNew;
        }
        /// <summary>The row in the sheet, counted from 1 (the header is row 1).</summary>
        public int Line { get; }
        public string Key { get; }
        public bool IsNew { get; }
        /// <summary>Field name to text, for the columns the schedule has.</summary>
        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string? Problem { get; internal set; }
    }

    public sealed class KeyFillPlan
    {
        public List<KeyRow> Rows { get; } = new List<KeyRow>();
        /// <summary>Header cells matched to schedule fields, in sheet order (the key column first).</summary>
        public List<string> Matched { get; } = new List<string>();
        /// <summary>Header cells with no field of that name: their columns are left out.</summary>
        public List<string> Unknown { get; } = new List<string>();
        public int New => Rows.Count(r => r.Problem == null && r.IsNew);
        public int Updated => Rows.Count(r => r.Problem == null && !r.IsNew);
        public int Skipped => Rows.Count(r => r.Problem != null);
    }

    /// <summary>
    /// Fills a key schedule from a table whose first row names the fields. The key column is
    /// the one headed like the schedule's key field (Key Name), or else the first column. Rows
    /// with a key the schedule has update that row; new keys add rows.
    /// </summary>
    public static class KeyFill
    {
        public static KeyFillPlan Plan(IReadOnlyList<string?[]> table, string keyField, IReadOnlyList<string> fields, ICollection<string> existingKeys)
        {
            var plan = new KeyFillPlan();
            if (table.Count == 0) return plan;
            var header = table[0].Select(h => (h ?? "").Trim()).ToArray();
            int keyCol = Array.FindIndex(header, h => string.Equals(h, keyField, StringComparison.OrdinalIgnoreCase));
            if (keyCol < 0) keyCol = 0;

            var columns = new List<(int Index, string Field)>();
            for (int c = 0; c < header.Length; c++)
            {
                if (c == keyCol || header[c].Length == 0) continue;
                var field = fields.FirstOrDefault(f => string.Equals(f, header[c], StringComparison.OrdinalIgnoreCase));
                if (field == null || string.Equals(field, keyField, StringComparison.OrdinalIgnoreCase)) { plan.Unknown.Add(header[c]); continue; }
                columns.Add((c, field));
            }
            plan.Matched.Add(keyField);
            plan.Matched.AddRange(columns.Select(c => c.Field));

            var existing = new HashSet<string>(existingKeys, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int r = 1; r < table.Count; r++)
            {
                var row = table[r];
                if (row.All(c => string.IsNullOrWhiteSpace(c))) continue;
                var key = (keyCol < row.Length ? row[keyCol] : null)?.Trim() ?? "";
                var k = new KeyRow(r + 1, key, !existing.Contains(key));
                foreach (var (index, field) in columns)
                    k.Values[field] = index < row.Length ? (row[index] ?? "").Trim() : "";
                if (key.Length == 0) k.Problem = "The key is empty.";
                else if (!seen.Add(key)) k.Problem = "The key " + key + " is listed twice.";
                plan.Rows.Add(k);
            }
            return plan;
        }
    }
}
