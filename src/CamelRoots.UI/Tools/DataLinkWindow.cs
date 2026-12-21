using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;
using Grid = System.Windows.Controls.Grid;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Data Link: model parameters out to Excel and back, or edited in place.
    ///
    /// Pick categories, pick parameters, then Export (one sheet per category), Import (with a
    /// review of every change first), or Edit in the built-in grid. Every write is one undo step.
    /// </summary>
    internal sealed partial class DataLinkWindow : ToolWindow
    {
        // The open model, and the one being read: the open model or one of its links.
        private readonly IModel _host;
        private IModel _model;
        private List<LinkSource> _links = new List<LinkSource>();
        private FrameworkElement? _scopeSegments;
        private ComboBox? _sourceCombo;
        private Border? _linkBanner;
        private Button? _editHere, _import;
        private Scope _scope;
        private bool _annotation;
        private bool _perType;

        private readonly ObservableCollection<PickRow<CategoryInfo>> _categories = new ObservableCollection<PickRow<CategoryInfo>>();
        private readonly ObservableCollection<PickRow<ParamInfo>> _available = new ObservableCollection<PickRow<ParamInfo>>();
        private readonly ObservableCollection<PickRow<ParamInfo>> _selected = new ObservableCollection<PickRow<ParamInfo>>();
        private readonly Dictionary<long, List<ParamInfo>> _paramCache = new Dictionary<long, List<ParamInfo>>();
        private DataGrid? _availableGrid, _selectedGrid;
        private FrameworkElement? _main;

        public DataLinkWindow(IModel model, IntPtr owner)
            : base("Data Link", "Parameters to Excel and back", "Fam.Data", Glyphs.DataLink, owner)
        {
            MinWidth = 940;
            MinHeight = 620;
            _host = model;
            _model = model;
            _scope = model.Selection.Count > 0 ? Scope.Selection : Scope.WholeModel;

            AddTab("Model Categories", Main);
            AddTab("Annotation Categories", Main);
            AddTab("Elements", ElementsTab);
            AddTab("Schedules", SchedulesTab);
            AddTab("Spatial", SpatialTab);

            AddAction(Ui.Button("Reset Values", ResetValues, Weight.Quiet, Glyphs.Undo, "Untick everything and empty the selected parameters"), 0, 1, 2, 4);
            _editHere = Ui.Button("Preview/Edit", EditInPlace, glyph: Glyphs.Table, tip: "Open the selected parameters in a grid, edit, and write back without leaving Revit");
            _import = Ui.Button("Import…", Import, glyph: Glyphs.Folder, tip: "Read an edited workbook, review the changes, then write them");
            AddAction(_editHere, 0, 1, 2, 4);
            AddAction(_import, 0, 1, 2, 4);
            AddAction(Ui.Button("Export", Export, Weight.Primary, Glyphs.Onward, "Export the selected parameters to Excel"), 0, 1, 2, 4);
            AddAction(Ui.Button("Import…", Import, glyph: Glyphs.Folder, tip: "Read an edited workbook (exported as editable), review the changes, then write them"), 3);
            AddAction(Ui.Button("Export schedules", ExportSchedules, Weight.Primary, Glyphs.Onward), 3);
        }

        private int _tab;

        protected override void OnTabShown(int index)
        {
            _tab = index;
            if (index == 3) { ScheduleStatus(); return; }
            // The parameter lists are one panel, moved into whichever tab is open.
            HostParams(index);
            if (index == 2) { if (_elCategories.Count == 0) LoadElementCategories(); RefreshAvailable(); return; }
            if (index == 4) { if (_spaces.Count == 0) LoadSpaces(); RefreshAvailable(); return; }
            // The list holds whichever kind was loaded last; reload when the tab asks for the other.
            bool wantAnnotation = index == 1;
            if (_loadedAnnotation != wantAnnotation)
            {
                _annotation = wantAnnotation;
                LoadCategories();
                _loadedAnnotation = wantAnnotation;
            }
        }

        private bool? _loadedAnnotation;

        // The two tabs share one surface; switching reloads the category list.
        private UIElement Main()
        {
            if (_main != null) return _main;

            var scope = Widgets.ScopeRow(_scope, s => { _scope = s; LoadCategories(); });
            _scopeSegments = scope;
            var perLabel = Ui.Label("One row per");
            perLabel.Margin = new Thickness(24, 0, 8, 0);
            var per = Ui.Segments(new[] { "Element", "Type" }, 0, i => { _perType = i == 1; Status(_perType ? "One row per type: only type parameters are exported, with how many instances each type has." : ""); });
            // Each control joins exactly one row, built once.
            _links = _host.Links();
            FrameworkElement scopeRow;
            if (_links.Count > 0)
            {
                // Links are read like the open model; their values can be exported, never written.
                var names = new List<string> { ThisModel };
                names.AddRange(_links.Select(l => l.Instances > 1 ? Tr.F("{0} ({1} instances)", l.Name, l.Instances) : l.Name));
                var source = Ui.Combo(names, ThisModel, ChangeSource, 260);
                _sourceCombo = source;
                var scopeLabel = Ui.Label("Elements in");
                scopeLabel.Margin = new Thickness(24, 0, 8, 0);
                scopeRow = Widgets.Row(Ui.Label("Source"), source, scopeLabel, scope, perLabel, per);
            }
            else scopeRow = Widgets.Row(Ui.Label("Elements in"), scope, perLabel, per);
            scopeRow.Margin = new Thickness(0, 0, 0, 10);

            var cats = Widgets.TickList("Categories", _categories, RefreshAvailable, out _, "Elements", discipline: c => c.Discipline, hideUnchecked: true);

            var avail = Widgets.TickList("Available parameters", _available, null, out _availableGrid, "", showDetail: true, detailHeader: "Kind");
            NarrowKind(_availableGrid);
            _availableGrid.MouseDoubleClick += (s, e) => AddPicked();

            var sel = Widgets.TickList("Selected parameters", _selected, null, out _selectedGrid, "", showDetail: true, detailHeader: "Kind");
            NarrowKind(_selectedGrid);
            _selectedGrid.MouseDoubleClick += (s, e) => RemovePicked();

            var moves = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
            moves.Children.Add(Spaced(Ui.Button("", AddPicked, glyph: Glyphs.Right, tip: "Add the ticked parameters")));
            moves.Children.Add(Spaced(Ui.Button("", RemovePicked, glyph: Glyphs.Left, tip: "Remove the ticked parameters")));
            moves.Children.Add(Spaced(Ui.Button("", () => Move(-1), glyph: Glyphs.Up, tip: "Move the ticked parameters up")));
            moves.Children.Add(Spaced(Ui.Button("", () => Move(1), glyph: Glyphs.Down, tip: "Move the ticked parameters down")));

            var paramsGrid = Widgets.ColumnsSized(0, new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star) }, avail, moves, sel);
            var right = Widgets.Fill(paramsGrid, Widgets.KindLegend());
            DockPanel.SetDock((UIElement)((DockPanel)right).Children[0], Dock.Bottom);
            _paramPane = right;
            _hosts[0] = new ContentControl { Content = right };

            var body = Widgets.ColumnsSized(14, new[] { new GridLength(270), new GridLength(1, GridUnitType.Star) }, cats, _hosts[0]);
            // Built here, not as a field, so it is translated once the window has loaded the language.
            _linkBanner = Ui.Banner("Reading a linked model. Its values can be exported to Excel, but nothing can be written back to it: open the linked file itself to change it.", Tone.Info);
            _linkBanner.Visibility = Visibility.Collapsed;
            _linkBanner.Margin = new Thickness(0, 0, 0, 10);
            _main = Widgets.Fill(body, scopeRow, _linkBanner);
            return _main;
        }

        private static string ThisModel => Tr.T("This model");

        private void ChangeSource(string name)
        {
            var link = _links.FirstOrDefault(l => name == l.Name || name.StartsWith(l.Name + " (", StringComparison.Ordinal));
            IModel? next = link == null ? _host : _host.OpenLink(link.Id);
            if (next == null)
            {
                Status("That link is no longer loaded. Reload it in Manage Links, then try again.", Tone.Bad);
                return;
            }
            _model = next;
            if (_scopeSegments != null) _scopeSegments.IsEnabled = !_model.IsReadOnly;
            if (_editHere != null) _editHere.IsEnabled = !_model.IsReadOnly;
            if (_import != null) _import.IsEnabled = !_model.IsReadOnly;
            if (_linkBanner != null) _linkBanner.Visibility = _model.IsReadOnly ? Visibility.Visible : Visibility.Collapsed;
            LoadCategories();
            if (_model.IsReadOnly)
                Status(Tr.F("{0} is a link: its whole model is read, and its values can be exported but not written.", _model.Title));
        }

        // The Kind column needs little room; the rest goes to the parameter names.
        private static void NarrowKind(DataGrid g)
        {
            if (g.Columns.Count > 3) g.Columns[3].Width = 76;
        }

        private static UIElement Spaced(FrameworkElement e)
        {
            e.Margin = new Thickness(0, 0, 0, 6);
            return e;
        }

        private void LoadCategories()
        {
            var checkedNames = new HashSet<string>(_categories.Where(c => c.On).Select(c => c.Name));
            _categories.Clear();
            _paramCache.Clear();
            var categories = _model.Categories(_scope, includeAnnotation: _annotation)
                .Where(c => c.IsAnnotation == _annotation)
                .ToList();
            foreach (var c in categories)
            {
                var row = new PickRow<CategoryInfo>(c, c.Name, count: c.Count) { On = checkedNames.Contains(c.Name) };
                _categories.Add(row);
            }
            Status(Tr.F("{0} elements in {1} categories", categories.Sum(c => c.Count).ToString("N0", CultureInfo.CurrentCulture), _categories.Count));
            RefreshAvailable();
        }

        private void RefreshAvailable()
        {
            var picked = Picked();
            var chosenKeys = new HashSet<string>(_selected.Select(s => s.Item.Key));
            var union = new Dictionary<string, ParamInfo>();
            foreach (var c in picked)
            {
                if (!_paramCache.TryGetValue(c.Id, out var ps))
                {
                    ps = _model.Parameters(c);
                    _paramCache[c.Id] = ps;
                }
                foreach (var p in ps) if (!union.ContainsKey(p.Key)) union[p.Key] = p;
            }

            _available.Clear();
            foreach (var p in union.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
                if (!chosenKeys.Contains(p.Key))
                    _available.Add(new PickRow<ParamInfo>(p, p.Name, p.KindLabel, dot: Lists.KindBrush(p.Kind)));
        }

        private void AddPicked()
        {
            var picked = _available.Where(a => a.On).ToList();
            if (picked.Count == 0 && _availableGrid?.SelectedItem is PickRow<ParamInfo> one) picked.Add(one);
            foreach (var p in picked)
            {
                _available.Remove(p);
                _selected.Add(new PickRow<ParamInfo>(p.Item, p.Name, p.Detail, dot: p.Dot));
            }
        }

        private void RemovePicked()
        {
            var picked = _selected.Where(a => a.On).ToList();
            if (picked.Count == 0 && _selectedGrid?.SelectedItem is PickRow<ParamInfo> one) picked.Add(one);
            foreach (var p in picked) _selected.Remove(p);
            RefreshAvailable();
        }

        private void Move(int delta)
        {
            var picked = _selected.Where(a => a.On).ToList();
            if (picked.Count == 0) return;
            var order = delta < 0 ? picked : Enumerable.Reverse(picked).ToList();
            foreach (var p in order)
            {
                int i = _selected.IndexOf(p);
                int j = i + delta;
                if (j < 0 || j >= _selected.Count || _selected[j].On) continue;
                _selected.Move(i, j);
            }
        }

        // ── Schedules ──

        private readonly ObservableCollection<PickRow<ScheduleItem>> _schedules = new ObservableCollection<PickRow<ScheduleItem>>();
        private readonly DataGrid _schedulePreview = RowsGrid.Make();
        private readonly TextBlock _scheduleTitle = Ui.Text("", Ui.Small, "Faint");
        private bool _scheduleEditable;

        private UIElement SchedulesTab()
        {
            foreach (var s in _host.Schedules().OrderBy(s => s.Name, Core.Text.NaturalComparer.Instance))
                _schedules.Add(new PickRow<ScheduleItem>(s, s.Name, s.Category));
            var list = Widgets.TickList("Schedules", _schedules, ScheduleStatus, out var grid, "", showDetail: true, detailHeader: "Category");
            grid.SelectionChanged += (s, e) => { if (grid.SelectedItem is PickRow<ScheduleItem> r) PreviewSchedule(r.Item); };
            var modeLabel = Ui.Label("Export");
            var mode = Ui.Segments(new[] { "As laid out in Revit", "Editable, one row per element" }, 0, i => { _scheduleEditable = i == 1; ScheduleStatus(); });
            var modeRow = Widgets.Row(modeLabel, mode);
            modeRow.Margin = new Thickness(0, 0, 0, 8);
            var preview = Widgets.Fill(_schedulePreview, ToolWindow.ListHeader("Preview", _scheduleTitle), modeRow);
            var first = _schedules.FirstOrDefault();
            if (first != null) PreviewSchedule(first.Item);
            return Widgets.ColumnsSized(14, new[] { new GridLength(340), new GridLength(1, GridUnitType.Star) }, list, preview);
        }

        private void PreviewSchedule(ScheduleItem s)
        {
            var rows = _host.ReadSchedule(s.Id);
            RowsGrid.Fill(_schedulePreview, rows, true, 300);
            _scheduleTitle.Text = Tr.F("{0} · {1} rows", s.Name, Math.Max(0, rows.Count - 1));
        }

        private void ScheduleStatus()
        {
            int n = _schedules.Count(s => s.On);
            Status(n == 0 ? (_scheduleEditable ? "Tick the schedules to export. Each becomes a sheet of its elements and fields; edit it in Excel and import it back." : "Tick the schedules to export. Each one becomes a sheet, exactly as Revit shows it.")
                : n == 1 ? Tr.T(_scheduleEditable ? "1 schedule to export as editable sheets." : "1 schedule to export.") : Tr.F(_scheduleEditable ? "{0} schedules to export as editable sheets." : "{0} schedules to export.", n));
        }

        private void ExportSchedules()
        {
            var ticked = _schedules.Where(s => s.On).Select(s => s.Item).ToList();
            if (ticked.Count == 0) { ScheduleStatus(); return; }
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _host.Title + " - Schedules.xlsx", OverwritePrompt = true };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                if (_scheduleEditable) TableWorkbook.WriteFile(dlg.FileName, ticked.Select(s => _host.ReadScheduleTable(s.Id)).ToList());
                else ScheduleWorkbook.WriteFile(dlg.FileName, ticked.Select(s => new KeyValuePair<string, List<string?[]>>(s.Name, _host.ReadSchedule(s.Id))).ToList());
            }
            catch (IOException ex) { Status(Tr.F("Could not write the file. Is it open in Excel? {0}", ex.Message), Tone.Bad); return; }
            Status(Tr.F("Exported {0} schedules to {1}.", ticked.Count, Path.GetFileName(dlg.FileName)), Tone.Good);
            try { Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch (Exception) { }
        }

        /// <summary>One table per ticked category, with the selected parameters that category carries.</summary>
        private List<ParamTable>? BuildTables()
        {
            var cats = Picked().Where(c => c.Count > 0).ToList();
            if (cats.Count == 0) { Status(_tab == 2 ? "Tick the types to export." : _tab == 4 ? "Tick the rooms or spaces to export." : "Tick at least one category.", Tone.Warn); return null; }
            if (_selected.Count == 0) { Status("Add at least one parameter to the selected list.", Tone.Warn); return null; }

            var tables = new List<ParamTable>();
            int done = 0;
            foreach (var c in cats)
            {
                var carried = new HashSet<string>(_paramCache.TryGetValue(c.Id, out var ps) ? ps.Select(p => p.Key) : Enumerable.Empty<string>());
                var columns = _selected.Select(s => s.Item).Where(p => carried.Contains(p.Key) && (!_perType || p.OnType)).Select(p => p.ToColumn()).ToList();
                int at = done;
                if (_perType) tables.Add(_model.ReadTypes(c.Name + " types", c.Elements, columns));
                else tables.Add(_model.Read(c.Name, c.Elements, columns, f => Progress((at + f) / cats.Count)));
                done++;
            }
            Progress(-1);
            if (_model.IsReadOnly) foreach (var t in tables) t.Source = _model.Title;
            return tables;
        }

        private void Export()
        {
            var tables = BuildTables();
            if (tables == null) return;

            var title = string.IsNullOrEmpty(_model.Title) ? "Model" : _model.Title;
            var dlg = new SaveFileDialog
            {
                Filter = "Excel workbook (*.xlsx)|*.xlsx",
                FileName = title + " - Data Link.xlsx",
                OverwritePrompt = true,
            };
            if (dlg.ShowDialog(this) != true) return;

            var sw = Stopwatch.StartNew();
            try
            {
                TableWorkbook.WriteFile(dlg.FileName, tables);
            }
            catch (IOException ex)
            {
                Status(Tr.F("Could not write the file. Is it open in Excel? {0}", ex.Message), Tone.Bad);
                return;
            }
            int rows = tables.Sum(t => t.Rows.Count);
            Status(Tr.F("Exported {0} rows to {1} in {2} s", rows.ToString("N0", CultureInfo.CurrentCulture), Path.GetFileName(dlg.FileName), sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.CurrentCulture)), Tone.Good);
            try { Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch (Exception) { }
        }

        private void Import()
        {
            var dlg = new OpenFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx" };
            if (dlg.ShowDialog(this) != true) return;

            var readNotes = new List<string>();
            List<ParamTable> edited;
            try
            {
                edited = TableWorkbook.ReadFile(dlg.FileName, readNotes);
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is System.Xml.XmlException)
            {
                Status(Tr.F("Could not read the workbook: {0}", ex.Message), Tone.Bad);
                return;
            }
            if (edited.Count == 0)
            {
                Status("The workbook has no sheet with an Element Id column.", Tone.Warn);
                return;
            }

            var fromLink = edited.Select(t => t.Source).FirstOrDefault(x => x != null);
            if (fromLink != null)
            {
                Status(Tr.F("This workbook was read from the link {0}. Its element ids belong to that model, so it can't be imported here.", fromLink), Tone.Warn);
                return;
            }
            // On the model tabs Import is off while a link is the source; the Schedules tab always writes to the open model.
            var target = _model.IsReadOnly ? _host : _model;
            var current = edited.Select(target.CurrentFor).ToList();
            var set = TableDiff.Compute(current, edited);
            WriteReviewed(set, readNotes);
        }

        private void WriteReviewed(ChangeSet set, IReadOnlyList<string> readNotes)
        {
            if (!ChangeReview.Confirm(set, this, readNotes)) { Status("Nothing was written."); return; }

            var target = _model.IsReadOnly ? _host : _model;
            var result = target.Apply(set.Changes, "CamelRoots Data Link", f => Progress(f));
            Progress(-1);
            if (result.Failures.Count == 0) Status(Tr.F("Wrote {0} values.", result.Written), Tone.Good);
            else
            {
                Status(Tr.F("Wrote {0} values; {1} could not be written.", result.Written, result.Failures.Count), Tone.Warn);
                target.Report("CamelRoots Data Link", Tr.T("These values were not written:") + "\n\n" + string.Join("\n", result.Failures.Take(40)) + (result.Failures.Count > 40 ? "\n" + Tr.F("…and {0} more.", result.Failures.Count - 40) : ""));
            }
            _paramCache.Clear();
        }

        /// <summary>Edit the tables in a grid inside Revit, then write back through the same review.</summary>
        private void EditInPlace()
        {
            var tables = BuildTables();
            if (tables == null) return;

            var editor = new TableEditor(tables, this);
            if (editor.ShowDialog() != true) return;

            var edited = editor.Edited();
            var set = TableDiff.Compute(tables, edited);
            WriteReviewed(set, Array.Empty<string>());
        }
    }

    /// <summary>A spreadsheet-like editor over parameter tables. Non-editable columns are locked.</summary>
    internal sealed partial class TableEditor : ToolWindow
    {
        private readonly List<(ParamTable Table, DataTable Data)> _sheets = new List<(ParamTable, DataTable)>();

        public TableEditor(IReadOnlyList<ParamTable> tables, Window owner)
            : base("Edit parameters", "Changed cells are written when you continue", "Fam.Data", Glyphs.Table, IntPtr.Zero, 1180, 720)
        {
            Owner = owner;
            foreach (var t in tables)
            {
                var data = new DataTable(t.Name);
                for (int c = 0; c < t.Columns.Count; c++)
                {
                    var col = data.Columns.Add("c" + c.ToString(CultureInfo.InvariantCulture), typeof(string));
                    col.Caption = t.Columns[c].Name;
                    col.ReadOnly = !t.Columns[c].IsEditable;
                }
                foreach (var r in t.Rows)
                {
                    var values = new object[t.Columns.Count];
                    for (int c = 0; c < values.Length; c++) values[c] = (object?)r[c] ?? DBNull.Value;
                    data.Rows.Add(values);
                }
                data.AcceptChanges();
                foreach (DataColumn dc in data.Columns) dc.ReadOnly = !t.Columns[data.Columns.IndexOf(dc)].IsEditable;
                _sheets.Add((t, data));
                var table = t;
                AddTab(t.Name + " (" + t.Rows.Count + ")", () => Sheet(table, data));
            }

            AddAction(Ui.Button("Cancel", () => { DialogResult = false; }));
            AddAction(Ui.Button("Review changes", () => { DialogResult = true; }, Weight.Primary, Glyphs.Onward));
            Status("Green headers are instance parameters, amber are type parameters. Grey columns are locked.");
        }

        private UIElement Sheet(ParamTable t, DataTable data)
        {
            var g = Ui.Grid(readOnly: false);
            g.SelectionUnit = DataGridSelectionUnit.CellOrRowHeader;
            g.HeadersVisibility = DataGridHeadersVisibility.Column;
            g.FrozenColumnCount = Math.Min(4, t.Columns.Count);
            for (int c = 0; c < t.Columns.Count; c++)
            {
                var col = t.Columns[c];
                var dc = new DataGridTextColumn
                {
                    Header = col.Name,
                    Binding = new System.Windows.Data.Binding("[c" + c.ToString(CultureInfo.InvariantCulture) + "]"),
                    IsReadOnly = !col.IsEditable,
                    Width = DataGridLength.Auto,
                    MinWidth = 60,
                    MaxWidth = 360,
                };
                var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader), g.ColumnHeaderStyle);
                if (col.Kind == ColumnKind.Instance) header.Setters.Add(new Setter(ForegroundProperty, Skin.Of("KindInstance")));
                else if (col.Kind == ColumnKind.Type) header.Setters.Add(new Setter(ForegroundProperty, Skin.Of("KindType")));
                else if (col.Kind == ColumnKind.ReadOnly) header.Setters.Add(new Setter(ForegroundProperty, Skin.Of("KindReadOnly")));
                dc.HeaderStyle = header;
                if (!col.IsEditable)
                {
                    var cell = new Style(typeof(DataGridCell), g.CellStyle);
                    cell.Setters.Add(new Setter(ForegroundProperty, Skin.Of("Muted")));
                    dc.CellStyle = cell;
                }
                g.Columns.Add(dc);
            }
            g.ItemsSource = data.DefaultView;
            return g;
        }

        public List<ParamTable> Edited()
        {
            var result = new List<ParamTable>();
            foreach (var (t, data) in _sheets)
            {
                var copy = new ParamTable(t.Name);
                copy.Columns.AddRange(t.Columns);
                for (int r = 0; r < data.Rows.Count; r++)
                {
                    var src = data.Rows[r];
                    var values = new string?[t.Columns.Count];
                    for (int c = 0; c < values.Length; c++) values[c] = src[c] == DBNull.Value ? null : (string)src[c];
                    copy.Rows.Add(new ParamRow(t.Rows[r].ElementId, t.Rows[r].TypeId, values, r + 2));
                }
                result.Add(copy);
            }
            return result;
        }
    }
}
