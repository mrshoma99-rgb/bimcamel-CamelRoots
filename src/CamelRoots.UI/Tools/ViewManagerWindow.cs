using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Text;
using CamelRoots.Core.Views;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>A view or template on the staging grids.</summary>
    internal sealed class ViewStageRow : Notify
    {
        private bool _on;
        public ViewStageRow(StagedView v, ViewRecord rec) { View = v; Record = rec; }
        public StagedView View { get; }
        public ViewRecord Record { get; }
        public bool On { get => _on; set => Set(ref _on, value); }
        public StageState State => View.State;
        public string Name { get => View.Name; set { View.Name = value ?? ""; Changed(); } }
        public string Kind => View.Kind;
        public string Template => View.Id == 0 ? Tr.T("(copy)") : Record.Template;
        public string Sheet => View.Id == 0 ? "" : Record.Sheet;
        public string Discipline => Record.Discipline;
        public string Associated => View.IsTemplate ? Record.Associated.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
        public string Mode => View.Id > 0 ? "" : Tr.T(View.Mode == ViewDuplicate.AsDependent ? "As a dependent" : View.Mode == ViewDuplicate.WithDetailing ? "With detailing" : "Duplicate");

        public string this[string key]
        {
            get => View.Values[key];
            set { View.Values[key] = value ?? ""; Changed(); }
        }

        public void Changed()
        {
            foreach (var n in new[] { nameof(State), nameof(Name), "Item[]" }) Raise(n);
        }
    }

    /// <summary>
    /// View Manager: every view and view template on staging grids (rename, duplicate, delete,
    /// edit values, Excel), Template Transfer copies template properties onto other templates,
    /// and View Range edits plan view ranges in bulk. Apply writes the staged work at once.
    /// </summary>
    internal sealed partial class ViewManagerWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly List<ViewStageRow> _all = new List<ViewStageRow>();
        private readonly List<string> _paramNames;
        private readonly List<string> _columns = new List<string> { "Title on Sheet", "Sheet Number" };
        private List<KeyValuePair<string, List<long>>> _sets;
        private int _tab;

        public ViewManagerWindow(IModel model, IntPtr owner)
            : base("View Manager", "Views, templates and view ranges in bulk", "Fam.Views", Glyphs.ViewManager, owner, 1180, 720)
        {
            MinWidth = 960;
            MinHeight = 620;
            _model = model;
            _paramNames = model.ViewParameters();
            _columns.RemoveAll(c => !_paramNames.Contains(c));
            _sets = model.PrintSets();
            Load();

            AddTab("Views", ViewsTab);
            AddTab("View Templates", TemplatesTab);
            AddTab("Template Transfer", TransferTab);
            AddTab("View Range", RangeTab);
            UseSteps();
            AddAction(Ui.Button("Open", Open, Weight.Secondary, Glyphs.Open, "Open the highlighted view when this window closes"), 0);
            AddAction(Ui.Button("Apply", Apply, Weight.Primary, Glyphs.Tick, "Write every staged change to the model as one undo step"), 0, 1, 3);
            AddAction(Ui.Button("Transfer", Transfer, Weight.Primary, Glyphs.Tick, "Copy the ticked properties onto the ticked destination templates"), 2);
            Counts();
        }

        protected override void OnTabShown(int index)
        {
            _tab = index;
            Refilter();
            Counts();
        }

        protected override void SaveProfile(IDictionary<string, string> values) => values["columns"] = string.Join("|", _columns);

        protected override void LoadProfile(IReadOnlyDictionary<string, string> values)
        {
            if (values.TryGetValue("columns", out var c)) SetColumns(c.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));
        }

        private void Load()
        {
            _all.Clear();
            foreach (var r in _model.ViewRecords(_paramNames).OrderBy(r => r.Kind).ThenBy(r => r.Name, NaturalComparer.Instance))
                Track(new ViewStageRow(StagedView.Existing(r.Id, r.Name, r.Kind, r.IsTemplate, r.Values), r));
            LoadRanges();
        }

        private ViewStageRow Track(ViewStageRow r)
        {
            r.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(ViewStageRow.State) || e.PropertyName == nameof(ViewStageRow.On)) Counts(); };
            _all.Add(r);
            return r;
        }

        private bool TemplateTab => _tab == 1;
        private IEnumerable<ViewStageRow> Scope => _all.Where(r => r.View.IsTemplate == TemplateTab);
        private List<ViewStageRow> Ticked => Scope.Where(r => r.On).ToList();

        private void Counts()
        {
            if (_tab == 2) { Status(TransferStatus()); return; }
            if (_tab == 3) { RangeCounts(); return; }
            var c = StageCounts.Of(Scope.Select(r => (r.State, r.On)));
            var problems = ViewStage.Problems(_all.Select(r => r.View).ToList());
            Status(StageText(c) + (problems.Count > 0 ? " · " + Tr.F("{0} need attention", problems.Count) : ""), problems.Count > 0 ? Tone.Warn : Tone.Neutral);
        }

        private void Open()
        {
            var r = _viewGrid?.SelectedItem as ViewStageRow;
            if (r == null || r.View.Id == 0) { Status("Highlight a view to open.", Tone.Warn); return; }
            _model.OpenLater(r.View.Id);
            Close();
        }

        // ── Apply ────────────────────────────────────────────────────────────

        private void Apply()
        {
            var staged = _all.Select(r => r.View).ToList();
            var plan = ViewStage.Plan(staged, out var problems);
            var ranges = ChangedRanges(out var rangeProblems);
            if (plan.Count == 0 && ranges.Count == 0)
            {
                var why = problems.Count > 0 ? problems.First().Value : rangeProblems.Count > 0 ? rangeProblems[0] : Tr.T("Nothing to apply: no view is new, changed or marked for deleting.");
                Status(why, Tone.Warn);
                return;
            }
            int deletes = plan.Count(c => c.Kind == ViewChangeKind.Delete);
            if (deletes > 0 && !Confirm(Tr.F("Apply deletes {0} views. Their dependent views and the annotation drawn in them go too. Go on?", deletes), "Apply")) return;

            var failures = new List<string>();
            int written = 0;
            if (plan.Count > 0)
            {
                var r = _model.ApplyViews(plan, f => Progress(f));
                written += r.Written;
                failures.AddRange(r.Failures);
            }
            if (ranges.Count > 0)
            {
                var r = _model.SetViewRanges(ranges);
                written += r.Written;
                failures.AddRange(r.Failures);
            }
            Progress(-1);
            var keep = _all.Where(x => x.View.Id == 0 && problems.ContainsKey(x.View)).ToList();
            Load();
            foreach (var k in keep) Track(k);
            Refilter();
            failures.AddRange(rangeProblems);
            if (failures.Count == 0) Status(Tr.F("Applied {0} changes.", written), Tone.Good);
            else
            {
                Status(Tr.F("Applied {0} changes; {1} need attention.", written, failures.Count), Tone.Warn);
                _model.Report("CamelRoots View Manager", string.Join("\n", failures.Take(60)));
            }
        }

        // ── Shared pieces ────────────────────────────────────────────────────

        private FrameworkElement Filter(string label, IEnumerable<string> options, string all, Action<string?> changed, double width = 170)
        {
            var list = new List<string> { Tr.T(all) };
            list.AddRange(options.Where(o => o.Length > 0).Distinct().OrderBy(o => o, StringComparer.CurrentCultureIgnoreCase));
            var combo = Ui.Combo(list, list[0], v => changed(v == list[0] ? null : v), width);
            System.Windows.Automation.AutomationProperties.SetName(combo, label);
            return combo;
        }

        private static DataGridTextColumn ReadOnly(string header, string binding, double width = double.NaN, bool star = false)
        {
            var c = star ? Ui.Column(header, binding, 1, star: true) : Ui.Column(header, binding, width);
            c.IsReadOnly = true;
            return c;
        }

        /// <summary>Duplicate, Delete and Undo on the ticked rows of the open tab.</summary>
        private void DuplicateTicked(ViewDuplicate mode)
        {
            var ticked = Ticked.Where(r => r.View.Id > 0).ToList();
            if (ticked.Count == 0) { Status("Tick the views to duplicate.", Tone.Warn); return; }
            var made = new List<ViewStageRow>();
            foreach (var r in ticked)
                foreach (var v in ViewStage.Duplicate(r.View, mode, 1, _all.Select(a => a.View)))
                    made.Add(Track(new ViewStageRow(v, r.Record)));
            foreach (var r in _all) r.On = made.Contains(r);
            Refilter();
            Status(Tr.F("{0} copies staged. Rename them in the grid, then Apply.", made.Count), Tone.Good);
        }

        private void DeleteTicked()
        {
            var ticked = Ticked;
            if (ticked.Count == 0) { Status("Tick the views to delete.", Tone.Warn); return; }
            foreach (var r in ticked)
            {
                if (r.View.Id == 0) { _all.Remove(r); continue; }
                r.View.MarkedForDelete = true;
                r.Changed();
            }
            Refilter();
            Counts();
        }

        private void UndoTicked()
        {
            foreach (var r in Ticked)
            {
                if (r.View.Id == 0) { _all.Remove(r); continue; }
                r.View.Values.Revert();
                r.Changed();
            }
            Refilter();
            Counts();
        }

        private void ClearModifications()
        {
            foreach (var r in _all.ToList())
            {
                if (r.View.Id == 0) { _all.Remove(r); continue; }
                r.View.Values.Revert();
                r.Changed();
            }
            Refilter();
            Counts();
            Status("Staging cleared: nothing is waiting for Apply.");
        }

        private void RenameTicked()
        {
            var ticked = Ticked;
            if (ticked.Count == 0) { Status("Tick the views to rename.", Tone.Warn); return; }
            var prefix = Ui.Field("");
            var suffix = Ui.Field("");
            var find = Ui.Field("");
            var with = Ui.Field("");
            var w = SmallWindow(460);
            var ok = Ui.Button("Rename", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var body = Widgets.Stack(Ui.Labelled("Prefix", prefix, 100), Ui.Labelled("Suffix", suffix, 100), Ui.Labelled("Find", find, 100), Ui.Labelled("Replace with", with, 100));
            foreach (FrameworkElement c in body.Children) c.Margin = new Thickness(0, 8, 0, 0);
            w.Content = SmallBody(w, Ui.Text(Tr.F("Rename {0} views", ticked.Count), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            int n = BatchNames.Rename(ticked.Select(r => r.View.Values), StagedView.NameKey, prefix.Text, suffix.Text, find.Text, with.Text);
            foreach (var r in ticked) r.Changed();
            Status(Tr.F("{0} names changed.", n), Tone.Good);
        }

        private void BuildNameTicked()
        {
            var ticked = Ticked;
            if (ticked.Count == 0) { Status("Tick the views to name.", Tone.Warn); return; }
            var choices = new List<string> { StagedView.NameKey };
            choices.AddRange(_paramNames);
            var rule = new BuildRule(choices, BuildPart.Parameter(StagedView.NameKey));
            var w = SmallWindow(640);
            var ok = Ui.Button("Build Name", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            rule.Preview = (parts, sep) => string.Join("   ", ticked.Take(3).Select((r, i) => BatchNames.Build(r.View.Values, parts, sep, i)));
            w.Content = SmallBody(w, Ui.Text(Tr.F("Build the name of {0} views", ticked.Count), Ui.Body, "Text", FontWeights.SemiBold), rule.Build(), ok);
            if (w.ShowDialog() != true) return;
            int n = BatchNames.BuildAll(ticked.Select(r => r.View.Values).ToList(), StagedView.NameKey, rule.Parts, rule.Separator);
            foreach (var r in ticked) r.Changed();
            Status(Tr.F("{0} names changed.", n), Tone.Good);
        }
    }
}
