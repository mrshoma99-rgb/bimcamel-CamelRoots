using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
using CamelRoots.Core.Params;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Family Editor: family parameters of many loaded families, one row per family type, edited
    /// in a grid (or Excel) and written back into every family, which is then reloaded. Formula
    /// driven and reporting parameters are read-only.
    /// </summary>
    internal sealed partial class FamilyEditorWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly ObservableCollection<PickRow<FamilyItem>> _families = new ObservableCollection<PickRow<FamilyItem>>();
        private readonly ObservableCollection<PickRow<ParamInfo>> _params = new ObservableCollection<PickRow<ParamInfo>>();
        private List<long> _loadedFor = new List<long>();

        internal sealed class RenameRow : Notify
        {
            private string _next, _problem = "";
            public RenameRow(ParamInfo p) { Param = p; _next = p.Name; }
            public ParamInfo Param { get; }
            public string Current => Param.Name;
            public string Kind => Param.KindLabel;
            public string Next { get => _next; set => Set(ref _next, (value ?? "").Trim()); }
            public string Problem { get => _problem; set => Set(ref _problem, value); }
        }

        private readonly ObservableCollection<RenameRow> _renames = new ObservableCollection<RenameRow>();
        private readonly TextBlock _renameCount = Ui.Text("", Ui.Caption, "Muted");
        private string _find = "", _with = "";
        private TextBox? _findField, _withField;
        private UIElement? _editTab, _renameTab;

        public FamilyEditorWindow(IModel model, IntPtr owner)
            : base("Family Editor", "Export, import, rename and check families", "Fam.Model", Glyphs.FamilyEditor, owner, 1180, 760)
        {
            MinWidth = 960;
            MinHeight = 620;
            _model = model;
            foreach (var f in model.Families().OrderBy(f => f.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
                _families.Add(new PickRow<FamilyItem>(f, f.Name, f.Category, f.Types));
            AddTab("Export", ExportTab);
            AddTab("Import", ImportTab);
            AddTab("Edit", NamesTab);
            AddTab("Worksets", WorksetsTab);
            AddTab("Health", HealthTab);
            AddTab("Parameter Values", () => _editTab ??= Build());
            AddTab("Rename Parameters", () => _renameTab ??= BuildRename());
            AddAction(Ui.Button("Export", Export, Weight.Primary, Glyphs.Save, "Save the ticked families to their repository folders"), 0);
            AddAction(Ui.Button("Import", Import, Weight.Primary, Glyphs.Add, "Load the ticked family files into the project"), 1);
            AddAction(Ui.Button("Undo", UndoNames, Weight.Secondary, Glyphs.Undo, "Take back the last name change"), 2);
            AddAction(Ui.Button("Apply", ApplyNames, Weight.Primary, Glyphs.Tick, "Write the new names to the model"), 2);
            AddAction(Ui.Button("Apply", ApplyWorksets, Weight.Primary, Glyphs.Tick, "Move the changed elements to their worksets"), 3);
            AddAction(Ui.Button("Read parameters", LoadParams, glyph: Glyphs.Find, tip: "Open the ticked families and list their parameters"), 5, 6);
            AddAction(Ui.Button("Edit types", Edit, Weight.Primary, Glyphs.Table), 5);
            AddAction(Ui.Button("Rename in families", Rename, Weight.Primary, Glyphs.Rename, "Rename the parameters in every ticked family that has them"), 6);
        }

        protected override void OnTabShown(int index)
        {
            _shownTab = index;
            switch (index)
            {
                case 0: CountExport(); break;
                case 1: CountImport(); break;
                case 2: CountNames(); break;
                case 3: CountWs(); break;
                case 4: Status(_health.Any(h => h.Status.Length > 0) ? "" : Tr.F("{0} family types. Run Health Check to check them.", _health.Count)); break;
                default: Status(Tr.F("{0} editable families in the project. Tick some, then Read parameters.", _families.Count)); break;
            }
        }

        private UIElement Build()
        {
            var fams = Widgets.TickList("Families", _families, () => Status(_families.Count(f => f.On) + " families ticked. Read parameters to list what they share."), out _, "Types", showDetail: true, detailHeader: "Category");
            var ps = Widgets.TickList("Family parameters", _params, null, out _, "", showDetail: true, detailHeader: "Kind");
            var legend = Widgets.KindLegend();
            var right = Widgets.Fill(ps, legend);
            DockPanel.SetDock(legend, Dock.Bottom);
            var note = Ui.Muted("Each family is opened in the background, changed, and loaded back with its parameter values overwritten. Instances keep their placement. Formula-driven parameters are shown read-only.");
            note.Margin = new Thickness(0, 0, 0, 10);
            return Widgets.Fill(Widgets.ColumnsSized(14, new[] { new GridLength(1.1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, fams, right), note);
        }

        private List<long> Ticked() => _families.Where(f => f.On).Select(f => f.Item.Id).ToList();

        internal void LoadParams()
        {
            var ids = Ticked();
            if (ids.Count == 0) { Status("Tick the families first.", Tone.Warn); return; }
            var keep = new HashSet<string>(_params.Where(p => p.On).Select(p => p.Item.Key));
            var list = _model.FamilyParameters(ids, f => Progress(f));
            Progress(-1);
            _params.Clear();
            foreach (var p in list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
                _params.Add(new PickRow<ParamInfo>(p, p.Name, p.KindLabel, dot: Lists.KindBrush(p.Kind)) { On = keep.Contains(p.Key) });
            _loadedFor = ids;
            _renames.Clear();
            foreach (var p in list.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)) _renames.Add(new RenameRow(p));
            ApplyFind();
            Status(Tr.F("{0} parameters across {1} families. Tick the ones to edit.", list.Count, ids.Count));
        }

        // ── Rename parameters ──

        private UIElement BuildRename()
        {
            var g = Ui.Grid(readOnly: false);
            var cur = Ui.Column("Parameter", "Current", 1, star: true);
            cur.IsReadOnly = true;
            cur.MinWidth = 130;
            g.Columns.Add(cur);
            var kind = Ui.Column("Kind", "Kind", 110);
            kind.IsReadOnly = true;
            g.Columns.Add(kind);
            var next = Ui.Column("New name", "Next", 1, star: true);
            ((System.Windows.Data.Binding)next.Binding).UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged;
            g.Columns.Add(next);
            next.MinWidth = 130;
            var why = Ui.Column("Problem", "Problem", 1, star: true);
            why.MinWidth = 120;
            why.IsReadOnly = true;
            g.Columns.Add(why);
            g.ItemsSource = _renames;
            g.CellEditEnding += (s, e) => Dispatcher.BeginInvoke(new Action(() => CheckRenames()), System.Windows.Threading.DispatcherPriority.Background);
            var data = Widgets.Fill(g, ToolWindow.ListHeader("Family parameters", _renameCount));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Find and replace"));
            var find = _findField = Ui.Field("", "Find");
            find.TextChanged += (s, e) => { _find = find.Text; ApplyFind(); };
            var with = _withField = Ui.Field("", "Replace with");
            with.TextChanged += (s, e) => { _with = with.Text; ApplyFind(); };
            o.Children.Add(Ui.Labelled("Find", find, 96));
            o.Children.Add(Ui.Labelled("Replace with", with, 96));
            o.Children.Add(Ui.Muted("Fills every new name; type in the New name column for one-off changes. Case is ignored when finding."));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("How it works"));
            o.Children.Add(Ui.Muted("Read parameters on the ticked families first. Each family that has a parameter gets it renamed and is loaded back; formulas that use it follow. Shared parameters keep their name, which lives in the shared parameter file."));
            return ToolWindow.DataWithOptions(data, o);
        }

        private void ApplyFind()
        {
            if (_find.Length > 0) foreach (var r in _renames) r.Next = ParamRename.Replace(r.Current, _find, _with);
            CheckRenames();
        }

        private List<ParamRenameLine> CheckRenames()
        {
            var lines = _renames.Select(r => new ParamRenameLine(r.Current, r.Next)).ToList();
            int n = ParamRename.Check(lines, _renames.Select(r => r.Current).ToList());
            for (int i = 0; i < lines.Count; i++) _renames[i].Problem = lines[i].Problem == null ? "" : Tr.T(lines[i].Problem!);
            _renameCount.Text = _renames.Count == 0 ? "" : Tr.F("{0} of {1} renamed", n, _renames.Count);
            return lines;
        }

        private void Rename()
        {
            var ids = Ticked();
            if (ids.Count == 0) { Status("Tick the families first.", Tone.Warn); return; }
            if (!ids.SequenceEqual(_loadedFor)) LoadParams();
            var go = CheckRenames().Where(l => l.Changes).Select(l => new KeyValuePair<string, string>(l.Current, l.Next)).ToList();
            if (go.Count == 0) { Status("Type a new name, or use Find and replace.", Tone.Warn); return; }
            var r = _model.RenameFamilyParameters(ids, go, f => Progress(f));
            Progress(-1);
            if (r.Failures.Count == 0) Status(Tr.F("Renamed {0} parameters and reloaded the families.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Renamed {0} parameters; {1} could not be renamed.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Family Editor", string.Join("\n", r.Failures.Take(40)));
            }
            LoadParams();
        }

        private void Edit()
        {
            var ids = Ticked();
            if (ids.Count == 0) { Status("Tick the families first.", Tone.Warn); return; }
            if (!ids.SequenceEqual(_loadedFor)) LoadParams();
            var cols = _params.Where(p => p.On).Select(p => p.Item.ToColumn()).ToList();
            if (cols.Count == 0) { Status("Tick the parameters to edit.", Tone.Warn); return; }
            var table = _model.ReadFamilies(ids, cols, f => Progress(f));
            Progress(-1);
            var editor = new TableEditor(new[] { table }, this);
            if (editor.ShowDialog() != true) return;
            var set = TableDiff.Compute(new[] { table }, editor.Edited());
            if (set.Changes.Count == 0) { Status("Nothing changed."); return; }
            if (!ChangeReview.Confirm(set, this)) { Status("Nothing was written."); return; }
            var r = _model.ApplyFamilies(set.Changes, f => Progress(f));
            Progress(-1);
            if (r.Failures.Count == 0) Status(Tr.F("Wrote {0} values and reloaded the families.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Wrote {0} values; {1} could not be written.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Family Editor", string.Join("\n", r.Failures.Take(40)));
            }
        }
    }
}
