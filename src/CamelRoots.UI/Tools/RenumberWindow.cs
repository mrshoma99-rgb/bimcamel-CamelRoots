using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Numbering;
using CamelRoots.Model;
using CamelRoots.UI;

using ComboBox = System.Windows.Controls.ComboBox;
using Grid = System.Windows.Controls.Grid;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>How the run is put in order.</summary>
    internal enum RenumberMode { Auto, Manually, Crossing, Vertex }

    /// <summary>What the window asks the command to pick in Revit after it closes.</summary>
    internal enum RenumberPick { None, Elements, Line }

    /// <summary>What Renumber remembers between openings, including across a pick in Revit.</summary>
    internal sealed class RenumberState
    {
        public static readonly RenumberState Current = new RenumberState();

        public Scope Scope = Scope.ActiveView;
        public HashSet<string> Categories = new HashSet<string>();
        public HashSet<string> Families = new HashSet<string>();
        public HashSet<string> Types = new HashSet<string>();
        public string? ParameterKey;
        public NumberFormat Format { get; } = new NumberFormat { Digits = 1 };
        public bool UseRule;
        public List<NumberRule> Rules = new List<NumberRule>();
        public int RuleIndex;
        public RenumberMode Mode = RenumberMode.Auto;
        /// <summary>Auto: 0 reading order, 1 left to right, 2 bottom to top.</summary>
        public int Order;
        public bool PerLevel;
        public List<Point2>? Path;
        /// <summary>Elements picked one by one in Manually mode, in the order picked.</summary>
        public List<long>? Picked;
        /// <summary>The ids the command may let the user pick (the listed elements).</summary>
        public HashSet<long> Pickable = new HashSet<long>();
        public bool PreviewColours;
        public double RowTolerance = 1.0; // feet
    }

    /// <summary>
    /// Renumber: give the instances of the ticked categories, families and types sequential values
    /// in any writable parameter, in the order they are picked, crossed or touched by a drawn line,
    /// or worked out from where they sit; with a prefix, start, step and suffix, or a rule built
    /// from other parameters.
    /// </summary>
    internal sealed partial class RenumberWindow : ToolWindow
    {
        private sealed class Line : Notify
        {
            private bool _on = true;
            public Line(ElementKey k) { Key = k; }
            public ElementKey Key { get; }
            public long Id => Key.Id;
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Category => Key.Category;
            public string Family => Key.Family;
            public string Type => Key.Type;
            public string Level { get; set; } = "";
            public string Old { get; set; } = "";
            public string New { get; set; } = "";
            public int Order { get; set; }
            public bool Clash { get; set; }
            public StageState State => New.Length == 0 ? StageState.Unchanged : New == Old ? StageState.Unchanged : StageState.Modified;
            public Brush Fill { get; set; } = Brushes.Transparent;
            public string Note => Clash ? Tr.T("Already used by another element") : "";
        }

        private readonly IModel _model;
        private readonly RenumberState _s = RenumberState.Current;
        private readonly ObservableCollection<PickRow<CategoryInfo>> _cats = new ObservableCollection<PickRow<CategoryInfo>>();
        private readonly ObservableCollection<PickRow<string>> _families = new ObservableCollection<PickRow<string>>();
        private readonly ObservableCollection<PickRow<string>> _types = new ObservableCollection<PickRow<string>>();
        private readonly List<Line> _all = new List<Line>();
        private readonly ObservableCollection<Line> _lines = new ObservableCollection<Line>();
        private List<ElementKey> _keys = new List<ElementKey>();
        private List<ParamInfo> _params = new List<ParamInfo>();
        private ComboBox? _paramCombo, _ruleCombo, _gradient;
        private DataGridTextColumn? _oldColumn;
        private Core.Text.SearchQuery _search = Core.Text.SearchQuery.Empty;
        private bool _loading;

        /// <summary>Set when the window closed so the command can let the user pick in Revit.</summary>
        public RenumberPick Wants { get; private set; }

        public RenumberWindow(IModel model, IntPtr owner)
            : base("Renumber", "Number elements in the order you pick, draw or choose", "Fam.Data", Glyphs.Renumber, owner, 1240, 780)
        {
            MinWidth = 980;
            MinHeight = 680;
            _model = model;
            if (model.Selection.Count > 0 && _s.Picked == null) _s.Scope = Scope.Selection;
            SetBody(Build());
            _loading = true;
            LoadCategories();
            _loading = false;
            Reload();

            AddAction(Ui.Button("Reset", Reset, Weight.Quiet, Glyphs.Undo, "Clear the ticks, the order and the values shown"));
            AddAction(Ui.Button("Remove all Values", RemoveValues, Weight.Quiet, Glyphs.Bin, "Empty the parameter on the ticked elements"));
            AddAction(Ui.Button("Reset Overrides", () => { _model.ResetColoursIn(new[] { _model.ActiveViewId }, _all.Select(l => l.Id).ToList()); Status("Cleared the colours in the active view.", Tone.Good); }, Weight.Quiet));
            AddAction(Ui.Button("Apply to Views", () => ApplyColours(true), tip: "Colour the elements by their new value in other views"));
            AddAction(Ui.Button("Apply Colors", () => ApplyColours(false), tip: "Colour the elements by their new value in the active view"));
            AddAction(Ui.Button("Apply", Apply, Weight.Primary, Glyphs.Tick, "Write the new values"));
        }

        // ── Layout ──

        private UIElement Build()
        {
            var scope = Widgets.ScopeRow(_s.Scope, sc => { _s.Scope = sc; LoadCategories(); });
            scope.Margin = new Thickness(0, 0, 0, 10);

            var cats = Widgets.TickList("Categories", _cats, () => { if (!_loading) { Remember(); LoadFamilies(); } }, out _, "Elements", discipline: c => c.Discipline);
            var fams = Widgets.TickList("Families", _families, () => { if (!_loading) { Remember(); LoadTypes(); } }, out _, "Elements");
            var types = Widgets.TickList("Types", _types, () => { if (!_loading) { Remember(); Reload(); } }, out _, "Elements");
            var lists = new Grid();
            // Each list keeps a floor, so the discipline filter, the search and a few rows always show.
            foreach (var floor in new[] { 190.0, 150.0, 150.0 })
                lists.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = floor });
            foreach (var (el, row) in new[] { (cats, 0), (fams, 1), (types, 2) })
            {
                el.Margin = new Thickness(0, row == 0 ? 0 : 8, 0, 0);
                Grid.SetRow(el, row);
                lists.Children.Add(el);
            }

            _paramCombo = Ui.Combo(Array.Empty<string>(), null, v => { _s.ParameterKey = _params.FirstOrDefault(p => p.Name == v)?.Key; ReadValues(); Preview(); });
            var f = _s.Format;
            var prefix = Bind(Ui.Field(f.Prefix, "Prefix"), v => f.Prefix = v);
            var start = Bind(Ui.Field(f.Start.ToString(CultureInfo.InvariantCulture)), v => f.Start = Int(v, 1));
            var step = Bind(Ui.Field(f.Step.ToString(CultureInfo.InvariantCulture)), v => f.Step = Int(v, 1));
            var digits = Bind(Ui.Field(f.Digits.ToString(CultureInfo.InvariantCulture)), v => f.Digits = Math.Max(1, Math.Min(9, Int(v, 1))));
            var suffix = Bind(Ui.Field(f.Suffix, "Suffix"), v => f.Suffix = v);
            var startStep = Widgets.ColumnsSized(6, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(54) }, start, step, digits);
            digits.ToolTip = Tr.T("Digits: 3 writes 001, 002…");

            _ruleCombo = Ui.Combo(RuleNames(), null, _ => { _s.RuleIndex = Math.Max(0, _ruleCombo!.SelectedIndex); Preview(); });
            if (_s.Rules.Count > 0) _ruleCombo.SelectedIndex = Math.Min(_s.RuleIndex, _s.Rules.Count - 1);
            var addRule = Ui.Button("New Rule", () => EditRule(null), Weight.Secondary, Glyphs.Add, "New rule");
            var editRule = Ui.Button("Edit Rule", () => EditRule(_s.Rules.Count > 0 ? _s.Rules[_s.RuleIndex] : null), Weight.Quiet, Glyphs.Pencil, "Edit this rule");
            var useRule = Ui.Check("Rules", _s.UseRule, v => { _s.UseRule = v; prefix.IsEnabled = suffix.IsEnabled = !v; Preview(); }, "Build the value from parameters, text and a counter");
            prefix.IsEnabled = suffix.IsEnabled = !_s.UseRule;
            var ruleRow = Widgets.ColumnsSized(6, new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }, useRule, _ruleCombo, editRule, addRule);
            ruleRow.Margin = new Thickness(0, 6, 0, 0);

            var define = Widgets.Group("Define Value",
                Ui.Labelled("Parameter", _paramCombo, 86),
                Ui.Labelled("Prefix", prefix, 86),
                Ui.Labelled("Start | Step", startStep, 86),
                Ui.Labelled("Suffix", suffix, 86),
                ruleRow);
            define.Margin = new Thickness(0, 10, 0, 0);

            // Four tiles in a 2x2 block: they never need more than the column's width.
            var modes = new UniformGrid { Columns = 2 };
            foreach (var tile in new UIElement[] {
                ModeTile("Manually", Glyphs.Pencil, "Pick the elements in Revit one by one, in the order to number them", () => { Wants = RenumberPick.Elements; _s.Mode = RenumberMode.Manually; ClosePick(); }),
                ModeTile("Crossing", Glyphs.Renumber, "Pick a line: every element it crosses is numbered along it", () => { Wants = RenumberPick.Line; _s.Mode = RenumberMode.Crossing; ClosePick(); }),
                ModeTile("Vertex", Glyphs.AlignViews, "Pick a line: the elements its points touch are numbered, in drawing order", () => { Wants = RenumberPick.Line; _s.Mode = RenumberMode.Vertex; ClosePick(); }),
                ModeTile("Auto", Glyphs.Table, "Number in reading order, by where each element sits", () => { _s.Mode = RenumberMode.Auto; Preview(); }) })
            {
                int n = modes.Children.Count;
                ((FrameworkElement)tile).Margin = new Thickness(0, 0, n % 2 == 0 ? 6 : 0, n < 2 ? 6 : 0);
                modes.Children.Add(tile);
            }
            modes.Margin = new Thickness(0, 10, 0, 0);
            var auto = Ui.Combo(new[] { "Reading order (rows, top to bottom)", "Left to right", "Bottom to top" }, null, v => { _s.Order = v.StartsWith("Left", StringComparison.Ordinal) ? 1 : v.StartsWith("Bottom", StringComparison.Ordinal) ? 2 : 0; _s.Mode = RenumberMode.Auto; Preview(); });
            auto.SelectedIndex = _s.Order;
            var perLevel = Ui.Check("Restart at each level", _s.PerLevel, v => { _s.PerLevel = v; Preview(); }, "Number each level as its own run");
            var autoRow = Widgets.Stack(Ui.Labelled("Auto order", auto, 86), perLevel);
            autoRow.Margin = new Thickness(0, 8, 0, 0);

            var bottom = Widgets.Stack(define, modes, autoRow);
            var left = Widgets.ScrollColumn(lists, bottom, lists.RowDefinitions.Sum(r => r.MinHeight) + 16);

            // Right: verbs, colours, grid.
            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _lines;
            g.Columns.Add(Ui.CheckColumn(nameof(Line.On)));
            g.Columns.Add(Widgets.StateColumn());
            g.Columns.Add(Col("#", nameof(Line.Order), 48));
            g.Columns.Add(Col("Category", nameof(Line.Category), 110));
            g.Columns.Add(Col("Family Name", nameof(Line.Family), 0, true));
            g.Columns.Add(Col("Type Name", nameof(Line.Type), 0, true));
            g.Columns.Add(Col("Level", nameof(Line.Level), 84));
            _oldColumn = Col("Current", nameof(Line.Old), 100);
            g.Columns.Add(_oldColumn);
            var newCol = Col("New Value", nameof(Line.New), 124);
            var fill = new Style(typeof(DataGridCell), g.CellStyle);
            fill.Setters.Add(new Setter(DataGridCell.BackgroundProperty, new System.Windows.Data.Binding(nameof(Line.Fill))));
            newCol.CellStyle = fill;
            g.Columns.Add(newCol);
            var note = Col("", nameof(Line.Note), 0, true);
            note.Width = new DataGridLength(0.5, DataGridLengthUnitType.Star);
            note.MinWidth = 0;
            g.Columns.Add(note);
            g.ContextMenu = RowMenu(g);

            var box = Ui.Button("Section Box", SectionBox, Weight.Secondary, Glyphs.SectionBox, "Box the ticked elements in a 3D view");
            var save = Ui.Button("Save Selection", SaveSelection, Weight.Secondary, Glyphs.Save);
            var iso = Ui.Button("Isolate Selection", () => { var ids = Ticked(); if (ids.Count > 0) Status(Tr.F("Isolated {0} elements in {1}.", ids.Count, _model.Isolate(ids)), Tone.Good); }, Weight.Secondary, Glyphs.Hide);
            var search = Ui.Search(q => { _search = Core.Text.SearchQuery.Parse(q); Refilter(); }, "Search");
            var bar = Widgets.Toolbar(search, box, save, iso);
            var preview = Ui.Check("Preview Colors", _s.PreviewColours, v => { _s.PreviewColours = v; Paint(); }, "Shade the New Value column by value");
            _gradient = Ui.Combo(ColorRamp.Defaults.Select(r => r.Name).ToList(), ColorRamp.Defaults[0].Name, _ => Paint(), 180);
            var colours = Widgets.Toolbar(null, preview, _gradient);
            var right = Widgets.Fill(g, bar, colours);

            var body = Widgets.ColumnsSized(12, new[] { new GridLength(360), new GridLength(1, GridUnitType.Star) }, left, right);
            return Widgets.Fill(body, scope);
        }

        private static Button ModeTile(string caption, string glyph, string tip, Action run)
        {
            var b = Ui.Button(caption, run, Weight.Secondary, glyph, tip);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            return b;
        }

        private static DataGridTextColumn Col(string header, string binding, double width, bool star = false)
        {
            var c = star ? Ui.Column(header, binding, 1, star: true) : Ui.Column(header, binding, width);
            c.IsReadOnly = true;
            if (star) c.MinWidth = 90;
            return c;
        }

        private TextBox Bind(TextBox tb, Action<string> set)
        {
            tb.TextChanged += (s, e) => { set(tb.Text); Preview(); };
            return tb;
        }

        private static int Int(string s, int fallback) => int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var v) ? v : fallback;

        private ContextMenu RowMenu(DataGrid g)
        {
            List<long> Highlighted() => g.SelectedItems.OfType<Line>().Select(l => l.Id).ToList();
            var menu = new ContextMenu();
            void Add(string caption, Action<List<long>> run)
            {
                var item = new MenuItem { Header = Tr.T(caption) };
                item.Click += (s, e) => { var ids = Highlighted(); if (ids.Count > 0) run(ids); };
                menu.Items.Add(item);
            }
            Add("Select Highlighted Elements", ids => _model.Select(ids));
            Add("Show Highlighted Elements", ids => { _model.Select(ids); _model.Show(ids); });
            Add("Isolate Instances Of Highlighted Families", ids =>
            {
                var fams = new HashSet<string>(g.SelectedItems.OfType<Line>().Select(l => l.Family));
                var all = _all.Where(l => fams.Contains(l.Family)).Select(l => l.Id).ToList();
                Status(Tr.F("Isolated {0} elements in {1}.", all.Count, _model.Isolate(all)), Tone.Good);
            });
            return menu;
        }

        private void ClosePick()
        {
            if (_all.Count == 0) { Wants = RenumberPick.None; Status("Tick the categories, families and types to number first.", Tone.Warn); return; }
            _s.Pickable = new HashSet<long>(_all.Select(l => l.Id));
            Close();
        }

        // ── Lists ──

        private void Remember()
        {
            _s.Categories = new HashSet<string>(_cats.Where(c => c.On).Select(c => c.Name));
            _s.Families = new HashSet<string>(_families.Where(c => c.On).Select(c => c.Name));
            _s.Types = new HashSet<string>(_types.Where(c => c.On).Select(c => c.Name));
        }

        private void LoadCategories()
        {
            _loading = true;
            _cats.Clear();
            foreach (var c in _model.Categories(_s.Scope, includeAnnotation: true).Where(c => c.Count > 0))
                _cats.Add(new PickRow<CategoryInfo>(c, c.Name, count: c.Count) { On = _s.Categories.Contains(c.Name) });
            _loading = false;
            LoadFamilies();
        }

        private void LoadFamilies()
        {
            _keys = _model.Describe(_cats.Where(c => c.On).SelectMany(c => c.Item.Elements).ToList());
            _loading = true;
            _families.Clear();
            foreach (var g in _keys.GroupBy(k => FamilyLabel(k)).OrderBy(g => g.Key, Core.Text.NaturalComparer.Instance))
                _families.Add(new PickRow<string>(g.Key, g.Key, count: g.Count()) { On = _s.Families.Contains(g.Key) });
            _loading = false;
            LoadTypes();
            LoadParams();
        }

        private static string FamilyLabel(ElementKey k) => k.Family.Length > 0 ? k.Family : k.Category;

        private void LoadTypes()
        {
            var fams = new HashSet<string>(_families.Where(f => f.On).Select(f => f.Name));
            _loading = true;
            _types.Clear();
            foreach (var g in _keys.Where(k => fams.Contains(FamilyLabel(k))).GroupBy(k => FamilyLabel(k) + ": " + k.Type).OrderBy(g => g.Key, Core.Text.NaturalComparer.Instance))
                _types.Add(new PickRow<string>(g.Key, g.Key, count: g.Count()) { On = _s.Types.Contains(g.Key) });
            _loading = false;
            Reload();
        }

        private void LoadParams()
        {
            var seen = new Dictionary<string, ParamInfo>();
            foreach (var c in _cats.Where(c => c.On))
                foreach (var p in _model.Parameters(c.Item))
                    if (p.Kind == ColumnKind.Instance && (p.ValueKind == ValueKind.Text || p.ValueKind == ValueKind.Integer) && !seen.ContainsKey(p.Key)) seen[p.Key] = p;
            _params = seen.Values.OrderBy(p => p.Name, Core.Text.NaturalComparer.Instance).ToList();
            if (_paramCombo == null) return;
            _paramCombo.ItemsSource = _params.Select(p => p.Name).ToList();
            var preferred = _params.FirstOrDefault(p => p.Key == _s.ParameterKey)
                ?? _model.NumberKeys.Select(k => _params.FirstOrDefault(p => p.Key == k)).FirstOrDefault(p => p != null)
                ?? _params.FirstOrDefault();
            _s.ParameterKey = preferred?.Key;
            _paramCombo.SelectedItem = preferred?.Name;
        }

        /// <summary>The elements of the ticked types become the run.</summary>
        private void Reload()
        {
            if (_loading) return;
            var types = new HashSet<string>(_types.Where(t => t.On).Select(t => t.Name));
            _all.Clear();
            var levels = new Dictionary<long, string>();
            var at = new Dictionary<long, Point2?>();
            foreach (var c in _cats.Where(c => c.On))
                foreach (var l in _model.Locate(c.Item)) { levels[l.Id] = l.Level ?? ""; at[l.Id] = l.At; }
            _where = at;
            foreach (var k in _keys.Where(k => types.Contains(FamilyLabel(k) + ": " + k.Type)))
            {
                var line = new Line(k) { Level = levels.TryGetValue(k.Id, out var lv) ? lv : "" };
                line.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(Line.On)) Count(); };
                _all.Add(line);
            }
            ReadValues();
            Preview();
        }

        private Dictionary<long, Point2?> _where = new Dictionary<long, Point2?>();
        private Dictionary<long, string?> _current = new Dictionary<long, string?>();

        private void ReadValues()
        {
            var p = _params.FirstOrDefault(x => x.Key == _s.ParameterKey);
            if (_oldColumn != null) _oldColumn.Header = p?.Name ?? Tr.T("Current");
            _current = p == null ? new Dictionary<long, string?>() : _model.Values(_all.Select(l => l.Id).ToList(), p.Key);
            foreach (var l in _all) l.Old = _current.TryGetValue(l.Id, out var v) ? v ?? "" : "";
        }

        // ── Order and values ──

        /// <summary>The run in numbering order; elements the mode leaves out are not in it.</summary>
        private List<long> Ordered(out string? problem)
        {
            problem = null;
            var ids = _all.Where(l => l.On).Select(l => l.Id).ToList();
            var set = new HashSet<long>(ids);
            switch (_s.Mode)
            {
                case RenumberMode.Manually:
                    if (_s.Picked == null) { problem = "Press Manually and pick the elements in Revit."; return new List<long>(); }
                    return _s.Picked.Where(set.Contains).Distinct().ToList();
                case RenumberMode.Crossing:
                case RenumberMode.Vertex:
                    if (_s.Path == null || _s.Path.Count < 2) { problem = "Press Crossing or Vertex and pick a line in Revit."; return new List<long>(); }
                    var boxes = _model.PlanBoxes(ids).Select(kv => new Boxed(kv.Key, kv.Value)).ToList();
                    return _s.Mode == RenumberMode.Crossing ? LineOrder.Crossing(boxes, _s.Path) : LineOrder.Vertex(boxes, _s.Path);
                default:
                    var placed = ids.Where(id => _where.TryGetValue(id, out var p) && p != null)
                        .Select(id => new Placed(id, _where[id]!.Value, _all.First(l => l.Id == id).Level)).ToList();
                    var ordered = _s.Order switch
                    {
                        1 => Order.ByAxis(placed, xFirst: true, descending: false),
                        2 => Order.ByAxis(placed, xFirst: false, descending: false),
                        _ => Order.Reading(placed, _s.RowTolerance),
                    };
                    if (_s.PerLevel)
                        ordered = ordered.Select((p, i) => (p, i)).OrderBy(x => x.p.Group, Core.Text.NaturalComparer.Instance).ThenBy(x => x.i).Select(x => x.p).ToList();
                    return ordered.Select(p => p.Id).ToList();
            }
        }

        private void Preview()
        {
            if (_loading || _paramCombo == null) return;
            foreach (var l in _all) { l.New = ""; l.Order = 0; l.Clash = false; }
            var ordered = Ordered(out var problem);
            var byId = _all.ToDictionary(l => l.Id);
            List<string> values;
            if (_s.UseRule && _s.Rules.Count > 0)
            {
                var reader = _model.Reader();
                values = NumberRule.Compose(_s.Rules[Math.Min(_s.RuleIndex, _s.Rules.Count - 1)], ordered, (id, name) => reader.For(id).TryGet(name, out var v) ? v : null);
            }
            else
            {
                var groups = ordered.Select(id => new Placed(id, new Point2(0, 0), byId[id].Level)).ToList();
                values = RenumberPlan.Build(groups, _current, _s.Format, null, _s.PerLevel && _s.Mode == RenumberMode.Auto).Select(a => a.NewValue).ToList();
            }
            var taken = TakenValues(ordered);
            for (int i = 0; i < ordered.Count; i++)
            {
                var l = byId[ordered[i]];
                l.Order = i + 1;
                l.New = values[i];
                l.Clash = taken.Contains(values[i]);
            }
            // Duplicates inside the run (a rule without a counter) also clash.
            foreach (var dup in ordered.Select(id => byId[id]).GroupBy(l => l.New).Where(g => g.Key.Length > 0 && g.Count() > 1))
                foreach (var l in dup) l.Clash = true;
            Refilter();
            Paint();
            if (problem != null) Status(problem, Tone.Info);
        }

        private HashSet<string> TakenValues(List<long> run)
        {
            var key = _s.ParameterKey;
            var taken = new HashSet<string>(StringComparer.Ordinal);
            if (key == null) return taken;
            var inRun = new HashSet<long>(run);
            foreach (var c in _cats.Where(c => c.On)) taken.UnionWith(_model.TakenValues(c.Item, key, inRun));
            return taken;
        }

        private void Refilter()
        {
            _lines.Clear();
            foreach (var l in _all.OrderBy(l => l.Order == 0 ? int.MaxValue : l.Order).ThenBy(l => l.Family, Core.Text.NaturalComparer.Instance))
                if (_search.Matches(new string?[] { l.Category, l.Family, l.Type, l.Level, l.Old, l.New })) _lines.Add(l);
            Count();
        }

        private void Count()
        {
            int numbered = _all.Count(l => l.Order > 0), clashes = _all.Count(l => l.Clash);
            Status(Tr.F("Total number of elements found {0}", _all.Count) + " · " + Tr.F("Selected {0}", _all.Count(l => l.On)) + " · " + Tr.F("Numbered {0}", numbered)
                + (clashes > 0 ? " · " + Tr.F("{0} values already used", clashes) : ""), clashes > 0 ? Tone.Warn : Tone.Neutral);
        }

        private void Paint()
        {
            var numbered = _all.Where(l => l.Order > 0).OrderBy(l => l.Order).ToList();
            var ramp = ColorRamp.Defaults.FirstOrDefault(r => r.Name == _gradient?.SelectedItem as string) ?? ColorRamp.Defaults[0];
            var cols = ramp.Spread(numbered.Select(l => l.Order.ToString(CultureInfo.InvariantCulture)).ToList());
            foreach (var l in _all) l.Fill = Brushes.Transparent;
            if (_s.PreviewColours)
                for (int i = 0; i < numbered.Count; i++)
                    numbered[i].Fill = new SolidColorBrush(Color.FromArgb(0x70, cols[i].R, cols[i].G, cols[i].B));
            // Rows are rebuilt so the cell style picks up the new brush.
            var keep = _lines.ToList();
            _lines.Clear();
            foreach (var l in keep) _lines.Add(l);
        }

        private List<long> Ticked() => _all.Where(l => l.On).Select(l => l.Id).ToList();

        // ── Rules ──

        private List<string> RuleNames() => _s.Rules.Count == 0 ? new List<string> { Tr.T("<None>") } : _s.Rules.Select(r => r.Describe()).ToList();

        private void EditRule(NumberRule? existing)
        {
            var rule = existing == null ? new NumberRule() : NumberRule.Parse(existing.ToText()) ?? new NumberRule();
            if (rule.Parts.Count == 0) { rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = Pseudo.Level }); rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter }); rule.CounterDigits = 3; }
            var names = new List<string> { Pseudo.Level, Pseudo.Family, Pseudo.Type };
            foreach (var c in _cats.Where(c => c.On)) foreach (var p in _model.Parameters(c.Item)) if (!names.Contains(p.Name)) names.Add(p.Name);

            var w = SmallWindow(560);
            var parts = new ObservableCollection<PickRow<RulePart>>();
            void Fill() { parts.Clear(); foreach (var p in rule.Parts) parts.Add(new PickRow<RulePart>(p, Describe(p))); }
            Fill();
            var list = Widgets.TickList("Fields in order", parts, null, out var grid, "");
            var param = Ui.Combo(names, names[0], width: 220);
            var custom = Ui.Field("", "Custom text", 160);
            var addParam = Ui.Button("Add", () => { rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = param.SelectedItem as string ?? "" }); Fill(); }, Weight.Secondary, Glyphs.Add);
            var addCustom = Ui.Button("Add", () => { if (custom.Text.Length > 0) { rule.Parts.Add(new RulePart { Kind = RulePartKind.Custom, Text = custom.Text }); Fill(); } }, Weight.Secondary, Glyphs.Add);
            var addCounter = Ui.Button("Add Counter", () => { rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter }); Fill(); }, Weight.Secondary, Glyphs.Add);
            var remove = Ui.Button("Remove ticked", () => { rule.Parts.RemoveAll(p => parts.Any(r => r.On && ReferenceEquals(r.Item, p))); Fill(); }, Weight.Quiet, Glyphs.Bin);
            var up = Ui.Button("", () => Move(-1), Weight.Quiet, Glyphs.Up, "Move the highlighted field up");
            var down = Ui.Button("", () => Move(1), Weight.Quiet, Glyphs.Down, "Move the highlighted field down");
            void Move(int by)
            {
                if (!(grid.SelectedItem is PickRow<RulePart> r)) return;
                int i = rule.Parts.IndexOf(r.Item), j = i + by;
                if (i < 0 || j < 0 || j >= rule.Parts.Count) return;
                rule.Parts.RemoveAt(i); rule.Parts.Insert(j, r.Item); Fill(); grid.SelectedIndex = j;
            }
            var sep = Ui.Field(rule.Separator, width: 60);
            var start = Ui.Field(rule.CounterStart.ToString(CultureInfo.InvariantCulture), width: 60);
            var digits = Ui.Field(rule.CounterDigits.ToString(CultureInfo.InvariantCulture), width: 60);
            var reset = Ui.Combo(new[] { Tr.T("<None>") }.Concat(names).ToList(), rule.ResetOn.FirstOrDefault() ?? Tr.T("<None>"), width: 220);
            var box = new Border { Height = 180, Child = list, Margin = new Thickness(0, 8, 0, 8) };
            var form = Widgets.Stack(box, Widgets.Row(up, down, remove),
                Ui.Labelled("Parameter", Widgets.Row(param, addParam), 120),
                Ui.Labelled("Custom Field", Widgets.Row(custom, addCustom), 120),
                Ui.Labelled("Counter", Widgets.Row(addCounter, Ui.Label("Start"), start, Ui.Label("Digits"), digits), 120),
                Ui.Labelled("Field Separator", sep, 120),
                Ui.Labelled("Reset count on", reset, 120));
            var ok = Ui.Button("Save rule", () => w.DialogResult = true, Weight.Primary);
            w.Content = SmallBody(w, Ui.Text(Tr.T("Numbering rule"), Ui.Body, "Text", FontWeights.SemiBold), form, ok);
            if (w.ShowDialog() != true) return;
            rule.Separator = sep.Text;
            rule.CounterStart = Int(start.Text, 1);
            rule.CounterDigits = Math.Max(1, Int(digits.Text, 1));
            rule.ResetOn = reset.SelectedIndex > 0 ? new List<string> { (string)reset.SelectedItem } : new List<string>();
            if (existing != null) _s.Rules[_s.Rules.IndexOf(existing)] = rule; else _s.Rules.Add(rule);
            _s.RuleIndex = _s.Rules.IndexOf(rule);
            _s.UseRule = true;
            if (_ruleCombo != null) { _ruleCombo.ItemsSource = RuleNames(); _ruleCombo.SelectedIndex = _s.RuleIndex; }
            Preview();
        }

        private static string Describe(RulePart p) => p.Kind switch
        {
            RulePartKind.Counter => Tr.T("Counter"),
            RulePartKind.Custom => "“" + p.Text + "”",
            _ => p.Text,
        };

        // ── Actions ──

        private void Reset()
        {
            _s.Picked = null;
            _s.Path = null;
            _s.Mode = RenumberMode.Auto;
            foreach (var c in _cats) c.On = false;
            Remember();
            LoadFamilies();
        }

        private List<CellChange> Changes(Func<Line, string?> value)
        {
            var p = _params.FirstOrDefault(x => x.Key == _s.ParameterKey);
            if (p == null) return new List<CellChange>();
            var column = p.ToColumn();
            return _all.Where(l => l.On).Select(l => (l, v: value(l))).Where(x => x.v != null && x.v != x.l.Old)
                .Select((x, i) => new CellChange(x.l.Category, x.l.Id, false, column, x.l.Old, x.v!, i + 1, 1)).ToList();
        }

        private void Apply()
        {
            if (_s.ParameterKey == null) { Status("Choose the parameter to write.", Tone.Warn); return; }
            var changes = Changes(l => l.Order > 0 ? l.New : null);
            if (changes.Count == 0) { Status("Nothing to write: no value changes.", Tone.Warn); return; }
            if (_all.Any(l => l.On && l.Clash) && !Confirm("Some new values are already used by other elements. Write them anyway?", "Write")) return;
            Finish(_model.Apply(changes, "CamelRoots renumber"), "Renumbered {0} elements.");
        }

        private void RemoveValues()
        {
            if (_s.ParameterKey == null) return;
            var changes = Changes(l => "");
            if (changes.Count == 0) { Status("The ticked elements have no value to remove.", Tone.Info); return; }
            if (!Confirm(Tr.F("Empty this parameter on {0} elements?", changes.Count), "Remove")) return;
            Finish(_model.Apply(changes, "CamelRoots remove values"), "Removed {0} values.");
        }

        private void Finish(WriteResult r, string done)
        {
            ReadValues();
            Preview();
            if (r.Failures.Count == 0) { Status(Tr.F(done, r.Written), Tone.Good); return; }
            Status(Tr.F("Wrote {0}; {1} failed.", r.Written, r.Failures.Count), Tone.Warn);
            _model.Report("CamelRoots Renumber", string.Join("\n", r.Failures.Take(30)));
        }

        private void ApplyColours(bool pick)
        {
            var numbered = _all.Where(l => l.Order > 0).OrderBy(l => l.Order).ToList();
            if (numbered.Count == 0) { Status("Number some elements first.", Tone.Warn); return; }
            var views = new List<long> { _model.ActiveViewId };
            if (pick)
            {
                var rows = new ObservableCollection<PickRow<long>>(_model.ColourableViews().Select(v => new PickRow<long>(v.Value, v.Key) { On = v.Value == _model.ActiveViewId }));
                var w = SmallWindow(520);
                var list = Widgets.TickList("Views", rows, null, out _, "", hideUnchecked: true);
                var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
                w.Content = SmallBody(w, Ui.Text(Tr.T("Apply the colours to these views"), Ui.Body, "Text", FontWeights.SemiBold), new Border { Height = 360, Child = list }, ok);
                if (w.ShowDialog() != true) return;
                views = rows.Where(r => r.On).Select(r => r.Item).ToList();
                if (views.Count == 0) return;
            }
            var ramp = ColorRamp.Defaults.FirstOrDefault(r => r.Name == _gradient?.SelectedItem as string) ?? ColorRamp.Defaults[0];
            var cols = ramp.Spread(numbered.Select(l => l.Order.ToString(CultureInfo.InvariantCulture)).ToList());
            var groups = numbered.Select((l, i) => new KeyValuePair<Rgb, List<long>>(cols[i], new List<long> { l.Id })).ToList();
            _model.ColourIn(views, groups, true);
            Status(Tr.F("Coloured {0} elements in {1} views.", numbered.Count, views.Count), Tone.Good);
        }

        private void SaveSelection()
        {
            var ids = Ticked();
            if (ids.Count == 0) return;
            var name = Ask("Name of the saved selection", "Renumber " + DateTime.Now.ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture));
            if (string.IsNullOrWhiteSpace(name)) return;
            var r = _model.SaveSelection(name!.Trim(), ids);
            Status(r.Failures.Count > 0 ? r.Failures[0] : Tr.F("Saved {0} elements as {1}.", ids.Count, name.Trim()), r.Failures.Count > 0 ? Tone.Bad : Tone.Good);
        }

        private void SectionBox()
        {
            var ids = Ticked();
            var views = _model.ThreeDViews();
            if (ids.Count == 0 || views.Count == 0) { Status("Tick elements, and make sure the project has a 3D view.", Tone.Warn); return; }
            _model.Select(ids);
            var r = _model.SectionBox(views[0].Value, 300, "", false);
            Status(r.Failures.Count > 0 ? r.Failures[0] : Tr.F("Boxed {0} elements in {1}.", ids.Count, views[0].Key), r.Failures.Count > 0 ? Tone.Bad : Tone.Good);
        }
    }
}
