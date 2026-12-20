using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using CamelRoots.Core.Naming;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Project Standards: copy families, types, view templates, sheets, schedules, filters and
    /// more from one open project into others. Names can be tidied first (find and replace,
    /// prefix, suffix, case); a name already used in a target is skipped or overwritten.
    /// </summary>
    internal sealed class ProjectStandardsWindow : ToolWindow
    {
        private sealed class Row : Notify
        {
            private bool? _on = false;
            private bool _expanded;
            private string _name;
            private bool _busy;
            public Row(string group) { Group = group; _name = group; }
            public Row(StandardItem item, Row parent) { Item = item; Parent = parent; Group = item.Group; _name = item.Name; }
            public StandardItem? Item { get; }
            public Row? Parent { get; }
            public string Group { get; }
            public List<Row> Children { get; } = new List<Row>();
            public bool IsGroup => Item == null;
            public string Name { get => _name; set { Set(ref _name, value); Raise(nameof(Weight)); } }
            public bool Renamed => Item != null && _name != Item.Name;
            public string Count => IsGroup ? Children.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
            public Thickness Indent => new Thickness(IsGroup ? 2 : 26, 0, 0, 0);
            public FontWeight Weight => IsGroup ? FontWeights.SemiBold : Renamed ? FontWeights.SemiBold : FontWeights.Normal;
            public string Toggle => IsGroup ? (_expanded ? "\u25BE" : "\u25B8") : "";
            public bool Expanded { get => _expanded; set { Set(ref _expanded, value); Raise(nameof(Toggle)); } }
            public bool? On
            {
                get => _on;
                set
                {
                    if (_busy) return;
                    _busy = true;
                    if (IsGroup) { foreach (var c in Children) c.On = value ?? false; _on = State(); }
                    else _on = value ?? false;
                    Raise(nameof(On));
                    _busy = false;
                    Parent?.Refresh();
                }
            }
            public void Refresh() { if (_busy) return; _on = State(); Raise(nameof(On)); }
            private bool? State()
            {
                int n = Children.Count(c => c._on == true);
                return n == 0 ? false : n == Children.Count ? true : (bool?)null;
            }
            public bool Ticked => !IsGroup && _on == true;
        }

        private readonly IModel _model;
        private readonly List<OpenProject> _projects;
        private readonly List<Row> _groups = new List<Row>();
        private readonly ObservableCollection<Row> _rows = new ObservableCollection<Row>();
        private readonly ObservableCollection<PickRow<OpenProject>> _targets = new ObservableCollection<PickRow<OpenProject>>();
        private readonly Stack<List<(Row Row, string Name)>> _undo = new Stack<List<(Row, string)>>();
        private string _source = "";
        private bool _hideUnchecked;
        private SearchQuery _search = SearchQuery.Empty;
        private DataGrid? _grid;
        private Border? _modify;
        private TextBox? _find, _with, _prefix, _suffix;
        private int _findAt = -1;

        public ProjectStandardsWindow(IModel model, IntPtr owner)
            : base("Project Standards", "Copy standards between open projects", "Fam.Model", Glyphs.Copy, owner, 1080, 760)
        {
            MinHeight = 600;
            _model = model;
            _projects = model.OpenProjects();
            _source = (_projects.FirstOrDefault(p => p.IsActive) ?? _projects.FirstOrDefault())?.Key ?? "";
            AddTab("Standards", Build);
            AddAction(Ui.Button("Transfer", Transfer, Weight.Primary, Glyphs.Onward, "Copy the ticked elements into the ticked target models"));
            LoadSource();
        }

        private UIElement Build()
        {
            var source = Ui.Combo(_projects.Select(p => p.Title).ToList(), _projects.FirstOrDefault(p => p.Key == _source)?.Title, v =>
            {
                var p = _projects.FirstOrDefault(x => x.Title == v);
                if (p != null && p.Key != _source) { _source = p.Key; LoadSource(); }
            });
            System.Windows.Automation.AutomationProperties.SetName(source, "Source model");
            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search");
            var modify = Ui.Button("Modify", ToggleModify, Weight.Secondary, Glyphs.Pencil, "Rename the elements before they are copied");
            var bar = Widgets.Toolbar(search, Ui.Label("Source model"), source, modify);

            var g = Ui.Grid(readOnly: false);
            _grid = g;
            g.ItemsSource = _rows;
            g.Columns.Add(TreeColumn());
            var count = Ui.Column("Count", nameof(Row.Count), 80);
            count.IsReadOnly = true;
            g.Columns.Add(count);

            var hide = Ui.Check("Hide un-checked items", false, on => { _hideUnchecked = on; Refilter(); });
            hide.HorizontalAlignment = HorizontalAlignment.Right;
            hide.Margin = new Thickness(0, 6, 4, 0);

            var targets = Widgets.TickList("Select Target Models", _targets, Count, out _, "");
            var split = new Grid();
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 200 });
            split.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
            split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(170), MinHeight = 120 });
            var listDock = Widgets.Fill(g);
            Grid.SetRow(listDock, 0);
            Grid.SetRow(hide, 1);
            var hsplit = new GridSplitter { Height = 12, HorizontalAlignment = HorizontalAlignment.Stretch, Background = System.Windows.Media.Brushes.Transparent, ResizeDirection = GridResizeDirection.Rows, Cursor = Cursors.SizeNS };
            Grid.SetRow(hsplit, 2);
            Grid.SetRow(targets, 3);
            split.Children.Add(listDock);
            split.Children.Add(hide);
            split.Children.Add(hsplit);
            split.Children.Add(targets);

            _modify = ModifyPanel();
            _modify.Visibility = Visibility.Collapsed;
            var body = new DockPanel();
            DockPanel.SetDock(_modify, Dock.Right);
            body.Children.Add(_modify);
            body.Children.Add(split);
            return Widgets.Fill(body, bar);
        }

        private DataGridTemplateColumn TreeColumn()
        {
            var row = new FrameworkElementFactory(typeof(DockPanel));
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.SetBinding(FrameworkElement.MarginProperty, new Binding(nameof(Row.Indent)));
            var toggle = new FrameworkElementFactory(typeof(TextBlock));
            toggle.SetBinding(TextBlock.TextProperty, new Binding(nameof(Row.Toggle)));
            toggle.SetValue(FrameworkElement.WidthProperty, 16.0);
            toggle.SetValue(FrameworkElement.CursorProperty, Cursors.Hand);
            toggle.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            toggle.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            toggle.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
            {
                if ((s as FrameworkElement)?.DataContext is Row r && r.IsGroup) { r.Expanded = !r.Expanded; Refilter(); e.Handled = true; }
            }));
            row.AppendChild(toggle);
            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetValue(Control.TemplateProperty, Ui.CheckTemplate());
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            check.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(Row.On)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            row.AppendChild(check);
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(nameof(Row.Name)));
            text.SetBinding(TextBlock.FontWeightProperty, new Binding(nameof(Row.Weight)));
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            row.AppendChild(text);
            return new DataGridTemplateColumn { Header = Tr.T("Elements"), CellTemplate = new DataTemplate { VisualTree = row }, Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true };
        }

        private Border ModifyPanel()
        {
            _find = Ui.Field("", "Find");
            _with = Ui.Field("", "Replace with");
            _prefix = Ui.Field("", "Prefix");
            _suffix = Ui.Field("", "Suffix");
            UIElement Pair(string a, Action x, string b, Action y)
            {
                var g = Widgets.ColumnsSized(6, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, Ui.Button(a, x, Weight.Secondary), Ui.Button(b, y, Weight.Secondary));
                g.Margin = new Thickness(0, 4, 0, 10);
                return g;
            }
            var cases = Widgets.ColumnsSized(6, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) },
                Ui.Button("UPPER", () => Case(NameCase.Upper), Weight.Secondary), Ui.Button("lower", () => Case(NameCase.Lower), Weight.Secondary), Ui.Button("Proper", () => Case(NameCase.Proper), Weight.Secondary));
            var stack = Widgets.Stack(
                Widgets.Group("Find", _find, Pair("Next", FindNext, "All", FindAll)),
                Widgets.Group("Replace", _with, Pair("Next", () => Replace(false), "All", () => Replace(true))),
                Widgets.Group("Prefix and suffix", _prefix, _suffix, Pair("Selected", () => Affix(false), "All ticked", () => Affix(true))),
                Widgets.Group("Case", cases),
                Pair("Reset", Reset, "Undo", Undo),
                Ui.Button("Apply names", ApplyNames, Weight.Primary, Glyphs.Tick, "Write the new names into the source model"));
            var b = new Border { Width = 280, Margin = new Thickness(12, 0, 0, 0), Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = stack } };
            return b;
        }

        private void ToggleModify()
        {
            if (_modify == null) return;
            _modify.Visibility = _modify.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void LoadSource()
        {
            _groups.Clear();
            foreach (var g in _model.StandardItems(_source).GroupBy(i => i.Group))
            {
                var group = new Row(g.Key);
                foreach (var i in g)
                {
                    var r = new Row(i, group);
                    r.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(Row.On)) { if (_hideUnchecked) Refilter(); Count(); } };
                    group.Children.Add(r);
                }
                _groups.Add(group);
            }
            _undo.Clear();
            _targets.Clear();
            foreach (var p in _projects.Where(p => p.Key != _source)) _targets.Add(new PickRow<OpenProject>(p, p.Title));
            Refilter();
        }

        private void Refilter()
        {
            _rows.Clear();
            foreach (var g in _groups)
            {
                var kids = g.Children.Where(c => (!_hideUnchecked || c.Ticked) && (_search.IsEmpty || _search.Matches(g.Group + " " + c.Name))).ToList();
                if (kids.Count == 0 && (!_search.IsEmpty || _hideUnchecked)) continue;
                _rows.Add(g);
                if (g.Expanded || !_search.IsEmpty) foreach (var k in kids) _rows.Add(k);
            }
            Count();
        }

        private IEnumerable<Row> Items => _groups.SelectMany(g => g.Children);

        private void Count()
        {
            var title = _projects.FirstOrDefault(p => p.Key == _source)?.Title ?? "";
            if (_projects.Count < 2) { Status("Open the target projects in this Revit session too, then open the tool again.", Tone.Warn); return; }
            Status(Tr.F("Selected: {0} Elements", Items.Count(i => i.Ticked)) + " · " + Tr.F("From Model: {0}", title) + " · " + Tr.F("Targets {0}", _targets.Count(t => t.On)));
        }

        private string Name(Row r) => r.Name;

        private void Remember(IEnumerable<Row> rows) => _undo.Push(rows.Select(r => (r, r.Name)).ToList());

        private void FindAll()
        {
            var f = _find?.Text ?? "";
            if (f.Length == 0) return;
            var hits = Items.Where(r => NameEdits.Contains(r.Name, f, false)).ToList();
            foreach (var g in _groups) g.Expanded = g.Children.Any(hits.Contains);
            Refilter();
            _grid?.SelectedItems.Clear();
            foreach (var h in hits) _grid?.SelectedItems.Add(h);
            Status(Tr.F("{0} names contain \u201c{1}\u201d.", hits.Count, f));
        }

        private void FindNext()
        {
            var f = _find?.Text ?? "";
            var all = Items.ToList();
            if (f.Length == 0 || all.Count == 0 || _grid == null) return;
            for (int k = 1; k <= all.Count; k++)
            {
                int i = (_findAt + k) % all.Count;
                if (!NameEdits.Contains(all[i].Name, f, false)) continue;
                _findAt = i;
                all[i].Parent!.Expanded = true;
                Refilter();
                _grid.SelectedItem = all[i];
                _grid.ScrollIntoView(all[i]);
                return;
            }
            Status(Tr.F("No name contains \u201c{0}\u201d.", f), Tone.Warn);
        }

        private List<Row> Highlighted() => _grid?.SelectedItems.OfType<Row>().Where(r => !r.IsGroup).ToList() ?? new List<Row>();

        private void Replace(bool all)
        {
            string f = _find?.Text ?? "", w = _with?.Text ?? "";
            if (f.Length == 0) { Status("Type what to find first.", Tone.Warn); return; }
            var rows = (all ? Items : Highlighted()).Where(r => r.Item!.CanRename && NameEdits.Contains(r.Name, f, false)).ToList();
            if (!all && rows.Count == 0) { FindNext(); return; }
            Remember(rows);
            foreach (var r in rows) r.Name = NameEdits.Replace(r.Name, f, w, false);
            if (!all) FindNext();
            Status(Tr.F("{0} names changed. Apply names writes them.", rows.Count));
        }

        private void Affix(bool ticked)
        {
            string p = _prefix?.Text ?? "", s = _suffix?.Text ?? "";
            var rows = (ticked ? Items.Where(r => r.Ticked) : Highlighted()).Where(r => r.Item!.CanRename).ToList();
            if (rows.Count == 0) { Status(ticked ? "Tick the elements first." : "Highlight the elements first.", Tone.Warn); return; }
            Remember(rows);
            foreach (var r in rows) r.Name = NameEdits.SuffixOnce(NameEdits.PrefixOnce(r.Name, p), s);
        }

        private void Case(NameCase c)
        {
            var rows = Highlighted();
            if (rows.Count == 0) rows = Items.Where(r => r.Ticked).ToList();
            if (rows.Count == 0) { Status("Highlight or tick the elements first.", Tone.Warn); return; }
            Remember(rows);
            foreach (var r in rows) r.Name = NameEdits.ToCase(r.Name, c);
        }

        private void Reset() { foreach (var r in Items) r.Name = r.Item!.Name; _undo.Clear(); Status("Names are back to the model's."); }

        private void Undo()
        {
            if (_undo.Count == 0) return;
            foreach (var (row, name) in _undo.Pop()) row.Name = name;
        }

        private void ApplyNames()
        {
            var changed = Items.Where(r => r.Renamed).ToList();
            if (changed.Count == 0) { Status("Nothing to apply: no name changed.", Tone.Warn); return; }
            var res = _model.RenameStandards(_source, changed.Select(r => new KeyValuePair<long, string>(r.Item!.Id, r.Name)).ToList());
            if (res.Failures.Count > 0) _model.Report("CamelRoots Project Standards", string.Join("\n", res.Failures.Take(60)));
            var ticked = new HashSet<long>(Items.Where(r => r.Ticked).Select(r => r.Item!.Id));
            LoadSource();
            foreach (var r in Items) if (ticked.Contains(r.Item!.Id)) r.On = true;
            Status(Tr.F("Renamed {0} elements.", res.Written), res.Failures.Count == 0 ? Tone.Good : Tone.Warn);
        }

        private void Transfer()
        {
            var items = Items.Where(r => r.Ticked).ToList();
            var targets = _targets.Where(t => t.On).Select(t => t.Item).ToList();
            if (items.Count == 0) { Status("Tick the elements to transfer.", Tone.Warn); return; }
            if (targets.Count == 0) { Status("Tick at least one target model.", Tone.Warn); return; }
            if (items.Any(r => r.Renamed)) { Status("Apply names first, or Reset them, so the copies carry the names you see.", Tone.Warn); return; }
            var ids = items.Select(r => r.Item!.Id).ToList();
            var clashes = _model.Clashes(_source, ids, targets.Select(t => t.Key).ToList());
            var choices = new Dictionary<(string, long), ClashChoice>();
            if (clashes.Count > 0 && !AskClashes(clashes, items, targets, choices)) return;
            var r = _model.Transfer(_source, ids, targets.Select(t => t.Key).ToList(),
                (t, id) => choices.TryGetValue((t, id), out var c) ? c : ClashChoice.Skip, f => Progress(f));
            Progress(-1);
            if (r.Failures.Count == 0 && r.Notes.Count == 0) Status(Tr.F("Transferred {0} elements.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Transferred {0} elements.", r.Written) + (r.Failures.Count > 0 ? " " + Tr.F("{0} could not.", r.Failures.Count) : ""), r.Failures.Count > 0 ? Tone.Warn : Tone.Good);
                _model.Report("CamelRoots Project Standards", string.Join("\n", r.Failures.Concat(r.Notes).Take(80)));
            }
        }

        /// <summary>Overwrite, Skip, or choose per element, as the transfer finds names already used.</summary>
        private bool AskClashes(Dictionary<string, List<long>> clashes, List<Row> items, List<OpenProject> targets, Dictionary<(string, long), ClashChoice> choices)
        {
            int n = clashes.Sum(c => c.Value.Count);
            var w = SmallWindow(560);
            int mode = 0;
            var modes = Ui.Segments(new[] { "Overwrite", "Skip", "Manual" }, 0, i => mode = i);
            var byId = items.ToDictionary(r => r.Item!.Id);
            var lines = new ObservableCollection<ClashLine>();
            foreach (var kv in clashes)
                foreach (var id in kv.Value)
                    lines.Add(new ClashLine { Target = targets.FirstOrDefault(t => t.Key == kv.Key)?.Title ?? kv.Key, TargetKey = kv.Key, Id = id, Name = byId.TryGetValue(id, out var r) ? r.Group + ": " + r.Name : id.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            var g = Ui.Grid(readOnly: false);
            g.Height = 220;
            g.ItemsSource = lines;
            var c1 = Ui.Column("Element", nameof(ClashLine.Name), 1, star: true); c1.IsReadOnly = true; g.Columns.Add(c1);
            var c2 = Ui.Column("Target model", nameof(ClashLine.Target), 160); c2.IsReadOnly = true; g.Columns.Add(c2);
            g.Columns.Add(Ui.CheckColumn(nameof(ClashLine.Overwrite), Tr.T("Overwrite")));
            var note = Ui.Muted("Overwriting replaces the target's element of the same name, and for families its parameter values. Manual uses the Overwrite ticks below.");
            var ok = Ui.Button("Run", () => w.DialogResult = true, Weight.Primary);
            w.Content = SmallBody(w, Ui.Text(Tr.F("{0} elements already exist in the target models under the same name.", n), Ui.Body, "Text", FontWeights.SemiBold, wrap: true), Widgets.Stack(modes, note, g), ok);
            if (w.ShowDialog() != true) return false;
            foreach (var l in lines)
                choices[(l.TargetKey, l.Id)] = mode == 0 || (mode == 2 && l.Overwrite) ? ClashChoice.Overwrite : ClashChoice.Skip;
            return true;
        }

        private sealed class ClashLine : Notify
        {
            private bool _overwrite;
            public string Target { get; set; } = "";
            public string TargetKey { get; set; } = "";
            public long Id { get; set; }
            public string Name { get; set; } = "";
            public bool Overwrite { get => _overwrite; set => Set(ref _overwrite, value); }
        }

        internal void Demo()
        {
            foreach (var g in _groups.Take(3)) { g.Expanded = true; g.On = true; }
            if (_targets.Count > 0) _targets[0].On = true;
            Refilter();
        }

        internal void DemoModify()
        {
            Demo();
            ToggleModify();
            if (_find != null) _find.Text = "Single";
            if (_prefix != null) _prefix.Text = "BC_";
            foreach (var r in Items.Where(r => r.Group.StartsWith("Families: Doors", StringComparison.Ordinal))) r.Name = NameEdits.PrefixOnce(r.Name, "BC_");
        }
    }
}
