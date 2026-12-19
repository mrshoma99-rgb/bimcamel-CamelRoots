using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
using CamelRoots.Core.Numbering;
using CamelRoots.Model;
using CamelRoots.UI;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>What Renumber remembers between openings, including across a path pick.</summary>
    internal sealed class RenumberState
    {
        public static readonly RenumberState Current = new RenumberState();

        public NumberFormat Format { get; } = new NumberFormat { Digits = 2 };
        public string? Category;
        public string? ParameterKey;
        public int Order; // 0 reading, 1 left-right, 2 bottom-top, 3 path, 4 selection order
        public bool PerLevel;
        public List<Point2>? Path;
        public double RowTolerance = 1.0; // feet
    }

    /// <summary>
    /// Renumber: give a run of elements sequential values in any writable parameter, ordered on
    /// the plan, along a drawn line, or in the order they were picked.
    /// </summary>
    internal sealed partial class RenumberWindow : ToolWindow
    {
        private sealed class Line
        {
            public int Order { get; set; }
            public string Id { get; set; } = "";
            public string Level { get; set; } = "";
            public string Old { get; set; } = "";
            public string New { get; set; } = "";
            public string Note { get; set; } = "";
        }

        private static readonly string[] OrderNames = { "Reading order (rows, top to bottom)", "Left to right", "Bottom to top", "Along a picked line", "Order in the selection" };

        private readonly IModel _model;
        private readonly RenumberState _s = RenumberState.Current;
        private readonly List<CategoryInfo> _categories;
        private readonly ObservableCollection<Line> _lines = new ObservableCollection<Line>();
        private ComboBox? _paramCombo;
        private List<ParamInfo> _params = new List<ParamInfo>();
        private List<Assignment> _plan = new List<Assignment>();
        private readonly TextBlock _count = Ui.Text("", Ui.Small, "Faint");

        /// <summary>Set when the window closed so the command can let the user pick a path line.</summary>
        public bool WantsPath { get; private set; }

        public RenumberWindow(IModel model, IntPtr owner)
            : base("Renumber", "Sequential values, in the order you choose", "Fam.Data", Glyphs.Renumber, owner, 1080, 700)
        {
            _model = model;
            var scope = model.Selection.Count > 0 ? Scope.Selection : Scope.ActiveView;
            _categories = model.Categories(scope, includeAnnotation: false);
            if (_s.Category == null || _categories.All(c => c.Name != _s.Category))
                _s.Category = _categories.OrderByDescending(c => c.Count).FirstOrDefault()?.Name;

            SetBody(Build(scope));
            LoadParams();

            AddAction(Ui.Button("Pick a line…", () => { WantsPath = true; Close(); }, glyph: Glyphs.Renumber, tip: "Pick a model or detail line to number along"));
            AddAction(Ui.Button("Renumber", Apply, Weight.Primary, Glyphs.Tick));
        }

        private UIElement Build(Scope scope)
        {
            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("#", "Order", 50));
            grid.Columns.Add(Ui.Column("Element", "Id", 100));
            grid.Columns.Add(Ui.Column("Level", "Level", 140));
            grid.Columns.Add(Ui.Column("Now", "Old", 1, star: true));
            grid.Columns.Add(Ui.Column("Will be", "New", 1, star: true));
            grid.Columns.Add(Ui.Column("", "Note", 1, star: true));
            grid.ItemsSource = _lines;
            var source = Ui.Muted(scope == Scope.Selection ? "Elements: the current selection." : "Elements: everything visible in the active view. Select elements first to number only those.");
            source.Margin = new Thickness(0, 0, 0, 8);
            var data = Widgets.Fill(grid, source, ToolWindow.ListHeader("Preview", _count));

            var f = _s.Format;
            var options = new StackPanel();
            options.Children.Add(Ui.Eyebrow("What to number"));
            var cat = Ui.Combo(_categories.Select(c => c.Name + " (" + c.Count + ")"), null, v =>
            {
                _s.Category = _categories.FirstOrDefault(c => v.StartsWith(c.Name + " (", StringComparison.Ordinal))?.Name;
                LoadParams();
            });
            var idx = _categories.FindIndex(c => c.Name == _s.Category);
            if (idx >= 0) cat.SelectedIndex = idx;
            options.Children.Add(Ui.Labelled("Category", cat, 80));
            _paramCombo = Ui.Combo(Array.Empty<string>(), null, v =>
            {
                _s.ParameterKey = _params.FirstOrDefault(p => p.Name == v)?.Key;
                Preview();
            });
            options.Children.Add(Ui.Labelled("Parameter", _paramCombo, 80));

            options.Children.Add(Ui.Divider());
            options.Children.Add(Ui.Eyebrow("Format"));
            options.Children.Add(Ui.Labelled("Prefix", Bind(Ui.Field(f.Prefix, "e.g. D- or {group}-"), v => f.Prefix = v), 80));
            options.Children.Add(Ui.Labelled("Start at", Bind(Ui.Field(f.Start.ToString(CultureInfo.InvariantCulture)), v => f.Start = Int(v, 1)), 80));
            options.Children.Add(Ui.Labelled("Step", Bind(Ui.Field(f.Step.ToString(CultureInfo.InvariantCulture)), v => f.Step = Int(v, 1)), 80));
            options.Children.Add(Ui.Labelled("Digits", Bind(Ui.Field(f.Digits.ToString(CultureInfo.InvariantCulture)), v => f.Digits = Int(v, 1)), 80));
            options.Children.Add(Ui.Labelled("Suffix", Bind(Ui.Field(f.Suffix), v => f.Suffix = v), 80));
            options.Children.Add(Ui.Labelled("Counter", Ui.Combo(new[] { "1, 2, 3", "A, B, C", "a, b, c" }, null, v =>
            {
                f.Style = v.StartsWith("A", StringComparison.Ordinal) ? CounterStyle.UpperLetters : v.StartsWith("a", StringComparison.Ordinal) ? CounterStyle.LowerLetters : CounterStyle.Numeric;
                Preview();
            }), 80));

            options.Children.Add(Ui.Divider());
            options.Children.Add(Ui.Eyebrow("Order"));
            var order = Ui.Combo(OrderNames, OrderNames[_s.Order], v => { _s.Order = Array.IndexOf(OrderNames, v); Preview(); });
            options.Children.Add(order);
            if (_s.Path != null) options.Children.Add(Spaced(Ui.Muted(Tr.F("A line with {0} points is picked.", _s.Path.Count))));
            options.Children.Add(Spaced(Ui.Check("Restart at each level", _s.PerLevel, v => { _s.PerLevel = v; Preview(); }, "Number each level as its own run. Use {group} in the prefix for the level name.")));

            return ToolWindow.DataWithOptions(data, options);
        }

        private TextBox Bind(TextBox tb, Action<string> set)
        {
            tb.TextChanged += (s, e) => { set(tb.Text); Preview(); };
            return tb;
        }

        private static UIElement Spaced(FrameworkElement e)
        {
            e.Margin = new Thickness(0, 8, 0, 0);
            return e;
        }

        private static int Int(string s, int fallback) => int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var v) ? v : fallback;

        private CategoryInfo? Category => _categories.FirstOrDefault(c => c.Name == _s.Category);

        private void LoadParams()
        {
            var c = Category;
            _params = c == null ? new List<ParamInfo>() : _model.Parameters(c)
                .Where(p => p.Kind == ColumnKind.Instance && (p.ValueKind == ValueKind.Text || p.ValueKind == ValueKind.Integer))
                .ToList();
            if (_paramCombo == null) return;
            _paramCombo.ItemsSource = _params.Select(p => p.Name).ToList();

            var preferred = _params.FirstOrDefault(p => p.Key == _s.ParameterKey)
                ?? _model.NumberKeys.Select(k => _params.FirstOrDefault(p => p.Key == k)).FirstOrDefault(p => p != null)
                ?? _params.FirstOrDefault();
            _s.ParameterKey = preferred?.Key;
            _paramCombo.SelectedItem = preferred?.Name;
            Preview();
        }

        private List<Placed> _placed = new List<Placed>();
        private Dictionary<long, string?> _current = new Dictionary<long, string?>();
        private HashSet<string> _taken = new HashSet<string>(StringComparer.Ordinal);
        private int _unplaced;
        private (string?, string?) _gathered;

        /// <summary>Read locations and values once per category and parameter; Preview only reorders.</summary>
        private void Gather(CategoryInfo c, string key)
        {
            if (_gathered == (c.Name, key)) return;
            _gathered = (c.Name, key);
            _placed = new List<Placed>();
            _unplaced = 0;
            foreach (var l in _model.Locate(c))
            {
                if (l.At == null) { _unplaced++; continue; }
                _placed.Add(new Placed(l.Id, l.At.Value, l.Level));
            }
            var run = _placed.Select(p => p.Id).ToList();
            _current = _model.Values(run, key);

            // Values held by elements of the category outside this run.
            _taken = _model.TakenValues(c, key, new HashSet<long>(run));
        }

        private void Preview()
        {
            if (_paramCombo == null) return;
            _lines.Clear();
            _plan = new List<Assignment>();
            var c = Category;
            var key = _s.ParameterKey;
            if (c == null || key == null) { _count.Text = "nothing to number"; return; }

            Gather(c, key);
            var placed = _placed;
            var current = _current;
            var taken = _taken;
            int unplaced = _unplaced;

            List<Placed> ordered;
            var off = new List<Placed>();
            switch (_s.Order)
            {
                case 1: ordered = Order.ByAxis(placed, xFirst: true, descending: false); break;
                case 2: ordered = Order.ByAxis(placed, xFirst: false, descending: false); break;
                case 3:
                    if (_s.Path == null || _s.Path.Count < 2) { _count.Text = "pick a line first"; Status("Press 'Pick a line…' and pick a model or detail line.", Tone.Warn); return; }
                    ordered = Order.AlongPath(placed, _s.Path, maxOffset: 0, offPath: off);
                    break;
                case 4:
                    var sel = _model.Selection;
                    var byId = placed.ToDictionary(p => p.Id);
                    ordered = sel.Where(byId.ContainsKey).Select(i => byId[i]).ToList();
                    break;
                default: ordered = Order.Reading(placed, _s.RowTolerance); break;
            }

            if (_s.PerLevel)
                ordered = ordered.Select((p, i) => (p, i)).OrderBy(x => x.p.Group, Core.Text.NaturalComparer.Instance).ThenBy(x => x.i).Select(x => x.p).ToList();

            _plan = RenumberPlan.Build(ordered, current, _s.Format, taken, _s.PerLevel);
            for (int i = 0; i < _plan.Count; i++)
            {
                var a = _plan[i];
                _lines.Add(new Line
                {
                    Order = i + 1,
                    Id = a.Id.ToString(CultureInfo.InvariantCulture),
                    Level = a.Group ?? "",
                    Old = a.OldValue ?? "(no parameter)",
                    New = a.NewValue,
                    Note = a.Clashes ? "Already used by another element" : a.OldValue == null ? "Has no such parameter" : a.Changes ? "" : "Unchanged",
                });
            }
            int clashes = _plan.Count(a => a.Clashes);
            _count.Text = unplaced > 0 ? Tr.F("{0} elements, {1} without a location", _plan.Count, unplaced) : Tr.F("{0} elements", _plan.Count);
            Status(clashes > 0 ? Tr.F("{0} new values are already used elsewhere in the category.", clashes) : Tr.F("{0} values will change.", _plan.Count(a => a.Changes)), clashes > 0 ? Tone.Warn : Tone.Neutral);
        }

        private void Apply()
        {
            if (_plan.Count == 0 || _s.ParameterKey == null) { Status("Nothing to number.", Tone.Warn); return; }
            var column = _params.First(p => p.Key == _s.ParameterKey).ToColumn();
            var changes = _plan.Where(a => a.Changes && a.OldValue != null)
                .Select((a, i) => new CellChange(_s.Category ?? "", a.Id, false, column, a.OldValue, a.NewValue, i + 1, 1))
                .ToList();
            if (changes.Count == 0) { Status("Every value is already as shown.", Tone.Good); return; }

            var result = _model.Apply(changes, "CamelRoots renumber");
            if (result.Failures.Count == 0)
            {
                Status(Tr.F("Renumbered {0} elements.", result.Written), Tone.Good);
                _gathered = (null, null);
                Preview();
            }
            else
            {
                Status(Tr.F("Renumbered {0}; {1} failed.", result.Written, result.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Renumber", string.Join("\n", result.Failures.Take(30)));
            }
        }
    }
}
