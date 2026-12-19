using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using CamelRoots.Core.Families;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Naming;
using CamelRoots.Core.Text;
using CamelRoots.Core.Xlsx;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    // Edit: family and type names in bulk with find and replace, prefix and suffix, staged until Apply.
    internal sealed partial class FamilyEditorWindow
    {
        private sealed class NameRow : Notify
        {
            private string _family, _type;
            public NameRow(FamilyTypeRow t) { Item = t; _family = t.Family; _type = t.Type; }
            public FamilyTypeRow Item { get; }
            public string Family { get => _family; set { Set(ref _family, value); Raise(nameof(State)); } }
            public string Type { get => _type; set { Set(ref _type, value); Raise(nameof(State)); } }
            public string Category => Item.Category;
            public StageState State => _family != Item.Family || _type != Item.Type ? StageState.Modified : StageState.Unchanged;
            public bool Found { get; set; }
            public void Revert() { Family = Item.Family; Type = Item.Type; }
        }

        private static readonly string[] Kinds = { "Loadable Families", "System Families", "Model Groups", "Assemblies" };
        private readonly List<NameRow> _nameAll = new List<NameRow>();
        private readonly ObservableCollection<NameRow> _nameRows = new ObservableCollection<NameRow>();
        private readonly Stack<List<(NameRow Row, string Family, string Type)>> _undo = new Stack<List<(NameRow, string, string)>>();
        private Scope _nameScope = Scope.WholeModel;
        private FamilyKind _nameKind = FamilyKind.Loadable;
        private string? _nameCategory;
        private bool _byType, _matchCase = true;
        private SearchQuery _nameSearch = SearchQuery.Empty;
        private DataGrid? _nameGrid;
        private ComboBox? _catCombo, _targetCombo;
        private TextBox? _nFind, _nWith, _nPrefix, _nSuffix;
        private int _findAt = -1;

        private UIElement NamesTab()
        {
            LoadNames();
            var scope = Widgets.ScopeRow(Scope.WholeModel, s => { _nameScope = s; LoadNames(); });

            var kind = Ui.Combo(Kinds.Select(Tr.T).ToList(), Tr.T(Kinds[0]), v =>
            {
                _nameKind = (FamilyKind)Array.IndexOf(Kinds.Select(Tr.T).ToArray(), v);
                if (_nameKind != FamilyKind.Loadable && _targetCombo != null) _targetCombo.SelectedIndex = 1;
                if (_targetCombo != null) _targetCombo.IsEnabled = _nameKind == FamilyKind.Loadable;
                FillCategories();
                RefilterNames();
            });
            System.Windows.Automation.AutomationProperties.SetName(kind, "Family kind");
            _catCombo = Ui.Combo(new[] { Tr.T("All Categories") }, Tr.T("All Categories"), v => { _nameCategory = v == Tr.T("All Categories") ? null : v; RefilterNames(); });
            System.Windows.Automation.AutomationProperties.SetName(_catCombo, "Category");
            _targetCombo = Ui.Combo(new[] { Tr.T("Family Name"), Tr.T("Type Name") }, Tr.T("Family Name"), v => _byType = v == Tr.T("Type Name"));
            System.Windows.Automation.AutomationProperties.SetName(_targetCombo, "Change");
            FillCategories();
            var families = Widgets.Group("Families", kind, _catCombo, _targetCombo);

            _nFind = Ui.Field("", "Find");
            var aa = Ui.Button("Aa", null, Weight.Secondary, tip: "Match case");
            void Paint() => aa.Opacity = _matchCase ? 1 : 0.5;
            aa.Click += (s, e) => { _matchCase = !_matchCase; Paint(); };
            Paint();
            var findRow = new DockPanel();
            DockPanel.SetDock(aa, Dock.Right);
            aa.Margin = new Thickness(6, 0, 0, 0);
            findRow.Children.Add(aa);
            findRow.Children.Add(_nFind);
            var findBtns = Pair(Ui.Button("Find Next", FindNext, Weight.Secondary), Ui.Button("Find All", FindAll, Weight.Secondary));
            _nWith = Ui.Field("", "Replace with");
            var replBtns = Pair(Ui.Button("Replace", () => ReplaceNames(false), Weight.Secondary), Ui.Button("Replace All", () => ReplaceNames(true), Weight.Secondary));
            var find = Widgets.Group("Find and Replace", findRow, findBtns, _nWith, replBtns);

            _nPrefix = Ui.Field("", "Prefix…");
            _nSuffix = Ui.Field("", "Suffix…");
            var pre = Pair(Ui.Button("Selected", () => Affix(true, false), Weight.Secondary), Ui.Button("All", () => Affix(true, true), Weight.Secondary));
            var suf = Pair(Ui.Button("Selected", () => Affix(false, false), Weight.Secondary), Ui.Button("All", () => Affix(false, true), Weight.Secondary));
            var affix = Widgets.Group("Prefix/Suffix", _nPrefix, pre, _nSuffix, suf);
            var clear = Ui.Button("Clear", () => { foreach (var t in new[] { _nFind, _nWith, _nPrefix, _nSuffix }) t.Text = ""; foreach (var r in _nameAll) r.Found = false; RefilterNames(); }, Weight.Secondary);
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            var left = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = Widgets.Stack(families, find, affix, clear) };

            var excel = Widgets.MenuButton("Export", Glyphs.Table, ("Export to Excel", ExportNames), ("Element IDs to CSV", ExportIds), ("Import from Excel", ImportNames));
            var reload = Ui.Button("Reload", () => { _undo.Clear(); LoadNames(); Status("Reloaded from the model."); }, Weight.Secondary, Glyphs.Undo, "Read the names from the model again");
            var search = Ui.Search(q => { _nameSearch = SearchQuery.Parse(q); RefilterNames(); }, "Search");
            var bar = Widgets.Toolbar(search, reload, excel);

            var g = Ui.Grid(readOnly: false);
            _nameGrid = g;
            g.ItemsSource = _nameRows;
            g.Columns.Add(Widgets.StateColumn());
            var fam = Ui.Column("Family Name", nameof(NameRow.Family), 1, star: true);
            fam.MinWidth = 180;
            g.Columns.Add(fam);
            var type = Ui.Column("Type Name", nameof(NameRow.Type), 1, star: true);
            type.MinWidth = 160;
            g.Columns.Add(type);
            g.Columns.Add(ReadOnlyCol("Category", nameof(NameRow.Category), 170));
            g.BeginningEdit += (s, e) => { if (e.Row.Item is NameRow r && e.Column == fam && r.Item.Kind != FamilyKind.Loadable) e.Cancel = true; };
            g.CellEditEnding += (s, e) => Dispatcher.BeginInvoke(new Action(CountNames), System.Windows.Threading.DispatcherPriority.Background);
            var right = Widgets.Fill(g, bar);
            return Widgets.Fill(Widgets.ColumnsSized(12, new[] { new GridLength(300), new GridLength(1, GridUnitType.Star) }, left, right), scope);
        }

        private static UIElement Pair(Button a, Button b)
        {
            var g = Widgets.ColumnsSized(6, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, a, b);
            g.Margin = new Thickness(0, 0, 0, 8);
            return g;
        }

        private void LoadNames()
        {
            _nameAll.Clear();
            foreach (var t in _model.FamilyTypes(_nameScope, false).OrderBy(t => t.Family, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Type, StringComparer.CurrentCultureIgnoreCase))
                _nameAll.Add(new NameRow(t));
            FillCategories();
            RefilterNames();
        }

        private void FillCategories()
        {
            if (_catCombo == null) return;
            var list = new List<string> { Tr.T("All Categories") };
            list.AddRange(_nameAll.Where(r => r.Item.Kind == _nameKind).Select(r => r.Category).Distinct().OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase));
            _catCombo.ItemsSource = list;
            _catCombo.SelectedIndex = _nameCategory != null && list.Contains(_nameCategory) ? list.IndexOf(_nameCategory) : 0;
        }

        private IEnumerable<NameRow> InView() => _nameAll.Where(r =>
            r.Item.Kind == _nameKind && (_nameCategory == null || r.Category == _nameCategory)
            && (_nameSearch.IsEmpty || _nameSearch.Matches(r.Family + " " + r.Type + " " + r.Category)));

        private bool _onlyFound;

        private void RefilterNames()
        {
            _nameRows.Clear();
            foreach (var r in InView()) if (!_onlyFound || r.Found) _nameRows.Add(r);
            CountNames();
        }

        private void CountNames()
        {
            int changed = _nameAll.Count(r => r.State == StageState.Modified);
            int sel = _nameGrid?.SelectedItems.Count ?? 0;
            if (_shownTab == 2) Status(Tr.F("Total number of elements found {0}", _nameRows.Count) + " · " + Tr.F("Selected {0}", sel) + " · " + Tr.F("Modified {0}", changed));
        }

        private string NameOf(NameRow r) => _byType ? r.Type : r.Family;

        private void SetName(NameRow r, string v) { if (_byType) r.Type = v; else r.Family = v; }

        private void FindAll()
        {
            var f = _nFind?.Text ?? "";
            foreach (var r in _nameAll) r.Found = NameEdits.Contains(NameOf(r), f, _matchCase);
            _onlyFound = f.Length > 0;
            RefilterNames();
            _onlyFound = false;
            _nameGrid?.SelectAll();
            Status(Tr.F("{0} names contain \u201c{1}\u201d.", _nameRows.Count, f));
        }

        private void FindNext()
        {
            var f = _nFind?.Text ?? "";
            if (f.Length == 0 || _nameGrid == null) return;
            for (int k = 1; k <= _nameRows.Count; k++)
            {
                int i = (_findAt + k) % _nameRows.Count;
                if (NameEdits.Contains(NameOf(_nameRows[i]), f, _matchCase))
                {
                    _findAt = i;
                    _nameGrid.SelectedItem = _nameRows[i];
                    _nameGrid.ScrollIntoView(_nameRows[i]);
                    return;
                }
            }
            Status(Tr.F("No name contains \u201c{0}\u201d.", f), Tone.Warn);
        }

        private void Remember(IEnumerable<NameRow> rows) => _undo.Push(rows.Select(r => (r, r.Family, r.Type)).ToList());

        private void ReplaceNames(bool all)
        {
            string f = _nFind?.Text ?? "", w = _nWith?.Text ?? "";
            if (f.Length == 0) { Status("Type what to find first.", Tone.Warn); return; }
            var rows = all ? _nameRows.ToList() : _nameGrid?.SelectedItems.OfType<NameRow>().ToList() ?? new List<NameRow>();
            rows = rows.Where(r => NameEdits.Contains(NameOf(r), f, _matchCase)).ToList();
            if (!all && rows.Count == 0) { FindNext(); return; }
            Remember(rows);
            foreach (var r in rows) SetName(r, NameEdits.Replace(NameOf(r), f, w, _matchCase));
            if (!all) FindNext();
            Status(Tr.F("{0} names changed. Apply writes them.", rows.Count));
        }

        private void Affix(bool prefix, bool all)
        {
            var text = (prefix ? _nPrefix?.Text : _nSuffix?.Text) ?? "";
            if (text.Length == 0) { Status(prefix ? "Type the prefix first." : "Type the suffix first.", Tone.Warn); return; }
            var rows = all ? _nameRows.ToList() : _nameGrid?.SelectedItems.OfType<NameRow>().ToList() ?? new List<NameRow>();
            if (rows.Count == 0) { Status("Highlight the rows first, or use All.", Tone.Warn); return; }
            Remember(rows);
            foreach (var r in rows) SetName(r, prefix ? NameEdits.PrefixOnce(NameOf(r), text) : NameEdits.SuffixOnce(NameOf(r), text));
            CountNames();
        }

        private void UndoNames()
        {
            if (_undo.Count == 0) { foreach (var r in _nameAll) r.Revert(); Status("Names are back to the model's."); return; }
            foreach (var (row, fam, type) in _undo.Pop()) { row.Family = fam; row.Type = type; }
            CountNames();
        }

        private void ApplyNames()
        {
            var changed = _nameAll.Where(r => r.State == StageState.Modified).ToList();
            if (changed.Count == 0) { Status("Nothing to apply: no name changed.", Tone.Warn); return; }
            var bad = changed.SelectMany(r => new[] { r.Family, r.Type }).Where(n => !RevitNames.IsValid(n, out _)).ToList();
            if (bad.Count > 0) { Status(Tr.F("{0} names have characters Revit refuses, such as {1}.", bad.Count, string.Join(" ", RevitNames.Forbidden.Take(6))), Tone.Warn); return; }
            var renames = new List<KeyValuePair<long, string>>();
            foreach (var g in changed.Where(r => r.Item.Kind == FamilyKind.Loadable && r.Family != r.Item.Family).GroupBy(r => r.Item.FamilyId))
                renames.Add(new KeyValuePair<long, string>(g.Key, g.First().Family));
            foreach (var r in changed.Where(r => r.Type != r.Item.Type || (r.Item.Kind != FamilyKind.Loadable && r.Family != r.Item.Family)))
                renames.Add(new KeyValuePair<long, string>(r.Item.TypeId, r.Item.Kind == FamilyKind.Loadable || r.Item.Kind == FamilyKind.System ? r.Type : r.Family));
            var res = _model.RenameFamilyNames(renames);
            _undo.Clear();
            LoadNames();
            Finish("Edit", res, "Renamed {0} families and types.");
        }

        private void ExportNames()
        {
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + " - families.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                XlsxWriter.WriteFile(dlg.FileName, w =>
                {
                    w.BeginSheet("Families", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 5, ColumnWidths = new[] { 14.0, 14, 40, 36, 24 } });
                    w.WriteRow(new List<XlsxCell> { "Family Id", "Type Id", "Family Name", "Type Name", "Category" });
                    foreach (var r in _nameRows)
                        w.WriteRow(new List<XlsxCell> { r.Item.FamilyId.ToString(CultureInfo.InvariantCulture), r.Item.TypeId.ToString(CultureInfo.InvariantCulture), r.Family, r.Type, r.Category });
                });
                Status(Tr.F("Wrote {0} rows to {1}.", _nameRows.Count, Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private void ExportIds()
        {
            var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = _model.Title + " - family ids.csv" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllLines(dlg.FileName, new[] { "Type Id,Family Id,Family Name,Type Name" }
                    .Concat(_nameRows.Select(r => string.Join(",", r.Item.TypeId, r.Item.FamilyId, Csv(r.Family), Csv(r.Type)))));
                Status(Tr.F("Wrote {0} rows to {1}.", _nameRows.Count, Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private static string Csv(string s) => s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

        private void ImportNames()
        {
            var dlg = new OpenFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var sheet = XlsxReader.ReadAllFile(dlg.FileName).FirstOrDefault();
                if (sheet == null || sheet.Rows.Count < 2) { Status("The workbook has no rows.", Tone.Warn); return; }
                var head = sheet.Rows[0].Select(c => (c ?? "").Trim()).ToList();
                int tid = head.IndexOf("Type Id"), fn = head.IndexOf("Family Name"), tn = head.IndexOf("Type Name");
                if (tid < 0) { Status("The first row needs a Type Id column: export from here, edit, then import.", Tone.Warn); return; }
                var byId = _nameAll.ToDictionary(r => r.Item.TypeId);
                Remember(_nameAll);
                int n = 0;
                foreach (var row in sheet.Rows.Skip(1))
                {
                    string Cell(int i) => i >= 0 && i < row.Length ? (row[i] ?? "").Trim() : "";
                    if (!long.TryParse(Cell(tid), out var id) || !byId.TryGetValue(id, out var r)) continue;
                    if (fn >= 0 && Cell(fn).Length > 0 && r.Item.Kind == FamilyKind.Loadable) r.Family = Cell(fn);
                    if (tn >= 0 && Cell(tn).Length > 0) r.Type = Cell(tn);
                    n++;
                }
                // A family name edited on one type row goes to all its types.
                foreach (var g in _nameAll.Where(r => r.Item.Kind == FamilyKind.Loadable).GroupBy(r => r.Item.FamilyId))
                {
                    var edited = g.FirstOrDefault(r => r.Family != r.Item.Family);
                    if (edited != null) foreach (var r in g) r.Family = edited.Family;
                }
                Status(Tr.F("{0} rows read from Excel. Apply writes the changes.", n), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not read the file: {0}", ex.Message), Tone.Bad); }
        }
    }
}
