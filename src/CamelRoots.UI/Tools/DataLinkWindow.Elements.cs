using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Model;
using CamelRoots.UI;
using Grid = System.Windows.Controls.Grid;

namespace CamelRoots.Tools
{
    /// <summary>
    /// The Elements tab (pick categories, then the family types inside them) and the Spatial tab
    /// (pick rooms or spaces one by one). Both share the parameter panel of the category tabs.
    /// </summary>
    internal sealed partial class DataLinkWindow
    {
        private const long RoomsCategory = -2000160;
        private const long SpacesCategory = -2003600;

        private FrameworkElement? _paramPane;
        private readonly ContentControl[] _hosts = new ContentControl[5];
        private readonly ObservableCollection<PickRow<CategoryInfo>> _elCategories = new ObservableCollection<PickRow<CategoryInfo>>();
        private readonly ObservableCollection<PickRow<List<long>>> _elTypes = new ObservableCollection<PickRow<List<long>>>();
        private readonly ObservableCollection<PickRow<long>> _spaces = new ObservableCollection<PickRow<long>>();
        private CategoryInfo? _spaceCategory;
        private bool _useSpaces;
        private Scope _elScope = Scope.WholeModel;

        /// <summary>Moves the one parameter panel into the tab that is open.</summary>
        private void HostParams(int index)
        {
            if (_paramPane == null) Main();
            int slot = index <= 1 ? 0 : index;
            var host = _hosts[slot] ??= new ContentControl();
            if (host.Content == _paramPane) return;
            foreach (var h in _hosts) if (h != null && h.Content == _paramPane) h.Content = null;
            host.Content = _paramPane;
        }

        private UIElement ElementsTab()
        {
            HostParams(2);
            var scope = Widgets.ScopeRow(_elScope, s => { _elScope = s; LoadElementCategories(); });
            var scopeRow = Widgets.Row(Ui.Label("Elements in"), scope);
            scopeRow.Margin = new Thickness(0, 0, 0, 10);

            var cats = Widgets.TickList("Categories", _elCategories, LoadTypes, out _, "Elements",
                discipline: c => c.Discipline, hideUnchecked: true);
            var types = Widgets.TickList("Family: Type", _elTypes, RefreshAvailable, out _, "Elements");
            var rows = new Grid();
            // Each list keeps room for its filter row, header and a few rows of its own.
            rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 150 });
            rows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 150 });
            Grid.SetRow(cats, 0);
            Grid.SetRow(types, 1);
            types.Margin = new Thickness(0, 10, 0, 0);
            rows.Children.Add(cats);
            rows.Children.Add(types);

            var body = Widgets.ColumnsSized(14, new[] { new GridLength(340), new GridLength(1, GridUnitType.Star) }, rows, _hosts[2]);
            return Widgets.Fill(body, scopeRow);
        }

        private void LoadElementCategories()
        {
            var on = new HashSet<string>(_elCategories.Where(c => c.On).Select(c => c.Name));
            _elCategories.Clear();
            foreach (var c in _model.Categories(_elScope, includeAnnotation: false).Where(c => !c.IsAnnotation))
                _elCategories.Add(new PickRow<CategoryInfo>(c, c.Name, count: c.Count) { On = on.Contains(c.Name) });
            LoadTypes();
        }

        /// <summary>Lists the family types of the ticked categories, each with its elements.</summary>
        private void LoadTypes()
        {
            var on = new HashSet<string>(_elTypes.Where(t => t.On).Select(t => t.Name));
            _elTypes.Clear();
            foreach (var c in _elCategories.Where(c => c.On).Select(c => c.Item))
            {
                var labels = _model.Labels(c.Elements, byType: true);
                foreach (var g in c.Elements.GroupBy(id => labels.TryGetValue(id, out var l) ? l : Tr.T("(no type)"))
                             .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
                {
                    var name = c.Name + " | " + g.Key;
                    _elTypes.Add(new PickRow<List<long>>(g.ToList(), name, count: g.Count()) { On = on.Contains(name) });
                }
            }
            Status(Tr.F("{0} types in {1} categories", _elTypes.Count, _elCategories.Count(c => c.On)));
            RefreshAvailable();
        }

        private UIElement SpatialTab()
        {
            HostParams(4);
            var kind = Ui.Segments(new[] { "Rooms", "Spaces" }, 0, i => { _useSpaces = i == 1; LoadSpaces(); });
            var kindRow = Widgets.Row(Ui.Label("Read"), kind);
            kindRow.Margin = new Thickness(0, 0, 0, 10);
            var list = Widgets.TickList("Number - Name", _spaces, RefreshAvailable, out _, "");
            var body = Widgets.ColumnsSized(14, new[] { new GridLength(320), new GridLength(1, GridUnitType.Star) }, list, _hosts[4]);
            return Widgets.Fill(body, kindRow);
        }

        private void LoadSpaces()
        {
            var on = new HashSet<long>(_spaces.Where(s => s.On).Select(s => s.Item));
            _spaces.Clear();
            long id = _useSpaces ? SpacesCategory : RoomsCategory;
            _spaceCategory = _model.Categories(Scope.WholeModel, includeAnnotation: false).FirstOrDefault(c => c.Id == id);
            if (_spaceCategory == null)
            {
                Status(_useSpaces ? "This model has no spaces." : "This model has no rooms.", Tone.Warn);
                RefreshAvailable();
                return;
            }
            var labels = _model.Labels(_spaceCategory.Elements, byType: false);
            foreach (var e in _spaceCategory.Elements.OrderBy(e => labels.TryGetValue(e, out var l) ? l : "", StringComparer.CurrentCultureIgnoreCase))
                _spaces.Add(new PickRow<long>(e, labels.TryGetValue(e, out var l) ? l : e.ToString(CultureInfo.InvariantCulture)) { On = on.Contains(e) });
            Status(Tr.F("{0} {1}", _spaces.Count, Tr.T(_useSpaces ? "spaces" : "rooms")));
            RefreshAvailable();
        }

        /// <summary>The categories the open tab has picked, cut down to the ticked types or rooms.</summary>
        private List<CategoryInfo> Picked()
        {
            if (_tab == 2)
            {
                var ids = new HashSet<long>(_elTypes.Where(t => t.On).SelectMany(t => t.Item));
                var list = new List<CategoryInfo>();
                foreach (var c in _elCategories.Where(c => c.On).Select(c => c.Item))
                {
                    var cut = Cut(c, c.Elements.Where(ids.Contains));
                    if (cut.Count > 0) list.Add(cut);
                }
                return list;
            }
            if (_tab == 4)
            {
                if (_spaceCategory == null) return new List<CategoryInfo>();
                var cut = Cut(_spaceCategory, _spaces.Where(s => s.On).Select(s => s.Item));
                return cut.Count > 0 ? new List<CategoryInfo> { cut } : new List<CategoryInfo>();
            }
            return _categories.Where(c => c.On).Select(c => c.Item).ToList();
        }

        private static CategoryInfo Cut(CategoryInfo c, IEnumerable<long> ids)
        {
            var copy = new CategoryInfo(c.Id, c.Name, c.IsAnnotation) { Discipline = c.Discipline };
            copy.Elements.AddRange(ids);
            return copy;
        }

        private void ResetValues()
        {
            foreach (var c in _categories) c.On = false;
            foreach (var c in _elCategories) c.On = false;
            foreach (var t in _elTypes) t.On = false;
            foreach (var s in _spaces) s.On = false;
            _selected.Clear();
            if (_tab == 2) LoadTypes();
            RefreshAvailable();
            Status("Everything unticked.");
        }
    }
}
