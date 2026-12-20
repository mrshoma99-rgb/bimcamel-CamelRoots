using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Parameter Fill: write what Revit knows but does not show as a parameter (coordinates against the internal
    /// origin, project base point or survey point, bounding boxes, ids, flipped and mirrored flags) into parameters,
    /// for schedules, tags and exports. Pick categories and properties, map each to a parameter, Extract.
    /// </summary>
    internal sealed class ParameterFillWindow : ToolWindow
    {
        private static readonly string[] Units = { "mm", "cm", "m", "ft", "in" };
        private const string NotMapped = "<Not mapped>";
        private readonly IModel _model;
        private readonly CheckTreeView _cats = new CheckTreeView();
        private readonly CheckTreeView _props = new CheckTreeView();
        private readonly ObservableCollection<MapRow> _rows = new ObservableCollection<MapRow>();
        private List<CategoryInfo> _categories = new List<CategoryInfo>();
        private Scope _scope = Scope.WholeModel;
        private ComboBox? _unit, _round;
        private CheckBox? _yesNo;
        private bool _hideCats, _hideProps;
        private string _catSearch = "", _propSearch = "";

        public ParameterFillWindow(IModel model, IntPtr owner)
            : base("Parameter Fill", "Coordinates, ids and orientation flags written into parameters", "Fam.Data", Glyphs.Parameters, owner, 1100, 680)
        {
            _model = model;
            AddTab("Select Parameters", SelectTab);
            AddTab("Create Parameters", MapTab);
            AddAction(Ui.Button("Map and Extract", () => ShowTab(1), Weight.Primary, Glyphs.Onward, "Map the ticked properties to parameters"), 0);
            AddAction(Ui.Button("Back", () => ShowTab(0), glyph: Glyphs.Left), 1);
            AddAction(Ui.Button("Extract", Extract, Weight.Primary, Glyphs.Tick, "Write the properties into the mapped parameters"), 1);
        }

        internal void DemoTab(int i) => ShowTab(i);

        internal void DemoTick(int categories, params string[] keys)
        {
            foreach (var l in _cats.Roots.SelectMany(r => r.Leaves()).Take(categories)) l.SetChecked(true);
            foreach (var l in _props.Roots.SelectMany(r => r.Leaves()).Where(l => keys.Contains(Key(l)))) l.SetChecked(true);
            foreach (var r in _props.Roots) r.Expanded = r.Leaves().Any(l => l.Checked == true);
            _cats.Refresh();
            _props.Refresh();
        }

        // ── Select ───────────────────────────────────────────────────────────

        private UIElement SelectTab()
        {
            Reload();
            var props = new List<CheckNode>();
            foreach (var g in ElementProps.All.GroupBy(p => p.Group))
            {
                var root = new CheckNode(g.Key);
                foreach (var p in g) root.Add(new CheckNode(Tr.T(p.Label), ElementProps.All.ToList().IndexOf(p)));
                props.Add(root);
            }
            _props.Show(props, new CheckTreeFilter());
            _cats.Changed += Counts;
            _props.Changed += Counts;
            UIElement Panel(string title, CheckTreeView tree, Action<string> search, Action<bool> hide) =>
                Widgets.Fill(Ui.Card(tree, new Thickness(4)), Ui.Eyebrow(title), Widgets.Toolbar(Ui.Search(search, "Search")))
                    .WithBottom(Ui.Check("Hide Unchecked", false, hide));
            var left = Panel("Categories", _cats, t => { _catSearch = t; Refilter(); }, v => { _hideCats = v; Refilter(); });
            var right = Panel("Properties", _props, t => { _propSearch = t; Refilter(); }, v => { _hideProps = v; Refilter(); });
            var body = Widgets.ColumnsSized(12, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, left, right);
            Counts();
            return Widgets.Fill(body, Widgets.ScopeRow(_scope, s => { _scope = s; Reload(); }));
        }

        private void Reload()
        {
            _categories = _model.Categories(_scope, includeAnnotation: false).Where(c => c.Count > 0).ToList();
            var ticked = new HashSet<long>(_cats.Ticked());
            var root = new CheckNode(Tr.T("Categories")) { Expanded = true };
            foreach (var c in _categories)
            {
                var n = root.Add(new CheckNode(c.Name, c.Id, c.Count.ToString()));
                if (ticked.Contains(c.Id)) n.SetChecked(true);
            }
            _cats.Show(new List<CheckNode> { root }, new CheckTreeFilter { Search = _catSearch, HideUnchecked = _hideCats });
        }

        private void Refilter()
        {
            _cats.UseFilter(new CheckTreeFilter { Search = _catSearch, HideUnchecked = _hideCats });
            _props.UseFilter(new CheckTreeFilter { Search = _propSearch, HideUnchecked = _hideProps });
        }

        private static string Key(CheckNode leaf) => ElementProps.All[(int)leaf.Id].Key;

        private List<CategoryInfo> TickedCategories()
        {
            var ids = new HashSet<long>(CheckTree.Ticked(_cats.Roots));
            return _categories.Where(c => ids.Contains(c.Id)).ToList();
        }

        private List<PropDef> TickedProps() => CheckTree.Ticked(_props.Roots).OrderBy(i => i).Select(i => ElementProps.All[(int)i]).ToList();

        private void Counts()
        {
            var c = TickedCategories();
            Status(Tr.F("{0} categories ({1} elements), {2} properties ticked.", c.Count, c.Sum(x => x.Count), TickedProps().Count));
        }

        // ── Map ──────────────────────────────────────────────────────────────

        private UIElement MapTab()
        {
            var grid = Ui.Grid(readOnly: false);
            grid.Columns.Add(Ui.CheckColumn(nameof(MapRow.On)));
            var g = Ui.Column("Group", nameof(MapRow.Group), 120); g.IsReadOnly = true;
            var p = Ui.Column("Property", nameof(MapRow.Label), 1, star: true); p.IsReadOnly = true; p.MinWidth = 160;
            var k = Ui.Column("Type", nameof(MapRow.Kind), 90); k.IsReadOnly = true;
            grid.Columns.Add(g); grid.Columns.Add(p); grid.Columns.Add(k);
            grid.Columns.Add(GridCells.ComboColumn("Mapped Parameter", nameof(MapRow.Choices), nameof(MapRow.Target), 240, null));
            grid.ItemsSource = _rows;
            _unit = Ui.Combo(Units, "mm", null, 90);
            _round = Ui.Combo(new[] { "0", "1", "2", "3", "4", "5", "6" }, "3", null, 70);
            _yesNo = Ui.Check("Yes/No as text", false, null, "Write Yes or No instead of 1 or 0, for text parameters.");
            _unit.Name = "unit"; _round.Name = "rounding"; _yesNo.Name = "yesNoText";
            var foot = Widgets.Row(Ui.Labelled("Units", _unit, 50), Ui.Labelled("Rounding", _round, 70), _yesNo);
            foreach (var f in foot.Children.OfType<FrameworkElement>()) { f.Margin = new Thickness(0, 10, 24, 0); f.VerticalAlignment = VerticalAlignment.Center; }
            var note = Ui.Muted("Only instance parameters that the ticked categories share are listed. Make new ones with Parameter Manager (shared, instance, Text or Number) and they appear here.");
            note.Margin = new Thickness(0, 0, 0, 8);
            return Widgets.Fill(grid, note).WithBottom(foot);
        }

        protected override void OnTabShown(int index)
        {
            if (index != 1) return;
            var cats = TickedCategories();
            var props = TickedProps();
            // Writable instance parameters every ticked category has, so one mapping works for all of them.
            HashSet<string>? common = null;
            foreach (var c in cats)
            {
                var names = new HashSet<string>(_model.Parameters(c).Where(x => !x.OnType && x.ToColumn().IsEditable && x.ValueKind != ValueKind.ElementId).Select(x => x.Name), StringComparer.OrdinalIgnoreCase);
                if (common == null) common = names; else common.IntersectWith(names);
            }
            var choices = new List<string> { Tr.T(NotMapped) };
            choices.AddRange((common ?? new HashSet<string>()).OrderBy(n => n, Core.Text.NaturalComparer.Instance));
            var old = _rows.ToDictionary(r => r.Def.Key, r => r.Target);
            _rows.Clear();
            foreach (var d in props)
            {
                var row = new MapRow(d, choices);
                if (old.TryGetValue(d.Key, out var t)) row.Target = t;
                else if (choices.Contains(d.Key)) row.Target = d.Key;
                _rows.Add(row);
            }
            if (cats.Count == 0 || props.Count == 0) Status(Tr.T("Tick categories and properties on the first tab."), Tone.Warn);
            else Status(Tr.F("Total: {0}", _rows.Count));
        }

        internal void DemoMap(params (string Key, string Target)[] maps)
        {
            foreach (var (key, target) in maps) { var r = _rows.FirstOrDefault(x => x.Def.Key == key); if (r != null) r.Target = target; }
        }

        private void Extract()
        {
            var maps = _rows.Where(r => r.On && r.Target != Tr.T(NotMapped)).ToList();
            if (maps.Count == 0) { Status(Tr.T("Map at least one ticked property to a parameter."), Tone.Warn); return; }
            string unit = _unit?.SelectedItem as string ?? "mm";
            int decimals = int.TryParse(_round?.SelectedItem as string, out var d) ? d : 3;
            bool yesNoText = _yesNo?.IsChecked == true;
            var keys = maps.Select(m => m.Def.Key).ToList();
            var all = new List<CellChange>();
            Progress(0);
            var cats = TickedCategories();
            int done = 0;
            foreach (var c in cats)
            {
                var ps = _model.Parameters(c);
                var cols = new List<ParamColumn>();
                var colOf = new Dictionary<string, int>();
                foreach (var m in maps)
                {
                    var p = ps.FirstOrDefault(x => !x.OnType && string.Equals(x.Name, m.Target, StringComparison.OrdinalIgnoreCase));
                    if (p == null) continue;
                    if (!colOf.ContainsKey(p.Key)) { colOf[p.Key] = cols.Count; cols.Add(p.ToColumn()); }
                    m.Column = p.Key;
                }
                if (cols.Count == 0) continue;
                var current = _model.Read(c.Name, c.Elements, cols);
                var values = _model.ElementProperties(c.Elements, keys, f => Progress((done + f) / Math.Max(1, cats.Count) * 0.8));
                var edited = new ParamTable(current.Name);
                edited.Columns.AddRange(current.Columns);
                foreach (var row in current.Rows)
                {
                    var v = (string?[])row.Values.Clone();
                    if (values.TryGetValue(row.ElementId, out var props))
                        foreach (var m in maps)
                        {
                            if (m.Column == null || !props.TryGetValue(m.Def.Key, out var val)) continue;
                            int at = current.IndexOfKey(m.Column);
                            if (at >= 0 && v[at] != null) v[at] = ElementProps.Format(m.Def, val.Number, val.Text, unit, decimals, yesNoText);
                        }
                    edited.Rows.Add(new ParamRow(row.ElementId, row.TypeId, v, row.SourceRow));
                }
                var set = new ChangeSet();
                TableDiff.Compute(current, edited, set);
                all.AddRange(set.Changes);
                done++;
            }
            if (all.Count == 0) { Progress(-1); Status(Tr.T("Every value is already up to date."), Tone.Good); return; }
            var r = _model.Apply(all, "CamelRoots Parameter Fill", f => Progress(0.8 + 0.2 * f));
            Progress(-1);
            if (r.Failures.Count > 0) { Status(Tr.F("Wrote {0} values; {1} could not be written.", r.Written, r.Failures.Count), Tone.Warn); _model.Report("CamelRoots Parameter Fill", string.Join("\n", r.Failures.Take(40))); }
            else Status(Tr.F("Wrote {0} values.", r.Written), Tone.Good);
        }

        internal sealed class MapRow : Notify
        {
            private bool _on = true;
            private string _target;
            public MapRow(PropDef def, List<string> choices) { Def = def; Choices = choices; _target = choices[0]; }
            public PropDef Def { get; }
            public string? Column;
            public List<string> Choices { get; }
            public string Group => Tr.T(Def.Group);
            public string Label => Tr.T(Def.Label);
            public string Kind => Tr.T(Def.IsYesNo ? "Yes/No" : Def.IsLength || Def.Key == "Rotation" ? "Number" : "Text");
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Target { get => _target; set => Set(ref _target, value != null && Choices.Contains(value) ? value : Choices[0]); }
        }
    }
}
