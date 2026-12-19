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
        private readonly RuleEditor _editor = new RuleEditor();
        private RuleGroup _rules => _editor.Rules;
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
            _editor.Add(new Condition(Pseudo.Type, Op.Contains, ""));

            AddAction(Ui.Button("Colour by value", ColourByValue, glyph: Glyphs.Model, tip: "Give each value of the chosen parameter its own colour in the active view"));
            AddAction(Ui.Button("Reset colours", ResetColours, Weight.Quiet, tip: "Remove the colours this tool set in the active view"));
            AddAction(Ui.Button("Isolate", Isolate, tip: "Temporarily isolate the results in the active view"));
            AddAction(Ui.Button("Select in Revit", SelectInRevit, Weight.Primary, Glyphs.Tick));
        }

        private UIElement Build()
        {
            var scope = Ui.Segments(new[] { "Whole model", "Active view", "Current selection" }, (int)_scope, i => { _scope = (Scope)i; LoadCategories(); });
            var scopeRow = Widgets.Row(Ui.Label("Search in"), scope);
            scopeRow.Margin = new Thickness(0, 0, 0, 10);

            var cats = Widgets.TickList("Categories", _categories, () => { RefreshParamNames(); Find(); }, out _, "Elements");

            // Rules card.
            _editor.Submitted += Find;
            var head = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 0, 0, 8) };
            head.Children.Add(Ui.Eyebrow("Rules"));
            var matchRow = _editor.MatchRow;
            matchRow.Margin = new Thickness(16, -6, 0, 0);
            head.Children.Add(matchRow);
            var load = Ui.Button("Load", LoadPreset, Weight.Quiet, Glyphs.Folder, "Load a saved rule set");
            var save = Ui.Button("Save", SavePreset, Weight.Quiet, Glyphs.Save, "Save these rules to a file");
            DockPanel.SetDock(save, Dock.Right);
            DockPanel.SetDock(load, Dock.Right);
            head.Children.Add(save);
            head.Children.Add(load);

            var add = _editor.AddButton;
            var findBtn = Ui.Button("Find", Find, glyph: Glyphs.Find);
            findBtn.HorizontalAlignment = HorizontalAlignment.Right;
            var actions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 4, 0, 0) };
            DockPanel.SetDock(findBtn, Dock.Right);
            actions.Children.Add(findBtn);
            actions.Children.Add(add);

            var rulesCard = Ui.Card(Widgets.Stack(head, _editor.Rows, actions));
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
            var colourRow = Widgets.Row(Ui.Label("Colour by"), _colourBy);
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

            _editor.SetParameters(_paramNames);

            if (_colourBy != null)
            {
                var keep = _colourBy.SelectedItem as string;
                _colourBy.ItemsSource = null;
                _colourBy.ItemsSource = _paramNames;
                _colourBy.SelectedItem = !string.IsNullOrEmpty(keep) && _paramNames.Contains(keep!) ? keep : Pseudo.Type;
            }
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
            _hitCount.Text = Tr.F("{0} of {1}", matched.ToString("N0", CultureInfo.CurrentCulture), total.ToString("N0", CultureInfo.CurrentCulture));
            Status(matched == 0 ? "No element matches." : Tr.F("{0} elements match.", matched.ToString("N0", CultureInfo.CurrentCulture)), matched == 0 ? Tone.Warn : Tone.Neutral);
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
            Status(Tr.F("Isolated {0} elements in {1}. Reset temporary isolation in Revit to undo.", _hits.Count, view), Tone.Good);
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
            Status(Tr.F("Coloured {0} elements by {1}: {2} values.", _hits.Count, param, colours.Count), Tone.Good);
        }

        private void ResetColours()
        {
            if (_hits.Count == 0) return;
            _model.ResetColours(HitIds());
            Status(Tr.F("Cleared overrides on {0} elements.", _hits.Count), Tone.Good);
        }

        private void SavePreset()
        {
            var dlg = new SaveFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = RuleEditor.PresetFolder(), FileName = "Filter.json" };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName, _rules.ToJson());
            Status(Tr.F("Saved {0}", Path.GetFileName(dlg.FileName)), Tone.Good);
        }

        private void LoadPreset()
        {
            var dlg = new OpenFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = RuleEditor.PresetFolder() };
            if (dlg.ShowDialog(this) != true) return;
            RuleGroup loaded;
            try { loaded = RuleGroup.FromJson(File.ReadAllText(dlg.FileName)); }
            catch (Exception ex) { Status(Tr.F("Could not read the filter: {0}", ex.Message), Tone.Bad); return; }

            _editor.Load(loaded);
            Find();
            Status(Tr.F("Loaded {0}", Path.GetFileName(dlg.FileName)), Tone.Good);
        }
    }
}
