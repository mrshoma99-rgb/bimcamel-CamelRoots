using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Export;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;
using CheckBox = System.Windows.Controls.CheckBox;

namespace CamelRoots.Tools
{
    /// <summary>A sheet or view on the Selection tab.</summary>
    internal sealed class ExportRow : Notify
    {
        private bool _on;
        private string _file;
        public ExportRow(ViewItem v, string file) { View = v; _file = file; }
        public ViewItem View { get; }
        public bool On { get => _on; set => Set(ref _on, value); }
        /// <summary>Sheet number, or the view's type.</summary>
        public string First => View.IsSheet ? View.Sheet : Tr.T(View.Kind);
        public string Name => View.Name;
        /// <summary>A sheet's revision, or the sheet a view is placed on.</summary>
        public string Third => View.IsSheet ? View.Revision : View.Sheet;
        public string Size => View.IsSheet ? View.Paper : "";
        public string FileName { get => _file; set => Set(ref _file, value); }
    }

    /// <summary>One line of the Create tab: an item in one format.</summary>
    internal sealed class QueueRow : Notify
    {
        private string _progress = "";
        public QueueRow(QueueItem item) { Item = item; }
        public QueueItem Item { get; }
        public string Glyph => Item.Source.Kind == SourceKind.Sheet ? Glyphs.SheetMaker : Glyphs.ViewMaker;
        public string KindName => Tr.T(Item.Source.Kind == SourceKind.Sheet ? "Sheet" : "View");
        public string Number => Item.Source.Number;
        public string Name => Item.Source.Name;
        public string Format => ExportPlan.Label(Item.Format);
        public string Size { get => Item.Size; set { Item.Size = value; Raise(nameof(Size)); } }
        public string Orientation { get => Item.Orientation; set { Item.Orientation = value; Raise(nameof(Orientation)); } }
        public string File => Item.IsExcluded ? "" : Item.RelativePath;
        public string Progress { get => _progress; set => Set(ref _progress, value); }
    }

    /// <summary>
    /// Batch Export in three steps: pick sheets or views (Selection), tick and set up the formats
    /// (Format), then check the queue and write the files (Create).
    /// </summary>
    internal sealed partial class BatchExportWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly List<ViewItem> _views;
        private readonly ObservableCollection<ExportRow> _rows = new ObservableCollection<ExportRow>();
        private readonly List<ExportRow> _all = new List<ExportRow>();
        private readonly ObservableCollection<QueueRow> _queue = new ObservableCollection<QueueRow>();
        private List<QueueRow> _queueAll = new List<QueueRow>();
        private readonly ExportJob _job = new ExportJob();
        private readonly PlanOptions _plan = new PlanOptions { CombinedPdfName = "" };
        private readonly HashSet<ExportKind> _formats = new HashSet<ExportKind> { ExportKind.Pdf };
        private readonly Dictionary<(long, ExportKind), (string Size, string Orientation)> _overrides = new Dictionary<(long, ExportKind), (string, string)>();

        private bool _sheets = true;
        private string _viewKind = AllViews;
        private SearchQuery _search = SearchQuery.Empty;
        private string _pattern = "{number} - {name}";
        private string _viewPattern = "{kind} - {name}";
        private string _folder;
        private int _report;
        private bool _showExcluded;
        private SearchQuery _queueSearch = SearchQuery.Empty;
        private string _queueFormat = AllFormats;
        private List<long> _order = new List<long>();

        private const string AllViews = "All views";
        private const string AllFormats = "All formats";
        private const string NoSet = "Filter by V/S Sets";

        private DataGrid _grid = null!;
        private DataGridColumn _colFirst = null!, _colThird = null!, _colSize = null!;
        private ComboBox _kindPick = null!;
        private ComboBox? _setPick;

        public BatchExportWindow(IModel model, IntPtr owner)
            : base("Batch Export", "Sheets and views to PDF, CAD, NWC, IFC and images", "Fam.Views", Glyphs.BatchExport, owner, 1180, 760)
        {
            MinWidth = 980;
            MinHeight = 640;
            _model = model;
            _folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CamelRoots Export");
            _plan.CombinedPdfName = model.Title;
            _plan.CombinedDwfName = model.Title;
            if ((model.Available & ExportFormat.Pdf) == 0) { _formats.Clear(); _formats.Add(ExportKind.Dwg); }
            _views = model.Views().Where(v => v.CanPrint && !v.IsTemplate).ToList();
            foreach (var v in _views.Where(v => v.IsSheet).OrderBy(v => v.Sheet, NaturalComparer.Instance))
                _all.Add(new ExportRow(v, FileNameFor(v, _pattern)));
            foreach (var v in _views.Where(v => !v.IsSheet).OrderBy(v => v.Kind).ThenBy(v => v.Name, NaturalComparer.Instance))
                _all.Add(new ExportRow(v, FileNameFor(v, _viewPattern)));
            foreach (var r in _all) r.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(ExportRow.On)) Counts(); };

            AddTab("Selection", BuildSelection);
            AddTab("Format", BuildFormat);
            AddTab("Create", BuildCreate);
            UseSteps();
            AddAction(Ui.Button("Create", Create, Weight.Primary, Glyphs.BatchExport), 2);
            Counts();
        }

        protected override void OnTabShown(int index)
        {
            if (index == 2) RebuildQueue();
            Counts();
        }

        // ── Profiles: what the controls alone don't hold ─────────────────────

        protected override void SaveProfile(IDictionary<string, string> values)
        {
            values["pattern"] = _pattern;
            values["viewPattern"] = _viewPattern;
        }

        protected override void LoadProfile(IReadOnlyDictionary<string, string> values)
        {
            if (values.TryGetValue("pattern", out var p) && p.Length > 0) _pattern = p;
            if (values.TryGetValue("viewPattern", out var vp) && vp.Length > 0) _viewPattern = vp;
            foreach (var r in _all) r.FileName = FileNameFor(r.View, r.View.IsSheet ? _pattern : _viewPattern);
        }

        // ── Selection ────────────────────────────────────────────────────────

        private UIElement BuildSelection()
        {
            var mode = Ui.Segments(new[] { "Sheets", "Views" }, 0, i => { _sheets = i == 0; _kindPick.Visibility = _sheets ? Visibility.Collapsed : Visibility.Visible; Refilter(); });
            System.Windows.Automation.AutomationProperties.SetName(mode, "Sheets or views");
            mode.VerticalAlignment = VerticalAlignment.Center;

            var kinds = new List<string> { AllViews };
            kinds.AddRange(_views.Where(v => !v.IsSheet).Select(v => v.Kind).Distinct().OrderBy(k => k));
            _kindPick = Ui.Combo(kinds, AllViews, v => { _viewKind = v; Refilter(); }, 150);
            System.Windows.Automation.AutomationProperties.SetName(_kindPick, "View type");
            _kindPick.Visibility = Visibility.Collapsed;

            var setLabel = Ui.Label("View/Sheet Set");
            setLabel.VerticalAlignment = VerticalAlignment.Center;
            setLabel.Margin = new Thickness(8, 0, 6, 0);
            var sets = _model.PrintSets();
            var setNames = new List<string> { NoSet };
            setNames.AddRange(sets.Select(x => x.Key));
            _setPick = Ui.Combo(setNames, NoSet, v => UseSet(v, sets), 190);
            System.Windows.Automation.AutomationProperties.SetName(_setPick, "View/Sheet Set");
            _setPick.Tag = "nosave";
            var saveSet = Ui.Button("Save V/S Set", SaveSet, Weight.Secondary, Glyphs.Save, "Save the ticked sheets and views as a Revit View/Sheet Set");

            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search sheets and views");
            var bar = Widgets.Toolbar(search, mode, _kindPick, setLabel, _setPick, saveSet);

            _grid = Ui.Grid(readOnly: false);
            _grid.ItemsSource = _rows;
            _grid.Columns.Add(Ui.CheckColumn("On"));
            _colFirst = Ro(Ui.Column("Sheet Number", nameof(ExportRow.First), 130));
            _grid.Columns.Add(_colFirst);
            var name = Ro(Ui.Column("Sheet Name", nameof(ExportRow.Name), 1, star: true));
            name.MinWidth = 200;
            _grid.Columns.Add(name);
            _colThird = Ro(Ui.Column("Revision", nameof(ExportRow.Third), 120));
            _grid.Columns.Add(_colThird);
            _colSize = Ro(Ui.Column("Size", nameof(ExportRow.Size), 90));
            _grid.Columns.Add(_colSize);
            var file = Ui.Column("Custom File Name", nameof(ExportRow.FileName), 1, star: true);
            file.MinWidth = 220;
            ((Binding)file.Binding).UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
            var head = Ui.Button("Custom File Name", EditFileNames, Weight.Quiet, Glyphs.Pencil, "Build the file names from tokens, for the ticked rows (or all rows when none is ticked)");
            head.Padding = new Thickness(6, 2, 6, 2);
            file.Header = head;
            _grid.Columns.Add(file);

            Refilter();
            return Widgets.Fill(_grid, bar);
        }

        private static DataGridColumn Ro(DataGridColumn c) { c.IsReadOnly = true; return c; }

        private void Refilter()
        {
            _rows.Clear();
            foreach (var r in _all)
            {
                if (r.View.IsSheet != _sheets) continue;
                if (!_sheets && _viewKind != AllViews && r.View.Kind != _viewKind) continue;
                if (!_search.IsEmpty && !_search.Matches(r.First + " " + r.Name + " " + r.FileName)) continue;
                _rows.Add(r);
            }
            if (_colFirst != null)
            {
                _colFirst.Header = Tr.T(_sheets ? "Sheet Number" : "View Type");
                _grid.Columns[2].Header = Tr.T(_sheets ? "Sheet Name" : "View Name");
                _colThird.Header = Tr.T(_sheets ? "Revision" : "On Sheet");
                _colSize.Visibility = _sheets ? Visibility.Visible : Visibility.Collapsed;
            }
            Counts();
        }

        private void UseSet(string name, List<KeyValuePair<string, List<long>>> sets)
        {
            var hit = sets.FirstOrDefault(x => x.Key == name);
            if (hit.Key == null) return;
            var ids = new HashSet<long>(hit.Value);
            foreach (var r in _all) r.On = ids.Contains(r.View.Id);
            int missing = ids.Count - _all.Count(r => r.On);
            Status(Tr.F("{0}: {1} sheets and views ticked.", name, _all.Count(r => r.On)) + (missing > 0 ? " " + Tr.F("{0} in the set can't be printed and were left out.", missing) : ""));
        }

        private void SaveSet()
        {
            var ticked = Ticked();
            if (ticked.Count == 0) { Status("Tick the sheets and views to save as a set.", Tone.Warn); return; }
            var current = _setPick?.SelectedItem as string;
            var name = Ask("Name the View/Sheet Set", current != null && current != NoSet ? current : "Issue set");
            if (string.IsNullOrWhiteSpace(name)) return;
            name = name!.Trim();
            var r = _model.SavePrintSet(name, ticked.Select(x => x.View.Id).ToList());
            if (r.Failures.Count > 0) { Status(Tr.F("Could not save the set: {0}", r.Failures[0]), Tone.Bad); return; }
            if (_setPick != null)
            {
                var names = new List<string> { NoSet };
                names.AddRange(_model.PrintSets().Select(x => x.Key));
                _setPick.ItemsSource = names;
                _setPick.SelectedItem = name;
            }
            Status(Tr.F("Saved the set '{0}' with {1} sheets and views.", name, r.Written), Tone.Good);
        }

        private List<ExportRow> Ticked()
        {
            var ticked = _all.Where(r => r.On).ToList();
            if (_order.Count == 0) return ticked;
            var at = new Dictionary<long, int>();
            for (int i = 0; i < _order.Count; i++) at[_order[i]] = i;
            return ticked.OrderBy(r => at.TryGetValue(r.View.Id, out var i) ? i : int.MaxValue).ToList();
        }

        private void Counts()
        {
            var t = _all.Where(r => r.On).ToList();
            int s = t.Count(r => r.View.IsSheet), v = t.Count - s;
            var text = Tr.F("{0} sheets and {1} views selected · Total selected {2}", s, v, t.Count);
            if (_queueAll.Count > 0 && t.Count > 0) text += " · " + Tr.F("{0} files to write", ExportPlan.FileCount(_queueAll.Select(q => q.Item)));
            Status(text);
        }

        // ── File names ───────────────────────────────────────────────────────

        private readonly Dictionary<long, Dictionary<string, string>> _values = new Dictionary<long, Dictionary<string, string>>();

        private void EditFileNames()
        {
            var targets = _rows.Where(r => r.On).ToList();
            if (targets.Count == 0) targets = _rows.ToList();
            if (targets.Count == 0) return;
            var first = targets[0].View;
            var values = Values(first);
            var tokens = first.IsSheet
                ? new List<(string, string)> { ("number", "Sheet Number"), ("name", "Sheet Name"), ("revision", "Revision"), ("size", "Size"), ("date", "Date"), ("project", "Project") }
                : new List<(string, string)> { ("kind", "View Type"), ("name", "View Name"), ("sheet", "On Sheet"), ("date", "Date"), ("project", "Project") };
            foreach (var k in values.Keys.OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase))
                if (!tokens.Any(t => string.Equals(t.Item1, k, StringComparison.OrdinalIgnoreCase))) tokens.Add((k, k));
            var builder = new TokenBuilder(first.IsSheet ? _pattern : _viewPattern, tokens, "Custom File Name");
            builder.Sample = p => FileNameFor(first, p);
            var w = SmallWindow(620);
            var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var note = Ui.Muted(Tr.F("Applies to {0} rows. You can still type over a single name in the grid.", targets.Count));
            note.Margin = new Thickness(0, 6, 0, 0);
            w.Content = SmallBody(w, Ui.Text(Tr.T("Custom File Name"), Ui.Body, "Text", FontWeights.SemiBold), Widgets.Stack(builder, note), ok);
            builder.Margin = new Thickness(0, 8, 0, 0);
            if (w.ShowDialog() != true) return;
            if (first.IsSheet) _pattern = builder.Pattern; else _viewPattern = builder.Pattern;
            foreach (var r in targets) r.FileName = FileNameFor(r.View, builder.Pattern);
            Status(Tr.F("File names set for {0} rows.", targets.Count), Tone.Good);
        }

        private Dictionary<string, string> Values(ViewItem v)
        {
            if (!_values.TryGetValue(v.Id, out var own)) _values[v.Id] = own = _model.ParameterValues(v.Id);
            return own;
        }

        private string FileNameFor(ViewItem v, string pattern)
        {
            var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["number"] = v.IsSheet ? v.Sheet : "",
                ["name"] = v.Name,
                ["kind"] = Tr.T(v.Kind),
                ["sheet"] = v.IsSheet ? "" : v.Sheet,
                ["revision"] = v.Revision,
                ["size"] = v.Paper,
                ["date"] = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["project"] = _model.Title,
            };
            // Parameter tokens ({Current Revision}) are read only when the pattern uses one.
            if (UsesOther(pattern, tokens))
                foreach (var kv in Values(v)) if (!tokens.ContainsKey(kv.Key)) tokens[kv.Key] = kv.Value;
            return NamePattern.FileName(NamePattern.Format(pattern, tokens).Trim(' ', '-'));
        }

        private static bool UsesOther(string pattern, Dictionary<string, string> builtIn)
        {
            for (int i = pattern.IndexOf('{'); i >= 0; i = pattern.IndexOf('{', i + 1))
            {
                int end = pattern.IndexOf('}', i + 1);
                if (end < 0) break;
                var key = pattern.Substring(i + 1, end - i - 1);
                if (key.Length > 0 && key.Trim('n').Length > 0 && !builtIn.ContainsKey(key)) return true;
            }
            return false;
        }

        // ── Create ───────────────────────────────────────────────────────────

        private DataGrid _queueGrid = null!;

        private UIElement BuildCreate()
        {
            var folder = Ui.Field(_folder);
            System.Windows.Automation.AutomationProperties.SetName(folder, "Folder");
            folder.TextChanged += (s, e) => { _folder = folder.Text.Trim(); };
            var browse = Ui.Button("", () => Browse(folder), glyph: Glyphs.Folder, tip: "Choose the folder");
            browse.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(browse, Dock.Right);
            var folderRow = new DockPanel();
            folderRow.Children.Add(browse);
            folderRow.Children.Add(folder);
            var split = Ui.Segments(new[] { "Save all files in the same folder", "Save and split files by file format" }, _plan.SplitByFormat ? 1 : 0, i => { _plan.SplitByFormat = i == 1; RebuildQueue(); }, vertical: true);
            var report = Ui.Combo(new[] { "Don't save report", "Save report as Excel" }, "Don't save report", v => _report = v == "Don't save report" ? 0 : 1, 200);
            System.Windows.Automation.AutomationProperties.SetName(report, "Report");
            report.HorizontalAlignment = HorizontalAlignment.Left;
            var where = Widgets.Stack(folderRow, Ui.Muted("Supports environment variables, such as %USERPROFILE%\\Desktop."));
            var how = Widgets.Stack(split, Ui.Labelled("Report", report, 60));
            var rules = Widgets.Group("Folder Selection", Widgets.ColumnsSized(24, new[] { new GridLength(3, GridUnitType.Star), new GridLength(2, GridUnitType.Star) }, where, how));
            rules.Margin = new Thickness(0, 0, 0, 10);

            var sizes = _model.PaperSizes();
            var setSize = Widgets.MenuButton("Set Paper Size", null, sizes.Select(n => (n, (Action)(() => SetPaper(n, null)))).ToArray());
            var setOrient = Widgets.MenuButton("Set Orientation", null,
                (ExportPlan.Landscape, () => SetPaper(null, ExportPlan.Landscape)), (ExportPlan.Portrait, () => SetPaper(null, ExportPlan.Portrait)));
            var formats = new List<string> { AllFormats };
            formats.AddRange(ExportPlan.Order.Select(ExportPlan.Label));
            var formatPick = Ui.Combo(formats, AllFormats, v => { _queueFormat = v; RefilterQueue(); }, 130);
            System.Windows.Automation.AutomationProperties.SetName(formatPick, "Format filter");
            formatPick.Tag = "nosave";
            var excluded = Ui.Check("Show Excluded Items", false, v => { _showExcluded = v; RefilterQueue(); });
            excluded.VerticalAlignment = VerticalAlignment.Center;
            excluded.Margin = new Thickness(0, 0, 12, 0);
            var search = Ui.Search(q => { _queueSearch = SearchQuery.Parse(q); RefilterQueue(); }, "Search the queue");
            search.Width = 220;
            // The check joins the buttons (they wrap together); the search keeps the right edge to itself.
            var bar = Widgets.Toolbar(search, setSize, setOrient, formatPick, excluded);

            _queueGrid = Ui.Grid();
            _queueGrid.ItemsSource = _queue;
            _queueGrid.SelectionMode = DataGridSelectionMode.Extended;
            _queueGrid.Columns.Add(GlyphColumn());
            _queueGrid.Columns.Add(Ui.Column("View/Sheet Number", nameof(QueueRow.Number), 145));
            var n = Ui.Column("View/Sheet Name", nameof(QueueRow.Name), 1, star: true);
            n.MinWidth = 140;
            _queueGrid.Columns.Add(n);
            _queueGrid.Columns.Add(Ui.Column("Format", nameof(QueueRow.Format), 80));
            _queueGrid.Columns.Add(Ui.Column("Size", nameof(QueueRow.Size), 100));
            _queueGrid.Columns.Add(Ui.Column("Orientation", nameof(QueueRow.Orientation), 115));
            var f = Ui.Column("File", nameof(QueueRow.File), 1, star: true);
            f.MinWidth = 140;
            _queueGrid.Columns.Add(f);
            _queueGrid.Columns.Add(Ui.Column("Progress", nameof(QueueRow.Progress), 130));

            RebuildQueue();
            return Widgets.Fill(_queueGrid, rules, bar);
        }

        private static DataGridTemplateColumn GlyphColumn()
        {
            // Drawn as the suite's stroked glyph (like the ribbon icons), not as a filled shape.
            var host = new FrameworkElementFactory(typeof(ContentControl));
            host.SetBinding(ContentControl.ContentProperty, new Binding(nameof(QueueRow.Glyph)) { Converter = new GlyphView() });
            host.SetBinding(FrameworkElement.ToolTipProperty, new Binding(nameof(QueueRow.KindName)));
            host.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            host.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            host.SetValue(UIElement.FocusableProperty, false);
            return new DataGridTemplateColumn { Header = "V/S", Width = 40, CellTemplate = new DataTemplate { VisualTree = host } };
        }

        private sealed class GlyphView : IValueConverter
        {
            public object? Convert(object value, Type t, object p, CultureInfo c) => value is string s ? Ui.Glyph(s, 14, "Muted") : null;
            public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
        }

        private void Browse(TextBox folder)
        {
            // A save dialog doubles as a folder picker on every runtime the add-in loads in.
            var dlg = new SaveFileDialog { FileName = "Export here", Filter = "Folder|*.", Title = Tr.T("Choose the export folder"), CheckPathExists = true, OverwritePrompt = false };
            var expanded = Environment.ExpandEnvironmentVariables(_folder);
            if (Directory.Exists(expanded)) dlg.InitialDirectory = expanded;
            if (dlg.ShowDialog(this) != true) return;
            folder.Text = Path.GetDirectoryName(dlg.FileName) ?? "";
        }

        private List<ExportSource> Sources() => Ticked().Select(r => new ExportSource
        {
            Id = r.View.Id,
            Number = r.View.IsSheet ? r.View.Sheet : "",
            Name = r.View.Name,
            Kind = r.View.IsSheet ? SourceKind.Sheet : r.View.Kind == "Schedule" ? SourceKind.Schedule : r.View.Kind.StartsWith("3D", StringComparison.Ordinal) ? SourceKind.View3D : SourceKind.View2D,
            Size = r.View.Paper,
            Orientation = r.View.Orientation,
            FileName = r.FileName,
        }).ToList();

        private void RebuildQueue()
        {
            _plan.Dwfx = _job.Dwfx;
            _plan.ImageExtension = ImageSettings.Types[_job.Image.NonShaded] == "JPEG" ? ".jpg" : "." + ImageSettings.Types[_job.Image.NonShaded].ToLowerInvariant();
            var items = ExportPlan.Build(Sources(), _formats.Where(Allowed), _plan);
            foreach (var q in items)
            {
                if (!ExportPlan.HasPaper(q.Format)) continue;
                bool keep = q.Format == ExportKind.Pdf ? _job.Pdf.KeepPaper : true;
                if (!keep) { q.Size = ExportPlan.DefaultSize; q.Orientation = ExportPlan.Landscape; }
                if (_overrides.TryGetValue((q.Source.Id, q.Format), out var o)) { q.Size = o.Size; q.Orientation = o.Orientation; }
            }
            _queueAll = items.Select(i => new QueueRow(i) { Progress = i.IsExcluded ? Tr.F("Excluded: {0}", Tr.T(i.Excluded)) : "" }).ToList();
            RefilterQueue();
        }

        private void RefilterQueue()
        {
            if (_queueGrid == null) return;
            _queue.Clear();
            foreach (var q in _queueAll)
            {
                if (q.Item.IsExcluded && !_showExcluded) continue;
                if (_queueFormat != AllFormats && q.Format != _queueFormat) continue;
                if (!_queueSearch.IsEmpty && !_queueSearch.Matches(q.Number + " " + q.Name + " " + q.File)) continue;
                _queue.Add(q);
            }
            Counts();
        }

        private void SetPaper(string? size, string? orientation)
        {
            var picked = _queueGrid.SelectedItems.OfType<QueueRow>().Where(q => ExportPlan.HasPaper(q.Item.Format) && !q.Item.IsExcluded).ToList();
            if (picked.Count == 0) { Status("Select PDF or DWF rows in the queue first.", Tone.Warn); return; }
            foreach (var q in picked)
            {
                if (size != null) q.Size = size;
                if (orientation != null) q.Orientation = orientation;
                _overrides[(q.Item.Source.Id, q.Item.Format)] = (q.Size, q.Orientation);
            }
            Status(Tr.F("{0} rows changed.", picked.Count), Tone.Good);
        }

        private void Create()
        {
            RebuildQueue();
            var live = _queueAll.Where(q => !q.Item.IsExcluded).ToList();
            if (live.Count == 0) { Status(Ticked().Count == 0 ? "Tick the sheets and views on the Selection tab." : "Tick at least one format that takes these sheets and views.", Tone.Warn); return; }
            var folder = Environment.ExpandEnvironmentVariables(_folder);
            if (folder.Length == 0) { Status("Choose the export folder.", Tone.Warn); return; }
            try { Directory.CreateDirectory(folder); }
            catch (Exception ex) { Status(Tr.F("Cannot use that folder: {0}", ex.Message), Tone.Bad); return; }

            // One file per path: a combined PDF gathers its sheets in the order they were set.
            var files = new List<ExportFile>();
            var rowsOf = new List<List<QueueRow>>();
            foreach (var g in live.GroupBy(q => q.Item.RelativePath, StringComparer.OrdinalIgnoreCase))
            {
                var first = g.First().Item;
                files.Add(new ExportFile { Format = first.Format, Path = Path.Combine(folder, g.Key), Ids = g.Select(q => q.Item.Source.Id).ToList(), Size = first.Size, Orientation = first.Orientation });
                rowsOf.Add(g.ToList());
                foreach (var q in g) q.Progress = Tr.T("Waiting");
            }
            _job.Files = files;
            int current = -1;
            var r = _model.Export(_job, (i, fraction) =>
            {
                if (current >= 0 && current < files.Count)
                    foreach (var q in rowsOf[current]) q.Progress = files[current].Error.Length == 0 ? Tr.T("Done") : Tr.F("Failed: {0}", files[current].Error);
                current = i;
                if (i < files.Count) foreach (var q in rowsOf[i]) q.Progress = Tr.T("Exporting…");
                Progress(fraction);
                DoEvents();
            });
            Progress(-1);

            if (_report == 1)
            {
                var outcome = new Dictionary<QueueItem, string>();
                for (int i = 0; i < files.Count; i++)
                    foreach (var q in rowsOf[i]) outcome[q.Item] = files[i].Error.Length == 0 ? "Done" : "Failed: " + files[i].Error;
                var path = Path.Combine(folder, NamePattern.FileName(_model.Title + " - Export report " + DateTime.Now.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture)) + ".xlsx");
                try { ExportPlan.WriteReport(path, _queueAll.Select(q => q.Item).ToList(), outcome, folder); }
                catch (Exception ex) { r.Failures.Add(Tr.F("Report: {0}", ex.Message)); }
            }

            if (r.Failures.Count == 0) Status(Tr.F("Created {0} files in {1}.", r.Written, folder), Tone.Good);
            else
            {
                Status(Tr.F("Created {0} files; {1} failed. See the Progress column.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Batch Export", string.Join("\n", r.Failures.Take(40)));
            }
        }
    }
}
