using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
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

        public FamilyEditorWindow(IModel model, IntPtr owner)
            : base("Family Editor", "Family types and parameters across many families", "Fam.Model", Glyphs.FamilyEditor, owner)
        {
            _model = model;
            foreach (var f in model.Families().OrderBy(f => f.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
                _families.Add(new PickRow<FamilyItem>(f, f.Name, f.Category, f.Types));
            SetBody(Build());
            AddAction(Ui.Button("Read parameters", LoadParams, glyph: Glyphs.Find, tip: "Open the ticked families and list their parameters"));
            AddAction(Ui.Button("Edit types", Edit, Weight.Primary, Glyphs.Table));
            Status(Tr.F("{0} editable families in the project. Tick some, then Read parameters.", _families.Count));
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
            Status(Tr.F("{0} parameters across {1} families. Tick the ones to edit.", list.Count, ids.Count));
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
