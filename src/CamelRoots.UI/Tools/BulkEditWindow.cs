using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;
using CamelRoots.UI;

using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Bulk Edit: change one parameter on many elements at once (set, find and replace, prefix
    /// and suffix, arithmetic, copy from another parameter, case, clear). Every change is
    /// listed for review before it is written, exactly like a Data Link import, and type
    /// parameters are written once per type.
    /// </summary>
    internal sealed partial class BulkEditWindow : ToolWindow
    {
        private static readonly string[] Ops =
        {
            "Set to", "Find and replace", "Add prefix and suffix", "Add a number", "Multiply by",
            "Copy from another parameter", "UPPER CASE", "lower case", "Clear the value", "Build from other parameters",
        };

        private readonly IModel _model;
        private Scope _scope;
        private readonly ObservableCollection<PickRow<CategoryInfo>> _categories = new ObservableCollection<PickRow<CategoryInfo>>();
        private readonly ObservableCollection<PickRow<ParamInfo>> _params = new ObservableCollection<PickRow<ParamInfo>>();
        private readonly Dictionary<long, List<ParamInfo>> _cache = new Dictionary<long, List<ParamInfo>>();
        private readonly TextBlock _paramCount = Ui.Text("", Ui.Small, "Faint");
        private DataGrid? _paramGrid;
        private readonly ValueEdit _edit = new ValueEdit();
        private ComboBox? _source;
        private bool _onlyEmpty;
        // "Only where": the same rule editor as Smart Filter, so rule sets load in either tool.
        // Built on first use, after the base constructor has chosen the language.
        private RuleEditor? _whereEditor;
        private RuleEditor _where => _whereEditor ??= new RuleEditor("Add condition", compact: true);
        private readonly Dictionary<EditOp, FrameworkElement> _fields = new Dictionary<EditOp, FrameworkElement>();

        public BulkEditWindow(IModel model, IntPtr owner)
            : base("Bulk Edit", "One parameter, many elements", "Fam.Data", Glyphs.BulkEdit, owner, 1120, 700)
        {
            MinWidth = 960;
            MinHeight = 640;
            _model = model;
            _scope = model.Selection.Count > 0 ? Scope.Selection : Scope.WholeModel;
            SetBody(Build());
            LoadCategories();
            AddAction(Ui.Button("Preview", Preview, Weight.Secondary, Glyphs.Find, "Show every new value in the grid; nothing is written yet"));
            AddAction(Ui.Button("Apply", Run, Weight.Primary, Glyphs.Tick, "Write the ticked new values"));
        }

        /// <summary>One element (or type) in the preview: its value now and after the edit.</summary>
        private sealed class PreviewRow : Notify
        {
            private bool _on = true;
            public PreviewRow(CellChange c) { Change = c; }
            public CellChange Change { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Id => Change.TargetId.ToString(CultureInfo.InvariantCulture);
            public string Category => Change.Table;
            public string Element => Change.Table + "  " + Id + (Change.IsType ? "  (" + Kind + ")" : "");
            public string Kind => Change.IsType ? Tr.F("Type ({0} elements)", Change.RowsAffected) : Tr.T("Instance");
            public string Current => Change.OldValue ?? "";
            public string New => Change.NewValue;
        }

        private readonly ObservableCollection<PreviewRow> _preview = new ObservableCollection<PreviewRow>();
        private readonly TextBlock _previewCount = Ui.Text("", Ui.Small, "Faint");
        private ChangeSet? _staged;

        private UIElement PreviewPane()
        {
            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _preview;
            g.Columns.Add(Ui.CheckColumn("On"));
            foreach (var (h, b, w) in new[] { ("Element", nameof(PreviewRow.Element), 0.0), ("Current Value", nameof(PreviewRow.Current), 0.0), ("New Value", nameof(PreviewRow.New), 0.0) })
            {
                var c = w == 0 ? Ui.Column(h, b, 1, star: true) : Ui.Column(h, b, w);
                c.IsReadOnly = true;
                if (w == 0) c.MinWidth = 70;
                g.Columns.Add(c);
            }
            var all = Ui.Button("All", () => { foreach (var r in _preview) r.On = true; }, Weight.Quiet);
            var none = Ui.Button("None", () => { foreach (var r in _preview) r.On = false; }, Weight.Quiet);
            var head = ToolWindow.ListHeader("Preview", _previewCount, all, none);
            var empty = Ui.Muted("Pick the categories, the parameter and the change, then Preview. New values show here before anything is written.");
            empty.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(empty, Dock.Bottom);
            _previewCount.Text = "";
            return Widgets.Fill(g, head);
        }

        /// <summary>Any change to the inputs drops the preview, so Apply never writes old values.</summary>
        private void Stale()
        {
            if (_preview.Count == 0) return;
            _preview.Clear();
            _staged = null;
            _previewCount.Text = "";
            Status("The inputs changed. Preview again to see the new values.");
        }

        private void Preview()
        {
            _preview.Clear();
            _staged = Compute();
            if (_staged == null) { _previewCount.Text = ""; return; }
            foreach (var c in _staged.Changes) _preview.Add(new PreviewRow(c));
            _previewCount.Text = Tr.F("{0} values change", _preview.Count.ToString("N0", CultureInfo.CurrentCulture));
            if (_staged.Changes.Count == 0) Status(Tr.T("No value would change.") + (_staged.Notes.Count > 0 ? " " + _staged.Notes[0].Message : ""), Tone.Warn);
            else Status(Tr.F("{0} new values shown. Untick any to leave alone, then Apply.", _staged.Changes.Count.ToString("N0", CultureInfo.CurrentCulture)) + (_staged.Notes.Count > 0 ? " " + Tr.F("{0} notes.", _staged.Notes.Count) : ""));
        }

        private UIElement Build()
        {
            var scope = Widgets.ScopeRow(_scope, s => { _scope = s; LoadCategories(); });
            var scopeRow = Widgets.Row(Ui.Label("Elements in"), scope);
            scopeRow.Margin = new Thickness(0, 0, 0, 10);

            var cats = Widgets.TickList("Categories", _categories, RefreshParams, out _, "Elements", discipline: c => c.Discipline, hideUnchecked: true);

            var g = Ui.Grid();
            g.SelectionMode = DataGridSelectionMode.Single;
            g.Columns.Add(Widgets.DotColumn());
            g.Columns.Add(Ui.Column("Parameter", "Name", star: true));
            g.Columns.Add(Ui.Column("Kind", "Detail", 120));
            g.ItemsSource = _params;
            g.SelectionChanged += (s, e) => Picked();
            _paramGrid = g;
            var search = Ui.Search(q => Lists.Filter(_params, q), "Search parameters");
            search.Margin = new Thickness(0, 0, 0, 6);
            var paramPane = Widgets.Fill(g, ToolWindow.ListHeader("Parameter to change", _paramCount), search);
            var legend = Widgets.KindLegend();
            var paramWithLegend = Widgets.Fill(paramPane, legend);
            DockPanel.SetDock(legend, Dock.Bottom);

            // Categories over the parameter, as one picker column; the preview beside them.
            var picker = new Grid();
            // The category list carries a filter, a search and a tick box above its rows, so it gets more room.
            picker.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star), MinHeight = 190 });
            picker.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            picker.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star), MinHeight = 140 });
            Grid.SetRow(cats, 0);
            Grid.SetRow(paramWithLegend, 2);
            picker.Children.Add(cats);
            picker.Children.Add(paramWithLegend);
            var lists = Widgets.ColumnsSized(14, new[] { new GridLength(280), new GridLength(1, GridUnitType.Star) }, picker, PreviewPane());
            return Widgets.Fill(ToolWindow.DataWithOptions(lists, Options()), scopeRow);
        }

        private TokenBuilder? _formula;

        private UIElement Options()
        {
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Change"));
            var op = Ui.Combo(Ops, Ops[0], v => Show((EditOp)Array.IndexOf(Ops, v)));
            System.Windows.Automation.AutomationProperties.SetName(op, "Operation");
            o.Children.Add(op);
            o.Children.Add(Ui.Divider());

            Fields(EditOp.Set, Field("Value", "", t => _edit.Text = t));
            var regex = Ui.Check("Use a pattern (regular expression)", false, v => _edit.Regex = v);
            Fields(EditOp.Replace, Field("Find", "", t => _edit.Text = t), Field("Replace with", "", t => _edit.With = t), regex);
            Fields(EditOp.Affix, Field("Prefix", "", t => _edit.Prefix = t), Field("Suffix", "", t => _edit.Suffix = t));
            Fields(EditOp.Add, Field("Add", "0", t => _edit.Number = Num(t)), Ui.Muted("Use a negative number to subtract. The value keeps its units: 3200 mm + 100 = 3300 mm."));
            Fields(EditOp.Multiply, Field("Multiply by", "1", t => _edit.Number = Num(t)), Ui.Muted("1.1 adds ten per cent. The result keeps the value's decimals."));
            _source = Ui.Combo(Array.Empty<string>());
            System.Windows.Automation.AutomationProperties.SetName(_source, "Source");
            _formula = new TokenBuilder("{Level} - {value}", new List<(string, string)> { ("value", "Current value"), ("n", "Position") }, "Formula");
            _formula.Changed += t => { _edit.Text = t; Stale(); };
            _pending.Add(() => _edit.Text = _formula.Pattern);
            Fields(EditOp.Formula, _formula, Ui.Muted("Pick any parameter of the category from the list. The new value is built from each element's own values."));
            Fields(EditOp.CopyFrom, Ui.Labelled("From", _source, 90), Field("Prefix", "", t => _edit.Prefix = t), Field("Suffix", "", t => _edit.Suffix = t));
            foreach (var kv in _fields) o.Children.Add(kv.Value);

            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Only where"));
            o.Children.Add(Ui.Muted("Leave this empty to change every element of the ticked categories."));
            _where.MatchRow.Margin = new Thickness(0, 6, 0, 8);
            o.Children.Add(_where.MatchRow);
            o.Children.Add(_where.Rows);
            // Add on the left, the rule-set file actions on the right, like Smart Filter's rules card.
            var load = Ui.Button("Load", LoadRules, Weight.Quiet, Glyphs.Folder, "Load a rule set saved in Smart Filter or here");
            var save = Ui.Button("Save", SaveRules, Weight.Quiet, Glyphs.Save, "Save these conditions as a rule set");
            // A wrapping row: in a narrow options column or in Italian the buttons drop to a second line.
            var whereFoot = new WrapPanel();
            whereFoot.Children.Add(_where.AddButton);
            whereFoot.Children.Add(load);
            whereFoot.Children.Add(save);
            o.Children.Add(whereFoot);
            _where.Changed += () => { Stale(); WhereChanged(); };
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Check("Only change empty values", false, v => { _onlyEmpty = v; Stale(); }, "Leave elements that already have a value alone"));
            var note = Ui.Muted("Preview shows every new value in the grid. Apply writes the ticked ones as one undo step.");
            note.Margin = new Thickness(0, 0, 0, 8);
            o.Children.Add(note);
            Show(EditOp.Set);
            return o;
        }

        private void WhereChanged()
        {
            if (!_where.Rules.HasRules) return;
            var cats = _categories.Where(c => c.On).Select(c => c.Item).ToList();
            if (cats.Count == 0) return;
            int total = cats.Sum(c => c.Count);
            int hit = Where(cats.SelectMany(c => c.Elements)).Count;
            Status(Tr.F("{0} of {1} elements match the conditions.", hit.ToString("N0", CultureInfo.CurrentCulture), total.ToString("N0", CultureInfo.CurrentCulture)), hit == 0 ? Tone.Warn : Tone.Neutral);
        }

        private List<long> Where(IEnumerable<long> ids)
        {
            var reader = _model.Reader();
            return _where.Rules.Matching(ids, reader.For);
        }

        private void SaveRules()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = RuleEditor.PresetFolder(), FileName = "Filter.json" };
            if (dlg.ShowDialog(this) != true) return;
            System.IO.File.WriteAllText(dlg.FileName, _where.Rules.ToJson());
            Status(Tr.F("Saved {0}", System.IO.Path.GetFileName(dlg.FileName)), Tone.Good);
        }

        private void LoadRules()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "CamelRoots filter (*.json)|*.json", InitialDirectory = RuleEditor.PresetFolder() };
            if (dlg.ShowDialog(this) != true) return;
            try { _where.Load(RuleGroup.FromJson(System.IO.File.ReadAllText(dlg.FileName))); }
            catch (Exception ex) { Status(Tr.F("Could not read the rule set: {0}", ex.Message), Tone.Bad); return; }
            Status(Tr.F("Loaded {0}", System.IO.Path.GetFileName(dlg.FileName)), Tone.Good);
        }

        private static double Num(string t) => double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;

        // Each operation's fields push their values again when it is picked, so text typed for
        // one operation never leaks into another that shares a ValueEdit property.
        private readonly List<Action> _pending = new List<Action>();
        private readonly Dictionary<EditOp, List<Action>> _reapply = new Dictionary<EditOp, List<Action>>();

        private FrameworkElement Field(string label, string value, Action<string> changed)
        {
            var f = Ui.Field(value);
            f.TextChanged += (s, e) => { changed(f.Text); Stale(); };
            _pending.Add(() => changed(f.Text));
            return Ui.Labelled(label, f, 90);
        }

        private void Fields(EditOp op, params UIElement[] children)
        {
            var p = Panel(children);
            _fields[op] = p;
            _reapply[op] = new List<Action>(_pending);
            _pending.Clear();
        }

        private static StackPanel Panel(params UIElement[] children)
        {
            var p = Widgets.Stack(children);
            p.Margin = new Thickness(0, 0, 0, 4);
            return p;
        }

        private void Show(EditOp op)
        {
            Stale();
            _edit.Op = op;
            _edit.Regex = false;
            if (_reapply.TryGetValue(op, out var again)) foreach (var a in again) a();
            if (op == EditOp.Replace && _fields[op] is Panel p) foreach (var c in p.Children) if (c is CheckBox cb) _edit.Regex = cb.IsChecked == true;
            foreach (var kv in _fields) kv.Value.Visibility = kv.Key == op ? Visibility.Visible : Visibility.Collapsed;
        }

        private void LoadCategories()
        {
            var keep = new HashSet<string>(_categories.Where(c => c.On).Select(c => c.Name));
            _categories.Clear();
            _cache.Clear();
            foreach (var c in _model.Categories(_scope, includeAnnotation: true))
                _categories.Add(new PickRow<CategoryInfo>(c, c.Name, count: c.Count) { On = keep.Contains(c.Name) });
            RefreshParams();
        }

        private void RefreshParams()
        {
            Stale();
            var picked = _categories.Where(c => c.On).Select(c => c.Item).ToList();
            var keep = (_paramGrid?.SelectedItem as PickRow<ParamInfo>)?.Item.Key;
            // Only parameters every ticked category has, so one edit means the same thing everywhere.
            Dictionary<string, ParamInfo>? common = null;
            foreach (var c in picked)
            {
                if (!_cache.TryGetValue(c.Id, out var ps)) _cache[c.Id] = ps = _model.Parameters(c);
                var here = ps.GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First());
                common = common == null ? here : common.Where(kv => here.ContainsKey(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
            }
            _params.Clear();
            var all = (common ?? new Dictionary<string, ParamInfo>()).Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var p in all) _params.Add(new PickRow<ParamInfo>(p, p.Name, p.KindLabel, dot: Lists.KindBrush(p.Kind)));
            _paramCount.Text = picked.Count == 0 ? Tr.T("tick a category") : picked.Count > 1 ? Tr.F("{0} shared by all ticked", _params.Count) : _params.Count.ToString(CultureInfo.CurrentCulture);
            var names = new List<string>(Pseudo.All);
            foreach (var p in all) if (!names.Contains(p.Name)) names.Add(p.Name);
            // Conditions can test any parameter of the ticked categories, not only shared ones.
            foreach (var c in picked) foreach (var p in _cache[c.Id]) if (!names.Contains(p.Name)) names.Add(p.Name);
            _where.SetParameters(names);
            if (_source != null)
            {
                _source.ItemsSource = all.Select(p => p.Name).ToList();
                _formula?.AddTokens(all.Select(p => (p.Name, p.Name)));
                if (_source.SelectedIndex < 0 && all.Count > 0) _source.SelectedIndex = 0;
            }
            var again = _params.FirstOrDefault(p => p.Item.Key == keep);
            if (_paramGrid != null && again != null) _paramGrid.SelectedItem = again;
            int n = picked.Sum(c => c.Count);
            Status(picked.Count == 0 ? "Tick the categories to edit." : picked.Count == 1 ? Tr.F("{0} elements in 1 category.", n.ToString("N0", CultureInfo.CurrentCulture)) : Tr.F("{0} elements in {1} categories.", n.ToString("N0", CultureInfo.CurrentCulture), picked.Count));
        }

        private void Picked()
        {
            Stale();
            if (_paramGrid?.SelectedItem is PickRow<ParamInfo> p && !p.Item.Kind.Equals(ColumnKind.Instance) && !p.Item.Kind.Equals(ColumnKind.Type))
                Status(Tr.F("{0} is read-only, so it cannot be changed. Pick another parameter.", p.Name), Tone.Warn);
        }

        /// <summary>Everything needed to compute the change set; used by Run and by the Studio.</summary>
        internal ChangeSet? Compute()
        {
            var target = (_paramGrid?.SelectedItem as PickRow<ParamInfo>)?.Item;
            var cats = _categories.Where(c => c.On).Select(c => c.Item).ToList();
            if (cats.Count == 0) { Status("Tick the categories to edit.", Tone.Warn); return null; }
            if (target == null) { Status("Pick the parameter to change.", Tone.Warn); return null; }
            if (!target.ToColumn().IsEditable) { Status(Tr.F("{0} is read-only.", target.Name), Tone.Warn); return null; }

            ParamInfo? source = null;
            if (_edit.Op == EditOp.CopyFrom)
            {
                var name = _source?.SelectedItem as string;
                source = _params.Select(p => p.Item).FirstOrDefault(p => p.Name == name);
                if (source == null) { Status("Pick the parameter to copy from.", Tone.Warn); return null; }
            }

            var all = new ChangeSet();
            foreach (var c in cats)
            {
                var cols = new List<ParamColumn> { target.ToColumn() };
                if (source != null && source.Key != target.Key) cols.Add(source.ToColumn());
                if (_edit.Op == EditOp.Formula && _cache.TryGetValue(c.Id, out var known))
                    foreach (var name in BulkEdit.Tokens(_edit.Text))
                    {
                        var p = known.Where(k => string.Equals(k.Name, name, StringComparison.CurrentCultureIgnoreCase)).OrderBy(k => k.OnType).FirstOrDefault();
                        if (p != null && cols.All(x => x.Key != p.Key)) cols.Add(p.ToColumn());
                    }
                // Conditions narrow the elements before anything is read, so a tight rule is also a fast one.
                var ids = _where.Rules.HasRules ? Where(c.Elements) : c.Elements;
                if (ids.Count == 0) continue;
                var table = _model.Read(c.Name, ids, cols);
                HashSet<long>? only = null;
                if (_onlyEmpty)
                {
                    int at = table.IndexOfKey(target.Key);
                    only = new HashSet<long>(table.Rows.Where(r => string.IsNullOrEmpty(r[at])).Select(r => r.ElementId));
                }
                var set = BulkEdit.Changes(table, target.Key, source?.Key, _edit, only);
                all.Changes.AddRange(set.Changes);
                all.Notes.AddRange(set.Notes);
            }
            return all;
        }

        private void Run()
        {
            // The values written are the ones on screen: preview first if the grid is empty.
            if (_staged == null || _preview.Count == 0) { Preview(); return; }
            var changes = _preview.Where(r => r.On).Select(r => r.Change).ToList();
            if (changes.Count == 0) { Status("Tick the values to write.", Tone.Warn); return; }
            var result = _model.Apply(changes, "CamelRoots Bulk Edit", f => Progress(f));
            Progress(-1);
            _preview.Clear();
            _staged = null;
            _previewCount.Text = "";
            if (result.Failures.Count == 0) Status(Tr.F("Wrote {0} values.", result.Written), Tone.Good);
            else
            {
                Status(Tr.F("Wrote {0} values; {1} could not be written.", result.Written, result.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Bulk Edit", string.Join("\n", result.Failures.Take(40)));
            }
        }
    }
}
