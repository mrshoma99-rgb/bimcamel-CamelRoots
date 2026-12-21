using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Params;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>A tickable view or sheet in a list.</summary>
    internal sealed class ViewRow : Notify
    {
        private bool _on;
        public ViewRow(ViewItem v) { View = v; }
        public ViewItem View { get; }
        public bool On { get => _on; set => Set(ref _on, value); }
        public string Name => View.IsSheet ? View.Sheet + " - " + View.Name : View.Name;
        public string Kind => View.IsTemplate ? Tr.T("Template") + " · " + Tr.T(View.Kind) : Tr.T(View.Kind);
        public string Level => View.Level;
        public string Template => View.Template;
        public string Sheet => View.IsSheet ? "" : View.Sheet;
        public string Paper => View.Paper;
        public void Refresh() { Raise(nameof(Template)); Raise(nameof(Name)); }
    }

    /// <summary>The filterable, tickable view list several view tools share.</summary>
    internal sealed class ViewList
    {
        public static readonly string[] Kinds = { "All", "Plans", "Sections and elevations", "3D", "Schedules", "Sheets", "Other" };

        private readonly ObservableCollection<ViewRow> _rows = new ObservableCollection<ViewRow>();
        private readonly TextBlock _count = Ui.Text("", Ui.Small, "Faint");
        private List<ViewRow> _all = new List<ViewRow>();
        private SearchQuery _search = SearchQuery.Empty;
        private int _kind;
        private bool _unplaced;
        private readonly Func<ViewItem, bool> _include;
        private readonly Action? _changed;

        private readonly bool _sheetsFirst;

        public ViewList(Func<ViewItem, bool> include, Action? changed = null, bool sheetsFirst = false) { _include = include; _changed = changed; _sheetsFirst = sheetsFirst; }

        public DataGrid Grid { get; private set; } = null!;
        public IEnumerable<ViewRow> All => _all;
        public List<ViewItem> Ticked => _all.Where(r => r.On).Select(r => r.View).ToList();

        public FrameworkElement Build(string title, bool showUnplaced = false, bool showTemplate = true, bool showSheet = true, bool showPaper = false)
        {
            var g = Ui.Grid(readOnly: false);
            g.Columns.Add(Ui.CheckColumn("On"));
            // Name and Template share the free width (star, floors so neither collapses, full text on hover);
            // Kind, Level and the rest keep a width that fits their words.
            void Col(string h, string b, double w, double weight = 0, double min = 0)
            {
                var c = weight > 0 ? Ui.Column(h, b, 1, star: true) : Ui.Column(h, b, w);
                if (weight > 0) { c.Width = new DataGridLength(weight, DataGridLengthUnitType.Star); c.MinWidth = min; }
                else c.MinWidth = Math.Min(w, 80);
                c.IsReadOnly = true;
                g.Columns.Add(c);
            }
            Col("Name", "Name", 0, 2, 140);
            Col("Kind", "Kind", 100);
            Col("Level", "Level", 80);
            if (showTemplate) Col("Template", "Template", 0, 1.2, 120);
            if (showSheet) Col("On sheet", "Sheet", 80);
            if (showPaper) Col("Paper", "Paper", 90);
            g.ItemsSource = _rows;
            Grid = g;

            var all = Ui.Button("All", () => SetAll(true), Weight.Quiet, tip: "Tick every view shown");
            var none = Ui.Button("None", () => SetAll(false), Weight.Quiet, tip: "Untick every view shown");
            var head = ToolWindow.ListHeader(title, _count, all, none);

            // One filter row under the title, like every other list: what to show on the
            // left, the search filling the rest up to the list's right edge.
            var kind = Ui.Combo(Kinds, Kinds[0], v => { _kind = Array.IndexOf(Kinds, v); Refilter(); }, 170);
            System.Windows.Automation.AutomationProperties.SetName(kind, "Show");
            // The kind combo shrinks with the list (down to a readable floor); the search sits under it.
            kind.Width = double.NaN;
            kind.MinWidth = 90;
            kind.HorizontalAlignment = HorizontalAlignment.Stretch;
            var showLabel = Ui.Label("Show");
            showLabel.VerticalAlignment = VerticalAlignment.Center;
            showLabel.Margin = new Thickness(0, 0, 8, 0);
            var left = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 6) };
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = 220 });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            System.Windows.Controls.Grid.SetColumn(kind, 1);
            left.Children.Add(showLabel);
            left.Children.Add(kind);
            CheckBox? unplaced = null;
            if (showUnplaced)
            {
                // Under the filter row, so the search keeps its width in narrow lists.
                unplaced = Ui.Check("Not on a sheet only", false, v => { _unplaced = v; Refilter(); });
                unplaced.Margin = new Thickness(0, 0, 0, 8);
            }
            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search views");
            search.Margin = new Thickness(0, 0, 0, 8);
            var filters = new StackPanel { Margin = new Thickness(0) };
            filters.Children.Add(left);
            filters.Children.Add(search);
            if (unplaced != null)
            {
                search.Margin = new Thickness(0, 0, 0, 6);
                return Widgets.Fill(g, head, filters, unplaced);
            }
            return Widgets.Fill(g, head, filters);
        }

        public void Load(IEnumerable<ViewItem> views)
        {
            var on = new HashSet<long>(_all.Where(r => r.On).Select(r => r.View.Id));
            _all = views.Where(_include).OrderBy(v => _sheetsFirst && v.IsSheet ? -1 : Order(v)).ThenBy(v => v.IsSheet ? v.Sheet : v.Name, NaturalComparer.Instance)
                .Select(v => new ViewRow(v) { On = on.Contains(v.Id) }).ToList();
            foreach (var r in _all) r.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(ViewRow.On)) Recount(); };
            Refilter();
        }

        private static int Order(ViewItem v) => v.IsSheet ? 9 : v.IsTemplate ? 8 : Bucket(v);

        public static int Bucket(ViewItem v)
        {
            if (v.IsSheet) return 5;
            var k = v.Kind;
            if (k.Contains("Plan")) return 1;
            if (k == "Section" || k == "Elevation" || k == "Detail") return 2;
            if (k.StartsWith("3D", StringComparison.Ordinal)) return 3;
            if (k == "Schedule") return 4;
            return 6;
        }

        private bool bulk;

        private void SetAll(bool on)
        {
            bulk = true;
            try { foreach (var r in _rows) r.On = on; }
            finally { bulk = false; }
            Recount();
        }

        private void Refilter()
        {
            _rows.Clear();
            foreach (var r in _all)
            {
                if (_kind > 0 && Bucket(r.View) != _kind) continue;
                if (_unplaced && (r.View.IsSheet || r.View.Sheet.Length > 0 || r.View.IsTemplate)) continue;
                if (!_search.Matches(r.Name + " " + r.Kind + " " + r.Level + " " + r.Template)) continue;
                _rows.Add(r);
            }
            Recount();
        }

        private void Recount()
        {
            if (bulk) return;
            _count.Text = Tr.F("{0} ticked · {1} of {2} shown", _all.Count(r => r.On), _rows.Count, _all.Count);
            _changed?.Invoke();
        }

        public void Tick(Func<ViewItem, bool> which)
        {
            bulk = true;
            try { foreach (var r in _all) r.On = which(r.View); }
            finally { bulk = false; }
            Recount();
        }

        public void RefreshRows() { foreach (var r in _all) r.Refresh(); }
    }

    internal static class ViewNames
    {
        /// <summary>Why Revit would refuse the name, or null.</summary>
        public static string? Problem(string name, ISet<string> taken)
        {
            if (name.Trim().Length == 0) return "The name is empty.";
            foreach (var c in name) if (ParamDefinitions.Forbidden.IndexOf(c) >= 0) return Tr.F("Revit does not allow {0} in view names.", c);
            if (taken.Contains(name)) return "A view of this kind already has this name.";
            return null;
        }
    }
}
