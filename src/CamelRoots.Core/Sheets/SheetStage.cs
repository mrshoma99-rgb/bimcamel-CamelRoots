using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Naming;
using CamelRoots.Core.Numbering;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Sheets
{
    /// <summary>How a copied sheet's views come along.</summary>
    public enum ViewCopy { None = 0, Duplicate = 1, WithDetailing = 2, AsDependent = 3 }

    /// <summary>What a new sheet takes from the sheet it is made from.</summary>
    public sealed class SheetCopyOptions
    {
        public ViewCopy Views = ViewCopy.Duplicate;
        public bool Legends = true;
        public bool Schedules = true;
        public bool Revisions;
        public bool TitleBlockValues = true;

        public SheetCopyOptions Clone() => (SheetCopyOptions)MemberwiseClone();
    }

    /// <summary>
    /// One row of the sheet staging grid: a sheet or placeholder in the model, or one Apply will
    /// create. Number, name and parameter columns are tracked against what was loaded.
    /// </summary>
    public sealed class StagedSheet
    {
        public const string NumberKey = "Sheet Number";
        public const string NameKey = "Sheet Name";
        private static int _nextKey;

        private StagedSheet(long id, bool placeholder, StagedValues values)
        {
            Id = id;
            IsPlaceholder = placeholder;
            Values = values;
            Key = id > 0 ? id.ToString(CultureInfo.InvariantCulture) : "new" + (++_nextKey).ToString(CultureInfo.InvariantCulture);
        }

        public static StagedSheet Existing(long id, string number, string name, bool placeholder,
            IEnumerable<KeyValuePair<string, string>>? parameters = null, IEnumerable<long>? views = null, IEnumerable<long>? revisions = null)
        {
            var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(NumberKey, number), new KeyValuePair<string, string>(NameKey, name) };
            if (parameters != null) all.AddRange(parameters);
            var s = new StagedSheet(id, placeholder, new StagedValues(all));
            if (views != null) { s.OriginalViews.AddRange(views); s.Views.AddRange(views); }
            if (revisions != null) { s.OriginalRevisions.AddRange(revisions); s.Revisions.AddRange(revisions); }
            return s;
        }

        public static StagedSheet New(string number, string name, bool placeholder, long template = 0, SheetCopyOptions? copy = null)
        {
            var s = new StagedSheet(0, placeholder, new StagedValues(new[]
            {
                new KeyValuePair<string, string>(NumberKey, number), new KeyValuePair<string, string>(NameKey, name),
            }, isNew: true));
            s.Template = template;
            s.Copy = copy?.Clone() ?? new SheetCopyOptions();
            return s;
        }

        /// <summary>The element id; 0 for a row Apply will create.</summary>
        public long Id { get; }
        /// <summary>Stable within the session; new rows get "newN".</summary>
        public string Key { get; }
        public bool IsPlaceholder { get; set; }
        public StagedValues Values { get; }

        /// <summary>For a new sheet: the sheet it is made from (0 for an empty one).</summary>
        public long Template { get; set; }
        public SheetCopyOptions Copy { get; set; } = new SheetCopyOptions();
        /// <summary>A placeholder that Apply turns into this new sheet, then deletes.</summary>
        public long FromPlaceholder { get; set; }

        public List<long> OriginalViews { get; } = new List<long>();
        /// <summary>The views to have on the sheet after Apply.</summary>
        public List<long> Views { get; } = new List<long>();
        public List<long> OriginalRevisions { get; } = new List<long>();
        /// <summary>The revisions added to the sheet (not the clouded ones).</summary>
        public List<long> Revisions { get; } = new List<long>();

        public string Number { get => Values[NumberKey]; set => Values[NumberKey] = value; }
        public string Name { get => Values[NameKey]; set => Values[NameKey] = value; }
        public bool MarkedForDelete { get => Values.MarkedForDelete; set => Values.MarkedForDelete = value; }

        public bool ViewsChanged => !Same(Views, OriginalViews);
        public bool RevisionsChanged => !Same(Revisions, OriginalRevisions);

        public StageState State
        {
            get
            {
                var s = Values.State;
                if (s == StageState.Unchanged && (ViewsChanged || RevisionsChanged)) return StageState.Modified;
                return s;
            }
        }

        /// <summary>Drop every edit not yet applied.</summary>
        public void Revert()
        {
            Values.Revert();
            Views.Clear(); Views.AddRange(OriginalViews);
            Revisions.Clear(); Revisions.AddRange(OriginalRevisions);
        }

        private static bool Same(List<long> a, List<long> b) => a.Count == b.Count && !a.Except(b).Any() && !b.Except(a).Any();
    }

    /// <summary>A piece of a Build Number or Build Name rule.</summary>
    public sealed class BuildPart
    {
        public enum Kind { Parameter, Custom, Counter }
        public Kind Type;
        /// <summary>The parameter name, or the custom text.</summary>
        public string Text = "";
        /// <summary>Written before this part; null uses the rule's default separator.</summary>
        public string? Separator;
        public int Start = 1, Step = 1, Digits = 2;

        public static BuildPart Parameter(string name, string? separator = null) => new BuildPart { Type = Kind.Parameter, Text = name, Separator = separator };
        public static BuildPart Custom(string text, string? separator = null) => new BuildPart { Type = Kind.Custom, Text = text, Separator = separator };
        public static BuildPart Counter(int start = 1, int step = 1, int digits = 2, string? separator = null) =>
            new BuildPart { Type = Kind.Counter, Start = start, Step = step, Digits = digits, Separator = separator };
    }

    /// <summary>Kinds of change Apply makes, in the order it makes them.</summary>
    public enum SheetChangeKind { Delete, Update, Create, Place, Revise }

    public sealed class SheetChange
    {
        public SheetChangeKind Kind;
        public StagedSheet Sheet = null!;
        /// <summary>For Update: the columns that changed (number, name, parameters).</summary>
        public List<string> Columns = new List<string>();
        /// <summary>For Place: views to add and to take off the sheet.</summary>
        public List<long> AddViews = new List<long>(), RemoveViews = new List<long>();
    }

    /// <summary>
    /// The rules of the sheet staging grid: checks numbers, renames and builds numbers and names
    /// in batch, duplicates rows, and turns the grid into the ordered list of changes Apply makes.
    /// </summary>
    public static class SheetStage
    {
        /// <summary>Why each row can't be applied (empty number, forbidden characters, a number used twice).</summary>
        public static Dictionary<StagedSheet, string> Problems(IReadOnlyList<StagedSheet> rows)
        {
            var problems = new Dictionary<StagedSheet, string>();
            var live = rows.Where(r => !r.MarkedForDelete).ToList();
            var counts = live.GroupBy(r => r.Number.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            foreach (var r in live)
            {
                if (r.State == StageState.Unchanged) continue;
                var n = r.Number.Trim();
                if (n.Length == 0) problems[r] = "The sheet number is empty.";
                else if (!RevitNames.IsValid(n, out var why)) problems[r] = why;
                else if (r.Name.Length > 0 && !RevitNames.IsValid(r.Name, out var whyName)) problems[r] = whyName;
                else if (counts[n] > 1) problems[r] = "Sheet number " + n + " is used twice.";
            }
            return problems;
        }

        /// <summary>Prefix, suffix and find/replace on the number or the name of each row.</summary>
        public static int Rename(IEnumerable<StagedSheet> rows, bool number, string prefix, string suffix, string find, string with)
        {
            int changed = 0;
            foreach (var r in rows)
            {
                var v = number ? r.Number : r.Name;
                var next = v;
                if (!string.IsNullOrEmpty(find)) next = Replace(next, find, with ?? "");
                next = (prefix ?? "") + next + (suffix ?? "");
                if (next == v) continue;
                if (number) r.Number = next; else r.Name = next;
                changed++;
            }
            return changed;
        }

        private static string Replace(string s, string find, string with)
        {
            int at = 0;
            var sb = new System.Text.StringBuilder();
            while (true)
            {
                int i = s.IndexOf(find, at, StringComparison.OrdinalIgnoreCase);
                if (i < 0) { sb.Append(s, at, s.Length - at); break; }
                sb.Append(s, at, i - at).Append(with);
                at = i + find.Length;
            }
            return sb.ToString();
        }

        /// <summary>The value one rule builds for the row at a position (0-based).</summary>
        public static string Build(StagedSheet row, IReadOnlyList<BuildPart> parts, string separator, int position)
        {
            var sb = new System.Text.StringBuilder();
            bool first = true;
            foreach (var p in parts)
            {
                string v = p.Type switch
                {
                    BuildPart.Kind.Parameter => row.Values[p.Text],
                    BuildPart.Kind.Custom => p.Text,
                    _ => (p.Start + p.Step * position).ToString(new string('0', Math.Max(1, p.Digits)), CultureInfo.InvariantCulture),
                };
                if (v.Length == 0) continue;
                if (!first) sb.Append(p.Separator ?? separator);
                sb.Append(v);
                first = false;
            }
            return sb.ToString();
        }

        /// <summary>Build Number or Build Name for every row, in order.</summary>
        public static int BuildAll(IReadOnlyList<StagedSheet> rows, bool number, IReadOnlyList<BuildPart> parts, string separator)
        {
            int changed = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var v = Build(rows[i], parts, separator, i);
                if (v == (number ? rows[i].Number : rows[i].Name)) continue;
                if (number) rows[i].Number = v; else rows[i].Name = v;
                changed++;
            }
            return changed;
        }

        /// <summary>Copies of a row, numbered on from it past every number already used.</summary>
        public static List<StagedSheet> Duplicate(StagedSheet source, int copies, SheetCopyOptions options, IEnumerable<StagedSheet> all)
        {
            var taken = new HashSet<string>(all.Select(r => r.Number), StringComparer.OrdinalIgnoreCase);
            var made = new List<StagedSheet>();
            var number = source.Number;
            for (int i = 0; i < copies; i++)
            {
                number = NextFree(number, taken);
                taken.Add(number);
                var copy = StagedSheet.New(number, source.Name, source.IsPlaceholder, source.Id > 0 ? source.Id : source.Template, options);
                foreach (var k in source.Values.ChangedKeys().Concat(new[] { StagedSheet.NameKey }))
                    if (k != StagedSheet.NumberKey) copy.Values[k] = source.Values[k];
                if (options.Revisions) copy.Revisions.AddRange(source.Revisions);
                made.Add(copy);
            }
            return made;
        }

        /// <summary>The next number after the given one that nothing uses yet.</summary>
        public static string NextFree(string number, ICollection<string> taken)
        {
            var n = Sequence.Next(number);
            int guard = 0;
            while (taken.Contains(n) && guard++ < 10000) n = Sequence.Next(n);
            return n;
        }

        /// <summary>
        /// The changes Apply makes, in a safe order: deletes, then edits, then new sheets, then
        /// view placement and revisions. Rows with a problem are left out.
        /// </summary>
        public static List<SheetChange> Plan(IReadOnlyList<StagedSheet> rows, out Dictionary<StagedSheet, string> problems)
        {
            problems = Problems(rows);
            var skip = problems;
            var changes = new List<SheetChange>();
            foreach (var r in rows.Where(r => r.MarkedForDelete && r.Id > 0))
                changes.Add(new SheetChange { Kind = SheetChangeKind.Delete, Sheet = r });
            foreach (var r in rows.Where(r => r.Id > 0 && !r.MarkedForDelete && !skip.ContainsKey(r)))
            {
                var cols = r.Values.ChangedKeys().ToList();
                if (cols.Count > 0) changes.Add(new SheetChange { Kind = SheetChangeKind.Update, Sheet = r, Columns = cols });
            }
            foreach (var r in rows.Where(r => r.Id == 0 && !r.MarkedForDelete && !skip.ContainsKey(r)))
                changes.Add(new SheetChange { Kind = SheetChangeKind.Create, Sheet = r, Columns = r.Values.ChangedKeys().Where(k => k != StagedSheet.NumberKey && k != StagedSheet.NameKey).ToList() });
            foreach (var r in rows.Where(r => !r.MarkedForDelete && !r.IsPlaceholder && !skip.ContainsKey(r) && r.ViewsChanged))
                changes.Add(new SheetChange
                {
                    Kind = SheetChangeKind.Place, Sheet = r,
                    AddViews = r.Views.Except(r.OriginalViews).ToList(),
                    RemoveViews = r.OriginalViews.Except(r.Views).ToList(),
                });
            foreach (var r in rows.Where(r => !r.MarkedForDelete && !r.IsPlaceholder && !skip.ContainsKey(r) && r.RevisionsChanged))
                changes.Add(new SheetChange { Kind = SheetChangeKind.Revise, Sheet = r });
            return changes;
        }

        /// <summary>Views that can't go where the grid puts them: a view (not a schedule or legend) on two sheets.</summary>
        public static Dictionary<long, List<StagedSheet>> ViewClashes(IReadOnlyList<StagedSheet> rows, ICollection<long> repeatable)
        {
            var by = new Dictionary<long, List<StagedSheet>>();
            foreach (var r in rows.Where(r => !r.MarkedForDelete))
                foreach (var v in r.Views.Distinct())
                {
                    if (repeatable.Contains(v)) continue;
                    if (!by.TryGetValue(v, out var l)) by[v] = l = new List<StagedSheet>();
                    l.Add(r);
                }
            return by.Where(kv => kv.Value.Count > 1).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        public const string IdColumn = "Element Id";

        /// <summary>The grid as a workbook: Element Id (empty for new rows), number, name, then the parameter columns.</summary>
        public static void WriteExcel(string path, IEnumerable<StagedSheet> rows, IReadOnlyList<string> parameters, string sheetName = "Sheets")
        {
            var head = new List<string> { IdColumn, StagedSheet.NumberKey, StagedSheet.NameKey };
            head.AddRange(parameters);
            XlsxWriter.WriteFile(path, w =>
            {
                var widths = new List<double> { 12, 16, 40 };
                widths.AddRange(parameters.Select(_ => 20.0));
                w.BeginSheet(sheetName, new SheetOptions { FreezeRows = 1, AutoFilterColumns = head.Count, ColumnWidths = widths.ToArray() });
                w.WriteRow(head.Select(c => (XlsxCell)c).ToList());
                foreach (var r in rows.Where(r => !r.MarkedForDelete))
                {
                    var cells = new List<XlsxCell> { r.Id > 0 ? r.Id.ToString(CultureInfo.InvariantCulture) : "", r.Number, r.Name };
                    cells.AddRange(parameters.Select(p => (XlsxCell)r.Values[p]));
                    w.WriteRow(cells);
                }
            });
        }

        /// <summary>
        /// Stage a workbook's rows onto the grid. A row matches by Element Id, else by number;
        /// a row that matches nothing becomes a new sheet. Returns (changed, added).
        /// </summary>
        public static (int Changed, int Added) ReadExcel(string path, IList<StagedSheet> grid, bool placeholders, bool lockNames, List<string> problems)
        {
            var sheet = XlsxReader.ReadAllFile(path).FirstOrDefault();
            if (sheet == null || sheet.Rows.Count == 0) { problems.Add("The workbook has no rows."); return (0, 0); }
            var head = sheet.Rows[0].Select(h => (h ?? "").Trim()).ToList();
            int Col(string name) => head.FindIndex(h => string.Equals(h, name, StringComparison.OrdinalIgnoreCase));
            int cId = Col(IdColumn), cNum = Col(StagedSheet.NumberKey), cName = Col(StagedSheet.NameKey);
            if (cNum < 0) { problems.Add("The first row needs a Sheet Number column."); return (0, 0); }
            var byId = grid.Where(r => r.Id > 0).ToDictionary(r => r.Id);
            var byNumber = new Dictionary<string, StagedSheet>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in grid) if (!byNumber.ContainsKey(r.Number)) byNumber[r.Number] = r;
            int changed = 0, added = 0;
            for (int i = 1; i < sheet.Rows.Count; i++)
            {
                string Cell(int c) => c >= 0 && c < sheet.Rows[i].Length ? (sheet.Rows[i][c] ?? "").Trim() : "";
                var number = Cell(cNum);
                if (number.Length == 0) continue;
                StagedSheet? row = null;
                if (long.TryParse(Cell(cId), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) byId.TryGetValue(id, out row);
                if (row == null) byNumber.TryGetValue(number, out row);
                bool isNew = row == null;
                if (row != null && row.IsPlaceholder != placeholders)
                {
                    problems.Add(string.Format(CultureInfo.InvariantCulture, "Row {0}: {1} is a {2}, left alone.", i + 1, number, row.IsPlaceholder ? "placeholder" : "sheet"));
                    continue;
                }
                if (row == null)
                {
                    row = StagedSheet.New(number, cName >= 0 ? Cell(cName) : "", placeholders);
                    grid.Add(row);
                    byNumber[number] = row;
                    added++;
                }
                var before = row.State;
                row.Number = number;
                if (cName >= 0 && !(lockNames && !isNew)) row.Name = Cell(cName);
                for (int c = 0; c < head.Count; c++)
                {
                    if (c == cId || c == cNum || c == cName || head[c].Length == 0) continue;
                    row.Values[head[c]] = Cell(c);
                }
                if (!isNew && (row.State != before || row.State == StageState.Modified)) changed++;
            }
            return (changed, added);
        }
    }
}
