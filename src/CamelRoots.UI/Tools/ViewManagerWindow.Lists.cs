using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Text;
using CamelRoots.Core.Views;
using CamelRoots.Core.Xlsx;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>The Views and View Templates staging grids.</summary>
    internal sealed partial class ViewManagerWindow
    {
        private readonly ObservableCollection<ViewStageRow> _viewRows = new ObservableCollection<ViewStageRow>();
        private readonly ObservableCollection<ViewStageRow> _templateRows = new ObservableCollection<ViewStageRow>();
        private DataGrid? _viewGrid, _templateGrid;
        private SearchQuery _viewSearch = SearchQuery.Empty, _templateSearch = SearchQuery.Empty;
        private string? _viewKind, _templateKind, _templateDiscipline;
        private HashSet<long>? _viewSet;
        private bool _hideUncheckedTemplates, _onlyUsedTemplates;

        private UIElement ViewsTab()
        {
            var batch = Widgets.MenuButton("Batch Actions", null,
                ("Duplicate", (Action)(() => DuplicateTicked(ViewDuplicate.Duplicate))),
                ("Duplicate with Detailing", () => DuplicateTicked(ViewDuplicate.WithDetailing)),
                ("Duplicate as a Dependent", () => DuplicateTicked(ViewDuplicate.AsDependent)),
                ("Delete", DeleteTicked),
                ("Undo changes on ticked", UndoTicked));
            var io = Widgets.MenuButton("Import/Export", null,
                ("Export to Excel…", (Action)ExportExcel),
                ("Import from Excel…", ImportExcel));
            var rename = Widgets.MenuButton("Rename", null,
                ("Rename ticked…", (Action)RenameTicked),
                ("Build Name…", BuildNameTicked));
            var columns = Ui.Button("Parameters", PickColumns, Weight.Secondary, Glyphs.Table, "Choose the parameter columns of the grid");
            var save = Ui.Button("Save V/S Set", SaveSet, Weight.Secondary, Glyphs.Save, "Save the ticked views as a view set Batch Export can use");
            var bar = Widgets.Toolbar(null, batch, io, rename, columns, save);

            var kinds = Filter("View type", _all.Where(r => !r.View.IsTemplate).Select(r => r.Kind), "All view types", k => { _viewKind = k; Refilter(); });
            var setNames = new List<string> { Tr.T("All views") };
            setNames.AddRange(_sets.Select(s => s.Key));
            var sets = Ui.Combo(setNames, setNames[0], v => { var hit = _sets.FirstOrDefault(s => s.Key == v); _viewSet = hit.Key == null ? null : new HashSet<long>(hit.Value); Refilter(); }, 200);
            System.Windows.Automation.AutomationProperties.SetName(sets, "Filter by V/S Set");
            var clear = Ui.Button("Clear all modifications", ClearModifications, Weight.Secondary, Glyphs.Undo);
            var search = Ui.Search(q => { _viewSearch = SearchQuery.Parse(q); Refilter(); }, "Search views");
            var bar2 = Widgets.Toolbar(search, kinds, Widgets.Row(Ui.Label("V/S Set"), sets), clear);

            _viewGrid = Ui.Grid(readOnly: false);
            _viewGrid.ItemsSource = _viewRows;
            _viewGrid.SelectionMode = DataGridSelectionMode.Extended;
            BuildViewColumns();
            _viewGrid.BeginningEdit += (s, e) => { if (e.Row.Item is ViewStageRow r && r.View.MarkedForDelete) e.Cancel = true; };
            _viewGrid.MouseDoubleClick += (s, e) => { if (e.OriginalSource is FrameworkElement fe && fe.DataContext is ViewStageRow && _viewGrid.CurrentColumn?.IsReadOnly == true) Open(); };
            _viewGrid.ContextMenu = RowMenu(false);
            Refilter();
            return Widgets.Fill(_viewGrid, bar, bar2);
        }

        private ContextMenu RowMenu(bool templates)
        {
            var m = new ContextMenu();
            void Item(string caption, Action run)
            {
                var i = new MenuItem { Header = Tr.T(caption) };
                i.Click += (s, e) => { TickHighlighted(templates); run(); };
                m.Items.Add(i);
            }
            if (!templates) m.Items.Add(new MenuItem { Header = Tr.T("Open view") });
            if (!templates) ((MenuItem)m.Items[0]).Click += (s, e) => Open();
            Item("Duplicate", () => DuplicateTicked(ViewDuplicate.Duplicate));
            if (!templates)
            {
                Item("Duplicate with Detailing", () => DuplicateTicked(ViewDuplicate.WithDetailing));
                Item("Duplicate as a Dependent", () => DuplicateTicked(ViewDuplicate.AsDependent));
            }
            Item("Delete", DeleteTicked);
            Item("Undo changes", UndoTicked);
            return m;
        }

        private void TickHighlighted(bool templates)
        {
            var grid = templates ? _templateGrid : _viewGrid;
            var hi = grid?.SelectedItems.OfType<ViewStageRow>().ToList() ?? new List<ViewStageRow>();
            if (hi.Count == 0) return;
            foreach (var r in Scope) r.On = hi.Contains(r);
        }

        private void BuildViewColumns()
        {
            if (_viewGrid == null) return;
            _viewGrid.Columns.Clear();
            _viewGrid.Columns.Add(Ui.CheckColumn("On"));
            _viewGrid.Columns.Add(Widgets.StateColumn());
            _viewGrid.Columns.Add(ReadOnly("View Type", nameof(ViewStageRow.Kind), 130));
            var name = Ui.Column("View Name", nameof(ViewStageRow.Name), 1, star: true);
            name.MinWidth = 220;
            _viewGrid.Columns.Add(name);
            _viewGrid.Columns.Add(ReadOnly("View Template", nameof(ViewStageRow.Template), 160));
            _viewGrid.Columns.Add(ReadOnly("Copy", nameof(ViewStageRow.Mode), 110));
            foreach (var p in _columns)
            {
                var c = Ui.Column(p, "[" + p + "]", 150);
                ((Binding)c.Binding).UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
                c.SortMemberPath = "[" + p + "]";
                _viewGrid.Columns.Add(c);
            }
        }

        private void SetColumns(IEnumerable<string> names)
        {
            _columns.Clear();
            _columns.AddRange(names.Where(n => _paramNames.Contains(n)));
            BuildViewColumns();
        }

        private void PickColumns()
        {
            var rows = new ObservableCollection<PickRow<string>>(_paramNames.Select(n => new PickRow<string>(n, n) { On = _columns.Contains(n) }));
            var list = Widgets.TickList("View parameters", rows, null, out _, "");
            list.Height = 380;
            var w = SmallWindow(420);
            var ok = Ui.Button("Show columns", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.T("Parameter columns"), Ui.Body, "Text", FontWeights.SemiBold), list, ok);
            if (w.ShowDialog() != true) return;
            SetColumns(rows.Where(r => r.On).Select(r => r.Item));
        }

        private UIElement TemplatesTab()
        {
            var batch = Widgets.MenuButton("Batch Actions", null,
                ("Duplicate View Templates", (Action)(() => DuplicateTicked(ViewDuplicate.Duplicate))),
                ("Delete View Templates", DeleteTicked),
                ("Undo changes on ticked", UndoTicked));
            var rename = Widgets.MenuButton("Rename", null,
                ("Rename ticked…", (Action)RenameTicked),
                ("Build Name…", BuildNameTicked));
            var hide = Ui.Check("Hide unchecked", false, v => { _hideUncheckedTemplates = v; Refilter(); });
            var used = Ui.Check("Has associated views", false, v => { _onlyUsedTemplates = v; Refilter(); });
            hide.VerticalAlignment = used.VerticalAlignment = VerticalAlignment.Center;
            var clear = Ui.Button("Clear all modifications", ClearModifications, Weight.Secondary, Glyphs.Undo);
            var bar = Widgets.Toolbar(null, batch, rename, hide, used, clear);
            var templates = _all.Where(r => r.View.IsTemplate).ToList();
            var disc = Filter("Discipline", templates.Select(r => r.Discipline), "All disciplines", d => { _templateDiscipline = d; Refilter(); });
            var kinds = Filter("View type", templates.Select(r => r.Kind), "All view types", k => { _templateKind = k; Refilter(); });
            var search = Ui.Search(q => { _templateSearch = SearchQuery.Parse(q); Refilter(); }, "Search view templates");
            var bar2 = Widgets.Toolbar(search, disc, kinds);

            _templateGrid = Ui.Grid(readOnly: false);
            _templateGrid.ItemsSource = _templateRows;
            _templateGrid.SelectionMode = DataGridSelectionMode.Extended;
            _templateGrid.Columns.Add(Ui.CheckColumn("On"));
            _templateGrid.Columns.Add(Widgets.StateColumn());
            var name = Ui.Column("View Template", nameof(ViewStageRow.Name), 1, star: true);
            name.MinWidth = 240;
            _templateGrid.Columns.Add(name);
            _templateGrid.Columns.Add(ReadOnly("View Type", nameof(ViewStageRow.Kind), 150));
            _templateGrid.Columns.Add(ReadOnly("Discipline", nameof(ViewStageRow.Discipline), 150));
            _templateGrid.Columns.Add(ReadOnly("Associated Views", nameof(ViewStageRow.Associated), 150));
            _templateGrid.BeginningEdit += (s, e) => { if (e.Row.Item is ViewStageRow r && r.View.MarkedForDelete) e.Cancel = true; };
            _templateGrid.ContextMenu = RowMenu(true);
            Refilter();
            return Widgets.Fill(_templateGrid, bar, bar2);
        }

        private void Refilter()
        {
            _viewRows.Clear();
            foreach (var r in _all.Where(r => !r.View.IsTemplate))
            {
                if (_viewKind != null && r.Kind != _viewKind) continue;
                if (_viewSet != null && r.View.Id > 0 && !_viewSet.Contains(r.View.Id)) continue;
                if (!_viewSearch.IsEmpty && !_viewSearch.Matches(r.Name + " " + r.Kind + " " + r.Template + " " + string.Join(" ", _columns.Select(c => r[c])))) continue;
                _viewRows.Add(r);
            }
            _templateRows.Clear();
            foreach (var r in _all.Where(r => r.View.IsTemplate))
            {
                if (_templateKind != null && r.Kind != _templateKind) continue;
                if (_templateDiscipline != null && r.Discipline != _templateDiscipline) continue;
                if (_hideUncheckedTemplates && !r.On) continue;
                if (_onlyUsedTemplates && r.Record.Associated == 0) continue;
                if (!_templateSearch.IsEmpty && !_templateSearch.Matches(r.Name + " " + r.Kind)) continue;
                _templateRows.Add(r);
            }
            RefilterRanges();
        }

        // ── Excel and sets ───────────────────────────────────────────────────

        private const string IdColumn = "Element Id";

        private void ExportExcel()
        {
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + " - views.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            var head = new List<string> { IdColumn, "View Type", StagedView.NameKey };
            head.AddRange(_columns);
            var rows = _viewRows.Where(r => r.View.Id > 0 && !r.View.MarkedForDelete).ToList();
            try
            {
                XlsxWriter.WriteFile(dlg.FileName, w =>
                {
                    var widths = new List<double> { 12, 18, 40 };
                    widths.AddRange(_columns.Select(_ => 20.0));
                    w.BeginSheet("Views", new SheetOptions { FreezeRows = 1, AutoFilterColumns = head.Count, ColumnWidths = widths.ToArray() });
                    w.WriteRow(head.Select(c => (XlsxCell)c).ToList());
                    foreach (var r in rows)
                    {
                        var cells = new List<XlsxCell> { r.View.Id.ToString(CultureInfo.InvariantCulture), r.Kind, r.Name };
                        cells.AddRange(_columns.Select(c => (XlsxCell)r[c]));
                        w.WriteRow(cells);
                    }
                });
                Status(Tr.F("Wrote {0} rows to {1}.", rows.Count, System.IO.Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        /// <summary>Stages the names and values of a workbook written by Export, matched by Element Id.</summary>
        private void ImportExcel()
        {
            var dlg = new OpenFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            XlsxSheetData? sheet;
            try { sheet = XlsxReader.ReadAllFile(dlg.FileName).FirstOrDefault(); }
            catch (Exception ex) { Status(Tr.F("Could not read the file: {0}", ex.Message), Tone.Bad); return; }
            if (sheet == null || sheet.Rows.Count < 2) { Status("The workbook has no rows.", Tone.Warn); return; }
            var head = sheet.Rows[0].Select(h => (h ?? "").Trim()).ToList();
            int cId = head.FindIndex(h => string.Equals(h, IdColumn, StringComparison.OrdinalIgnoreCase));
            if (cId < 0) { Status("The first row needs an Element Id column: export from here, edit, then import.", Tone.Warn); return; }
            var byId = _all.Where(r => r.View.Id > 0).ToDictionary(r => r.View.Id);
            int changed = 0, missing = 0;
            for (int i = 1; i < sheet.Rows.Count; i++)
            {
                var row = sheet.Rows[i];
                string Cell(int c) => c >= 0 && c < row.Length ? (row[c] ?? "").Trim() : "";
                if (!long.TryParse(Cell(cId), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || !byId.TryGetValue(id, out var r)) { missing++; continue; }
                var before = r.State;
                for (int c = 0; c < head.Count; c++)
                {
                    if (c == cId || head[c].Length == 0 || head[c] == "View Type") continue;
                    if (head[c] != StagedView.NameKey && !_paramNames.Contains(head[c])) continue;
                    r.View.Values[head[c]] = Cell(c);
                }
                r.Changed();
                if (r.State != before || r.State == StageState.Modified) changed++;
            }
            Status(Tr.F("{0} views changed from Excel.", changed) + (missing > 0 ? " " + Tr.F("{0} rows matched no view.", missing) : ""), missing > 0 ? Tone.Warn : Tone.Good);
        }

        private void SaveSet()
        {
            var ids = Ticked.Where(r => r.View.Id > 0).Select(r => r.View.Id).ToList();
            if (ids.Count == 0) { Status("Tick views already in the model to save them as a set.", Tone.Warn); return; }
            var name = Ask("Name the view set", "Views " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            if (string.IsNullOrWhiteSpace(name)) return;
            var r = _model.SavePrintSet(name!.Trim(), ids);
            _sets = _model.PrintSets();
            Status(r.Failures.Count == 0 ? Tr.F("Saved {0} views as {1}.", ids.Count, name) : r.Failures[0], r.Failures.Count == 0 ? Tone.Good : Tone.Bad);
        }
    }
}
