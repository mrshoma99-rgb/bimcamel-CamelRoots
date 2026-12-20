using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;
using Condition = CamelRoots.Core.Filtering.Condition;
using Grid = System.Windows.Controls.Grid;

namespace CamelRoots.Tools
{
    internal sealed partial class SmartFilterWindow
    {
        private static readonly GridLength Left = new GridLength(330);

        private UIElement Layout(int tab, FrameworkElement left, FrameworkElement right, bool scopeSelection = true)
        {
            var p = P(tab);
            var scope = scopeSelection
                ? Widgets.ScopeRow(p.Scope, s => { p.Scope = s; Rescope(tab); })
                : Ui.Segments(new[] { "Whole Model", "Active View" }, p.Scope == Scope.ActiveView ? 1 : 0, i => { p.Scope = i == 1 ? Scope.ActiveView : Scope.WholeModel; Rescope(tab); });
            scope.Margin = new Thickness(0, 0, 0, 10);
            return Widgets.Fill(Widgets.ColumnsSized(12, new[] { Left, new GridLength(1, GridUnitType.Star) }, left, right), scope);
        }

        private void Rescope(int tab)
        {
            switch (tab)
            {
                case TabContains: LoadCategories(tab); LoadContainers(); break;
                case TabRuleFilters: LoadCategories(tab, RuleFilterCategory); break;
                case TabSelections: LoadCategories(tab, SelectionCategory); break;
                case TabVisualize: LoadCategories(tab); LoadVisualizeParams(); break;
                default: LoadCategories(tab); RunTab(tab); break;
            }
        }

        private void RunTab(int tab)
        {
            switch (tab)
            {
                case TabFilter: RunFilter(); break;
                case TabRules: RunRules(); break;
                case TabLevels: RunLevels(); break;
                case TabRuleFilters: RunRuleFilters(); break;
                case TabSelections: RunSelections(); break;
            }
        }

        // ── Filter ──

        private ComboBox? _paramType, _byValue, _op;
        private TextBox? _value;
        private List<string> _knownValues = new List<string>();
        private bool _filterApplied;
        private List<ParamInfo> _filterParams = new List<ParamInfo>();

        private UIElement FilterTab()
        {
            LoadCategories(TabFilter, c => P(TabFilter).Scope != Scope.WholeModel || c.Count > 0);
            var cats = CategoryList(TabFilter, () => { LoadFilterParams(); RunFilter(); });

            _paramType = Ui.Combo(new[] { "Both", "Instance", "Type" }, "Both", _ => LoadFilterParams());
            _byValue = Ui.Combo(Array.Empty<string>());
            _byValue.SelectionChanged += (s, e) => { LoadOps(); LoadValues(); };
            _op = Ui.Combo(Array.Empty<string>());
            _value = Ui.Field("", "Value (press ↓ for the model's values)");
            _value.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Down && e.Key != System.Windows.Input.Key.Right) return;
                if (e.Key == System.Windows.Input.Key.Right && _value.CaretIndex < _value.Text.Length) return;
                ShowValueMenu();
                e.Handled = true;
            };
            var clear = Ui.Button("Clear", ClearFilter, Weight.Secondary);
            var go = Ui.Button("Filter", () => { _filterApplied = true; RunFilter(); }, Weight.Primary, Glyphs.Filter);
            var buttons = Widgets.ColumnsSized(8, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, clear, go);
            buttons.Margin = new Thickness(0, 8, 0, 0);
            var card = Widgets.Group("Filter",
                Ui.Labelled("Parameter Type", _paramType, 104),
                Ui.Labelled("Filter By Value", _byValue, 104),
                Ui.Labelled("", _op, 104),
                Ui.Labelled("", _value, 104),
                buttons);
            card.Margin = new Thickness(0, 10, 0, 0);
            LoadFilterParams();
            RunFilter();
            return Layout(TabFilter, Widgets.ScrollColumn(cats, card, 190), Results(TabFilter));
        }

        private void LoadFilterParams()
        {
            if (_byValue == null || _paramType == null) return;
            var keep = _byValue.SelectedItem as string;
            var scope = (_paramType.SelectedItem as string) switch { "Instance" => ParamScope.Instance, "Type" => ParamScope.Type, _ => ParamScope.Both };
            var names = new List<string> { Pseudo.FamilyAndType, Pseudo.Family, Pseudo.Type, Pseudo.Level };
            var seen = new Dictionary<string, ParamInfo>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var c in P(TabFilter).Categories.Where(c => c.On))
                foreach (var p in _model.Parameters(c.Item, sample: 150))
                    if ((scope == ParamScope.Both || (scope == ParamScope.Type) == p.OnType) && !seen.ContainsKey(p.Name)) seen[p.Name] = p;
            _filterParams = seen.Values.OrderBy(p => p.Name, Core.Text.NaturalComparer.Instance).ToList();
            names.AddRange(_filterParams.Select(p => p.Name).Where(n => !names.Contains(n)));
            _byValue.ItemsSource = names;
            _byValue.SelectedItem = keep != null && names.Contains(keep) ? keep : Pseudo.FamilyAndType;
        }

        private bool IsNumeric(string? name)
        {
            var p = _filterParams.FirstOrDefault(x => x.Name == name);
            return p != null && (p.ValueKind == ValueKind.Number || p.ValueKind == ValueKind.Integer);
        }

        private void LoadOps()
        {
            if (_op == null || _byValue == null) return;
            var keep = _op.SelectedItem as string;
            var ops = FilterOps.For(IsNumeric(_byValue.SelectedItem as string)).Select(o => Tr.T(Condition.Describe(o))).ToList();
            _op.ItemsSource = ops;
            _op.SelectedItem = keep != null && ops.Contains(keep) ? keep : ops[0];
        }

        /// <summary>The values the chosen parameter holds on the ticked categories, to pick from.</summary>
        private void LoadValues()
        {
            if (_value == null || _byValue == null) return;
            var name = _byValue.SelectedItem as string;
            if (name == null) return;
            var reader = _model.Reader();
            var values = new SortedSet<string>(Core.Text.NaturalComparer.Instance);
            foreach (var id in Candidates(TabFilter).Take(5000))
                if (reader.For(id).TryGet(name, out var v) && !string.IsNullOrWhiteSpace(v)) { values.Add(v!.Trim()); if (values.Count >= 300) break; }
            _knownValues = values.ToList();
        }

        private void ShowValueMenu()
        {
            if (_value == null) return;
            var q = _value.Text.Trim();
            var menu = new ContextMenu { PlacementTarget = _value, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom, MaxHeight = 320 };
            foreach (var v in _knownValues.Where(v => q.Length == 0 || v.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).Take(200))
            {
                var item = new MenuItem { Header = v };
                item.Click += (s, e) => { _value.Text = v; _value.CaretIndex = v.Length; };
                menu.Items.Add(item);
            }
            if (menu.Items.Count == 0) menu.Items.Add(new MenuItem { Header = Tr.T("No matching values"), IsEnabled = false });
            menu.IsOpen = true;
        }

        private Condition? FilterCondition()
        {
            if (!_filterApplied || _byValue?.SelectedItem is not string name || _op == null) return null;
            var ops = FilterOps.For(IsNumeric(name));
            int i = Math.Max(0, _op.SelectedIndex);
            return new Condition(name, ops[Math.Min(i, ops.Length - 1)], _value?.Text ?? "");
        }

        private void RunFilter()
        {
            var ids = Candidates(TabFilter);
            var c = FilterCondition();
            if (c != null)
            {
                var reader = _model.Reader();
                ids = ids.Where(id => c.Evaluate(reader.For(id))).ToList();
            }
            ShowResults(TabFilter, ids);
        }

        private void ClearFilter()
        {
            _filterApplied = false;
            if (_value != null) _value.Text = "";
            if (_paramType != null) _paramType.SelectedItem = "Both";
            RunFilter();
        }

        // ── Rules & Sets ──

        // Built on first use, after the base constructor has chosen the language. Compact, so a
        // rule row fits the left panel.
        private RuleEditor? _ruleEditor;
        private RuleEditor _editor => _ruleEditor ??= new RuleEditor("Rule", compact: true);
        private bool _rulesApplied;

        private UIElement RulesTab()
        {
            LoadCategories(TabRules, c => c.Count > 0);
            var cats = CategoryList(TabRules, () => { LoadRuleParams(); RunRules(); });
            _editor.Add(new Condition(Pseudo.Type, Op.Contains, ""));
            _editor.Submitted += () => { _rulesApplied = true; RunRules(); };
            var open = Ui.Button("", OpenRules, Weight.Quiet, Glyphs.Folder, "Open saved rules");
            var save = Ui.Button("", SaveRules, Weight.Quiet, Glyphs.Save, "Save these rules to a file");
            // The match choice takes the room the two icons leave; it wraps inside its own cell.
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(_editor.MatchRow, 0);
            Grid.SetColumn(open, 1);
            Grid.SetColumn(save, 2);
            head.Children.Add(_editor.MatchRow);
            head.Children.Add(open);
            head.Children.Add(save);
            var clear = Ui.Button("Clear", ClearRules, Weight.Secondary);
            var go = Ui.Button("Filter", () => { _rulesApplied = true; RunRules(); }, Weight.Primary, Glyphs.Filter);
            var buttons = Widgets.ColumnsSized(8, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, clear, go);
            buttons.Margin = new Thickness(0, 8, 0, 0);
            var scroll = new ScrollViewer { Content = _editor.Rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 250 };
            var card = Widgets.Group("Rules & Sets", head, scroll, _editor.AddButton, buttons);
            card.Margin = new Thickness(0, 10, 0, 0);
            LoadRuleParams();
            RunRules();
            return Layout(TabRules, Widgets.ScrollColumn(cats, card, 190), Results(TabRules));
        }

        private void LoadRuleParams()
        {
            var names = new List<string>(Pseudo.All);
            var set = new SortedSet<string>(Core.Text.NaturalComparer.Instance);
            foreach (var c in P(TabRules).Categories.Where(c => c.On))
                foreach (var p in _model.Parameters(c.Item, sample: 150)) set.Add(p.Name);
            names.AddRange(set.Where(n => !names.Contains(n)));
            _editor.SetParameters(names);
        }

        private void RunRules()
        {
            var ids = Candidates(TabRules);
            if (_rulesApplied && !_editor.IsEmpty)
            {
                var reader = _model.Reader();
                ids = _editor.Rules.Matching(ids, id => reader.For(id));
            }
            ShowResults(TabRules, ids);
        }

        private void ClearRules()
        {
            _rulesApplied = false;
            _editor.Load(new RuleGroup { Conditions = { new Condition(Pseudo.Type, Op.Contains, "") } });
            RunRules();
        }

        private void SaveRules()
        {
            var dlg = new SaveFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = RuleEditor.PresetFolder(), FileName = "Rules.json" };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName, _editor.Rules.ToJson());
            Status(Tr.F("Saved {0}", Path.GetFileName(dlg.FileName)), Tone.Good);
        }

        private void OpenRules()
        {
            var dlg = new OpenFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = RuleEditor.PresetFolder() };
            if (dlg.ShowDialog(this) != true) return;
            try { _editor.Load(RuleGroup.FromJson(File.ReadAllText(dlg.FileName))); }
            catch (Exception ex) { Status(Tr.F("Could not read the filter: {0}", ex.Message), Tone.Bad); return; }
            _rulesApplied = true;
            RunRules();
        }

        // ── Selections ──

        private readonly ObservableCollection<PickRow<SavedSelectionItem>> _selections = new ObservableCollection<PickRow<SavedSelectionItem>>();
        private bool _selectionsLoaded;

        private UIElement SelectionsTab()
        {
            LoadSelections();
            var list = Widgets.TickList("Select Selection", _selections, () => { LoadCategories(TabSelections, SelectionCategory); foreach (var c in P(TabSelections).Categories) c.On = true; RunSelections(); },
                out var selGrid, "Elements", hideUnchecked: true);
            var cats = CategoryList(TabSelections, RunSelections);
            var left = Widgets.Fill(cats, new UIElement[0]).WithTop(list, 230);
            RunSelections();
            return Layout(TabSelections, left, Results(TabSelections), scopeSelection: false);
        }

        private void LoadSelections()
        {
            var on = new HashSet<long>(_selections.Where(s => s.On).Select(s => s.Item.Id));
            _selections.Clear();
            foreach (var s in _model.Selections())
                _selections.Add(new PickRow<SavedSelectionItem>(s, s.Name, count: s.Ids.Count) { On = on.Contains(s.Id) });
            _selectionsLoaded = true;
        }

        private HashSet<long> SelectedSaved() => new HashSet<long>(_selections.Where(s => s.On).SelectMany(s => s.Item.Ids));

        private bool SelectionCategory(CategoryInfo c)
        {
            var ids = SelectedSaved();
            return ids.Count > 0 && c.Elements.Any(ids.Contains);
        }

        private void RunSelections()
        {
            var saved = SelectedSaved();
            ShowResults(TabSelections, Candidates(TabSelections).Where(saved.Contains).ToList());
        }

        // ── Rule Filters ──

        private readonly ObservableCollection<PickRow<RuleFilterItem>> _ruleFilters = new ObservableCollection<PickRow<RuleFilterItem>>();

        private UIElement RuleFiltersTab()
        {
            foreach (var f in _model.RuleFilters())
                _ruleFilters.Add(new PickRow<RuleFilterItem>(f, f.Name, count: f.Categories.Count));
            var list = Widgets.TickList("Select Rule-based Filters", _ruleFilters, () => { LoadCategories(TabRuleFilters, RuleFilterCategory); foreach (var c in P(TabRuleFilters).Categories) c.On = true; RunRuleFilters(); },
                out var ruleGrid, "Categories", hideUnchecked: true);
            var cats = CategoryList(TabRuleFilters, RunRuleFilters);
            var left = Widgets.Fill(cats, new UIElement[0]).WithTop(list, 230);
            RunRuleFilters();
            return Layout(TabRuleFilters, left, Results(TabRuleFilters), scopeSelection: false);
        }

        private bool RuleFilterCategory(CategoryInfo c) => _ruleFilters.Any(f => f.On && f.Item.Categories.Contains(c.Id));

        private void RunRuleFilters()
        {
            var candidates = Candidates(TabRuleFilters);
            var passing = new HashSet<long>();
            if (candidates.Count > 0)
                foreach (var f in _ruleFilters.Where(f => f.On)) passing.UnionWith(_model.Passing(f.Item.Id, candidates));
            ShowResults(TabRuleFilters, candidates.Where(passing.Contains).ToList());
        }

        // ── Levels ──

        private sealed class LevelRuleRow : Notify
        {
            private string _kind = "Level", _side = "Above", _name = "";
            public string Kind { get => _kind; set => Set(ref _kind, value); }
            public string Side { get => _side; set => Set(ref _side, value); }
            public string Name { get => _name; set => Set(ref _name, value); }
        }

        private readonly ObservableCollection<LevelRuleRow> _levelRules = new ObservableCollection<LevelRuleRow>();
        private List<LevelRef> _levelRefs = new List<LevelRef>();
        private ComboBox? _levelMatch;
        private bool _levelsApplied;

        private static string RefName(LevelRef r) => r.Name.Length > 0 ? r.Name : Tr.F("Reference Plane {0}", r.Id);

        private UIElement LevelsTab()
        {
            _levelRefs = _model.LevelRefs();
            LoadCategories(TabLevels, c => c.Count > 0);
            var cats = CategoryList(TabLevels, RunLevels);
            _levelMatch = Ui.Combo(new[] { "AND (all rules must be true)", "OR (any rule can be true)" }, "AND (all rules must be true)", width: 200);
            var rule = Ui.Button("Rule", () => _levelRules.Add(new LevelRuleRow { Name = _levelRefs.Where(r => r.Kind == LevelRefKind.Level).Select(RefName).FirstOrDefault() ?? "" }), Weight.Quiet, Glyphs.Add);
            var head = Widgets.Row(_levelMatch, rule);

            _levelRows = new StackPanel();
            _levelRules.CollectionChanged += (s2, e2) => RebuildLevelRows();
            var g = new ScrollViewer { Content = _levelRows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MinHeight = 96, MaxHeight = 200, Margin = new Thickness(0, 8, 0, 0) };

            var clear = Ui.Button("Clear", ClearLevels, Weight.Secondary);
            var go = Ui.Button("Filter", () => { _levelsApplied = true; RunLevels(); }, Weight.Primary, Glyphs.Filter);
            var buttons = Widgets.ColumnsSized(8, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, clear, go);
            buttons.Margin = new Thickness(0, 8, 0, 0);
            var card = Widgets.Group("Find Elements", head, g, buttons);
            card.Margin = new Thickness(0, 10, 0, 0);
            _levelRules.Add(new LevelRuleRow { Name = _levelRefs.Where(r => r.Kind == LevelRefKind.Level).Select(RefName).FirstOrDefault() ?? "" });
            RunLevels();
            return Layout(TabLevels, Widgets.ScrollColumn(cats, card, 190), Results(TabLevels), scopeSelection: false);
        }

        private StackPanel? _levelRows;

        /// <summary>One line per rule: Level or Reference Plane, Above or Below, and which one.</summary>
        private void RebuildLevelRows()
        {
            if (_levelRows == null) return;
            _levelRows.Children.Clear();
            var names = _levelRefs.Select(RefName).ToList();
            foreach (var r in _levelRules.ToList())
            {
                var kind = Ui.Combo(new[] { "Level", "Reference Plane" }, r.Kind, v => r.Kind = v);
                var side = Ui.Combo(new[] { "Above", "Below" }, r.Side, v => r.Side = v);
                var name = Ui.Combo(names, r.Name, v => r.Name = v);
                var bin = Ui.Button("", () => _levelRules.Remove(r), Weight.Quiet, Glyphs.Bin, "Remove this rule");
                // Two lines, so each combo has real width in the narrow card: kind and side (and the
                // bin) above, the level's name across the full width below.
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                kind.Margin = new Thickness(0, 0, 6, 4);
                side.Margin = new Thickness(0, 0, 6, 4);
                bin.Margin = new Thickness(0, 0, 0, 4);
                Grid.SetColumn(side, 1);
                Grid.SetColumn(bin, 2);
                Grid.SetRow(name, 1);
                Grid.SetColumnSpan(name, 3);
                row.Children.Add(kind);
                row.Children.Add(side);
                row.Children.Add(bin);
                row.Children.Add(name);
                _levelRows.Children.Add(row);
            }
        }

        private List<LevelRule> LevelRuleList() => _levelRules.Select(r =>
        {
            var kind = r.Kind == Tr.T("Reference Plane") || r.Kind == "Reference Plane" ? LevelRefKind.ReferencePlane : LevelRefKind.Level;
            var match = _levelRefs.FirstOrDefault(x => RefName(x) == r.Name);
            return new LevelRule { Kind = match?.Kind ?? kind, Above = r.Side == "Above" || r.Side == Tr.T("Above"), Name = match?.Name ?? r.Name, Id = match?.Id ?? 0 };
        }).ToList();

        private void RunLevels()
        {
            var ids = Candidates(TabLevels);
            if (_levelsApplied && _levelRules.Count > 0)
            {
                var rules = LevelRuleList();
                var unknown = LevelRules.Unknown(rules, _levelRefs);
                if (unknown.Count > 0) { Status(Tr.F("No level or reference plane is called {0}.", unknown[0]), Tone.Warn); return; }
                bool all = _levelMatch?.SelectedIndex != 1;
                var heights = _model.Heights(ids);
                ids = ids.Where(id => heights.TryGetValue(id, out var h) && LevelRules.Matches(h.Key, h.Value, rules, all, _levelRefs)).ToList();
            }
            ShowResults(TabLevels, ids);
        }

        private void ClearLevels()
        {
            _levelsApplied = false;
            _levelRules.Clear();
            _levelRules.Add(new LevelRuleRow { Name = _levelRefs.Where(r => r.Kind == LevelRefKind.Level).Select(RefName).FirstOrDefault() ?? "" });
            RunLevels();
        }
    }

    internal static class SmartFilterLayout
    {
        /// <summary>Dock a fixed panel under a filling one.</summary>
        public static DockPanel WithBottom(this DockPanel fill, UIElement bottom)
        {
            var child = fill.Children[fill.Children.Count - 1];
            fill.Children.Remove(child);
            DockPanel.SetDock(bottom, Dock.Bottom);
            fill.Children.Add(bottom);
            fill.Children.Add(child);
            return fill;
        }

        /// <summary>Put a list of fixed height above a filling one, with a gap.</summary>
        public static DockPanel WithTop(this DockPanel fill, UIElement top, double height)
        {
            var child = fill.Children[fill.Children.Count - 1];
            fill.Children.Remove(child);
            var box = new Border { Height = height, Margin = new Thickness(0, 0, 0, 10), Child = top };
            DockPanel.SetDock(box, Dock.Top);
            fill.Children.Add(box);
            fill.Children.Add(child);
            return fill;
        }
    }
}
