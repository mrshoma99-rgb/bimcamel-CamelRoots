using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Params;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Parameter Manager: see every project parameter, add shared parameters to many categories
    /// at once, create new shared parameters from a pasted list, and remove parameters in bulk.
    /// </summary>
    internal sealed partial class ParameterManagerWindow : ToolWindow
    {
        private sealed class ParamLine : Notify
        {
            private bool _on;
            public ParamLine(ProjectParam p) { Param = p; }
            public ProjectParam Param { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Name => Param.Name;
            public string Kind => Tr.T(Param.Instance ? "Instance" : "Type");
            public string Shared => Param.Shared ? "Shared" : "Project";
            public string DataType => Param.DataType;
            public string Group => Param.Group;
            public string Categories => Param.Categories.Count <= 3 ? string.Join(", ", Param.Categories) : Tr.F("{0} categories", Param.Categories.Count);
        }

        private sealed class NewLine
        {
            public string Name { get; set; } = "";
            public string Type { get; set; } = "";
            public string Group { get; set; } = "";
            public string Problem { get; set; } = "";
        }

        private readonly IModel _model;
        private readonly ObservableCollection<ParamLine> _project = new ObservableCollection<ParamLine>();
        private readonly ObservableCollection<PickRow<SharedDef>> _defs = new ObservableCollection<PickRow<SharedDef>>();
        private readonly ObservableCollection<PickRow<long>> _cats = new ObservableCollection<PickRow<long>>();
        private readonly ObservableCollection<NewLine> _newLines = new ObservableCollection<NewLine>();
        private readonly TextBlock _projectCount = Ui.Text("", Ui.Small, "Faint");
        private readonly TextBlock _newCount = Ui.Text("", Ui.Small, "Faint");
        private List<ParamLine> _allProject = new List<ParamLine>();
        private SearchQuery _search = SearchQuery.Empty;
        private string _file;
        private TextBox? _fileField;
        private bool _instance = true;
        private string _group = "";
        private string _pasted = "";
        private string _newGroup = "BIMCamel";
        private List<NewParameter> _parsed = new List<NewParameter>();

        public ParameterManagerWindow(IModel model, IntPtr owner)
            : base("Parameter Manager", "Project and shared parameters in bulk", "Fam.Data", Glyphs.Parameters, owner)
        {
            _model = model;
            _file = model.SharedParameterFile ?? "";

            AddTab("Project parameters", ProjectTab);
            AddTab("Add from shared file", AddTab_);
            AddTab("Create shared parameters", CreateTab);

            AddAction(Ui.Button("Remove ticked", RemoveTicked, Weight.Danger, Glyphs.Bin, "Delete the ticked parameters and their values from the project"), 0);
            AddAction(Ui.Button("Add to project", AddToProject, Weight.Primary, Glyphs.Add), 1);
            AddAction(Ui.Button("Create in shared file", CreateInFile, Weight.Primary, Glyphs.Add), 2);
            LoadProject();
        }

        protected override void OnTabShown(int index)
        {
            if (index == 1 && _defs.Count == 0) LoadFile();
            if (index == 2) PreviewNew();
        }

        // ── Project parameters ──

        private UIElement ProjectTab()
        {
            var grid = Ui.Grid(readOnly: false);
            grid.Columns.Add(Ui.CheckColumn("On"));
            foreach (var (h, b, w) in new[] { ("Name", "Name", 0.0), ("Kind", "Kind", 90.0), ("", "Shared", 80.0), ("Data type", "DataType", 120.0), ("Group under", "Group", 150.0), ("Categories", "Categories", 0.0) })
            {
                var c = w == 0 ? Ui.Column(h, b, 1, star: true) : Ui.Column(h, b, w);
                c.IsReadOnly = true;
                grid.Columns.Add(c);
            }
            grid.ItemsSource = _project;
            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search parameters", 260);
            var head = ToolWindow.ListHeader("Parameters in the project", _projectCount, search);
            return Widgets.Fill(grid, head);
        }

        private void LoadProject()
        {
            _allProject = _model.ProjectParameters().OrderBy(p => p.Name, NaturalComparer.Instance).Select(p => new ParamLine(p)).ToList();
            Refilter();
        }

        private void Refilter()
        {
            _project.Clear();
            foreach (var p in _allProject) if (_search.Matches(p.Name + " " + p.Group + " " + p.Categories)) _project.Add(p);
            _projectCount.Text = Tr.F("{0} of {1}", _project.Count, _allProject.Count);
            Status(Tr.F("{0} shared and {1} project parameters.", _allProject.Count(p => p.Param.Shared), _allProject.Count(p => !p.Param.Shared)));
        }

        private void RemoveTicked()
        {
            var names = _allProject.Where(p => p.On).Select(p => p.Name).ToList();
            if (names.Count == 0) { Status("Tick the parameters to remove.", Tone.Warn); return; }
            if (MessageBox.Show(this, Tr.F("Remove {0} and every value they hold?", Params(names.Count)) + "\n\n" + string.Join("\n", names.Take(20)) + (names.Count > 20 ? "\n…" : ""),
                    Tr.T("Parameter Manager"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            var r = _model.RemoveParameters(names);
            Report(r, "Removed");
            LoadProject();
        }

        // ── Add from shared file ──

        private UIElement AddTab_()
        {
            _fileField = Ui.Field(_file, "Shared parameter file (.txt)");
            _fileField.IsReadOnly = true;
            var browse = Ui.Button("Browse…", Browse, glyph: Glyphs.Folder);
            browse.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(browse, Dock.Right);
            var fileRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            fileRow.Children.Add(browse);
            fileRow.Children.Add(_fileField);

            var defs = Widgets.TickList("Shared parameters", _defs, null, out _, "", showDetail: true, detailHeader: "Type · group");
            var cats = Widgets.TickList("Categories", _cats, null, out _, "");

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Bind as"));
            o.Children.Add(Ui.Segments(new[] { "Instance", "Type" }, 0, i => _instance = i == 0));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Group parameter under"));
            var groups = _model.ParameterGroups();
            _group = groups.FirstOrDefault(g => g == "Identity Data") ?? groups.FirstOrDefault() ?? "";
            o.Children.Add(Ui.Combo(groups, _group, v => _group = v));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Muted("Parameters already in the project are skipped. Categories that cannot take parameters are not listed."));

            var lists = Widgets.ColumnsSized(14, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, defs, cats);
            return Widgets.Fill(ToolWindow.DataWithOptions(lists, o), fileRow);
        }

        private void Browse()
        {
            var dlg = new OpenFileDialog { Filter = "Shared parameter file (*.txt)|*.txt|All files|*.*" };
            if (_file.Length > 0 && File.Exists(_file)) dlg.InitialDirectory = Path.GetDirectoryName(_file);
            if (dlg.ShowDialog(this) != true) return;
            _file = dlg.FileName;
            if (_fileField != null) _fileField.Text = _file;
            LoadFile();
        }

        private void LoadFile()
        {
            _defs.Clear();
            if (_cats.Count == 0)
                foreach (var c in _model.BindableCategories()) _cats.Add(new PickRow<long>(c.Value, c.Key));
            if (_file.Length == 0) { Status("Choose a shared parameter file.", Tone.Warn); return; }
            List<SharedDef> defs;
            try { defs = _model.ReadSharedFile(_file); }
            catch (Exception ex) { Status(Tr.F("Could not read the file: {0}", ex.Message), Tone.Bad); return; }
            var existing = new HashSet<Guid>(_model.ProjectParameters().Where(p => p.Guid.HasValue).Select(p => p.Guid!.Value));
            foreach (var d in defs.OrderBy(d => d.Group).ThenBy(d => d.Name, NaturalComparer.Instance))
                if (!existing.Contains(d.Guid)) _defs.Add(new PickRow<SharedDef>(d, d.Name, d.DataType + " · " + d.Group));
            Status(Tr.F("{0} parameters in {1}; {2} already in the project.", defs.Count, Path.GetFileName(_file), defs.Count - _defs.Count));
        }

        private void AddToProject()
        {
            var guids = _defs.Where(d => d.On).Select(d => d.Item.Guid).ToList();
            var cats = _cats.Where(c => c.On).Select(c => c.Item).ToList();
            if (guids.Count == 0) { Status("Tick the shared parameters to add.", Tone.Warn); return; }
            if (cats.Count == 0) { Status("Tick the categories to add them to.", Tone.Warn); return; }
            var r = _model.Bind(_file, guids, cats, _instance, _group);
            Report(r, "Added");
            LoadProject();
            LoadFile();
        }

        // ── Create ──

        private UIElement CreateTab()
        {
            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("Name", "Name", 1, star: true));
            grid.Columns.Add(Ui.Column("Type", "Type", 110));
            grid.Columns.Add(Ui.Column("Group in file", "Group", 140));
            grid.Columns.Add(Ui.Column("", "Problem", 1, star: true));
            grid.ItemsSource = _newLines;
            var data = Widgets.Fill(grid, ToolWindow.ListHeader("Parameters to create", _newCount));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Paste or type"));
            o.Children.Add(Ui.Muted("One per line: name, type, group. Paste three columns from Excel, or separate with ; or ,. Type defaults to Text."));
            var paste = Ui.Field(_pasted);
            paste.AcceptsReturn = true;
            paste.AcceptsTab = true;
            paste.Height = 200;
            paste.Margin = new Thickness(0, 8, 0, 8);
            paste.VerticalContentAlignment = VerticalAlignment.Top;
            paste.FontFamily = new System.Windows.Media.FontFamily("Consolas");
            paste.TextChanged += (s, e) => { _pasted = paste.Text; PreviewNew(); };
            System.Windows.Automation.AutomationProperties.SetName(paste, "Definitions");
            o.Children.Add(paste);
            var group = Ui.Field(_newGroup);
            group.TextChanged += (s, e) => { _newGroup = group.Text.Trim().Length == 0 ? "General" : group.Text.Trim(); PreviewNew(); };
            o.Children.Add(Ui.Labelled("Default group", group, 100));
            o.Children.Add(Ui.Muted("Written to the shared parameter file chosen on the previous tab. Add them to categories there afterwards."));
            return ToolWindow.DataWithOptions(data, o);
        }

        private void PreviewNew()
        {
            List<string> existing;
            try { existing = _file.Length > 0 && File.Exists(_file) ? _model.ReadSharedFile(_file).Select(d => d.Name).ToList() : new List<string>(); }
            catch (Exception) { existing = new List<string>(); }
            _parsed = ParamDefinitions.Parse(_pasted, _newGroup, new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase));
            _newLines.Clear();
            foreach (var p in _parsed) _newLines.Add(new NewLine { Name = p.Name, Type = ParamDefinitions.Label(p.Kind), Group = p.Group, Problem = p.Problem ?? "" });
            int ok = _parsed.Count(p => p.Problem == null);
            _newCount.Text = Tr.F("{0} of {1} can be created", ok, _parsed.Count);
            if (_file.Length == 0) Status("Choose a shared parameter file on the previous tab first.", Tone.Warn);
            else Status(_parsed.Count == 0 ? "Paste a list of parameters." : ok == _parsed.Count ? Tr.F("{0} ready.", Params(ok)) : Tr.F("{0} lines have a problem and will be skipped.", _parsed.Count - ok), ok == _parsed.Count ? Tone.Neutral : Tone.Warn);
        }

        private void CreateInFile()
        {
            var good = _parsed.Where(p => p.Problem == null).ToList();
            if (_file.Length == 0) { Status("Choose a shared parameter file first.", Tone.Warn); return; }
            if (good.Count == 0) { Status("Nothing to create.", Tone.Warn); return; }
            var r = _model.CreateShared(_file, good);
            Report(r, "Created");
            _defs.Clear();
            PreviewNew();
        }

        private static string Params(int n) => n == 1 ? Tr.T("1 parameter") : Tr.F("{0} parameters", n);

        private void Report(WriteResult r, string verb)
        {
            if (r.Failures.Count == 0) Status(Tr.T(verb) + " " + Params(r.Written) + ".", Tone.Good);
            else
            {
                Status(Tr.F("{0} {1}; {2} failed.", Tr.T(verb), r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Parameter Manager", string.Join("\n", r.Failures.Take(30)));
            }
        }
    }
}
