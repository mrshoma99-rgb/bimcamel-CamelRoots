using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Hide Across Views: hide or unhide the selected elements, or their categories, in many
    /// views in one step. Category mode works through Visibility/Graphics, so views whose
    /// template controls categories can't be picked there.
    /// </summary>
    internal sealed class HideAcrossViewsWindow : ToolWindow
    {
        private sealed class TargetRow : Notify
        {
            private bool _on;
            private bool _enabled = true;
            public TargetRow(ViewItem v, bool active) { View = v; Active = active; }
            public ViewItem View { get; }
            public bool Active { get; }
            public bool On { get => _on; set { if (_enabled || !value) Set(ref _on, value); } }
            public bool Enabled { get => _enabled; set { Set(ref _enabled, value); if (!value) On = false; Raise(nameof(Note)); } }
            public string Name => View.Name;
            public string Kind => Tr.T(View.Kind);
            public string Template => View.Template;
            public string Note => Active ? Tr.T("Active") : !_enabled ? Tr.T("Template controls categories") : "";
        }

        private static readonly HashSet<string> Supported = new HashSet<string> { "Floor Plan", "Ceiling Plan", "Structural Plan", "Area Plan", "Elevation", "Section", "3D View", "Detail" };

        private readonly IModel _model;
        private readonly List<TargetRow> _all = new List<TargetRow>();
        private readonly ObservableCollection<TargetRow> _rows = new ObservableCollection<TargetRow>();
        private readonly IReadOnlyList<long> _selection;
        private readonly List<KeyValuePair<string, long>> _categories;
        private bool _categoryMode;
        private string? _kind;
        private SearchQuery _search = SearchQuery.Empty;
        private TextBlock? _what;

        public HideAcrossViewsWindow(IModel model, IntPtr owner)
            : base("Hide Across Views", "Hide the selection in many views at once", "Fam.Views", Glyphs.Hide, owner, 1060, 680)
        {
            _model = model;
            _selection = model.Selection;
            _categories = _selection.Count > 0 ? model.CategoriesOf(_selection) : new List<KeyValuePair<string, long>>();
            long active = model.ActiveView;
            foreach (var v in model.Views().Where(v => !v.IsTemplate && !v.IsSheet && v.CanHide && Supported.Contains(v.Kind)).OrderBy(v => v.Kind).ThenBy(v => v.Name, NaturalComparer.Instance))
            {
                var row = new TargetRow(v, v.Id == active);
                row.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(TargetRow.On)) Counts(); };
                _all.Add(row);
            }
            AddTab("Views", Build);
            AddAction(Ui.Button("Unhide", () => Run(false), Weight.Secondary, Glyphs.Undo, "Show the selection again in the ticked views"));
            AddAction(Ui.Button("Hide", () => Run(true), Weight.Primary, Glyphs.Hide, "Hide the selection in the ticked views"));
            Counts();
        }

        private UIElement Build()
        {
            var mode = Ui.Segments(new[] { "Elements", "Category" }, 0, i => { _categoryMode = i == 1; Lock(); Describe(); Counts(); });
            var modeRow = Widgets.Row(Ui.Label("Hide or unhide"), mode);
            _what = Ui.Text("", Ui.Small, "Faint", wrap: true);
            _what.Margin = new Thickness(0, 6, 0, 10);
            Describe();

            var kinds = new List<string> { Tr.T("All view types") };
            kinds.AddRange(_all.Select(r => r.View.Kind).Distinct().Select(Tr.T));
            var kind = Ui.Combo(kinds, kinds[0], k => { _kind = k == kinds[0] ? null : k; Refilter(); }, 200);
            System.Windows.Automation.AutomationProperties.SetName(kind, "View type");
            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search views");
            var all = Ui.Button("All", () => { foreach (var r in _rows) r.On = true; }, Weight.Quiet);
            var none = Ui.Button("None", () => { foreach (var r in _rows) r.On = false; }, Weight.Quiet);
            var bar = Widgets.Toolbar(search, kind, all, none);

            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _rows;
            var tick = Ui.CheckColumn("On");
            g.Columns.Add(tick);
            var name = Ui.Column("View Name", nameof(TargetRow.Name), 1, star: true);
            name.IsReadOnly = true;
            name.MinWidth = 180;
            g.Columns.Add(name);
            foreach (var (h, b, w) in new[] { ("View Type", nameof(TargetRow.Kind), 140.0), ("View Template", nameof(TargetRow.Template), 180.0) })
            {
                var c = Ui.Column(h, b, w);
                c.IsReadOnly = true;
                g.Columns.Add(c);
            }
            // The note shares the free width with the name (trimmed, full text on hover) and has a header.
            var note = Ui.Column("Note", nameof(TargetRow.Note), 1, star: true);
            note.IsReadOnly = true;
            note.MinWidth = 220;
            g.Columns.Add(note);
            g.BeginningEdit += (s, e) => { if (e.Row.Item is TargetRow r && !r.Enabled) e.Cancel = true; };
            Refilter();
            return Widgets.Fill(g, modeRow, _what, bar);
        }

        private void Describe()
        {
            if (_what == null) return;
            if (_selection.Count == 0) { _what.Text = Tr.T("Nothing is selected. Select elements in Revit, then open the tool again."); return; }
            _what.Text = _categoryMode
                ? Tr.F("Categories of the selection: {0}. Category mode turns them off or on in Visibility/Graphics, so the whole category goes, not only the selected elements.", string.Join(", ", _categories.Select(c => c.Key)))
                : Tr.F("{0} selected elements. Elements mode hides only those elements (Hide in View > Elements).", _selection.Count);
        }

        private void Lock()
        {
            foreach (var r in _all) r.Enabled = !_categoryMode || r.View.Template.Length == 0;
        }

        private void Refilter()
        {
            _rows.Clear();
            foreach (var r in _all)
            {
                if (_kind != null && Tr.T(r.View.Kind) != _kind) continue;
                if (!_search.IsEmpty && !_search.Matches(r.Name)) continue;
                _rows.Add(r);
            }
        }

        private void Counts()
        {
            int views = _all.Count(r => r.On);
            string what = _categoryMode ? Tr.F("Categories collected {0}", _categories.Count) : Tr.F("Selected elements {0}", _selection.Count);
            Status(Tr.F("Selected views {0}", views) + " · " + what, _selection.Count == 0 ? Tone.Warn : Tone.Neutral);
        }

        private void Run(bool hide)
        {
            var views = _all.Where(r => r.On).Select(r => r.View.Id).ToList();
            if (_selection.Count == 0) { Status("Select elements in Revit first.", Tone.Warn); return; }
            if (views.Count == 0) { Status(hide ? "Tick the views to hide the selection in." : "Tick the views to show the selection in.", Tone.Warn); return; }
            var r = _categoryMode
                ? _model.HideCategoriesInViews(_categories.Select(c => c.Value).ToList(), views, hide)
                : _model.HideElementsInViews(_selection, views, hide);
            if (r.Failures.Count == 0) Status(Tr.F(hide ? "Hidden in {0} views." : "Shown in {0} views.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Done in {0} views; {1} views refused.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Hide Across Views", string.Join("\n", r.Failures.Take(40)));
            }
        }

        internal void DemoTick(Func<ViewItem, bool> which, bool categories)
        {
            if (categories) { _categoryMode = true; Lock(); Describe(); }
            foreach (var r in _all) r.On = which(r.View);
            Counts();
        }
    }
}
