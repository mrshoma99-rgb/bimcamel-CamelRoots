using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;
using Grid = System.Windows.Controls.Grid;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;
using Condition = CamelRoots.Core.Filtering.Condition;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Smart Filter: find elements by category and parameter rules, then select, isolate or colour
    /// them by value. Rules can be saved as presets and shared as small JSON files.
    /// </summary>
    internal sealed partial class SmartFilterWindow : ToolWindow
    {
        private sealed class Hit
        {
            public Hit(long elementId, string category, string family, string type, string value)
            {
                ElementId = elementId; Id = elementId.ToString(CultureInfo.InvariantCulture); Category = category; Family = family; Type = type; Value = value;
            }
            public long ElementId { get; }
            public string Id { get; }
            public string Category { get; }
            public string Family { get; }
            public string Type { get; }
            public string Value { get; }
        }

        private readonly IModel _model;
        private Scope _scope;
        private readonly ObservableCollection<PickRow<CategoryInfo>> _categories = new ObservableCollection<PickRow<CategoryInfo>>();
        private readonly RuleGroup _rules = new RuleGroup();
        private readonly StackPanel _ruleRows = new StackPanel();
        private readonly List<string> _paramNames = new List<string>();
        private readonly ObservableCollection<Hit> _hits = new ObservableCollection<Hit>();
        private readonly TextBlock _hitCount = Ui.Text("", Ui.Small, "Faint");
        private ComboBox? _colourBy;
        private DataGridTextColumn? _valueColumn;

        public SmartFilterWindow(IModel model, IntPtr owner)
            : base("Smart Filter", "Find elements by category and parameter value", "Fam.Inspect", Glyphs.SmartFilter, owner)
        {
            _model = model;
            _scope = model.Selection.Count > 0 ? Scope.Selection : Scope.ActiveView;

            SetBody(Build());
            LoadCategories();
            AddCondition(new Condition(Pseudo.Type, Op.Contains, ""));

            AddAction(Ui.Button("Colour by value", ColourByValue, glyph: Glyphs.Model, tip: "Give each value of the chosen parameter its own colour in the active view"));
            AddAction(Ui.Button("Reset colours", ResetColours, Weight.Quiet, tip: "Remove the colours this tool set in the active view"));
            AddAction(Ui.Button("Isolate", Isolate, tip: "Temporarily isolate the results in the active view"));
            AddAction(Ui.Button("Select in Revit", SelectInRevit, Weight.Primary, Glyphs.Tick));
        }

        private UIElement Build()
        {
            var scope = Ui.Segments(new[] { "Whole model", "Active view", "Current selection" }, (int)_scope, i => { _scope = (Scope)i; LoadCategories(); });
            var scopeRow = Widgets.Row(Ui.Text("Search in", Ui.Small, "Muted"), scope);
            scopeRow.Margin = new Thickness(0, 0, 0, 10);

            var cats = Widgets.TickList("Categories", _categories, () => { RefreshParamNames(); Find(); }, out _, "Elements");

            // Rules card.
            var match = Ui.Segments(new[] { "All conditions", "Any condition" }, 0, i => { _rules.MatchAll = i == 0; Find(); });
            var head = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 8) };
            head.Children.Add(Ui.Eyebrow("Rules"));
            var matchRow = Widgets.Row(Ui.Text("Match", Ui.Small, "Muted"), match);
            matchRow.Margin = new Thickness(16, -6, 0, 0);
            head.Children.Add(matchRow);
            var load = Ui.Button("Load", LoadPreset, Weight.Quiet, Glyphs.Folder, "Load a saved rule set");
            var save = Ui.Button("Save", SavePreset, Weight.Quiet, Glyphs.Save, "Save these rules to a file");
            DockPanel.SetDock(save, Dock.Right);
            DockPanel.SetDock(load, Dock.Right);
            head.Children.Add(save);
            head.Children.Add(load);

            var add = Ui.Button("Add condition", () => AddCondition(new Condition("", Op.Equals, "")), Weight.Quiet, Glyphs.Add);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            var findBtn = Ui.Button("Find", Find, glyph: Glyphs.Find);
            findBtn.HorizontalAlignment = HorizontalAlignment.Right;
            var actions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(findBtn, Dock.Right);
            actions.Children.Add(findBtn);
            actions.Children.Add(add);

            var rulesCard = Ui.Card(Widgets.Stack(head, _ruleRows, actions));
            rulesCard.Margin = new Thickness(0, 0, 0, 12);

            // Results.
            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("Id", "Id", 90));
            grid.Columns.Add(Ui.Column("Category", "Category", 150));
            grid.Columns.Add(Ui.Column("Family", "Family", 1, star: true));
            grid.Columns.Add(Ui.Column("Type", "Type", 1, star: true));
            _valueColumn = Ui.Column("Value", "Value", 1, star: true);
            grid.Columns.Add(_valueColumn);
            grid.ItemsSource = _hits;
            grid.MouseDoubleClick += (s, e) =>
            {
                if (grid.SelectedItem is Hit h)
                {
                    _model.Select(new[] { h.ElementId });
                    Close();
                }
            };

            _colourBy = Ui.Combo(Array.Empty<string>(), width: 200);
            _colourBy.IsEditable = false;
            var colourRow = Widgets.Row(Ui.Text("Colour by", Ui.Small, "Muted"), _colourBy);
            DockPanel.SetDock(colourRow, Dock.Right);
            var resultsHead = ToolWindow.ListHeader("Results", _hitCount, colourRow);

            var right = Widgets.Fill(grid, rulesCard, resultsHead);
            var body = Widgets.ColumnsSized(14, new[] { new GridLength(280), new GridLength(1, GridUnitType.Star) }, cats, right);
            return Widgets.Fill(body, scopeRow);
        }

        private void LoadCategories()
        {
            var on = new HashSet<string>(_categories.Where(c => c.On).Select(c => c.Name));
            bool first = _categories.Count == 0;
            _categories.Clear();
            foreach (var c in _model.Categories(_scope, includeAnnotation: true))
                _categories.Add(new PickRow<CategoryInfo>(c, c.Name, count: c.Count) { On = first ? _scope != Scope.WholeModel : on.Contains(c.Name) });
            RefreshParamNames();
            Find();
        }

        private void RefreshParamNames()
        {
            _paramNames.Clear();
            _paramNames.AddRange(Pseudo.All);
            var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var c in _categories.Where(c => c.On))
                foreach (var p in _model.Parameters(c.Item, sample: 150))
                    names.Add(p.Name);
            foreach (var n in names) if (!_paramNames.Contains(n)) _paramNames.Add(n);

            foreach (var child in _ruleRows.Children.OfType<FrameworkElement>())
                if (child.Tag is ComboBox combo)
                {
                    var text = combo.SelectedItem as string ?? combo.Text;
                    combo.ItemsSource = null;
                    combo.ItemsSource = _paramNames;
                    combo.SelectedItem = _paramNames.Contains(text) ? text : null;
                }

            if (_colourBy != null)
            {
                var keep = _colourBy.SelectedItem as string;
                _colourBy.ItemsSource = null;
                _colourBy.ItemsSource = _paramNames;
                _colourBy.SelectedItem = !string.IsNullOrEmpty(keep) && _paramNames.Contains(keep!) ? keep : Pseudo.Type;
            }
        }

        private static readonly Op[] Ops = (Op[])Enum.GetValues(typeof(Op));

        private void AddCondition(Condition c)
        {
            _rules.Conditions.Add(c);

            var param = Ui.Dress(new ComboBox { IsEditable = false, IsTextSearchEnabled = true, Width = 200, ItemsSource = _paramNames, SelectedItem = c.Parameter, Margin = new Thickness(0, 0, 8, 0) });
            param.SelectionChanged += (s, e) => { if (param.SelectedItem is string v) c.Parameter = v; };

            var op = Ui.Dress(new ComboBox { Width = 150, Margin = new Thickness(0, 0, 8, 0) });
            foreach (var o in Ops) op.Items.Add(Condition.Describe(o));
            op.SelectedIndex = Array.IndexOf(Ops, c.Op);

            var value = Ui.Field(c.Value, "value");
            value.TextChanged += (s, e) => c.Value = value.Text;
            value.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) Find(); };
            op.SelectionChanged += (s, e) =>
            {
                c.Op = Ops[Math.Max(0, op.SelectedIndex)];
                value.IsEnabled = c.NeedsValue;
            };

            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6), Tag = param };
            var remove = Ui.Button("", () => { _rules.Conditions.Remove(c); _ruleRows.Children.Remove(row); Find(); }, Weight.Quiet, Glyphs.Close, "Remove this condition");
            DockPanel.SetDock(param, Dock.Left);
            DockPanel.SetDock(op, Dock.Left);
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(param);
            row.Children.Add(op);
            row.Children.Add(remove);
            row.Children.Add(value);
            _ruleRows.Children.Add(row);
        }

        private void Find()
        {
            if (_valueColumn == null) return;
            var cats = _categories.Where(c => c.On).Select(c => c.Item).ToList();
            _hits.Clear();
            if (cats.Count == 0)
            {
                _hitCount.Text = "tick a category";
                return;
            }

            var show = _rules.Conditions.FirstOrDefault(c => !string.IsNullOrEmpty(c.Parameter))?.Parameter;
            _valueColumn.Header = show ?? "Value";
            var values = _model.Reader();
            int total = 0, matched = 0;
            var hits = new List<Hit>();
            foreach (var c in cats)
            {
                foreach (var e in c.Elements)
                {
                    total++;
                    var src = values.For(e);
                    if (!_rules.Evaluate(src)) continue;
                    matched++;
                    string shown = "";
                    if (show != null && src.TryGet(show, out var v)) shown = v ?? "";
                    hits.Add(new Hit(e, c.Name, values.Family(e), values.Type(e), shown));
                }
            }
            foreach (var h in hits) _hits.Add(h);
            _hitCount.Text = matched.ToString("N0", CultureInfo.CurrentCulture) + " of " + total.ToString("N0", CultureInfo.CurrentCulture);
            Status(matched == 0 ? "No element matches." : matched.ToString("N0", CultureInfo.CurrentCulture) + " elements match.", matched == 0 ? Tone.Warn : Tone.Neutral);
        }

        private List<long> HitIds() => _hits.Select(h => h.ElementId).ToList();

        private void SelectInRevit()
        {
            if (_hits.Count == 0) { Status("Nothing to select.", Tone.Warn); return; }
            _model.Select(HitIds());
            Close();
        }

        private void Isolate()
        {
            if (_hits.Count == 0) { Status("Nothing to isolate.", Tone.Warn); return; }
            var view = _model.Isolate(HitIds());
            Status("Isolated " + _hits.Count + " elements in " + view + ". Reset temporary isolation in Revit to undo.", Tone.Good);
        }

        private void ColourByValue()
        {
            var param = _colourBy?.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(param)) { Status("Choose a parameter to colour by.", Tone.Warn); return; }
            if (_hits.Count == 0) { Status("Nothing to colour.", Tone.Warn); return; }

            var values = _model.Reader();
            var byValue = new Dictionary<string, List<long>>(StringComparer.Ordinal);
            foreach (var h in _hits)
            {
                values.For(h.ElementId).TryGet(param!, out var v);
                var key = (v ?? string.Empty).Trim();
                if (!byValue.TryGetValue(key, out var list)) byValue[key] = list = new List<long>();
                list.Add(h.ElementId);
            }

            var colours = ValueColors.Assign(byValue.Keys);
            _model.Colour(colours.Select(kv => new KeyValuePair<Rgb, List<long>>(kv.Value, byValue[kv.Key])).ToList());
            Status("Coloured " + _hits.Count + " elements by " + param + ": " + colours.Count + " values.", Tone.Good);
        }

        private void ResetColours()
        {
            if (_hits.Count == 0) return;
            _model.ResetColours(HitIds());
            Status("Cleared overrides on " + _hits.Count + " elements.", Tone.Good);
        }

        private static string PresetFolder()
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIMCamel", "CamelRoots", "Filters");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private void SavePreset()
        {
            var dlg = new SaveFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = PresetFolder(), FileName = "Filter.json" };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName, _rules.ToJson());
            Status("Saved " + Path.GetFileName(dlg.FileName), Tone.Good);
        }

        private void LoadPreset()
        {
            var dlg = new OpenFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = PresetFolder() };
            if (dlg.ShowDialog(this) != true) return;
            RuleGroup loaded;
            try { loaded = RuleGroup.FromJson(File.ReadAllText(dlg.FileName)); }
            catch (Exception ex) { Status("Could not read the filter: " + ex.Message, Tone.Bad); return; }

            _rules.Conditions.Clear();
            _ruleRows.Children.Clear();
            _rules.MatchAll = loaded.MatchAll;
            foreach (var c in loaded.Conditions) AddCondition(c);
            Find();
            Status("Loaded " + Path.GetFileName(dlg.FileName), Tone.Good);
        }
    }
}
