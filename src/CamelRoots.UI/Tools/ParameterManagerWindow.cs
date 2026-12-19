using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Params;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>A parameter on the staging grids.</summary>
    internal sealed class StageRow : Notify
    {
        private bool _on;
        public StageRow(StagedParam p) { Param = p; }
        public StagedParam Param { get; }
        public bool On { get => _on; set => Set(ref _on, value); }
        public StageState State => Param.State;
        public bool IsNew => !Param.Exists;
        public string Name { get => Param.Name; set { if (IsNew) { Param.Name = value.Trim(); Changed(); } } }
        public string DataType { get => Param.DataType; set { if (IsNew) { Param.DataType = value; Changed(); } } }
        public string Group { get => Param.Group; set { Param.Group = value; Changed(); } }
        public string Kind { get => Tr.T(Param.Instance ? "Instance" : "Type"); set { Param.Instance = value == Tr.T("Instance"); Changed(); } }
        public string Source => Tr.T(Param.Shared ? "Shared" : "Project");
        public string CategoriesText => Param.Categories.Count == 0 ? Tr.T("None yet") : Param.Categories.Count <= 3 ? string.Join(", ", Param.Categories.OrderBy(c => c)) : Tr.F("{0} categories", Param.Categories.Count);
        public void Changed()
        {
            foreach (var n in new[] { nameof(State), nameof(Name), nameof(DataType), nameof(Group), nameof(Kind), nameof(CategoriesText) }) Raise(n);
        }
    }

    /// <summary>
    /// Parameter Manager: stage new and changed project parameters on a grid, give them
    /// categories, then Apply writes everything at once. A third tab edits shared parameter files.
    /// </summary>
    internal sealed partial class ParameterManagerWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly List<StageRow> _all = new List<StageRow>();
        private readonly ObservableCollection<StageRow> _rows = new ObservableCollection<StageRow>();
        private readonly ObservableCollection<StageRow> _catRows = new ObservableCollection<StageRow>();
        private readonly List<string> _groups;
        private readonly List<KeyValuePair<string, long>> _bindable;
        private readonly List<string> _types = Enum.GetValues(typeof(SpecKind)).Cast<SpecKind>().Select(ParamDefinitions.Label).ToList();
        private string _file;
        private string _fileGroup = "CamelRoots";
        private bool _showExisting = true;
        private SearchQuery _search = SearchQuery.Empty;
        private SearchQuery _catSearch = SearchQuery.Empty;
        private DataGrid _grid = null!, _catGrid = null!;
        private readonly TextBlock _catList = Ui.Text("", Ui.Small, "Text", wrap: true);

        public ParameterManagerWindow(IModel model, IntPtr owner)
            : base("Parameter Manager", "Project and shared parameters in bulk", "Fam.Data", Glyphs.Parameters, owner)
        {
            _model = model;
            _file = model.SharedParameterFile ?? "";
            _groups = model.ParameterGroups();
            _bindable = model.BindableCategories();
            Load();

            AddTab("Parameters", ParametersTab);
            AddTab("Categories", CategoriesTab);
            AddTab("Shared Editor", SharedTab);
            UseSteps();
            AddAction(Ui.Button("Apply", Apply, Weight.Primary, Glyphs.Tick, "Write every staged change to the model"), 0, 1);
            AddAction(Ui.Button("Save file", SaveShared, Weight.Primary, Glyphs.Save, "Save the shared parameter file"), 2);
            Counts();
        }

        protected override void OnTabShown(int index)
        {
            if (index == 1) RefilterCats();
            if (index == 2) LoadShared();
            Counts();
        }

        private void Load()
        {
            _all.Clear();
            foreach (var p in _model.ProjectParameters().OrderBy(p => p.Name, NaturalComparer.Instance))
                Track(new StageRow(StagedParam.Existing(p.Name, p.DataType, p.Group, p.Instance, p.Shared, p.Guid, p.Categories)));
        }

        private StageRow Track(StageRow r)
        {
            r.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(StageRow.State) || e.PropertyName == nameof(StageRow.On)) Counts(); };
            _all.Add(r);
            return r;
        }

        private IEnumerable<StageRow> Ticked => _all.Where(r => r.On);

        private void Counts()
        {
            var visible = new HashSet<StageRow>(_rows);
            var c = ParamStage.Counts(_all.Select(r => (r.Param, r.On)));
            var (_, problems) = ParamStage.Plan(_all.Select(r => r.Param));
            Status(StageText(c) + (problems.Count > 0 ? " · " + Tr.F("{0} need attention", problems.Count) : ""), problems.Count > 0 ? Tone.Warn : Tone.Neutral);
        }

        // ── Parameters ───────────────────────────────────────────────────────

        private UIElement ParametersTab()
        {
            var file = FileRow();
            var add = Ui.Button("New", NewParam, Weight.Secondary, Glyphs.Add, "Add a new parameter to the grid");
            var batch = Widgets.MenuButton("Batch Actions", null,
                ("Duplicate ticked", (Action)DuplicateTicked),
                ("Delete ticked", DeleteTicked),
                ("Set ticked to Instance", () => SetKind(true)),
                ("Set ticked to Type", () => SetKind(false)),
                ("Undo changes on ticked", UndoTicked));
            var io = Widgets.MenuButton("Import/Export", null,
                ("Import from a shared parameter file…", (Action)ImportShared),
                ("Export ticked to a shared parameter file…", ExportShared),
                ("Import from Excel…", ImportExcel),
                ("Export ticked to Excel…", ExportExcel));
            var modify = Ui.Button("Modify", ModifyNames, Weight.Secondary, Glyphs.Pencil, "Prefix, suffix or replace text in the names of ticked new parameters");
            var existing = Ui.Check("Show existing parameters", _showExisting, v => { _showExisting = v; Refilter(); });
            existing.VerticalAlignment = VerticalAlignment.Center;
            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search parameters");
            var bar = Widgets.Toolbar(search, add, batch, io, modify, existing);

            _grid = Ui.Grid(readOnly: false);
            _grid.ItemsSource = _rows;
            _grid.SelectionMode = DataGridSelectionMode.Extended;
            _grid.Columns.Add(Ui.CheckColumn("On"));
            _grid.Columns.Add(Widgets.StateColumn());
            var name = Ui.Column("Parameter Name", nameof(StageRow.Name), 1, star: true);
            name.MinWidth = 200;
            _grid.Columns.Add(name);
            _grid.Columns.Add(ComboColumn("Data Type", nameof(StageRow.DataType), _types, 120));
            _grid.Columns.Add(ComboColumn("Group Under", nameof(StageRow.Group), _groups, 170));
            _grid.Columns.Add(ComboColumn("Instance/Type", nameof(StageRow.Kind), new[] { Tr.T("Instance"), Tr.T("Type") }, 110));
            var src = Ui.Column("Shared/Project", nameof(StageRow.Source), 110);
            src.IsReadOnly = true;
            _grid.Columns.Add(src);
            var cats = Ui.Column("Categories", nameof(StageRow.CategoriesText), 1, star: true);
            cats.IsReadOnly = true;
            _grid.Columns.Add(cats);
            // Only new parameters can be renamed or change their data type.
            _grid.BeginningEdit += (s, e) =>
            {
                if (e.Row.Item is StageRow r && !r.IsNew && (e.Column == name || (string)e.Column.Header == Tr.T("Data Type"))) e.Cancel = true;
            };
            Refilter();
            return Widgets.Fill(_grid, file, bar);
        }

        private static DataGridComboBoxColumn ComboColumn(string header, string binding, IEnumerable<string> items, double width) => new DataGridComboBoxColumn
        {
            Header = Tr.T(header),
            ItemsSource = items.ToList(),
            SelectedItemBinding = new Binding(binding) { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
            Width = width,
            ElementStyle = CenteredCombo(),
        };

        /// <summary>The read-only face of a combo cell, centred like the text cells beside it.</summary>
        private static Style CenteredCombo()
        {
            var st = new Style(typeof(ComboBox));
            st.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            st.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 0, 4, 0)));
            return st;
        }

        private UIElement FileRow()
        {
            var field = Ui.Field(_file, "Shared parameter file (.txt)");
            System.Windows.Automation.AutomationProperties.SetName(field, "Shared parameter file");
            field.TextChanged += (s, e) => _file = field.Text.Trim();
            var browse = Ui.Button("", () => { var f = PickFile(false); if (f != null) field.Text = f; }, glyph: Glyphs.Folder, tip: "Choose the shared parameter file");
            browse.Margin = new Thickness(6, 0, 0, 0);
            var group = Ui.Field(_fileGroup, width: 160);
            System.Windows.Automation.AutomationProperties.SetName(group, "Group in file");
            group.TextChanged += (s, e) => _fileGroup = group.Text.Trim().Length == 0 ? "CamelRoots" : group.Text.Trim();
            var groupBox = Ui.Labelled("Group in file", group, 96);
            groupBox.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(groupBox, Dock.Right);
            DockPanel.SetDock(browse, Dock.Right);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(groupBox);
            row.Children.Add(browse);
            var label = Ui.Label("New parameters go into");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(field);
            return row;
        }

        private void Refilter()
        {
            _rows.Clear();
            foreach (var r in _all)
            {
                if (!_showExisting && r.Param.Exists && r.State == StageState.Unchanged) continue;
                if (!_search.Matches(r.Name + " " + r.Group + " " + r.DataType + " " + string.Join(" ", r.Param.Categories))) continue;
                _rows.Add(r);
            }
            Counts();
        }

        private void NewParam()
        {
            var taken = new HashSet<string>(_all.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            var r = Track(new StageRow(StagedParam.New(NamePattern.Unique("New Parameter", taken), ParamDefinitions.Label(SpecKind.Text), _groups.FirstOrDefault(g => g == "Identity Data") ?? _groups.FirstOrDefault() ?? "", true)));
            r.On = true;
            Refilter();
            _grid.SelectedItem = r;
            _grid.ScrollIntoView(r);
            Status("New parameter added. Name it here, then give it categories on the next tab.");
        }

        private List<StageRow> TickedOrWarn(string what)
        {
            var t = Ticked.ToList();
            if (t.Count == 0) Status(Tr.F("Tick the parameters to {0}.", Tr.T(what)), Tone.Warn);
            return t;
        }

        private void DuplicateTicked()
        {
            var taken = new HashSet<string>(_all.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var r in TickedOrWarn("duplicate")) { r.On = false; Track(new StageRow(r.Param.Duplicate(taken)) { On = true }); }
            Refilter();
        }

        private void DeleteTicked()
        {
            foreach (var r in TickedOrWarn("delete")) { r.Param.MarkedForDelete = true; r.Changed(); }
            _all.RemoveAll(r => r.IsNew && r.Param.MarkedForDelete);
            Refilter();
        }

        private void SetKind(bool instance)
        {
            foreach (var r in TickedOrWarn("change")) { r.Param.Instance = instance; r.Changed(); }
        }

        private void UndoTicked()
        {
            foreach (var r in TickedOrWarn("put back")) { r.Param.Revert(); r.Changed(); }
            Counts();
        }

        private void ModifyNames()
        {
            var targets = Ticked.Where(r => r.IsNew).ToList();
            if (targets.Count == 0) { Status("Tick new parameters to rename. Parameters already in the project keep their names.", Tone.Warn); return; }
            var prefix = Ui.Field("", width: double.NaN);
            var suffix = Ui.Field("");
            var find = Ui.Field("");
            var with = Ui.Field("");
            var w = SmallWindow(460);
            var ok = Ui.Button("Modify", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var body = Widgets.Stack(Ui.Labelled("Prefix", prefix, 90), Ui.Labelled("Suffix", suffix, 90), Ui.Labelled("Find", find, 90), Ui.Labelled("Replace with", with, 90));
            foreach (FrameworkElement c in body.Children) c.Margin = new Thickness(0, 8, 0, 0);
            w.Content = SmallBody(w, Ui.Text(Tr.F("Rename {0} new parameters", targets.Count), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            int n = ParamStage.Modify(targets.Select(r => r.Param), prefix.Text, suffix.Text, find.Text, with.Text);
            foreach (var r in targets) r.Changed();
            Status(Tr.F("{0} names changed.", n), Tone.Good);
        }

        // ── Import and export ────────────────────────────────────────────────

        private string? PickFile(bool save, string filter = "Shared parameter file (*.txt)|*.txt|All files|*.*", string name = "")
        {
            FileDialog dlg = save ? new SaveFileDialog { Filter = filter, FileName = name } : (FileDialog)new OpenFileDialog { Filter = filter };
            if (_file.Length > 0 && File.Exists(_file)) dlg.InitialDirectory = Path.GetDirectoryName(_file);
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }

        private void ImportShared()
        {
            var path = PickFile(false);
            if (path == null) return;
            List<SharedDef> defs;
            try { defs = _model.ReadSharedFile(path); }
            catch (Exception ex) { Status(Tr.F("Could not read the file: {0}", ex.Message), Tone.Bad); return; }
            var have = new HashSet<string>(_all.Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            var rows = new ObservableCollection<PickRow<SharedDef>>(defs.Where(d => !have.Contains(d.Name)).OrderBy(d => d.Group).ThenBy(d => d.Name, NaturalComparer.Instance)
                .Select(d => new PickRow<SharedDef>(d, d.Name, d.Group + " · " + d.DataType)));
            if (rows.Count == 0) { Status("Every parameter in that file is already on the grid.", Tone.Warn); return; }
            var list = Widgets.TickList("Shared parameters", rows, null, out _, "", showDetail: true, detailHeader: "Group · type");
            ((FrameworkElement)list).Height = 380;
            var w = SmallWindow(560);
            var ok = Ui.Button("Import", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Path.GetFileName(path), Ui.Body, "Text", FontWeights.SemiBold), list, ok);
            if (w.ShowDialog() != true) return;
            _file = path;
            int n = 0;
            foreach (var d in rows.Where(r => r.On).Select(r => r.Item))
            {
                var type = ParamDefinitions.TryParseKind(d.DataType, out var k) ? ParamDefinitions.Label(k) : d.DataType;
                Track(new StageRow(StagedParam.New(d.Name, type, _groups.FirstOrDefault(g => g == "Identity Data") ?? _groups.FirstOrDefault() ?? "", true, d.Guid)) { On = true });
                n++;
            }
            Refilter();
            Status(Tr.F("{0} parameters imported. Give them categories on the Categories tab.", n), Tone.Good);
        }

        private void ExportShared()
        {
            var t = TickedOrWarn("export");
            if (t.Count == 0) return;
            var path = PickFile(true, name: "CamelRoots parameters.txt");
            if (path == null) return;
            try
            {
                var file = File.Exists(path) ? SharedParameterFile.Load(path) : new SharedParameterFile();
                var group = file.GroupNamed(_fileGroup);
                var taken = new HashSet<string>(file.Parameters.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
                int n = 0;
                foreach (var r in t)
                {
                    if (!taken.Add(r.Name)) continue;
                    var kind = ParamDefinitions.TryParseKind(r.DataType, out var k) ? k : SpecKind.Text;
                    file.Parameters.Add(new SharedParameter { Guid = r.Param.Guid ?? Guid.NewGuid(), Name = r.Name, DataType = ParamDefinitions.FileToken(kind), GroupId = group.Id });
                    n++;
                }
                file.Save(path);
                Status(Tr.F("Wrote {0} parameters to {1}.", n, Path.GetFileName(path)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private void ExportExcel()
        {
            var t = TickedOrWarn("export");
            if (t.Count == 0) return;
            var path = PickFile(true, "Excel workbook (*.xlsx)|*.xlsx", _model.Title + " - parameters.xlsx");
            if (path == null) return;
            try { ParamStage.WriteExcel(path, t.Select(r => r.Param)); Status(Tr.F("Wrote {0} parameters to {1}.", t.Count, Path.GetFileName(path)), Tone.Good); }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private void ImportExcel()
        {
            var path = PickFile(false, "Excel workbook (*.xlsx)|*.xlsx");
            if (path == null) return;
            var problems = new List<string>();
            List<StagedParam> read;
            try { read = ParamStage.ReadExcel(path, problems); }
            catch (Exception ex) { Status(Tr.F("Could not read the file: {0}", ex.Message), Tone.Bad); return; }
            var have = _all.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);
            int added = 0, updated = 0;
            foreach (var p in read)
            {
                if (have.TryGetValue(p.Name, out var row))
                {
                    // A row already on the grid takes the workbook's kind, group and categories.
                    row.Param.Instance = p.Instance;
                    if (p.Group.Length > 0) row.Param.Group = p.Group;
                    row.Param.Categories.Clear();
                    row.Param.Categories.UnionWith(p.Categories);
                    row.Changed();
                    updated++;
                }
                else { Track(new StageRow(p) { On = true }); added++; }
            }
            Refilter();
            Status(Tr.F("{0} new and {1} changed parameters staged from Excel.", added, updated) + (problems.Count > 0 ? " " + problems[0] : ""), problems.Count > 0 ? Tone.Warn : Tone.Good);
        }

        // ── Categories ───────────────────────────────────────────────────────

        private UIElement CategoriesTab()
        {
            var assign = Ui.Button("Assign Categories", AssignCategories, Weight.Primary, Glyphs.Add, "Choose the categories of the ticked parameters");
            var copy = Ui.Button("Copy to ticked", CopyCategories, Weight.Secondary, Glyphs.Copy, "Give the ticked parameters the categories of the highlighted one");
            var existing = Ui.Check("Show existing parameters", _showExisting, v => { _showExisting = v; RefilterCats(); Refilter(); });
            existing.VerticalAlignment = VerticalAlignment.Center;
            var search = Ui.Search(q => { _catSearch = SearchQuery.Parse(q); RefilterCats(); }, "Search parameters or categories");
            var bar = Widgets.Toolbar(search, assign, copy, existing);

            _catGrid = Ui.Grid(readOnly: false);
            _catGrid.ItemsSource = _catRows;
            _catGrid.Columns.Add(Ui.CheckColumn("On"));
            _catGrid.Columns.Add(Widgets.StateColumn());
            foreach (var (h, b, w) in new[] { ("Parameter Name", nameof(StageRow.Name), 0.0), ("Instance/Type", nameof(StageRow.Kind), 110.0), ("Categories", nameof(StageRow.CategoriesText), 0.0) })
            {
                var c = w == 0 ? Ui.Column(h, b, 1, star: true) : Ui.Column(h, b, w);
                c.IsReadOnly = true;
                _catGrid.Columns.Add(c);
            }
            _catGrid.SelectionChanged += (s, e) => ShowCats();

            var side = new StackPanel();
            side.Children.Add(Ui.Eyebrow("Categories of the highlighted parameter"));
            side.Children.Add(_catList);
            RefilterCats();
            return Widgets.Fill(ToolWindow.DataWithOptions(_catGrid, new ScrollViewer { Content = side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }), bar);
        }

        private void RefilterCats()
        {
            if (_catGrid == null) return;
            _catRows.Clear();
            foreach (var r in _all)
            {
                if (r.Param.MarkedForDelete) continue;
                if (!_showExisting && r.Param.Exists && r.State == StageState.Unchanged) continue;
                if (!_catSearch.Matches(r.Name + " " + string.Join(" ", r.Param.Categories))) continue;
                _catRows.Add(r);
            }
            ShowCats();
        }

        private void ShowCats()
        {
            var r = _catGrid?.SelectedItem as StageRow;
            _catList.Text = r == null ? Tr.T("Highlight a parameter to see its categories.") : r.Param.Categories.Count == 0 ? Tr.T("None yet") : string.Join("\n", r.Param.Categories.OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase));
        }

        private void AssignCategories()
        {
            var targets = Ticked.Where(r => !r.Param.MarkedForDelete).ToList();
            if (targets.Count == 0) { Status("Tick the parameters to give categories.", Tone.Warn); return; }
            // Start from the categories every ticked parameter already shares.
            var shared = new HashSet<string>(targets[0].Param.Categories, StringComparer.OrdinalIgnoreCase);
            foreach (var t in targets.Skip(1)) shared.IntersectWith(t.Param.Categories);
            var rows = new ObservableCollection<PickRow<CategoryInfo>>(_bindable.Select(c =>
            {
                var info = new CategoryInfo(c.Value, c.Key, false) { Discipline = DisciplineOf(c.Key) };
                return new PickRow<CategoryInfo>(info, c.Key, Tr.T(info.Discipline)) { On = shared.Contains(c.Key) };
            }));
            var list = Widgets.TickList("Categories", rows, null, out _, "", showDetail: true, detailHeader: "Discipline", discipline: c => c.Discipline, hideUnchecked: true);
            ((FrameworkElement)list).Height = 440;
            var w = SmallWindow(560);
            var ok = Ui.Button("OK", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.F("Categories for {0} parameters", targets.Count), Ui.Body, "Text", FontWeights.SemiBold), list, ok);
            if (w.ShowDialog() != true) return;
            var picked = rows.Where(r => r.On).Select(r => r.Name).ToList();
            foreach (var t in targets)
            {
                t.Param.Categories.Clear();
                t.Param.Categories.UnionWith(picked);
                t.Changed();
            }
            ShowCats();
            Status(Tr.F("{0} categories set on {1} parameters.", picked.Count, targets.Count), Tone.Good);
        }

        private static string DisciplineOf(string categoryName)
        {
            // Bindable categories come by name; their built-in names follow the usual pattern.
            var builtIn = "OST_" + categoryName.Replace(" ", "");
            return Disciplines.Of(builtIn);
        }

        private void CopyCategories()
        {
            if (!(_catGrid.SelectedItem is StageRow source)) { Status("Highlight the parameter to copy categories from.", Tone.Warn); return; }
            var targets = Ticked.Where(r => r != source && !r.Param.MarkedForDelete).ToList();
            if (targets.Count == 0) { Status("Tick the parameters to copy the categories to.", Tone.Warn); return; }
            foreach (var t in targets)
            {
                t.Param.Categories.Clear();
                t.Param.Categories.UnionWith(source.Param.Categories);
                t.Changed();
            }
            Status(Tr.F("Copied {0} categories from {1} to {2} parameters.", source.Param.Categories.Count, source.Name, targets.Count), Tone.Good);
        }

        // ── Apply ────────────────────────────────────────────────────────────

        private void Apply()
        {
            var (changes, problems) = ParamStage.Plan(_all.Select(r => r.Param));
            if (changes.Count == 0)
            {
                Status(problems.Count > 0 ? problems[0] : "Nothing to apply: no parameter is new, changed or marked for deleting.", Tone.Warn);
                return;
            }
            int deletes = changes.Count(c => c.Kind == ParamChangeKind.Delete);
            if (deletes > 0 && !Confirm(Tr.F("Apply deletes {0} parameters and every value they hold. Go on?", deletes), "Apply")) return;
            var r = _model.ApplyParameters(_file, _fileGroup, changes);
            r.Failures.InsertRange(0, problems);
            // New rows that could not go yet stay on the grid, to fix and apply again.
            var applied = new HashSet<StagedParam>(changes.Select(c => c.Param));
            var keep = _all.Where(x => x.IsNew && !applied.Contains(x.Param)).ToList();
            Load();
            foreach (var k in keep) _all.Add(k);
            Refilter();
            RefilterCats();
            if (r.Failures.Count == 0) Status(Tr.F("Applied {0} changes.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Applied {0} changes; {1} need attention.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Parameter Manager", string.Join("\n", r.Failures.Take(40)));
            }
        }
    }
}
