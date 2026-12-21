using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Core.Text;
using CamelRoots.Core.Xlsx;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using ComboBox = System.Windows.Controls.ComboBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Smart Filter: find elements by category and parameter value, by rules, by the room or
    /// other container they sit in, between levels, by the project's own filters or by a saved
    /// selection; then select, isolate, box or colour them. Every tab shares the results grid,
    /// grouped by type, and the same export, section box, save and isolate verbs.
    /// </summary>
    internal sealed partial class SmartFilterWindow : ToolWindow
    {
        private const int TabFilter = 0, TabRules = 1, TabContains = 2, TabVisualize = 3, TabSelections = 4, TabRuleFilters = 5, TabLevels = 6;

        /// <summary>One row of a results grid: the elements of one type, optionally in one container.</summary>
        private sealed class GroupRow : Notify
        {
            private bool _on = true;
            private string _value = "";
            public GroupRow(TypeGroup g, string container = "") { Group = g; Container = container; }
            public TypeGroup Group { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Category => Group.Category;
            public string Family => Group.Family;
            public string Type => Group.Type;
            public string InPlace => Group.InPlace ? Tr.T("Yes") : Tr.T("No");
            public int Count => Group.Count;
            public string Container { get; }
            /// <summary>The Define Value column: a parameter's value(s) on the row's elements.</summary>
            public string Value { get => _value; set => Set(ref _value, value); }
        }

        /// <summary>The state behind one tab: its scope, category list and results.</summary>
        private sealed class Pane
        {
            public Scope Scope = Scope.WholeModel;
            public readonly ObservableCollection<PickRow<CategoryInfo>> Categories = new ObservableCollection<PickRow<CategoryInfo>>();
            public readonly List<GroupRow> All = new List<GroupRow>();
            public readonly ObservableCollection<GroupRow> Rows = new ObservableCollection<GroupRow>();
            public string Search = "";
            public DataGrid? Grid;
            public List<long> Ticked() => All.Where(r => r.On).SelectMany(r => r.Group.Ids).Distinct().ToList();
            public int Found => All.Sum(r => r.Count);
        }

        private readonly IModel _model;
        private readonly Dictionary<int, Pane> _panes = new Dictionary<int, Pane>();
        private int _tab;

        public SmartFilterWindow(IModel model, IntPtr owner)
            : base("Smart Filter", "Find elements by category, parameter, room or level", "Fam.Model", Glyphs.SmartFilter, owner, 1240, 780)
        {
            MinWidth = 980;
            MinHeight = 680;
            _model = model;
            var start = model.Selection.Count > 0 ? Scope.Selection : Scope.WholeModel;
            foreach (var t in new[] { TabFilter, TabRules, TabContains, TabVisualize, TabSelections, TabRuleFilters, TabLevels })
                _panes[t] = new Pane { Scope = t == TabVisualize || t == TabFilter ? start : Scope.WholeModel };

            AddTab("Filter", FilterTab);
            AddTab("Rules & Sets", RulesTab);
            AddTab("Contains", ContainsTab);
            AddTab("Visualize", VisualizeTab);
            AddTab("Selections", SelectionsTab);
            AddTab("Rule Filters", RuleFiltersTab);
            AddTab("Levels", LevelsTab);

            AddAction(Ui.Button("Reset", ResetTab, Weight.Quiet, Glyphs.Undo, "Clear this tab's filters and results"));
            AddAction(Ui.Button("Contains", () => CarryTo(TabContains), tip: "Look for these elements' rooms, spaces or areas"), TabLevels);
            AddAction(Ui.Button("Visualize", () => CarryTo(TabVisualize), tip: "Colour the ticked elements by a parameter's value"),
                TabFilter, TabRules, TabContains, TabSelections, TabRuleFilters, TabLevels);
            AddAction(Ui.Button("Find", FindContained, Weight.Secondary, Glyphs.Find, "List the ticked categories' elements inside the ticked containers"), TabContains);
            AddAction(Ui.Button("Set Parameter Value", SetContainerValue, tip: "Write each element's room, space or area into a text parameter"), TabContains);
            AddAction(Ui.Button("Apply Colors", () => ApplyColours(false), Weight.Secondary, Glyphs.Model, "Colour the elements in the active view"), TabVisualize);
            AddAction(Ui.Button("Reset Overrides", ResetOverrides, Weight.Quiet, tip: "Remove the colour overrides from the active view"), TabVisualize);
            AddAction(Ui.Button("Select", SelectInRevit, Weight.Primary, Glyphs.Tick, "Select the ticked elements in Revit"));
        }

        protected override void OnTabShown(int index)
        {
            _tab = index;
            Count(index);
        }

        private Pane P(int tab) => _panes[tab];

        // ── Shared pieces ──

        /// <summary>The category list on the left of every tab, with discipline filter and Hide un-checked.</summary>
        private FrameworkElement CategoryList(int tab, Action changed)
        {
            var list = Widgets.TickList("Select Category", P(tab).Categories, changed, out var grid, "Elements",
                discipline: c => c.Discipline, hideUnchecked: true);
            return list;
        }

        private void LoadCategories(int tab, Func<CategoryInfo, bool>? keepOnly = null)
        {
            var p = P(tab);
            var on = new HashSet<string>(p.Categories.Where(c => c.On).Select(c => c.Name));
            p.Categories.Clear();
            foreach (var c in _model.Categories(p.Scope, includeAnnotation: false))
                if (keepOnly == null || keepOnly(c))
                    p.Categories.Add(new PickRow<CategoryInfo>(c, c.Name, count: c.Count) { On = on.Contains(c.Name) });
        }

        /// <summary>The element ids of the ticked categories.</summary>
        private List<long> Candidates(int tab) => P(tab).Categories.Where(c => c.On).SelectMany(c => c.Item.Elements).ToList();

        /// <summary>The grid on the right of every tab, with the verbs above it.</summary>
        private FrameworkElement Results(int tab, bool container = false, bool value = false, UIElement? lead = null)
        {
            var p = P(tab);
            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = p.Rows;
            g.Columns.Add(Ui.CheckColumn(nameof(GroupRow.On)));
            if (container) g.Columns.Add(ReadOnly("Container", nameof(GroupRow.Container), 140));
            g.Columns.Add(ReadOnly("Category", nameof(GroupRow.Category), 120));
            g.Columns.Add(ReadOnly("Family Name", nameof(GroupRow.Family), star: true));
            g.Columns.Add(ReadOnly("Type Name", nameof(GroupRow.Type), star: true));
            if (value) g.Columns.Add(ReadOnly("Define Value", nameof(GroupRow.Value), 130));
            else g.Columns.Add(ReadOnly("In-Place", nameof(GroupRow.InPlace), 84));
            g.Columns.Add(ReadOnly("Count", nameof(GroupRow.Count), 70));
            g.ContextMenu = RowMenu(g);
            p.Grid = g;
            foreach (var c in g.Columns) c.MinWidth = Math.Max(c.MinWidth, 60);

            var export = Widgets.MenuButton("Export", Glyphs.Table, ("Export to Excel", () => ExportExcel(tab)), ("Element IDs to CSV", () => ExportIds(tab)));
            var box = Ui.Button("Section Box", () => SectionBoxFor(tab), Weight.Secondary, Glyphs.SectionBox, "Box the ticked elements in a 3D view, or in a copy of it");
            var save = Ui.Button("Save Selection", () => SaveSelection(tab), Weight.Secondary, Glyphs.Save, "Save the ticked elements as a Revit selection set");
            var iso = Ui.Button("Isolate Selection", () => IsolateTicked(tab), Weight.Secondary, Glyphs.Hide, "Temporarily isolate the ticked elements in the active view");
            var search = Ui.Search(q => { p.Search = q; Refilter(tab); }, "Search");
            var bar = lead == null ? Widgets.Toolbar(search, export, box, save, iso) : Widgets.Toolbar(search, lead, export, box, save, iso);
            return Widgets.Fill(g, bar);
        }

        private static DataGridTextColumn ReadOnly(string header, string binding, double width = 0, bool star = false)
        {
            var c = star ? Ui.Column(header, binding, 1, star: true) : Ui.Column(header, binding, width);
            c.IsReadOnly = true;
            if (star) c.MinWidth = 100;
            return c;
        }

        private ContextMenu RowMenu(DataGrid g)
        {
            List<long> Highlighted() => g.SelectedItems.OfType<GroupRow>().SelectMany(r => r.Group.Ids).Distinct().ToList();
            var menu = new ContextMenu();
            void Add(string caption, Action<List<long>> run)
            {
                var item = new MenuItem { Header = Tr.T(caption) };
                item.Click += (s, e) => { var ids = Highlighted(); if (ids.Count == 0) { Status("Highlight rows first.", Tone.Warn); return; } run(ids); };
                menu.Items.Add(item);
            }
            Add("Select Highlighted Elements", ids => { _model.Select(ids); Status(Tr.F("Selected {0} elements in Revit.", ids.Count), Tone.Good); });
            Add("Show Highlighted Elements", ids => { _model.Select(ids); _model.Show(ids); });
            Add("Isolate Highlighted Elements", ids => { var v = _model.Isolate(ids); Status(Tr.F("Isolated {0} elements in {1}.", ids.Count, v), Tone.Good); });
            return menu;
        }

        /// <summary>Fill a tab's results with the given ids, grouped by type (and container, when given).</summary>
        private void ShowResults(int tab, IReadOnlyCollection<long> ids, IReadOnlyDictionary<long, string>? containerOf = null)
        {
            var p = P(tab);
            p.All.Clear();
            var keys = _model.Describe(ids);
            if (containerOf == null)
                foreach (var g in TypeGroups.Group(keys)) p.All.Add(new GroupRow(g));
            else
                foreach (var byContainer in keys.GroupBy(k => containerOf.TryGetValue(k.Id, out var c) ? c : "").OrderBy(x => x.Key, Core.Text.NaturalComparer.Instance))
                    foreach (var g in TypeGroups.Group(byContainer)) p.All.Add(new GroupRow(g, byContainer.Key));
            foreach (var r in p.All) r.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(GroupRow.On)) Count(tab); };
            Refilter(tab);
        }

        private void Refilter(int tab)
        {
            var p = P(tab);
            var q = SearchQuery.Parse(p.Search);
            p.Rows.Clear();
            foreach (var r in p.All)
                if (q.Matches(new string?[] { r.Category, r.Family, r.Type, r.Container, r.Value })) p.Rows.Add(r);
            Count(tab);
        }

        private void Count(int tab)
        {
            if (tab != _tab || !_panes.ContainsKey(tab)) return;
            var p = P(tab);
            if (tab == TabVisualize) { CountVisualize(); return; }
            Status(Tr.F("Total number of elements found {0}", p.Found.ToString("N0", CultureInfo.CurrentCulture)) + " · " +
                   Tr.F("Selected {0}", p.Ticked().Count.ToString("N0", CultureInfo.CurrentCulture)));
        }

        private bool NeedTicked(int tab, out List<long> ids)
        {
            ids = tab == TabVisualize ? VisualizeIds() : P(tab).Ticked();
            if (ids.Count > 0) return true;
            Status("Tick some results first.", Tone.Warn);
            return false;
        }

        // ── Verbs above the grid ──

        private void ExportExcel(int tab)
        {
            var p = P(tab);
            if (p.Rows.Count == 0) { Status("There are no results to export.", Tone.Warn); return; }
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + " - filter.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                bool container = tab == TabContains;
                XlsxWriter.WriteFile(dlg.FileName, w =>
                {
                    var head = new List<XlsxCell>();
                    if (container) head.Add("Container");
                    head.AddRange(new XlsxCell[] { "Category", "Family Name", "Type Name", container ? "Define Value" : "In-Place", "Count", "Element Ids" });
                    w.BeginSheet("Results", new SheetOptions { FreezeRows = 1, AutoFilterColumns = head.Count, ColumnWidths = container ? new[] { 26.0, 20, 32, 32, 24, 10, 50 } : new[] { 20.0, 32, 32, 10, 10, 50 } });
                    w.WriteRow(head);
                    foreach (var r in p.Rows)
                    {
                        var row = new List<XlsxCell>();
                        if (container) row.Add(r.Container);
                        row.AddRange(new XlsxCell[] { r.Category, r.Family, r.Type, container ? r.Value : r.InPlace, new XlsxCell(r.Count), string.Join(";", r.Group.Ids) });
                        w.WriteRow(row);
                    }
                });
                Status(Tr.F("Wrote {0} rows to {1}.", p.Rows.Count, Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private void ExportIds(int tab)
        {
            if (!NeedTicked(tab, out var ids)) return;
            var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = _model.Title + " - element ids.csv" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllLines(dlg.FileName, new[] { "Element Id" }.Concat(ids.Select(i => i.ToString(CultureInfo.InvariantCulture))));
                Status(Tr.F("Wrote {0} ids to {1}.", ids.Count, Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private void SaveSelection(int tab)
        {
            if (!NeedTicked(tab, out var ids)) return;
            var name = Ask("Name of the saved selection", "Smart Filter " + DateTime.Now.ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture));
            if (string.IsNullOrWhiteSpace(name)) return;
            var r = _model.SaveSelection(name!.Trim(), ids);
            if (r.Failures.Count > 0) { Status(Tr.F("Could not save the selection: {0}", r.Failures[0]), Tone.Bad); return; }
            Status(Tr.F("Saved {0} elements as {1}. Revit lists it under Manage > Selection > Load.", ids.Count, name.Trim()), Tone.Good);
            if (_selectionsLoaded) LoadSelections();
        }

        private void IsolateTicked(int tab)
        {
            if (!NeedTicked(tab, out var ids)) return;
            var view = _model.Isolate(ids);
            Status(Tr.F("Isolated {0} elements in {1}. Reset temporary isolation in Revit to undo.", ids.Count, view), Tone.Good);
        }

        /// <summary>Box the ticked elements: pick the 3D view, an offset, and whether to copy and isolate.</summary>
        private void SectionBoxFor(int tab)
        {
            if (!NeedTicked(tab, out var ids)) return;
            var views = _model.ThreeDViews();
            if (views.Count == 0) { Status("The project has no 3D view to box. Open the default 3D view once, then try again.", Tone.Warn); return; }
            var w = SmallWindow(460);
            var view = Ui.Combo(views.Select(v => v.Key).ToList(), views[0].Key, width: 260);
            var offset = Ui.Field("300 " + _model.LengthUnit, width: 120);
            var dupName = Ui.Field(views[0].Key + " " + Tr.T("Copy 01"), width: 260);
            bool duplicate = true, isolate = false;
            var dup = Ui.Check("Duplicate Selected View", duplicate, v => { duplicate = v; dupName.IsEnabled = v; });
            var iso = Ui.Check("Isolate Selected Elements", isolate, v => isolate = v);
            var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
            var form = Widgets.Stack(Ui.Labelled("3D view", view), Ui.Labelled("Offset", offset), dup, Ui.Labelled("Name", dupName), iso);
            w.Content = SmallBody(w, Ui.Text(Tr.F("Section box around {0} elements", ids.Count), Ui.Body, "Text", FontWeights.SemiBold), form, ok);
            if (w.ShowDialog() != true) return;
            var mm = Core.Text.LengthText.ToMm(offset.Text, _model.LengthUnit) ?? 0;
            var id = views.First(v => v.Key == (view.SelectedItem as string ?? views[0].Key)).Value;
            _model.Select(ids);
            var r = _model.SectionBox(id, mm, duplicate ? dupName.Text.Trim() : "", isolate);
            if (r.Failures.Count > 0) { Status(r.Failures[0], Tone.Bad); return; }
            Status(Tr.F("Boxed {0} elements. The view opens when this window closes.", ids.Count), Tone.Good);
        }

        // ── Footer actions ──

        private void SelectInRevit()
        {
            if (!NeedTicked(_tab, out var ids)) return;
            _model.Select(ids);
            Close();
        }

        private void ResetTab()
        {
            var p = P(_tab);
            p.All.Clear();
            p.Rows.Clear();
            foreach (var c in p.Categories) c.On = false;
            switch (_tab)
            {
                case TabFilter: ClearFilter(); break;
                case TabRules: ClearRules(); break;
                case TabContains: foreach (var c in _containers) c.On = false; break;
                case TabVisualize: ResetVisualize(); break;
                case TabSelections: foreach (var s in _selections) s.On = false; break;
                case TabRuleFilters: foreach (var f in _ruleFilters) f.On = false; break;
                case TabLevels: ClearLevels(); break;
            }
            Count(_tab);
        }

        /// <summary>Open another tab with this tab's ticked elements as its starting set.</summary>
        private void CarryTo(int target)
        {
            if (!NeedTicked(_tab, out var ids)) return;
            var from = new HashSet<long>(ids);
            ShowTab(target);
            var p = P(target);
            // Tick only the categories the carried elements belong to.
            foreach (var c in p.Categories) c.On = c.Item.Elements.Any(from.Contains);
            if (target == TabVisualize) CarryIntoVisualize(ids);
            else ShowResults(target, ids);
        }
    }
}
