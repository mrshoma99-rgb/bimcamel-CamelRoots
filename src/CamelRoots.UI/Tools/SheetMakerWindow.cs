using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>A sheet on the staging grids.</summary>
    internal sealed class SheetRow : Notify
    {
        private bool _on;
        private readonly Func<long, string> _viewName, _revisionName;

        public SheetRow(StagedSheet s, Func<long, string> viewName, Func<long, string> revisionName)
        {
            Sheet = s;
            _viewName = viewName;
            _revisionName = revisionName;
        }

        public StagedSheet Sheet { get; }
        public bool On { get => _on; set => Set(ref _on, value); }
        public StageState State => Sheet.State;
        public string Number { get => Sheet.Number; set { Sheet.Number = (value ?? "").Trim(); Changed(); } }
        public string Name { get => Sheet.Name; set { Sheet.Name = value ?? ""; Changed(); } }

        public string this[string key]
        {
            get => Sheet.Values[key];
            set { Sheet.Values[key] = value ?? ""; Changed(); }
        }

        public string Template { get; set; } = "";
        public string ViewsText => Sheet.Views.Count == 0 ? "" : string.Join(", ", Sheet.Views.Select(_viewName));
        public string RevisionsText => string.Join(", ", Sheet.Revisions.Select(_revisionName));
        public string CloudsText => string.Join(", ", Clouds.Select(_revisionName));
        public List<long> Clouds { get; } = new List<long>();

        public void Changed()
        {
            foreach (var n in new[] { nameof(State), nameof(Number), nameof(Name), "Item[]", nameof(ViewsText), nameof(RevisionsText) }) Raise(n);
        }
    }

    /// <summary>
    /// Sheet Maker: every sheet and placeholder on staging grids. Sheet List creates, copies,
    /// renames and numbers sheets; View List puts views on them; Revision List gives them
    /// revisions; Placeholder Sheets does the same for placeholders. Apply writes it all at once.
    /// </summary>
    internal sealed partial class SheetMakerWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly List<SheetRow> _all = new List<SheetRow>();
        private readonly List<ViewItem> _views;
        private readonly Dictionary<long, ViewItem> _viewById;
        private readonly HashSet<long> _repeatable;
        private List<RevisionItem> _revisionList = new List<RevisionItem>();
        private Dictionary<long, RevisionItem> _revisionById = new Dictionary<long, RevisionItem>();
        private readonly List<KeyValuePair<string, long>> _titleBlocks;
        private long _titleBlock = -1;
        private List<KeyValuePair<string, List<long>>> _sets = new List<KeyValuePair<string, List<long>>>();
        private readonly List<string> _paramNames;
        private readonly List<string> _columns = new List<string>();
        private readonly List<string> _placeholderColumns = new List<string>();
        private int _tab;

        public SheetMakerWindow(IModel model, IntPtr owner)
            : base("Sheet Maker", "Sheets, views on sheets and revisions, staged then applied", "Fam.Views", Glyphs.SheetMaker, owner, 1180, 720)
        {
            _model = model;
            _titleBlocks = model.TitleBlocks().OrderBy(t => t.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (_titleBlocks.Count > 0) _titleBlock = _titleBlocks[0].Value;
            _views = model.Views().Where(v => !v.IsSheet && !v.IsTemplate).ToList();
            _viewById = _views.ToDictionary(v => v.Id);
            _repeatable = new HashSet<long>(_views.Where(v => v.Kind == "Schedule" || v.Kind == "Legend").Select(v => v.Id));
            _paramNames = model.SheetParameters();
            _sets = model.PrintSets();
            Load();

            AddTab("Sheet List", () => SheetsTab(false));
            AddTab("View List", ViewsTab);
            AddTab("Revision List", RevisionsTab);
            AddTab("Placeholder Sheets", () => SheetsTab(true));
            UseSteps();
            AddAction(Ui.Button("Apply", Apply, Weight.Primary, Glyphs.Tick, "Write every staged change to the model as one undo step"));
            Counts();
        }

        protected override void OnTabShown(int index)
        {
            _tab = index;
            Refilter();
            Counts();
        }

        protected override void SaveProfile(IDictionary<string, string> values)
        {
            values["columns"] = string.Join("|", _columns);
            values["placeholderColumns"] = string.Join("|", _placeholderColumns);
        }

        protected override void LoadProfile(IReadOnlyDictionary<string, string> values)
        {
            if (values.TryGetValue("columns", out var c)) SetColumns(false, c.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
            if (values.TryGetValue("placeholderColumns", out var p)) SetColumns(true, p.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
        }

        // ── Loading and counts ───────────────────────────────────────────────

        private string ViewName(long id) => _viewById.TryGetValue(id, out var v) ? v.Name : id.ToString(CultureInfo.InvariantCulture);

        private string RevisionName(long id) =>
            _revisionById.TryGetValue(id, out var r) ? (r.Number.Length > 0 ? r.Number : r.Sequence.ToString(CultureInfo.CurrentCulture)) : "?";

        private void Load()
        {
            _revisionList = _model.Revisions();
            _revisionById = _revisionList.ToDictionary(r => r.Id);
            var wanted = _paramNames;
            _all.Clear();
            foreach (var s in _model.Sheets(wanted).OrderBy(s => s.Number, NaturalComparer.Instance))
            {
                var row = new SheetRow(StagedSheet.Existing(s.Id, s.Number, s.Name, s.IsPlaceholder, s.Values, s.Views, s.Additional), ViewName, RevisionName);
                row.Clouds.AddRange(s.FromClouds);
                Track(row);
            }
        }

        private SheetRow Track(SheetRow r)
        {
            r.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(SheetRow.State) || e.PropertyName == nameof(SheetRow.On)) Counts(); };
            _all.Add(r);
            return r;
        }

        private SheetRow Add(StagedSheet s, string template = "")
        {
            var row = Track(new SheetRow(s, ViewName, RevisionName) { Template = template });
            return row;
        }

        private bool PlaceholderTab => _tab == 3;

        /// <summary>The rows the open tab works on: sheets, or placeholders.</summary>
        private IEnumerable<SheetRow> Scope => _all.Where(r => r.Sheet.IsPlaceholder == PlaceholderTab);

        private List<SheetRow> Ticked => Scope.Where(r => r.On).ToList();

        private void Counts()
        {
            var rows = Scope.ToList();
            var c = StageCounts.Of(rows.Select(r => (r.State, r.On)));
            var problems = SheetStage.Problems(_all.Select(r => r.Sheet).ToList());
            var clashes = SheetStage.ViewClashes(_all.Select(r => r.Sheet).ToList(), _repeatable);
            int attention = problems.Count + clashes.Count;
            Status(StageText(c) + (attention > 0 ? " · " + Tr.F("{0} need attention", attention) : ""), attention > 0 ? Tone.Warn : Tone.Neutral);
        }

        // ── Apply ────────────────────────────────────────────────────────────

        private void Apply()
        {
            var staged = _all.Select(r => r.Sheet).ToList();
            var clashes = SheetStage.ViewClashes(staged, _repeatable);
            if (clashes.Count > 0)
            {
                var first = clashes.First();
                Status(Tr.F("{0} is on {1} sheets. A view can sit on one sheet only; take it off the others first.", ViewName(first.Key), first.Value.Count), Tone.Bad);
                return;
            }
            var plan = SheetStage.Plan(staged, out var problems);
            if (plan.Count == 0)
            {
                Status(problems.Count > 0 ? Tr.F("{0} rows need attention before Apply: {1}", problems.Count, problems.First().Value) : Tr.T("Nothing to apply: no sheet is new, changed or marked for deleting."), Tone.Warn);
                return;
            }
            int deletes = plan.Count(c => c.Kind == SheetChangeKind.Delete);
            if (deletes > 0 && !Confirm(Tr.F("Apply deletes {0} sheets and the views placed on them stay unplaced. Go on?", deletes), "Apply")) return;

            var r = _model.ApplySheets(plan, _titleBlock, f => Progress(f));
            Progress(-1);
            // Rows with a problem stay staged; everything else reloads from the model.
            var keep = _all.Where(x => problems.ContainsKey(x.Sheet)).ToList();
            Load();
            foreach (var k in keep.Where(k => k.Sheet.Id == 0)) Track(k);
            Refilter();
            if (r.Failures.Count == 0) Status(Tr.F("Applied {0} changes.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Applied {0} changes; {1} need attention.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Sheet Maker", string.Join("\n", r.Failures.Take(60)));
            }
        }

        // ── Shared pieces ────────────────────────────────────────────────────

        private FrameworkElement SetFilter(Action<HashSet<long>?> changed)
        {
            var names = new List<string> { Tr.T("All sheets") };
            names.AddRange(_sets.Select(s => s.Key));
            var combo = Ui.Combo(names, names[0], v =>
            {
                var set = _sets.FirstOrDefault(s => s.Key == v);
                changed(set.Key == null ? null : new HashSet<long>(set.Value));
            }, 200);
            System.Windows.Automation.AutomationProperties.SetName(combo, "Filter by V/S Set");
            var row = Widgets.Row(Ui.Label("Filter by V/S Set"), combo);
            row.VerticalAlignment = VerticalAlignment.Center;
            return row;
        }

        private static DataGridTextColumn ReadOnly(string header, string binding, double width = double.NaN, bool star = false)
        {
            var c = star ? Ui.Column(header, binding, 1, star: true) : Ui.Column(header, binding, width);
            c.IsReadOnly = true;
            return c;
        }
    }
}
