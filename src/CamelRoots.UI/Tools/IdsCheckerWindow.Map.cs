using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Ids;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    internal sealed partial class IdsCheckerWindow
    {
        /// <summary>One IDS property and the Revit parameter that fills it.</summary>
        internal sealed class MapRow : Notify
        {
            public const string NotMapped = "Not mapped";
            private readonly IdsMapRow _row;
            private readonly Action _changed;

            public MapRow(IdsMapRow row, IReadOnlyList<string> parameters, Action changed)
            {
                _row = row;
                _changed = changed;
                var choices = new List<string> { Tr.T(NotMapped) };
                if (row.PropertySet.StartsWith("Pset_", StringComparison.OrdinalIgnoreCase) || row.ExporterFills) choices.Add(DefaultText);
                choices.AddRange(parameters);
                if (row.Parameter.Length > 0 && !choices.Contains(row.Parameter)) choices.Add(row.Parameter);
                Choices = choices;
            }

            public IdsMapRow Row => _row;
            public string Id => _row.Id;
            public string Entity => _row.Entity;
            public string PropertySet => _row.PropertySet;
            public string Property => _row.Property;
            public string DataType => _row.DataType;
            public string Categories => _row.Categories;
            public IReadOnlyList<string> Choices { get; }
            private string DefaultText => "<Default> - " + _row.Property;
            public MapState State => _row.State;
            public string StateText => Tr.T(_row.State == MapState.Mapped ? "Mapped" : _row.State == MapState.Default ? "Default" : NotMapped);
            public string Tone => _row.State == MapState.Mapped ? "ok" : _row.State == MapState.Default ? "none" : "warn";

            /// <summary>The choice shown in the Revit Parameter cell.</summary>
            public string Parameter
            {
                get => _row.Parameter.Length > 0 ? _row.Parameter : _row.State == MapState.Default ? DefaultText : Tr.T(NotMapped);
                set
                {
                    var next = value == null || value == DefaultText || value == Tr.T(NotMapped) ? "" : value;
                    if (next == _row.Parameter) return;
                    _row.Parameter = next;
                    Raise(nameof(Parameter));
                    Raise(nameof(StateText));
                    Raise(nameof(Tone));
                    _changed();
                }
            }

            public void Refresh() { Raise(nameof(Parameter)); Raise(nameof(StateText)); Raise(nameof(Tone)); Raise(nameof(Categories)); }
        }

        private static readonly string[] MapFilters = { "Mapping status: All", "Mapped", "Default", "Not mapped" };

        private readonly List<MapRow> _allMaps = new List<MapRow>();
        private readonly ObservableCollection<MapRow> _maps = new ObservableCollection<MapRow>();
        private readonly TextBlock _mapCount = Ui.Text("", Ui.Small, "Muted");
        private DataGrid? _mapGrid;
        private SearchQuery _mapSearch = SearchQuery.Empty;
        private int _mapFilter;

        private UIElement BuildMapping()
        {
            var search = Ui.Search(q => { _mapSearch = SearchQuery.Parse(q); RefilterMaps(); }, "Search");
            var filter = Ui.Combo(MapFilters.Select(Tr.T), Tr.T(MapFilters[0]), v => { _mapFilter = Array.IndexOf(MapFilters.Select(Tr.T).ToArray(), v); RefilterMaps(); }, 190);
            var refresh = Ui.Button("Refresh Parameters", () => { _parameters = null; _ifcCategories = null; FillCategories(); RebuildMapping(); RebuildValidation(); Status("Parameters reloaded from the project.", Tone.Good); },
                glyph: Glyphs.Sync, tip: "Reload the parameter list from the project");
            var bar = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
            var right = Widgets.Row(refresh);
            DockPanel.SetDock(right, Dock.Right);
            bar.Children.Add(right);
            DockPanel.SetDock(filter, Dock.Left);
            filter.Margin = new Thickness(0, 0, 8, 0);
            bar.Children.Add(filter);
            search.VerticalAlignment = VerticalAlignment.Center;
            search.Margin = new Thickness(0, 0, 8, 0);
            bar.Children.Add(search);

            var grid = Ui.Grid(readOnly: false);
            grid.RowHeight = Ui.RowHeight;
            grid.ItemsSource = _maps;
            grid.SelectionMode = DataGridSelectionMode.Extended;
            grid.Columns.Add(ReadOnly(Ui.Column("Spec Id", "Id", 72)));
            grid.Columns.Add(ReadOnly(Ui.Column("IFC Entity", "Entity", 130)));
            var set = Ui.Column("IFC Property Set", "PropertySet", 1, star: true);
            set.MinWidth = 130;
            grid.Columns.Add(ReadOnly(set));
            var prop = Ui.Column("IFC Property", "Property", 1, star: true);
            prop.MinWidth = 120;
            grid.Columns.Add(ReadOnly(prop));
            grid.Columns.Add(ReadOnly(Ui.Column("Data Type", "DataType", 120)));
            var cats = Ui.Column("Mapped Categories", "Categories", 1, star: true);
            cats.MinWidth = 120;
            grid.Columns.Add(ReadOnly(cats));
            grid.Columns.Add(GridCells.ComboColumn("Revit Parameter", "Choices", "Parameter", 210, null));
            grid.SelectionChanged += (s, e) => CountMaps();
            _mapGrid = grid;

            var create = Ui.Button("Create Parameters…", CreateParameters, glyph: Glyphs.Add, tip: "Create Revit parameters for the properties that are not mapped");
            var foot = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(create, Dock.Right);
            foot.Children.Add(create);
            _mapCount.VerticalAlignment = VerticalAlignment.Center;
            _mapCount.Margin = new Thickness(0, 0, 10, 0);
            DockPanel.SetDock(_mapCount, Dock.Right);
            foot.Children.Add(_mapCount);

            var body = new DockPanel { LastChildFill = true };
            var header = Header();
            DockPanel.SetDock(header, Dock.Top);
            body.Children.Add(header);
            DockPanel.SetDock(bar, Dock.Top);
            body.Children.Add(bar);
            DockPanel.SetDock(foot, Dock.Bottom);
            body.Children.Add(foot);
            body.Children.Add(grid);
            RebuildMapping();
            return body;
        }

        private static DataGridColumn ReadOnly(DataGridColumn c) { c.IsReadOnly = true; return c; }

        private List<string> Parameters()
        {
            if (_parameters != null) return _parameters;
            var cats = IfcCategories().Values.SelectMany(x => x).Distinct().ToList();
            return _parameters = _model.MappableParameters(cats);
        }

        private void RebuildMapping()
        {
            _allMaps.Clear();
            var parameters = _mapping.Rows.Count > 0 ? Parameters() : new List<string>();
            var names = new HashSet<string>(parameters, StringComparer.OrdinalIgnoreCase);
            foreach (var r in _mapping.Rows) r.ExporterFills = names.Contains(r.Property);
            foreach (var r in _mapping.Rows) _allMaps.Add(new MapRow(r, parameters, MappingChanged));
            RefilterMaps();
        }

        private void MappingChanged()
        {
            CountMaps();
            // A requirement that was "not mapped" shows so on Pre-validation until the next run.
            RebuildValidation();
        }

        private void RefilterMaps()
        {
            _maps.Clear();
            foreach (var m in _allMaps)
            {
                if (_mapFilter > 0 && m.State != (MapState)(_mapFilter - 1)) continue;
                if (!_mapSearch.IsEmpty && !_mapSearch.Matches(new[] { m.Id, m.Entity, m.PropertySet, m.Property, m.DataType, m.Categories, m.Parameter })) continue;
                _maps.Add(m);
            }
            CountMaps();
        }

        private void CountMaps()
        {
            int sel = _mapGrid?.SelectedItems.Count ?? 0;
            _mapCount.Text = Tr.F("{0} mapped · {1} default · {2} not mapped", _mapping.Count(MapState.Mapped), _mapping.Count(MapState.Default), _mapping.Count(MapState.NotMapped))
                + (sel > 0 ? " · " + Tr.F("{0} selected", sel) : "");
        }

        // ── Create parameters ──

        private void CreateParameters()
        {
            if (_doc == null) { Status("Select an IDS file first.", Tone.Warn); return; }
            // The selected rows that still need a parameter, or every such row when none is selected.
            var picked = _mapGrid?.SelectedItems.OfType<MapRow>().Select(m => m.Row).ToList() ?? new List<IdsMapRow>();
            var plan = IdsParamPlan.For(_mapping, e => IfcCategories().TryGetValue(e, out var c) ? c : new List<string>());
            if (picked.Count > 0) plan = plan.Where(p => picked.Any(r => r.Id == p.Id)).ToList();
            if (plan.Count == 0) { Status("Every property is mapped already. Choose Not mapped on a row to create a parameter for it.", Tone.Warn); return; }
            var rows = ShowCreateWindow(plan);
            if (rows == null) return;
            var r = _model.CreateIdsParameters(rows);
            if (r.Failures.Count > 0) _model.Report(Tr.T("Create Parameters"), string.Join("\n", r.Failures));
            // Map the new parameters straight away.
            foreach (var p in rows)
            {
                if (r.Failures.Any(f => f.IndexOf(p.Name, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                foreach (var m in _mapping.Rows.Where(m => m.Id == p.Id || (m.Property == p.IfcProperty && m.State == MapState.NotMapped))) m.Parameter = p.Name;
            }
            _parameters = null;
            RebuildMapping();
            RebuildValidation();
            Status(Tr.F("Created and mapped {0} parameters.", r.Written), r.Failures.Count > 0 ? Tone.Warn : Tone.Good);
        }

        /// <summary>A row of the Create Parameters table: one new Revit parameter.</summary>
        internal sealed class CreateRow : Notify
        {
            public CreateRow(IdsParamRow row, IReadOnlyList<string> groups) { Row = row; Groups = groups; }
            public IdsParamRow Row { get; }
            public IReadOnlyList<string> Groups { get; }
            public IReadOnlyList<string> Kinds { get; } = new[] { Tr.T("Instance"), Tr.T("Type") };
            public bool Create { get => Row.Create; set { Row.Create = value; Raise(nameof(Create)); } }
            public string Id => Row.Id;
            public string IfcProperty => Row.IfcProperty;
            public string IfcEntity => IdsText.EntityName(Row.IfcEntity);
            public string Name { get => Row.Name; set { Row.Name = (value ?? "").Trim(); Raise(nameof(Name)); } }
            public string Categories { get => string.Join(", ", Row.Categories); set { Row.Categories = (value ?? "").Split(',').Select(c => c.Trim()).Where(c => c.Length > 0).ToList(); Raise(nameof(Categories)); } }
            public string Kind { get => Kinds[Row.Instance ? 0 : 1]; set { Row.Instance = value != Kinds[1]; Raise(nameof(Kind)); } }
            public string RevitType => Tr.T(Row.RevitType);
            public string Group { get => Row.Group; set { Row.Group = value ?? "Other"; Raise(nameof(Group)); } }
        }

        internal List<IdsParamRow>? ShowCreateWindow(List<IdsParamRow> plan, bool modal = true)
        {
            var w = BuildCreateWindow(plan, out var result);
            if (!modal) { w.Show(); return null; }
            return w.ShowDialog() == true ? result() : null;
        }

        internal Window BuildCreateWindow(List<IdsParamRow> plan, out Func<List<IdsParamRow>> result)
        {
            var groups = _model.ParameterGroups();
            foreach (var p in plan) if (!groups.Contains(p.Group)) p.Group = groups.Contains("Other") ? "Other" : groups.FirstOrDefault() ?? p.Group;
            var rows = new ObservableCollection<CreateRow>(plan.Select(p => new CreateRow(p, groups)));
            var w = SmallWindow(940);
            w.Title = Tr.T("Create Parameters");
            var grid = Ui.Grid(readOnly: false);
            grid.RowHeight = Ui.RowHeight;
            grid.Height = 300;
            grid.ItemsSource = rows;
            grid.Columns.Add(GridCells.CheckColumn("", "Create", null));
            grid.Columns[0].Width = 40;
            grid.Columns.Add(ReadOnly(Ui.Column("Id", "Id", 50)));
            grid.Columns.Add(ReadOnly(Ui.Column("IFC Property", "IfcProperty", 140)));
            grid.Columns.Add(ReadOnly(Ui.Column("IFC Entity", "IfcEntity", 110)));
            var name = Ui.Column("Revit Parameter Name", "Name", 1, star: true);
            name.MinWidth = 150;
            grid.Columns.Add(name);
            var cats = Ui.Column("Categories", "Categories", 1, star: true);
            cats.MinWidth = 130;
            grid.Columns.Add(cats);
            grid.Columns.Add(GridCells.ComboColumn("Instance/Type", "Kinds", "Kind", 110, null));
            grid.Columns.Add(ReadOnly(Ui.Column("Parameter Type", "RevitType", 125)));
            grid.Columns.Add(GridCells.ComboColumn("Group Under", "Groups", "Group", 150, null));
            var ok = Ui.Button("Create and Map", () =>
            {
                if (rows.Any(r => r.Create && (r.Name.Length == 0 || r.Row.Categories.Count == 0))) return;
                w.DialogResult = true;
            }, Weight.Primary, Glyphs.Tick);
            var note = Ui.Muted("Each parameter is created as a shared parameter and bound to its categories, then mapped to its IFC property. Edit the name, categories (comma separated), kind or group first if needed.");
            w.Content = SmallBody(w, note, grid, ok);
            result = () => rows.Where(r => r.Create).Select(r => r.Row).ToList();
            return w;
        }

        /// <summary>For screenshots: pick a choice on the first rows of the mapping.</summary>
        internal void DemoMap(params (string Property, string Parameter)[] picks)
        {
            foreach (var (prop, par) in picks)
                foreach (var m in _allMaps.Where(x => x.Property == prop)) m.Parameter = par;
            RefilterMaps();
        }
    }
}
