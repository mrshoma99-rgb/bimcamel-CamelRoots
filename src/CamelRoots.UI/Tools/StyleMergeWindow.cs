using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using CamelRoots.Core.Styles;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Style Merge: one tab per kind of style. Pick what each style should become in Replace With, tick the rows
    /// and Sync: every element moves to the new style. Then Delete clears the styles nothing uses any more.
    /// Rows with the same coloured bar look like copies of each other.
    /// </summary>
    internal sealed class StyleMergeWindow : ToolWindow
    {
        private const string NotSelected = "<Not Selected>";
        private static readonly string[] BarColours = { "#E8590C", "#1C7ED6", "#2F9E44", "#AE3EC9", "#F08C00", "#0C8599", "#E64980", "#5C940D" };
        private readonly IModel _model;
        private readonly Dictionary<StyleKind, StyleTab> _tabs = new Dictionary<StyleKind, StyleTab>();
        private StyleKind _current = StyleKind.LineStyles;
        private string _search = "";

        public StyleMergeWindow(IModel model, IntPtr owner)
            : base("Style Merge", "Move everything from one style to another, then delete the leftovers", "Fam.Model", Glyphs.Sync, owner, 1200, 720)
        {
            _model = model;
            foreach (StyleKind k in Enum.GetValues(typeof(StyleKind)))
            {
                var kind = k;
                AddTab(StyleColumns.Tab(kind), () => Tab(kind).View);
            }
            AddAction(Ui.Button("Sync", Sync, Weight.Primary, Glyphs.Sync, "Move the users of the ticked styles to their Replace With style"));
        }

        internal void DemoTab(int index) => ShowTab(index);

        protected override void OnTabShown(int index)
        {
            _current = (StyleKind)index;
            if (_tabs.TryGetValue(_current, out var t)) t.Counts();
        }

        /// <summary>The tab for a kind, read from the model the first time it is shown.</summary>
        internal StyleTab Tab(StyleKind kind)
        {
            if (!_tabs.TryGetValue(kind, out var t)) { t = new StyleTab(this, kind); _tabs[kind] = t; }
            return t;
        }

        private void Sync()
        {
            var tab = Tab(_current);
            var pairs = tab.Rows.Where(r => r.On && r.Target != null).Select(r => (r.Entry.Id, r.Target!.Id)).ToList();
            if (pairs.Count == 0) { Status(Tr.T("Choose Replace With for the ticked rows first."), Tone.Warn); return; }
            var plan = StyleMerge.Plan(pairs);
            if (plan.Errors.Count > 0) { Status(plan.Errors[0], Tone.Bad); return; }
            int users = tab.Rows.Where(r => r.On && r.Target != null).Sum(r => r.Entry.Instances);
            if (!Confirm(Tr.F("Move {0} elements from {1} styles to their new style?", users, plan.Pairs.Count), "Sync")) return;
            Progress(0);
            var r = _model.MergeStyles(_current, plan.Pairs, Progress);
            Progress(1);
            tab.Reload();
            if (r.Failures.Count > 0) Status(Tr.F("Synced {0}; {1} failed: {2}", r.Written, r.Failures.Count, r.Failures[0]), Tone.Warn);
            else Status(Tr.F("Synced {0} styles. The old ones can now be deleted.", r.Written), Tone.Good);
        }

        internal sealed class StyleTab
        {
            private readonly StyleMergeWindow _w;
            private readonly StyleKind _kind;
            private readonly DataGrid _grid;
            private readonly CheckBox _duplicates;
            public ObservableCollection<StyleRow> Rows { get; } = new ObservableCollection<StyleRow>();
            private List<StyleEntry> _all = new List<StyleEntry>();
            public UIElement View { get; }

            public StyleTab(StyleMergeWindow w, StyleKind kind)
            {
                _w = w;
                _kind = kind;
                _grid = Ui.Grid(readOnly: false);
                _grid.Columns.Add(GridCells.BarColumn(nameof(StyleRow.Bar)));
                _grid.Columns.Add(Ui.CheckColumn(nameof(StyleRow.On)));
                var group = StyleColumns.GroupHeader(kind);
                if (group != null) _grid.Columns.Add(ReadOnly(group, nameof(StyleRow.Group), 120));
                var nameCol = Ui.Column(kind == StyleKind.Families ? "Family" : "Name", nameof(StyleRow.Name), 1, star: true);
                nameCol.IsReadOnly = true;
                nameCol.MinWidth = 160;
                _grid.Columns.Add(nameCol);
                var keys = StyleColumns.For(kind);
                for (int i = 0; i < keys.Count; i++) _grid.Columns.Add(ReadOnly(keys[i], "V[" + i + "]", keys[i].Length > 12 ? 120 : 100));
                if (StyleColumns.HasColor(kind)) _grid.Columns.Add(GridCells.SwatchColumn(kind == StyleKind.LineStyles ? "Line Color" : "Color", nameof(StyleRow.Swatch), nameof(StyleRow.SwatchText), 130));
                var inst = ReadOnly("Instances", nameof(StyleRow.Instances), 84);
                inst.ElementStyle = new Style(typeof(TextBlock)) { Setters = { new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right), new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0)) } };
                _grid.Columns.Add(inst);
                _grid.Columns.Add(GridCells.ComboColumn("Replace With", nameof(StyleRow.Choices), nameof(StyleRow.Replace), 200, null));
                _grid.ItemsSource = Rows;
                _grid.ContextMenu = Menu(("Select Elements", SelectUsers), ("Tick duplicates", TickDuplicates), ("Delete unused", Delete));

                var search = Ui.Search(t => { w._search = t; Fill(); }, "Search");
                _duplicates = Ui.Check("Show only duplicates", kind == StyleKind.Families, v => Fill(), "Rows with the same coloured bar look like copies of each other.");
                _duplicates.VerticalAlignment = VerticalAlignment.Center;
                _duplicates.Margin = new Thickness(12, 0, 4, 0);
                var bar = Widgets.Toolbar(search,
                    _duplicates,
                    Ui.Button("Select Users", SelectUsers, glyph: Glyphs.Find, tip: "Select the elements that use the selected style"),
                    Ui.Button("Delete Unused", Delete, glyph: Glyphs.Bin, tip: "Delete the ticked styles that nothing uses"),
                    Ui.Button("Reload", Reload, glyph: Glyphs.Sync, tip: "Read the model again"));
                View = Widgets.Fill(_grid, bar);
                Reload();
            }

            private static DataGridTextColumn ReadOnly(string header, string binding, double width)
            {
                var c = Ui.Column(header, binding, width);
                c.IsReadOnly = true;
                return c;
            }

            private static ContextMenu Menu(params (string Caption, Action Run)[] items)
            {
                var m = new ContextMenu();
                foreach (var (caption, run) in items)
                {
                    var i = new MenuItem { Header = Tr.T(caption) };
                    i.Click += (s, e) => run();
                    m.Items.Add(i);
                }
                return m;
            }

            public void Reload()
            {
                _all = _w._model.Styles(_kind);
                Fill();
            }

            private void Fill()
            {
                var dup = StyleMerge.Duplicates(_all);
                var keep = Rows.ToDictionary(r => r.Entry.Id, r => (r.On, r.Replace));
                Rows.Clear();
                var shown = _all.Where(e => (_duplicates.IsChecked != true || dup.ContainsKey(e.Id)) && Matches(e));
                // Duplicates first, grouped, so look-alikes sit together.
                if (_duplicates.IsChecked == true) shown = shown.OrderBy(e => dup[e.Id]);
                foreach (var e in shown)
                {
                    var choices = new List<string> { Tr.T(NotSelected) };
                    var candidates = StyleMerge.Candidates(e, _all);
                    choices.AddRange(candidates.Select(c => c.Name));
                    var row = new StyleRow(e, choices, candidates, dup.TryGetValue(e.Id, out var g) ? Skin.Brush(BarColours[(g - 1) % BarColours.Length]) : Brushes.Transparent);
                    if (keep.TryGetValue(e.Id, out var k)) { row.On = k.On; row.Replace = k.Replace; }
                    row.Changed = Counts;
                    Rows.Add(row);
                }
                Counts();
            }

            private bool Matches(StyleEntry e)
            {
                var q = _w._search;
                if (q.Length == 0) return true;
                if (e.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || e.Group.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                return e.Props.Any(p => p.Value.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            public void Counts()
            {
                if (_w._current != _kind || _w._tabs.Count == 0) return;
                _w.Status(Tr.F("Items: {0} | Selected: {1}", Rows.Count, Rows.Count(r => r.On)));
            }

            private void TickDuplicates()
            {
                foreach (var r in Rows) if (r.Bar != Brushes.Transparent) r.On = true;
            }

            private void SelectUsers()
            {
                if (_grid.SelectedItem is not StyleRow r) { _w.Status(Tr.T("Select a row first."), Tone.Warn); return; }
                var ids = _w._model.StyleUsers(_kind, r.Entry.Id);
                if (ids.Count == 0) { _w.Status(Tr.T("Nothing uses this style."), Tone.Warn); return; }
                _w._model.SelectElements(ids);
                _w.Status(Tr.F("Selected {0} elements in Revit.", ids.Count), Tone.Good);
            }

            private void Delete()
            {
                var ticked = Rows.Where(r => r.On).Select(r => r.Entry).ToList();
                var ids = ticked.Where(StyleMerge.CanDelete).Select(e => e.Id).ToList();
                if (ids.Count == 0) { _w.Status(Tr.T("Tick styles with no instances to delete them. Revit's own styles stay."), Tone.Warn); return; }
                if (!_w.Confirm(Tr.F("Delete {0} unused styles? {1} ticked styles are in use or Revit's own and stay.", ids.Count, ticked.Count - ids.Count), "Delete")) return;
                var r = _w._model.DeleteStyles(_kind, ids);
                Reload();
                if (r.Failures.Count > 0) _w.Status(r.Failures[0], Tone.Warn);
                else _w.Status(Tr.F("Deleted {0} styles.", r.Written), Tone.Good);
            }
        }

        internal sealed class StyleRow : Notify
        {
            private readonly List<StyleEntry> _candidates;
            private bool _on;
            private string _replace;

            public StyleRow(StyleEntry entry, List<string> choices, List<StyleEntry> candidates, Brush bar)
            {
                Entry = entry;
                Choices = choices;
                _candidates = candidates;
                _replace = choices[0];
                Bar = bar;
                V = StyleColumns.For(entry.Kind).Select(entry.Prop).ToArray();
                Swatch = entry.Color.Length == 7 ? Skin.Brush(entry.Color) : Brushes.Transparent;
                SwatchText = Swatch is SolidColorBrush b && entry.Color.Length == 7 ? "RGB (" + b.Color.R + "," + b.Color.G + "," + b.Color.B + ")" : "";
            }

            public StyleEntry Entry { get; }
            public Action? Changed;
            public string Name => Entry.Name;
            public string Group => Entry.Group;
            public int Instances => Entry.Instances;
            public string[] V { get; }
            public Brush Bar { get; }
            public Brush Swatch { get; }
            public string SwatchText { get; }
            public List<string> Choices { get; }
            public StyleEntry? Target => _candidates.FirstOrDefault(c => c.Name == _replace);

            public bool On
            {
                get => _on;
                set { Set(ref _on, value); Changed?.Invoke(); }
            }

            /// <summary>Choosing a style to replace with ticks the row, as there is nothing else to do with it.</summary>
            public string Replace
            {
                get => _replace;
                set
                {
                    Set(ref _replace, value ?? Choices[0]);
                    if (Target != null && !_on) On = true;
                }
            }
        }
    }
}
