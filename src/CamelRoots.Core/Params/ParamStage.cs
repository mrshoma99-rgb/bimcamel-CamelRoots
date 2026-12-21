using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Params
{
    /// <summary>One parameter on the staging grid: as it is in the model (if it is) and as the user left it.</summary>
    public sealed class StagedParam
    {
        private StagedParam(bool exists) { Exists = exists; }

        /// <summary>A parameter already bound in the model.</summary>
        public static StagedParam Existing(string name, string dataType, string group, bool instance, bool shared, Guid? guid, IEnumerable<string> categories)
        {
            var p = new StagedParam(true) { Name = name, DataType = dataType, Group = group, Instance = instance, Shared = shared, Guid = guid };
            p.Categories.UnionWith(categories);
            p._origGroup = group;
            p._origInstance = instance;
            p._origCategories = new HashSet<string>(p.Categories, StringComparer.OrdinalIgnoreCase);
            return p;
        }

        /// <summary>A parameter to create. A Guid means it comes from a shared parameter file.</summary>
        public static StagedParam New(string name, string dataType, string group, bool instance, Guid? guid = null, IEnumerable<string>? categories = null)
        {
            var p = new StagedParam(false) { Name = name, DataType = dataType, Group = group, Instance = instance, Shared = true, Guid = guid };
            if (categories != null) p.Categories.UnionWith(categories);
            return p;
        }

        public bool Exists { get; }
        /// <summary>Editable only while the parameter is new.</summary>
        public string Name { get; set; } = "";
        public string DataType { get; set; } = "";
        public string Group { get; set; } = "";
        public bool Instance { get; set; }
        public bool Shared { get; private set; }
        public Guid? Guid { get; set; }
        public HashSet<string> Categories { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool MarkedForDelete { get; set; }

        private string _origGroup = "";
        private bool _origInstance;
        private HashSet<string> _origCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public StageState State =>
            MarkedForDelete ? (Exists ? StageState.ToDelete : StageState.Unchanged)
            : !Exists ? StageState.ToCreate
            : Group != _origGroup || Instance != _origInstance || !Categories.SetEquals(_origCategories) ? StageState.Modified
            : StageState.Unchanged;

        /// <summary>Put an existing parameter back as it is in the model.</summary>
        public void Revert()
        {
            if (!Exists) return;
            Group = _origGroup;
            Instance = _origInstance;
            Categories.Clear();
            Categories.UnionWith(_origCategories);
            MarkedForDelete = false;
        }

        public StagedParam Duplicate(ISet<string> takenNames)
        {
            var name = Text.NamePattern.Unique(Name + " - Copy", takenNames);
            return New(name, DataType, Group, Instance, null, Categories);
        }
    }

    public enum ParamChangeKind { Create, Rebind, Delete }

    /// <summary>One thing Apply writes.</summary>
    public sealed class ParamChange
    {
        public ParamChange(ParamChangeKind kind, StagedParam p) { Kind = kind; Param = p; }
        public ParamChangeKind Kind { get; }
        public StagedParam Param { get; }
    }

    public static class ParamStage
    {
        /// <summary>
        /// What Apply would write, and why any staged row can't be written. New parameters with
        /// no name, no categories or a name already taken are refused; deleting wins over edits.
        /// </summary>
        public static (List<ParamChange> Changes, List<string> Problems) Plan(IEnumerable<StagedParam> rows)
        {
            var list = rows.ToList();
            var changes = new List<ParamChange>();
            var problems = new List<string>();
            var existing = new HashSet<string>(list.Where(r => r.Exists && !r.MarkedForDelete).Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            var fresh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in list)
            {
                switch (r.State)
                {
                    case StageState.ToDelete:
                        changes.Add(new ParamChange(ParamChangeKind.Delete, r));
                        break;
                    case StageState.Modified:
                        if (r.Categories.Count == 0) problems.Add(r.Name + ": give it at least one category, or delete it.");
                        else changes.Add(new ParamChange(ParamChangeKind.Rebind, r));
                        break;
                    case StageState.ToCreate:
                        var name = (r.Name ?? "").Trim();
                        if (name.Length == 0) problems.Add("A new parameter has no name.");
                        else if (name.IndexOfAny(ParamDefinitions.Forbidden.ToCharArray()) >= 0) problems.Add(name + ": the name has a character Revit refuses.");
                        else if (existing.Contains(name)) problems.Add(name + ": already in the project.");
                        else if (!fresh.Add(name)) problems.Add(name + ": staged twice.");
                        else if (r.Categories.Count == 0) problems.Add(name + ": pick its categories on the Categories tab.");
                        else changes.Add(new ParamChange(ParamChangeKind.Create, r));
                        break;
                }
            }
            return (changes, problems);
        }

        public static StageCounts Counts(IEnumerable<(StagedParam Row, bool Selected)> rows) =>
            StageCounts.Of(rows.Select(r => (r.Row.State, r.Selected)));

        /// <summary>Prefix, suffix and find-and-replace on new parameters' names.</summary>
        public static int Modify(IEnumerable<StagedParam> rows, string prefix, string suffix, string find, string with)
        {
            int n = 0;
            foreach (var r in rows.Where(r => !r.Exists))
            {
                var name = find.Length > 0 ? ParamRename.Replace(r.Name, find, with) : r.Name;
                name = prefix + name + suffix;
                if (name != r.Name) { r.Name = name; n++; }
            }
            return n;
        }

        // ── Excel ──

        public static readonly string[] Columns = { "Name", "Data type", "Group under", "Instance or type", "Categories", "Shared GUID" };

        public static void WriteExcel(string path, IEnumerable<StagedParam> rows)
        {
            XlsxWriter.WriteFile(path, w =>
            {
                w.BeginSheet("Parameters", new SheetOptions { FreezeRows = 1, AutoFilterColumns = Columns.Length, ColumnWidths = new double[] { 32, 14, 22, 14, 70, 38 } });
                w.WriteRow(Columns.Select(c => (XlsxCell)c).ToList());
                foreach (var r in rows)
                    w.WriteRow(new XlsxCell[]
                    {
                        r.Name, r.DataType, r.Group, r.Instance ? "Instance" : "Type",
                        string.Join("; ", r.Categories.OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase)),
                        r.Guid?.ToString() ?? "",
                    });
            });
        }

        /// <summary>Read rows written by <see cref="WriteExcel"/> (or typed by hand) as new parameters.</summary>
        public static List<StagedParam> ReadExcel(string path, List<string> problems)
        {
            var sheet = XlsxReader.ReadAllFile(path).FirstOrDefault();
            var list = new List<StagedParam>();
            if (sheet == null || sheet.Rows.Count == 0) { problems.Add("The workbook has no rows."); return list; }
            var head = sheet.Rows[0].Select(h => (h ?? "").Trim()).ToList();
            int Col(string name) => head.FindIndex(h => string.Equals(h, name, StringComparison.OrdinalIgnoreCase));
            int cName = Col("Name"), cType = Col("Data type"), cGroup = Col("Group under"), cKind = Col("Instance or type"), cCats = Col("Categories"), cGuid = Col("Shared GUID");
            if (cName < 0) { problems.Add("The first row needs a Name column."); return list; }
            for (int i = 1; i < sheet.Rows.Count; i++)
            {
                string Cell(int c) => c >= 0 && c < sheet.Rows[i].Length ? (sheet.Rows[i][c] ?? "").Trim() : "";
                var name = Cell(cName);
                if (name.Length == 0) continue;
                Guid? guid = System.Guid.TryParse(Cell(cGuid), out var g) ? g : (Guid?)null;
                var type = Cell(cType);
                if (type.Length == 0) type = ParamDefinitions.Label(SpecKind.Text);
                else if (ParamDefinitions.TryParseKind(type, out var k)) type = ParamDefinitions.Label(k);
                else problems.Add(string.Format(CultureInfo.InvariantCulture, "Row {0}: '{1}' isn't a data type CamelRoots can create; it is read as Text.", i + 1, type));
                var cats = Cell(cCats).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim()).Where(c => c.Length > 0);
                list.Add(StagedParam.New(name, type, Cell(cGroup), !Cell(cKind).StartsWith("T", StringComparison.OrdinalIgnoreCase), guid, cats));
            }
            return list;
        }
    }
}
