using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Data
{
    /// <summary>What a column of an exported table is, and whether an edit to it can be written back.</summary>
    public enum ColumnKind
    {
        /// <summary>Identifies the row (element id, category, family, type name). Never written.</summary>
        Identity = 0,
        /// <summary>An instance parameter: one value per element.</summary>
        Instance = 1,
        /// <summary>A type parameter: one value per type, shared by every element of it.</summary>
        Type = 2,
        /// <summary>A parameter Revit computes or locks. Shown, never written.</summary>
        ReadOnly = 3,
    }

    /// <summary>The storage behind a value, which decides how an edited cell is validated.</summary>
    public enum ValueKind
    {
        Text = 0,
        Integer = 1,
        /// <summary>A measured value, edited as display text with units ("3000 mm", "10'").</summary>
        Number = 2,
        YesNo = 3,
        ElementId = 4,
    }

    /// <summary>One column of a parameter table.</summary>
    public sealed class ParamColumn
    {
        public ParamColumn(string key, string name, ColumnKind kind, ValueKind valueKind = ValueKind.Text)
        {
            Key = key ?? throw new ArgumentNullException(nameof(key));
            Name = name ?? key;
            Kind = kind;
            ValueKind = valueKind;
        }

        /// <summary>
        /// Stable identity of the parameter, independent of its display name: a built-in id, a
        /// shared parameter GUID, or the name for project parameters. The adapter decides.
        /// </summary>
        public string Key { get; }

        /// <summary>The header text.</summary>
        public string Name { get; set; }

        public ColumnKind Kind { get; }
        public ValueKind ValueKind { get; }

        public bool IsEditable => Kind == ColumnKind.Instance || Kind == ColumnKind.Type;

        public override string ToString() => Name + " (" + Kind + ")";
    }

    /// <summary>One element's values, aligned with the table's columns. Null means "no such parameter".</summary>
    public sealed class ParamRow
    {
        public ParamRow(long elementId, long typeId, string?[] values, int sourceRow = 0)
        {
            ElementId = elementId;
            TypeId = typeId;
            Values = values ?? throw new ArgumentNullException(nameof(values));
            SourceRow = sourceRow;
        }

        /// <summary>The 1-based spreadsheet row this came from, or 0 when it came from the model.</summary>
        public int SourceRow { get; }

        public long ElementId { get; }

        /// <summary>The element's type id, or -1 when it has none (or the row is a type itself).</summary>
        public long TypeId { get; }

        public string?[] Values { get; }

        public string? this[int column] => column >= 0 && column < Values.Length ? Values[column] : null;
    }

    /// <summary>A rectangular set of parameter values: one sheet of the round-trip workbook.</summary>
    public sealed class ParamTable
    {
        public ParamTable(string name)
        {
            Name = name ?? "Table";
        }

        /// <summary>What the table holds, usually a category name. Becomes the sheet name.</summary>
        public string Name { get; set; }

        public List<ParamColumn> Columns { get; } = new List<ParamColumn>();
        public List<ParamRow> Rows { get; } = new List<ParamRow>();

        /// <summary>
        /// The linked model the rows were read from, or null for the open model. Element ids only
        /// mean something in the model they came from, so a table from a link is never written back.
        /// </summary>
        public string? Source { get; set; }

        public int IndexOfKey(string key)
        {
            for (int i = 0; i < Columns.Count; i++)
                if (string.Equals(Columns[i].Key, key, StringComparison.Ordinal)) return i;
            return -1;
        }

        /// <summary>
        /// Make header names unique, since a sheet is matched back by header. A second "Mark" in
        /// the same table becomes "Mark [Type]", then "Mark (2)".
        /// </summary>
        public void MakeHeadersUnique()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in Columns)
            {
                var name = string.IsNullOrWhiteSpace(c.Name) ? c.Key : c.Name.Trim();
                if (seen.Contains(name) && c.Kind == ColumnKind.Type) name += " [Type]";
                var candidate = name;
                int n = 2;
                while (seen.Contains(candidate)) candidate = name + " (" + n++ + ")";
                c.Name = candidate;
                seen.Add(candidate);
            }
        }
    }
}
