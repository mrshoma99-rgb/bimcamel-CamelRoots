using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Tables;
using CamelRoots.Core.Text;
using CamelRoots.Core.Xlsx;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Table Import: Excel regions, CSV files, PDF pages and images become legend, drafting or
    /// schedule views, linked to their files. One grid lists every imported table and the files
    /// staged for import; Apply writes them all, and a changed file shows up as out of date until
    /// it is synced.
    /// </summary>
    internal sealed partial class TableImportWindow : ToolWindow
    {
        internal const string UsedRange = "<Used Range>";
        internal const string PrintArea = "<Print Area>";
        private static readonly string[] Dpis = { "72", "150", "300", "600" };
        private static readonly string[] TableViews = { "Legend View", "Drafting View", "Schedule View" };
        private static readonly string[] ImageViews = { "Legend View", "Drafting View" };

        private readonly IModel _model;
        private readonly ObservableCollection<TableRow> _rows = new ObservableCollection<TableRow>();
        private readonly DataGrid _grid = Ui.Grid(false);
        private readonly TextBlock _counts = Ui.Text("", Ui.Small, "Muted");
        private readonly Dictionary<string, (long Ticks, StyledWorkbook Book)> _books = new Dictionary<string, (long, StyledWorkbook)>(StringComparer.OrdinalIgnoreCase);
        private readonly List<KeyValuePair<string, long>> _textTypes;
        private readonly List<KeyScheduleInfo> _keySchedules;
        private readonly string _folder;
        private string _query = "";
        /// <summary>The settings dialog's choices last for the Revit session, and the open-time sync uses them.</summary>
        internal static TableSettings SharedSettings { get; } = new TableSettings();
        internal TableSettings Settings => SharedSettings;

        public TableImportWindow(IModel model, IntPtr owner)
            : base("Table Import", "Excel, CSV, PDF and images as linked Revit views", "Fam.Views", Glyphs.TableImport, owner, 1440, 700)
        {
            _model = model;
            _textTypes = model.TextTypes();
            _keySchedules = model.KeySchedules();
            _folder = model.ModelFolder();
            if (_textTypes.Count > 0 && !_textTypes.Any(t => t.Value == Settings.PlainTextType)) Settings.PlainTextType = _textTypes[0].Value;
            foreach (var t in model.ImportedTables()) _rows.Add(TableRow.Existing(t, Resolve(t.Link.Path)));
            SetBody(Build());
            AddAction(Ui.Button("Apply", Apply, Weight.Primary, Glyphs.Tick, "Create the new tables and update the changed ones"));
            foreach (var r in _rows)
            {
                LoadSheets(r);
                if (r.Link.Source == TableSource.Pdf && File.Exists(r.FullPath)) r.PageCount = PdfInfo.PageCount(r.FullPath);
            }
            Recount();
        }

        // ── Layout ───────────────────────────────────────────────────────────

        private UIElement Build()
        {
            var add = Ui.Button("Add Tables", Browse, Weight.Primary, Glyphs.Add, "Choose Excel, CSV, PDF or image files");
            var batch = Widgets.MenuButton("Batch Actions", Glyphs.Menu,
                ("Update Views", (Action)UpdateTicked),
                ("Duplicate Views", DuplicateTicked),
                ("Absolute/Relative Path", TogglePaths),
                ("Reload From…", ReloadFrom),
                ("Open Files", () => OpenTicked(false)),
                ("Open Folders", () => OpenTicked(true)),
                ("Fill Key Schedule…", FillKeySchedule),
                ("Delete Views", DeleteTicked),
                ("Unlink View", UnlinkTicked));
            var sync = Ui.Button("", Sync, glyph: Glyphs.Sync, tip: "Check every file for changes");
            var settings = Ui.Button("", OpenSettings, glyph: Glyphs.Sliders, tip: "Formatting, black and white, line and text styles");
            var search = Ui.Search(q => { _query = q; Refilter(); }, "Search");
            var bar = Widgets.Toolbar(search, add, batch, sync, settings);

            _grid.ItemsSource = _rows;
            _grid.SelectionMode = DataGridSelectionMode.Extended;
            _grid.CanUserAddRows = false;
            _grid.Columns.Add(Ui.CheckColumn(nameof(TableRow.On)));
            _grid.Columns.Add(Widgets.StateColumn());
            _grid.Columns.Add(TextCol("Source", nameof(TableRow.SourceText), 78));
            _grid.Columns.Add(TextCol("Type", nameof(TableRow.TypeText), 70));
            var name = Ui.Column("View Name", nameof(TableRow.Name), 170);
            name.IsReadOnly = false;
            _grid.Columns.Add(name);
            var dpi = Combo(nameof(TableRow.DpiChoices), null, null);
            dpi.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, new Binding(nameof(TableRow.DpiIndex)) { Mode = BindingMode.TwoWay });
            dpi.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(TableRow.ImageVisible)));
            _grid.Columns.Add(new DataGridTemplateColumn { Header = Tr.T("DPI"), Width = 96, CellTemplate = new DataTemplate { VisualTree = dpi }, SortMemberPath = nameof(TableRow.Dpi) });
            _grid.Columns.Add(CheckCol("Auto Sync", nameof(TableRow.AutoSync), null));
            _grid.Columns.Add(CheckCol("Black and White", nameof(TableRow.BlackWhite), nameof(TableRow.IsTable)));
            _grid.Columns.Add(TextCol("Last Modified", nameof(TableRow.Modified), 150));
            _grid.Columns.Add(RegionCol());
            _grid.Columns.Add(ComboCol("View Type", nameof(TableRow.ViewChoices), nameof(TableRow.ViewText), 140, nameof(TableRow.ViewTypeOpen)));
            var scale = Ui.Column("View Scale", nameof(TableRow.ScaleText), 96);
            scale.IsReadOnly = false;
            _grid.Columns.Add(scale);
            _grid.Columns.Add(PathCol());
            _grid.AllowDrop = true;
            _grid.Drop += OnDrop;
            _grid.DragOver += (s, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };

            var drop = new TextBlock { FontSize = Ui.Small, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            drop.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
            drop.Inlines.Add(new System.Windows.Documents.Run("↑ " + Tr.T("Drop your files here or") + " "));
            var link = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Tr.T("click here to browse")));
            link.Click += (s, e) => Browse();
            link.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Accent");
            drop.Inlines.Add(link);
            var foot = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            foot.Children.Add(_counts);
            foot.Children.Add(drop);
            return Widgets.Fill(_grid, bar).WithBottom(foot);
        }

        private static DataGridTextColumn TextCol(string header, string binding, double width)
        {
            var c = Ui.Column(header, binding, width);
            c.IsReadOnly = true;
            return c;
        }

        private static FrameworkElementFactory Combo(string items, string? selected, string? enabled)
        {
            var f = new FrameworkElementFactory(typeof(ComboBox));
            f.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(items));
            if (selected != null) f.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(selected) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            if (enabled != null) f.SetBinding(UIElement.IsEnabledProperty, new Binding(enabled));
            f.SetValue(Control.FontSizeProperty, Ui.Small);
            f.SetValue(FrameworkElement.HeightProperty, 24.0);
            f.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
            f.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            f.SetValue(Control.PaddingProperty, new Thickness(5, 0, 4, 0));
            f.SetValue(Control.TemplateProperty, Ui.PickTemplate());
            f.SetResourceReference(Control.BackgroundProperty, "Field");
            f.SetResourceReference(Control.BorderBrushProperty, "FieldBd");
            f.SetResourceReference(Control.ForegroundProperty, "Text");
            return f;
        }

        private static DataGridTemplateColumn ComboCol(string header, string items, string selected, double width, string? enabled, string? visible = null)
        {
            var f = Combo(items, selected, enabled);
            if (visible != null) f.SetBinding(UIElement.VisibilityProperty, new Binding(visible));
            return new DataGridTemplateColumn { Header = Tr.T(header), Width = width, CellTemplate = new DataTemplate { VisualTree = f }, SortMemberPath = selected };
        }

        private static DataGridTemplateColumn CheckCol(string header, string binding, string? enabled)
        {
            var f = new FrameworkElementFactory(typeof(CheckBox));
            f.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(binding) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            if (enabled != null) f.SetBinding(UIElement.IsEnabledProperty, new Binding(enabled));
            f.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            f.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            return new DataGridTemplateColumn { Header = Tr.T(header), Width = header.Length > 10 ? 136 : 96, CellTemplate = new DataTemplate { VisualTree = f }, SortMemberPath = binding };
        }

        /// <summary>Sheet and region for a workbook; the page list for a PDF.</summary>
        private static DataGridTemplateColumn RegionCol()
        {
            var grid = new FrameworkElementFactory(typeof(Grid));
            var c0 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c0.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            var c1 = new FrameworkElementFactory(typeof(ColumnDefinition));
            c1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
            grid.AppendChild(c0);
            grid.AppendChild(c1);

            var sheet = Combo(nameof(TableRow.Sheets), nameof(TableRow.Sheet), nameof(TableRow.IsExcel));
            sheet.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(TableRow.SheetVisible)));
            grid.AppendChild(sheet);
            var region = Combo(nameof(TableRow.Regions), nameof(TableRow.Region), nameof(TableRow.IsExcel));
            region.SetValue(FrameworkElement.ToolTipProperty, Tr.T("The used range, the print area or a named range of the sheet"));
            region.SetValue(Grid.ColumnProperty, 1);
            region.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(TableRow.ExcelVisible)));
            grid.AppendChild(region);

            var pages = new FrameworkElementFactory(typeof(TextBox));
            pages.SetValue(Grid.ColumnProperty, 1);
            pages.SetBinding(TextBox.TextProperty, new Binding(nameof(TableRow.Pages)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            pages.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(TableRow.PdfVisible)));
            pages.SetValue(FrameworkElement.ToolTipProperty, Tr.T("Pages to place, such as 1, 3, 5-7. Empty places every page."));
            pages.SetValue(Control.FontSizeProperty, Ui.Small);
            pages.SetValue(FrameworkElement.HeightProperty, 24.0);
            pages.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
            pages.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            pages.SetResourceReference(Control.BackgroundProperty, "Field");
            pages.SetResourceReference(Control.ForegroundProperty, "Text");
            pages.SetResourceReference(Control.BorderBrushProperty, "Bd");
            grid.AppendChild(pages);

            var whole = new FrameworkElementFactory(typeof(TextBlock));
            whole.SetValue(Grid.ColumnProperty, 0);
            whole.SetBinding(TextBlock.TextProperty, new Binding(nameof(TableRow.PageNote)));
            whole.SetBinding(UIElement.VisibilityProperty, new Binding(nameof(TableRow.PdfVisible)));
            whole.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            whole.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 4, 0));
            whole.SetValue(TextBlock.FontSizeProperty, Ui.Small);
            whole.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            grid.AppendChild(whole);
            return new DataGridTemplateColumn { Header = Tr.T("Region / Page Selection"), Width = 270, CellTemplate = new DataTemplate { VisualTree = grid }, SortMemberPath = nameof(TableRow.Sheet) };
        }

        private DataGridTemplateColumn PathCol()
        {
            var dock = new FrameworkElementFactory(typeof(DockPanel));
            var b = new FrameworkElementFactory(typeof(Button));
            b.SetValue(ContentControl.ContentProperty, "…");
            b.SetValue(DockPanel.DockProperty, Dock.Right);
            b.SetValue(FrameworkElement.ToolTipProperty, Tr.T("Choose another file"));
            b.SetValue(Control.PaddingProperty, new Thickness(6, 0, 6, 0));
            b.SetValue(FrameworkElement.MarginProperty, new Thickness(2));
            b.SetResourceReference(Control.BackgroundProperty, "BtnBg");
            b.SetResourceReference(Control.BorderBrushProperty, "BtnBd");
            b.SetResourceReference(Control.ForegroundProperty, "Text");
            b.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                if (s is FrameworkElement fe && fe.DataContext is TableRow r) Relink(new[] { r });
            }));
            dock.AppendChild(b);
            var t = new FrameworkElementFactory(typeof(TextBlock));
            t.SetBinding(TextBlock.TextProperty, new Binding(nameof(TableRow.PathText)));
            t.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(TableRow.FullPath)));
            t.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            t.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            t.SetValue(FrameworkElement.MarginProperty, new Thickness(4, 0, 2, 0));
            t.SetValue(TextBlock.FontSizeProperty, Ui.Small);
            dock.AppendChild(t);
            return new DataGridTemplateColumn { Header = Tr.T("File Path"), Width = 280, CellTemplate = new DataTemplate { VisualTree = dock }, SortMemberPath = nameof(TableRow.PathText) };
        }

        // ── Adding files ─────────────────────────────────────────────────────

        private const string FileFilter = "Tables and images|*.xlsx;*.xlsm;*.csv;*.txt;*.pdf;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff|Excel workbook|*.xlsx;*.xlsm|CSV|*.csv;*.txt|PDF|*.pdf|Image|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff";

        private void Browse()
        {
            var dlg = new OpenFileDialog { Filter = FileFilter, Multiselect = true };
            if (dlg.ShowDialog(this) != true) return;
            AddFiles(dlg.FileNames);
        }

        private void OnDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
        }

        /// <summary>Stage files: a workbook adds one row per worksheet, as the worksheet dialog would.</summary>
        internal void AddFiles(IEnumerable<string> paths)
        {
            int added = 0;
            var skipped = new List<string>();
            foreach (var path in paths)
            {
                TableSource source;
                try { source = TableLink.SourceOf(path); }
                catch (ArgumentException) { skipped.Add(Path.GetFileName(path)); continue; }
                if (source == TableSource.Excel)
                {
                    var book = Book(path);
                    if (book == null) { skipped.Add(Path.GetFileName(path)); continue; }
                    var picked = PickSheets(path, book);
                    if (picked == null) continue;
                    foreach (var (sheet, region) in picked)
                    {
                        var row = TableRow.New(path, source, Settings, Ticks(path));
                        row.Link.Sheet = sheet;
                        row.Name = sheet;
                        LoadSheets(row, region);
                        _rows.Add(row);
                        added++;
                    }
                }
                else
                {
                    var row = TableRow.New(path, source, Settings, Ticks(path));
                    if (source == TableSource.Pdf) row.PageCount = PdfInfo.PageCount(path);
                    _rows.Add(row);
                    added++;
                }
            }
            Recount();
            if (skipped.Count > 0) Status(Tr.F("Could not add: {0}.", string.Join(", ", skipped)), Tone.Warn);
            else if (added > 0) Status(Tr.F("{0} tables staged. Apply creates them.", added));
        }

        /// <summary>Which worksheets to add, and the region of each. Null when cancelled.</summary>
        private List<(string Sheet, string Region)>? PickSheets(string path, StyledWorkbook book)
        {
            if (book.Sheets.Count == 1 && book.Sheets[0].PrintArea == null && book.NamesOn(book.Sheets[0].Name).Count == 0)
                return new List<(string, string)> { (book.Sheets[0].Name, UsedRange) };
            if (Demoing) return book.Sheets.Select(s => (s.Name, UsedRange)).ToList();
            var w = SmallWindow(560);
            var rows = book.Sheets.Select(s => new SheetPick(s.Name, RegionsOf(book, s))).ToList();
            var grid = Ui.Grid(false);
            grid.ItemsSource = rows;
            grid.Height = Math.Min(320, 40 + 32 * rows.Count);
            grid.Columns.Add(Ui.CheckColumn(nameof(SheetPick.On)));
            grid.Columns.Add(TextCol("Worksheet", nameof(SheetPick.Name), 200));
            grid.Columns.Add(new DataGridTemplateColumn { Header = Tr.T("Region"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), CellTemplate = new DataTemplate { VisualTree = Combo(nameof(SheetPick.Regions), nameof(SheetPick.Region), null) } });
            var ok = Ui.Button("Add", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var head = Widgets.Stack(Ui.Text(Path.GetFileName(path), Ui.Body, "Text", FontWeights.SemiBold), Ui.Muted("Tick the worksheets to import. A named range or the print area imports just that part of the sheet."));
            w.Content = SmallBody(w, head, grid, ok);
            grid.Margin = new Thickness(0, 10, 0, 0);
            if (w.ShowDialog() != true) return null;
            return rows.Where(r => r.On).Select(r => (r.Name, r.Region)).ToList();
        }

        internal bool Demoing { get; set; }

        internal void DemoSync() => Sync();

        private static List<string> RegionsOf(StyledWorkbook book, StyledSheet sheet)
        {
            var list = new List<string> { UsedRange };
            if (sheet.PrintArea != null) list.Add(PrintArea);
            list.AddRange(book.NamesOn(sheet.Name));
            return list;
        }

        private StyledWorkbook? Book(string path)
        {
            long ticks = Ticks(path);
            if (_books.TryGetValue(path, out var hit) && hit.Ticks == ticks) return hit.Book;
            try
            {
                var book = XlsxStyledReader.ReadFile(path);
                _books[path] = (ticks, book);
                return book;
            }
            catch (Exception ex)
            {
                Status(Tr.F("Could not read {0}: {1}", Path.GetFileName(path), ex.Message), Tone.Bad);
                return null;
            }
        }

        /// <summary>Studio: a workbook held in memory under a made-up path.</summary>
        internal void UseBook(string path, StyledWorkbook book, long ticks) => _books[path] = (ticks, book);

        internal Func<string, long>? TicksOverride { get; set; }

        private long Ticks(string path)
        {
            if (TicksOverride != null) return TicksOverride(path);
            try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }

        private void LoadSheets(TableRow row, string? region = null)
        {
            if (!row.IsExcel) return;
            var book = Book(row.FullPath);
            if (book == null) { row.SetSheets(new List<string> { row.Link.Sheet }, new List<string> { UsedRange }); return; }
            var names = book.Sheets.Select(s => s.Name).ToList();
            if (!names.Contains(row.Link.Sheet) && names.Count > 0 && row.Link.ViewId < 0) row.Link.Sheet = names[0];
            row.RegionsFor = s => { var sh = book.Sheet(s); return sh == null ? new List<string> { UsedRange } : RegionsOf(book, sh); };
            row.SetSheets(names, null);
            if (region != null) row.Region = region;
        }

        private string Resolve(string path) => string.IsNullOrEmpty(_folder) ? path : TableLink.Resolve(path, _folder);

        // ── Counts and filter ────────────────────────────────────────────────

        private void Recount()
        {
            int legends = _rows.Count(r => r.Link.View == TableViewKind.Legend);
            int schedules = _rows.Count(r => r.Link.View == TableViewKind.Schedule);
            int drafting = _rows.Count(r => r.Link.View == TableViewKind.Drafting);
            int staging = _rows.Count(r => r.State != StageState.Unchanged && r.State != StageState.Missing);
            _counts.Text = Tr.F("Total {0} | Legends {1} | Schedules {2} | Drafting {3} | Staging {4}", _rows.Count, legends, schedules, drafting, staging);
            foreach (var r in _rows) r.Changed = Recount;
        }

        private void Refilter()
        {
            var q = SearchQuery.Parse(_query);
            var view = CollectionViewSource.GetDefaultView(_rows);
            view.Filter = o => o is TableRow r && q.Matches(new string?[] { r.Name, r.SourceText, r.TypeText, r.Sheet, r.Region, r.ViewText, r.PathText });
        }

        private List<TableRow> Ticked()
        {
            var on = _rows.Where(r => r.On).ToList();
            if (on.Count == 0) on = _grid.SelectedItems.OfType<TableRow>().ToList();
            return on;
        }

        // ── Batch actions ────────────────────────────────────────────────────

        private void Sync()
        {
            int changed = 0;
            foreach (var r in _rows)
            {
                if (r.Link.ViewId < 0) continue;
                bool exists = TicksOverride != null || File.Exists(r.FullPath);
                var s = r.Link.StateFor(exists, Ticks(r.FullPath));
                r.State = s == LinkState.Missing ? StageState.Missing : s == LinkState.FileChanged ? StageState.Outdated : r.Edited ? StageState.Modified : StageState.Unchanged;
                r.Modified = TableRow.Stamp(Ticks(r.FullPath));
                if (s == LinkState.FileChanged) changed++;
                LoadSheets(r);
            }
            Recount();
            Status(changed == 0 ? "Every linked table is up to date." : Tr.F("{0} files changed. Apply updates their views.", changed), changed == 0 ? Tone.Good : Tone.Warn);
        }

        private void UpdateTicked()
        {
            var on = Ticked().Where(r => r.Link.ViewId >= 0 && r.State != StageState.Missing).ToList();
            if (on.Count == 0) { Status("Tick imported tables to update.", Tone.Warn); return; }
            foreach (var r in on) r.State = StageState.Outdated;
            Recount();
            Status(Tr.F("{0} views will be updated on Apply.", on.Count));
        }

        private void DuplicateTicked()
        {
            var ids = Ticked().Where(r => r.Link.ViewId >= 0).Select(r => r.Link.ViewId).ToList();
            if (ids.Count == 0) { Status("Tick imported tables to duplicate.", Tone.Warn); return; }
            var r = _model.DuplicateTableViews(ids);
            Reload();
            Report(r, "Duplicated {0} views.");
        }

        private void TogglePaths()
        {
            var on = Ticked();
            if (on.Count == 0) { Status("Tick tables to change.", Tone.Warn); return; }
            if (string.IsNullOrEmpty(_folder)) { Status("Save the project first: a relative path starts from its folder.", Tone.Warn); return; }
            bool toRelative = on.Any(r => !r.Link.Relative);
            foreach (var r in on) r.SetRelative(toRelative, _folder);
            Status(toRelative ? Tr.F("{0} paths are now relative to the project folder.", on.Count) : Tr.F("{0} paths are now absolute.", on.Count));
        }

        private void ReloadFrom() => Relink(Ticked());

        private void Relink(IReadOnlyList<TableRow> rows)
        {
            if (rows.Count == 0) { Status("Tick tables to relink.", Tone.Warn); return; }
            var dlg = new OpenFileDialog { Filter = FileFilter };
            if (dlg.ShowDialog(this) != true) return;
            TableSource source;
            try { source = TableLink.SourceOf(dlg.FileName); }
            catch (ArgumentException) { Status("That kind of file cannot be imported.", Tone.Warn); return; }
            foreach (var r in rows)
            {
                if ((r.IsImage) != (source == TableSource.Pdf || source == TableSource.Image)) continue;
                r.Relink(dlg.FileName, source, _folder, Ticks(dlg.FileName));
                if (source == TableSource.Pdf) r.PageCount = PdfInfo.PageCount(dlg.FileName);
                LoadSheets(r);
            }
            Recount();
        }

        private void OpenTicked(bool folders)
        {
            var paths = Ticked().Select(r => folders ? Path.GetDirectoryName(r.FullPath) : r.FullPath).Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (paths.Count == 0) { Status("Tick tables first.", Tone.Warn); return; }
            foreach (var p in paths)
            {
                try { Process.Start(new ProcessStartInfo(p!) { UseShellExecute = true }); }
                catch (Exception ex) { Status(Tr.F("Could not open {0}: {1}", p!, ex.Message), Tone.Bad); }
            }
        }

        private void DeleteTicked()
        {
            var on = Ticked();
            if (on.Count == 0) { Status("Tick tables to delete.", Tone.Warn); return; }
            foreach (var r in on.Where(r => r.Link.ViewId < 0).ToList()) _rows.Remove(r);
            foreach (var r in on.Where(r => r.Link.ViewId >= 0)) r.State = StageState.ToDelete;
            Recount();
            Status("Apply deletes the marked views.");
        }

        private void UnlinkTicked()
        {
            var ids = Ticked().Where(r => r.Link.ViewId >= 0).Select(r => r.Link.ViewId).ToList();
            if (ids.Count == 0) { Status("Tick imported tables to unlink.", Tone.Warn); return; }
            var r = _model.UnlinkTables(ids);
            foreach (var row in _rows.Where(x => ids.Contains(x.Link.ViewId)).ToList()) _rows.Remove(row);
            Recount();
            Report(r, "Unlinked {0} views. They stay in the project as they are.");
        }

        private void Reload()
        {
            var staged = _rows.Where(r => r.Link.ViewId < 0).ToList();
            _rows.Clear();
            foreach (var t in _model.ImportedTables())
            {
                var row = TableRow.Existing(t, Resolve(t.Link.Path));
                row.Modified = TableRow.Stamp(Ticks(row.FullPath));
                _rows.Add(row);
                LoadSheets(row);
            }
            foreach (var r in staged) _rows.Add(r);
            Recount();
        }

        private void Report(WriteResult r, string done)
        {
            if (r.Failures.Count == 0) Status(Tr.F(done, r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Done with {0} problems.", r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Table Import", string.Join("\n", r.Failures.Take(40)));
            }
        }

        // ── Apply ────────────────────────────────────────────────────────────

        private void Apply()
        {
            var delete = _rows.Where(r => r.State == StageState.ToDelete).ToList();
            var write = _rows.Where(r => r.State == StageState.ToCreate || r.State == StageState.Modified || r.State == StageState.Outdated).ToList();
            if (delete.Count + write.Count == 0) { Status("Nothing to apply.", Tone.Warn); return; }
            if (write.Any(r => r.Link.View == TableViewKind.Legend && r.Link.ViewId < 0) && !_model.HasLegendView())
            {
                Status("Revit makes a legend only as a copy of another. Add one legend view to the project (View > Legends), or pick Drafting View.", Tone.Warn);
                return;
            }

            var jobs = new List<TableJob>();
            var problems = new List<string>();
            foreach (var r in write)
            {
                var job = Job(r, out var problem);
                if (job == null) problems.Add(r.Name + ": " + Tr.T(problem ?? "could not be read"));
                else { r.Link.FileTicks = Ticks(r.FullPath); jobs.Add(job); }
            }

            int deleted = 0;
            if (delete.Count > 0)
            {
                var d = _model.DeleteTableViews(delete.Select(r => r.Link.ViewId).ToList());
                deleted = d.Written;
                problems.AddRange(d.Failures);
                foreach (var r in delete) _rows.Remove(r);
            }

            var res = jobs.Count > 0 ? _model.ApplyTables(jobs, Settings, f => Progress(f)) : new WriteResult();
            Progress(-1);
            problems.AddRange(res.Failures);
            foreach (var r in write.Where(r => jobs.Any(j => j.Link == r.Link)))
            {
                if (r.Link.ViewId < 0) continue;
                r.Applied();
            }
            Recount();
            if (problems.Count == 0) Status(Tr.F("{0} views written, {1} deleted.", res.Written, deleted), Tone.Good);
            else
            {
                Status(Tr.F("{0} views written with {1} problems.", res.Written, problems.Count), Tone.Warn);
                _model.Report("CamelRoots Table Import", string.Join("\n", problems.Take(40)));
            }
        }

        /// <summary>The laid-out table (or the pages) for a row.</summary>
        internal TableJob? Job(TableRow r, out string? problem)
        {
            problem = null;
            r.Link.ViewName = r.Name.Trim().Length == 0 ? Path.GetFileNameWithoutExtension(r.FullPath) : r.Name.Trim();
            if (TicksOverride == null && !File.Exists(r.FullPath) && !_books.ContainsKey(r.FullPath)) { problem = "the file is missing"; return null; }
            r.Link.RegionName = r.Link.Source == TableSource.Pdf ? r.Pages : r.Link.RegionName;
            return BuildJob(r.Link, r.FullPath, r.PageCount, Settings, Book, out problem);
        }

        /// <summary>
        /// The job for one link: the laid-out table for a workbook or CSV, the pages for a PDF or
        /// an image. Shared by Apply and by the sync that runs when a project opens.
        /// </summary>
        internal static TableJob? BuildJob(TableLink link, string fullPath, int pageCount, TableSettings settings, Func<string, StyledWorkbook?> book, out string? problem)
        {
            problem = null;
            var job = new TableJob { Link = link, FullPath = fullPath };
            if (link.IsImage)
            {
                if (link.Source == TableSource.Pdf)
                {
                    if (!PageList.TryParse(link.RegionName, Math.Max(1, pageCount), out var pages)) { problem = "the page list is not valid"; return null; }
                    job.Pages = pages;
                }
                else job.Pages = new List<int> { 1 };
                return job;
            }

            var options = new LayoutOptions
            {
                TextLines = link.BlackWhite ? settings.TextLines == TextLineMode.Keep ? TextLineMode.AllBlack : settings.TextLines : TextLineMode.Keep,
                Backgrounds = link.BlackWhite ? settings.Backgrounds : BackgroundMode.Keep,
                GridWhenNoBorders = link.Source == TableSource.Csv,
            };
            StyledSheet? sheet;
            CellRange? range;
            if (link.Source == TableSource.Csv)
            {
                List<string?[]> rows;
                try { rows = CsvTable.Parse(File.ReadAllText(fullPath)); }
                catch (Exception ex) { problem = ex.Message; return null; }
                sheet = SheetFromRows(Path.GetFileNameWithoutExtension(fullPath), rows);
                range = sheet.UsedRange;
            }
            else
            {
                var wb = book(fullPath);
                if (wb == null) { problem = "the workbook could not be read"; return null; }
                sheet = wb.Sheet(link.Sheet);
                if (sheet == null) { problem = "the worksheet is not in the workbook any more"; return null; }
                range = RangeOf(wb, sheet, link);
            }
            if (range == null) { problem = "the region is empty"; return null; }
            job.Table = StyledTable.Lay(sheet, range.Value, options);
            return job;
        }

        internal static CellRange? RangeOf(StyledWorkbook book, StyledSheet sheet, TableLink link)
        {
            switch (link.Region)
            {
                case RegionKind.PrintArea: return sheet.PrintArea ?? sheet.UsedRange;
                case RegionKind.Named: return book.Names.TryGetValue(link.RegionName, out var n) ? n.Range : (CellRange?)null;
                case RegionKind.Custom: return CellRange.TryParse(link.RegionName, out var c, out _) ? c : (CellRange?)null;
                default: return sheet.UsedRange;
            }
        }

        /// <summary>Plain cells as a sheet with Calibri 11 and Excel's default sizes.</summary>
        internal static StyledSheet SheetFromRows(string name, IReadOnlyList<string?[]> rows)
        {
            var s = new StyledSheet(name);
            for (int r = 0; r < rows.Count; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    var text = rows[r][c];
                    if (string.IsNullOrEmpty(text)) continue;
                    s.Cells[((long)r << 20) | (uint)c] = new StyledCell { Text = text, Bold = r == 0, IsNumber = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _) };
                }
            int cols = rows.Count == 0 ? 0 : rows.Max(x => x.Length);
            for (int c = 0; c < cols; c++)
            {
                int longest = rows.Max(x => c < x.Length && x[c] != null ? x[c]!.Length : 0);
                s.ColumnWidths[c] = Math.Max(8.43, Math.Min(60, longest * 1.1 + 1));
            }
            return s;
        }

        /// <summary>The region's cell text, for filling a key schedule.</summary>
        private List<string?[]>? PlainRows(TableRow r)
        {
            if (r.Link.Source == TableSource.Csv)
            {
                try { return CsvTable.Parse(File.ReadAllText(r.FullPath)); }
                catch (Exception) { return null; }
            }
            var book = r.IsExcel ? Book(r.FullPath) : null;
            var sheet = book?.Sheet(r.Link.Sheet);
            if (book == null || sheet == null) return null;
            var range = RangeOf(book, sheet, r.Link);
            if (range == null) return new List<string?[]>();
            var g = range.Value;
            int bottom = Math.Min(g.Bottom, sheet.UsedRange?.Bottom ?? g.Top), right = Math.Min(g.Right, sheet.UsedRange?.Right ?? g.Left);
            var rows = new List<string?[]>();
            for (int i = g.Top; i <= bottom; i++)
            {
                var row = new string?[right - g.Left + 1];
                for (int j = g.Left; j <= right; j++) row[j - g.Left] = sheet.Cell(i, j)?.Text;
                rows.Add(row);
            }
            return rows;
        }

        private sealed class SheetPick : Notify
        {
            private bool _on = true;
            private string _region = UsedRange;
            public SheetPick(string name, List<string> regions) { Name = name; Regions = regions; }
            public string Name { get; }
            public List<string> Regions { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Region { get => _region; set => Set(ref _region, value ?? UsedRange); }
        }
    }
}
