using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using CamelRoots.Core.Families;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    // Export and Import: a family library on disk. Repositories are folders; export writes each
    // family under its category, import lists what the repositories hold and loads the ticked files.
    internal sealed partial class FamilyEditorWindow
    {
        private sealed class ExportRow : Notify
        {
            private bool _on;
            private string _repository = "", _location = "";
            private bool _tooLong;
            public ExportRow(FamilyTypeRow f) { Family = f; }
            public FamilyTypeRow Family { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Name => Family.Family;
            public string Category => Family.Category;
            public string Link => Family.Link;
            public string Repository { get => _repository; set => Set(ref _repository, value); }
            public string Location { get => _location; set => Set(ref _location, value); }
            public bool TooLong { get => _tooLong; set { Set(ref _tooLong, value); Raise(nameof(LocationNote)); } }
            public string LocationNote => _tooLong ? Tr.T("Path too long") : "";
        }

        private sealed class ImportRow : Notify
        {
            private bool _on;
            private string _version = "";
            public ImportRow(LibraryEntry e) { Entry = e; }
            public LibraryEntry Entry { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Name => Entry.FileName;
            public string Version { get => _version; set => Set(ref _version, value); }
            public string Repository => Path.GetFileName(Entry.Repository.TrimEnd('\\', '/'));
            public string Location => Entry.Folder.Length == 0 ? Entry.Repository : Path.Combine(Entry.Repository, Entry.Folder);
        }

        private static string PrefsPath => Path.Combine(Path.GetDirectoryName(UserSettings.DefaultPath)!, "family-library.txt");
        private LibraryPrefs _prefs = LibraryPrefs.Parse(File.Exists(PrefsPath) ? SafeRead(PrefsPath) : "");
        private bool _exportSelected, _withLinks;
        private readonly ObservableCollection<PickRow<string>> _exportCats = new ObservableCollection<PickRow<string>>();
        private readonly List<ExportRow> _exportAll = new List<ExportRow>();
        private readonly ObservableCollection<ExportRow> _exportRows = new ObservableCollection<ExportRow>();
        private readonly ObservableCollection<string> _repoNames = new ObservableCollection<string>();
        private readonly ObservableCollection<PickRow<string>> _importFolders = new ObservableCollection<PickRow<string>>();
        private readonly List<ImportRow> _importAll = new List<ImportRow>();
        private readonly ObservableCollection<ImportRow> _importRows = new ObservableCollection<ImportRow>();

        private static string SafeRead(string path) { try { return File.ReadAllText(path); } catch (Exception) { return ""; } }

        private void SavePrefs()
        {
            try { Directory.CreateDirectory(Path.GetDirectoryName(PrefsPath)!); File.WriteAllText(PrefsPath, _prefs.Write()); } catch (Exception) { }
        }

        private static string RepoName(string path) => Path.GetFileName(path.TrimEnd('\\', '/'));

        // ── Export ──

        private UIElement ExportTab()
        {
            LoadExportRows();
            var scope = Ui.Segments(new[] { "All Families", "Selected Families" }, 0, i => { _exportSelected = i == 1; LoadExportRows(); });
            var links = Ui.Check("Families in linked models", false, on => { _withLinks = on; LoadExportRows(); }, "Also export the families of loaded links, each to a folder named after its link");
            var prefs = Ui.Button("Preferences", Preferences, Weight.Secondary, Glyphs.Pencil);
            var add = Ui.Button("Add Repository", AddRepository, Weight.Secondary, Glyphs.Add);
            var remove = Ui.Button("Remove Repository", RemoveRepository, Weight.Secondary, Glyphs.Bin);
            var top = Widgets.Toolbar(null, scope, links, prefs, add, remove);

            var cats = Widgets.TickList("Select Family Category", _exportCats, RefilterExport, out _, "Families", hideUnchecked: true);

            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _exportRows;
            g.Columns.Add(Ui.CheckColumn("On"));
            g.Columns.Add(ReadOnlyCol("Family Name", nameof(ExportRow.Name), star: true, min: 130));
            g.Columns.Add(ReadOnlyCol("Category", nameof(ExportRow.Category), 140));
            var linkCol = ReadOnlyCol("Linked File", nameof(ExportRow.Link), 110);
            linkCol.Visibility = _withLinks ? Visibility.Visible : Visibility.Collapsed;
            _linkColumn = linkCol;
            g.Columns.Add(linkCol);
            g.Columns.Add(new DataGridComboBoxColumn
            {
                Header = Tr.T("Repository Name"),
                ItemsSource = _repoNames,
                SelectedItemBinding = new System.Windows.Data.Binding(nameof(ExportRow.Repository)) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 150,
                ElementStyle = Ui.CenteredCombo(),
            });
            g.Columns.Add(ReadOnlyCol("Location", nameof(ExportRow.Location), star: true, min: 180));
            var noteCol = ReadOnlyCol("", nameof(ExportRow.LocationNote), 110);
            noteCol.Visibility = Visibility.Collapsed;
            _noteColumn = noteCol;
            g.Columns.Add(noteCol);
            g.CellEditEnding += (s, e) => Dispatcher.BeginInvoke(new Action(() => PlanExport()), System.Windows.Threading.DispatcherPriority.Background);
            var right = Widgets.Fill(g, ToolWindow.ListHeader("Families", _exportCount));
            return Widgets.Fill(Widgets.ColumnsSized(12, new[] { new GridLength(230), new GridLength(1, GridUnitType.Star) }, cats, right), top);
        }

        private readonly TextBlock _exportCount = Ui.Text("", Ui.Small, "Faint");
        private DataGridColumn? _linkColumn, _noteColumn;

        private static DataGridTextColumn ReadOnlyCol(string header, string binding, double width = 0, bool star = false, double min = 0)
        {
            var c = star ? Ui.Column(header, binding, 1, star: true) : Ui.Column(header, binding, width);
            c.IsReadOnly = true;
            if (min > 0) c.MinWidth = min;
            return c;
        }

        private void LoadExportRows()
        {
            var keep = new HashSet<string>(_exportCats.Where(c => c.On).Select(c => c.Item));
            var scope = _exportSelected ? Scope.Selection : Scope.WholeModel;
            var fams = _model.FamilyTypes(scope, _withLinks).Where(t => t.Kind == FamilyKind.Loadable)
                .GroupBy(t => (t.FamilyId, t.Link)).Select(g => g.First())
                .OrderBy(t => t.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Family, StringComparer.CurrentCultureIgnoreCase).ToList();
            _exportAll.Clear();
            string repo = _prefs.Repositories.Count > 0 ? RepoName(_prefs.Repositories[0]) : "";
            foreach (var f in fams)
            {
                var row = new ExportRow(f) { On = true, Repository = repo };
                row.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(ExportRow.On)) CountExport(); };
                _exportAll.Add(row);
            }
            _exportCats.Clear();
            foreach (var g in fams.GroupBy(f => f.Category).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
                _exportCats.Add(new PickRow<string>(g.Key, g.Key, "", g.Count()) { On = keep.Count == 0 || keep.Contains(g.Key) });
            RefreshRepoNames();
            RefilterExport();
        }

        private void RefreshRepoNames()
        {
            _repoNames.Clear();
            foreach (var r in _prefs.Repositories) _repoNames.Add(RepoName(r));
        }

        private void RefilterExport()
        {
            var cats = new HashSet<string>(_exportCats.Where(c => c.On).Select(c => c.Item));
            _exportRows.Clear();
            foreach (var r in _exportAll) if (cats.Contains(r.Category)) _exportRows.Add(r);
            PlanExport();
        }

        private List<ExportTarget> PlanExport()
        {
            var targets = new List<ExportTarget>();
            foreach (var r in _exportRows)
            {
                var repo = _prefs.Repositories.FirstOrDefault(p => RepoName(p) == r.Repository) ?? "";
                targets.Add(new ExportTarget { Family = r.Family.FamilyId, Name = r.Name, Category = r.Category, Link = r.Link, Folder = repo });
            }
            FamilyLibrary.Plan(targets, _prefs.GroupByCategory);
            for (int i = 0; i < targets.Count; i++)
            {
                var r = _exportRows[i];
                r.Location = r.Repository.Length == 0 ? Tr.T("Add a repository first") : Path.GetDirectoryName(targets[i].Path) ?? "";
                r.TooLong = targets[i].TooLong;
            }
            if (_noteColumn != null) _noteColumn.Visibility = _exportRows.Any(r => r.TooLong) ? Visibility.Visible : Visibility.Collapsed;
            if (_linkColumn != null) _linkColumn.Visibility = _withLinks ? Visibility.Visible : Visibility.Collapsed;
            CountExport();
            return targets;
        }

        private void CountExport()
        {
            int on = _exportRows.Count(r => r.On);
            _exportCount.Text = Tr.F("{0} families selected in {1} categories", on, _exportRows.Where(r => r.On).Select(r => r.Category).Distinct().Count());
            if (_shownTab == 0) Status(Tr.F("{0} families selected to export", on));
        }

        private int _shownTab;

        private string? PickFolder(string title)
        {
            var dlg = new SaveFileDialog { FileName = "Use this folder", Filter = "Folder|*.", Title = Tr.T(title), CheckPathExists = true, OverwritePrompt = false };
            if (dlg.ShowDialog(this) != true) return null;
            return Path.GetDirectoryName(dlg.FileName);
        }

        private void AddRepository()
        {
            var dir = PickFolder("Choose or create the repository folder");
            if (dir == null) return;
            if (!_prefs.Repositories.Contains(dir, StringComparer.OrdinalIgnoreCase)) _prefs.Repositories.Add(dir);
            SavePrefs();
            RefreshRepoNames();
            foreach (var r in _exportAll.Where(r => r.Repository.Length == 0)) r.Repository = RepoName(dir);
            PlanExport();
            ScanImport();
            Status(Tr.F("Repository {0} added.", RepoName(dir)), Tone.Good);
        }

        private void RemoveRepository()
        {
            if (_prefs.Repositories.Count == 0) { Status("There are no repositories yet.", Tone.Warn); return; }
            var names = _prefs.Repositories.Select(RepoName).ToList();
            var pick = Ui.Combo(names, names[0]);
            var w = SmallWindow();
            var ok = Ui.Button("Remove", () => w.DialogResult = true, Weight.Danger);
            w.Content = SmallBody(w, Ui.Text(Tr.T("Remove which repository from the list? Its folder and files stay on disk."), Ui.Body, "Text", FontWeights.SemiBold, wrap: true), pick, ok);
            if (w.ShowDialog() != true || !(pick.SelectedItem is string name)) return;
            _prefs.Repositories.RemoveAll(p => RepoName(p) == name);
            SavePrefs();
            RefreshRepoNames();
            foreach (var r in _exportAll.Where(r => r.Repository == name)) r.Repository = _repoNames.FirstOrDefault() ?? "";
            PlanExport();
            ScanImport();
        }

        private void Preferences()
        {
            var w = SmallWindow(460);
            var del = Ui.Check("Delete Backup Families", _prefs.DeleteBackups, null, "Delete Revit's numbered backups (Door.0001.rfa) instead of moving them to zBackup");
            var max = Ui.Field(_prefs.MaxBackups.ToString(System.Globalization.CultureInfo.InvariantCulture), width: 80);
            var group = Ui.Check("Group export by category", _prefs.GroupByCategory, null, "A folder per category under each repository");
            var depth = Ui.Field(_prefs.SubfolderDepth.ToString(System.Globalization.CultureInfo.InvariantCulture), width: 80);
            var body = Widgets.Stack(del, Ui.Labelled("Maximum backups (1-999)", max, 200), group, Ui.Labelled("Subfolder depth (0-5)", depth, 200),
                Ui.Muted("Subfolder depth is how many folders below each repository the Import tab reads."));
            foreach (var c in new FrameworkElement[] { del, group }) c.Margin = new Thickness(0, 6, 0, 6);
            var ok = Ui.Button("Save", () => w.DialogResult = true, Weight.Primary);
            w.Content = SmallBody(w, Ui.Text(Tr.T("Library preferences"), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            _prefs.DeleteBackups = del.IsChecked == true;
            _prefs.GroupByCategory = group.IsChecked == true;
            if (int.TryParse(max.Text, out var m)) _prefs.MaxBackups = Math.Max(1, Math.Min(999, m));
            if (int.TryParse(depth.Text, out var d)) _prefs.SubfolderDepth = Math.Max(0, Math.Min(5, d));
            SavePrefs();
            PlanExport();
            ScanImport();
        }

        private void Export()
        {
            var targets = PlanExport();
            var picked = new List<ExportTarget>();
            for (int i = 0; i < targets.Count; i++) if (_exportRows[i].On) picked.Add(targets[i]);
            if (picked.Count == 0) { Status("Tick the families to export.", Tone.Warn); return; }
            if (picked.Any(t => t.Folder.Length == 0)) { Status("Add a repository and choose it for every ticked family.", Tone.Warn); return; }
            if (picked.Any(t => t.TooLong)) { Status("Some paths are too long for Windows. Choose a shorter repository for those rows.", Tone.Warn); return; }
            FamilyLibrary.Plan(picked, _prefs.GroupByCategory);
            var clash = picked.Where(t => t.Clash).Select(t => t.Name).Distinct().ToList();
            if (clash.Count > 0)
            {
                if (!Confirm(Tr.F("{0} families would be saved to the same file: {1}. Export them under separate file names?", clash.Count, string.Join(", ", clash.Take(6))), "Continue")) return;
                FamilyLibrary.SplitClashes(picked);
            }
            if (_model.RevitYear >= 2027 && !Confirm("Revit 2027 may close unexpectedly while it saves many families. Save your project first. Continue?", "Export")) return;
            var r = _model.ExportFamilies(picked, _prefs, f => Progress(f));
            Progress(-1);
            Finish("Export", r, "Exported {0} families.");
            ScanImport();
        }

        private void Finish(string what, WriteResult r, string done)
        {
            if (r.Failures.Count == 0 && r.Notes.Count == 0) { Status(Tr.F(done, r.Written), Tone.Good); return; }
            Status(Tr.F(done, r.Written) + (r.Failures.Count > 0 ? " " + Tr.F("{0} could not.", r.Failures.Count) : ""), r.Failures.Count > 0 ? Tone.Warn : Tone.Good);
            _model.Report("CamelRoots Family Editor · " + Tr.T(what), string.Join("\n", r.Failures.Concat(r.Notes).Take(80)));
        }

        // ── Import ──

        private UIElement ImportTab()
        {
            ScanImport();
            var prefs = Ui.Button("Preferences", Preferences, Weight.Secondary, Glyphs.Pencil);
            var add = Ui.Button("Add Repository", AddRepository, Weight.Secondary, Glyphs.Add);
            var remove = Ui.Button("Remove Repository", RemoveRepository, Weight.Secondary, Glyphs.Bin);
            var rescan = Ui.Button("Refresh", ScanImport, Weight.Quiet, Glyphs.Undo);
            var top = Widgets.Toolbar(null, prefs, add, remove, rescan);
            var folders = Widgets.TickList("Include Repository", _importFolders, RefilterImport, out _, "Files", hideUnchecked: true);

            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _importRows;
            g.Columns.Add(Ui.CheckColumn("On"));
            g.Columns.Add(ReadOnlyCol("File Name", nameof(ImportRow.Name), star: true, min: 160));
            g.Columns.Add(ReadOnlyCol("Version", nameof(ImportRow.Version), 80));
            g.Columns.Add(ReadOnlyCol("Repository Name", nameof(ImportRow.Repository), star: true, min: 150));
            g.Columns.Add(ReadOnlyCol("Location", nameof(ImportRow.Location), star: true, min: 180));
            var menu = new ContextMenu();
            var open = new MenuItem { Header = Tr.T("Open folder") };
            open.Click += (s, e) =>
            {
                if (g.SelectedItem is ImportRow r && Directory.Exists(r.Location))
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(r.Location) { UseShellExecute = true }); } catch (Exception) { }
            };
            menu.Items.Add(open);
            g.ContextMenu = menu;
            var right = Widgets.Fill(g, ToolWindow.ListHeader("Families in the repositories", _importCount));
            return Widgets.Fill(Widgets.ColumnsSized(12, new[] { new GridLength(280), new GridLength(1, GridUnitType.Star) }, folders, right), top);
        }

        private readonly TextBlock _importCount = Ui.Text("", Ui.Small, "Faint");

        private void ScanImport()
        {
            var entries = FamilyLibrary.Scan(_prefs.Repositories, _prefs.SubfolderDepth);
            if (entries.Count == 0) entries = DemoLibrary ?? entries;
            var years = _model.FileYears(entries.Select(e => e.Path).ToList());
            var keep = new HashSet<string>(_importFolders.Where(f => !f.On).Select(f => f.Item));
            _importAll.Clear();
            foreach (var e in entries)
            {
                var row = new ImportRow(e) { Version = years.TryGetValue(e.Path, out var y) && y > 0 ? y.ToString(System.Globalization.CultureInfo.InvariantCulture) : "" };
                row.PropertyChanged += (s, a) => { if (a.PropertyName == nameof(ImportRow.On)) CountImport(); };
                _importAll.Add(row);
            }
            _importFolders.Clear();
            foreach (var g in _importAll.GroupBy(r => FolderKey(r.Entry)).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
                _importFolders.Add(new PickRow<string>(g.Key, g.Key, "", g.Count()) { On = !keep.Contains(g.Key) });
            RefilterImport();
        }

        /// <summary>Sample entries the Studio sets, as it has no repository on disk.</summary>
        internal List<LibraryEntry>? DemoLibrary { get; set; }

        private static string FolderKey(LibraryEntry e) => RepoName(e.Repository) + (e.Folder.Length > 0 ? " / " + e.Folder.Replace('\\', '/') : "");

        private void RefilterImport()
        {
            var on = new HashSet<string>(_importFolders.Where(f => f.On).Select(f => f.Item));
            _importRows.Clear();
            foreach (var r in _importAll) if (on.Contains(FolderKey(r.Entry))) _importRows.Add(r);
            CountImport();
        }

        private void CountImport()
        {
            int on = _importRows.Count(r => r.On);
            _importCount.Text = Tr.F("{0} of {1} files ticked", on, _importRows.Count);
            if (_shownTab == 1) Status(_prefs.Repositories.Count == 0 && DemoLibrary == null ? Tr.T("Add a repository to list its families.") : Tr.F("{0} families selected to import", on));
        }

        private void Import()
        {
            var rows = _importRows.Where(r => r.On).ToList();
            if (rows.Count == 0) { Status("Tick the families to import.", Tone.Warn); return; }
            var newer = rows.Where(r => int.TryParse(r.Version, out var y) && y > _model.RevitYear).ToList();
            if (newer.Count > 0) { Status(Tr.F("{0} files are from a newer Revit and can't be loaded here. Untick them.", newer.Count), Tone.Warn); return; }
            var r = _model.LoadFamilies(rows.Select(x => x.Entry.Path).ToList(), f => Progress(f));
            Progress(-1);
            Finish("Import", r, "Loaded {0} families.");
        }
    }
}
