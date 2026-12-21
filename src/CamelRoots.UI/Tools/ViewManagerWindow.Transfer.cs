using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Text;
using CamelRoots.Core.Views;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>Template Transfer (origin, properties, destinations) and View Range (plan ranges in bulk).</summary>
    internal sealed partial class ViewManagerWindow
    {
        // ── Template Transfer ────────────────────────────────────────────────

        private readonly ObservableCollection<PickRow<ViewRecord>> _origins = new ObservableCollection<PickRow<ViewRecord>>();
        private readonly ObservableCollection<PickRow<TemplateProperty>> _properties = new ObservableCollection<PickRow<TemplateProperty>>();
        private readonly ObservableCollection<PickRow<ViewRecord>> _destinations = new ObservableCollection<PickRow<ViewRecord>>();
        private List<TemplateProperty> _allProperties = new List<TemplateProperty>();
        private DataGrid? _originGrid;
        private ViewRecord? _origin;
        private FilterMerge _merge = FilterMerge.AddAndOverwrite;
        private string? _originKind, _originDiscipline, _destKind, _destDiscipline;
        private SearchQuery _originSearch = SearchQuery.Empty;
        private bool _hideUncheckedProps, _hideUncheckedDest;

        private IEnumerable<ViewRecord> Templates => _all.Where(r => r.View.IsTemplate && r.View.Id > 0).Select(r => r.Record);

        private UIElement TransferTab()
        {
            // Origin: one template, picked by highlighting.
            var oDisc = Filter("Origin discipline", Templates.Select(t => t.Discipline), "All disciplines", d => { _originDiscipline = d; FillOrigins(); }, 140);
            var oKind = Filter("Origin view type", Templates.Select(t => t.Kind), "All view types", k => { _originKind = k; FillOrigins(); }, 140);
            var oSearch = Ui.Search(q => { _originSearch = SearchQuery.Parse(q); FillOrigins(); }, "Search templates");
            oSearch.Margin = new Thickness(0, 6, 0, 6);
            _originGrid = Ui.Grid();
            _originGrid.ItemsSource = _origins;
            _originGrid.SelectionMode = DataGridSelectionMode.Single;
            _originGrid.Columns.Add(ReadOnly("View Template", nameof(PickRow<ViewRecord>.Name), star: true));
            _originGrid.Columns.Add(ReadOnly("View Type", nameof(PickRow<ViewRecord>.Detail), 110));
            _originGrid.SelectionChanged += (s, e) => { if (_originGrid.SelectedItem is PickRow<ViewRecord> r) PickOrigin(r.Item); };
            var originHead = Ui.Eyebrow("1  Origin template");
            var originFilters = Widgets.Row(oDisc, oKind);
            originFilters.Margin = new Thickness(0, 0, 0, 0);
            var origin = Widgets.Fill(_originGrid, originHead, originFilters, oSearch);

            // Properties of the origin to copy.
            var props = Widgets.TickList("2  Properties to transfer", _properties, () => Status(TransferStatus()), out var propGrid, "", showDetail: true, detailHeader: "Value");
            var hideProps = Ui.Check("Hide unchecked properties", false, v => { _hideUncheckedProps = v; FillProperties(); });
            var merge = Ui.Combo(new[] { Tr.T("Add only new"), Tr.T("Add and overwrite existing filters"), Tr.T("Replace all filters") }, Tr.T("Add and overwrite existing filters"), null, double.NaN);
            merge.SelectionChanged += (s, e) => _merge = (FilterMerge)Math.Max(0, merge.SelectedIndex);
            System.Windows.Automation.AutomationProperties.SetName(merge, "Filters on the destination");
            var mergeRow = Ui.Labelled("Filters already there", merge, 140);
            var propFoot = Widgets.Stack(hideProps, mergeRow);
            // The gap sits above the whole footer (not on each line), so the first check is never drawn under the list.
            foreach (FrameworkElement c in propFoot.Children) c.Margin = new Thickness(0, 0, 0, 6);
            propFoot.Margin = new Thickness(0, 8, 0, 0);
            // "Medium · not included" needs more than the shared detail width.
            if (propGrid.Columns.Count > 3) propGrid.Columns[3].Width = 170;
            var properties = Widgets.Fill(props, Widgets.Stack());
            DockPanel.SetDock(propFoot, Dock.Bottom);
            ((DockPanel)properties).Children.Insert(0, propFoot);

            // Destinations.
            var dDisc = Filter("Destination discipline", Templates.Select(t => t.Discipline), "All disciplines", d => { _destDiscipline = d; FillDestinations(); }, 140);
            var dKind = Filter("Destination view type", Templates.Select(t => t.Kind), "All view types", k => { _destKind = k; FillDestinations(); }, 140);
            var dest = Widgets.TickList("3  Destination templates", _destinations, () => Status(TransferStatus()), out _, "", showDetail: true, detailHeader: "View Type");
            var hideDest = Ui.Check("Hide unchecked templates", false, v => { _hideUncheckedDest = v; FillDestinations(); });
            hideDest.Margin = new Thickness(0, 8, 0, 0);
            // The filters sit under the title (like column 1), so the three titles line up.
            var destFilters = Widgets.Row(dDisc, dKind);
            destFilters.Margin = new Thickness(0, 0, 0, 6);
            DockPanel.SetDock(destFilters, Dock.Top);
            if (dest is DockPanel destDock) destDock.Children.Insert(1, destFilters);
            var destinations = Widgets.Fill(dest);
            DockPanel.SetDock(hideDest, Dock.Bottom);
            ((DockPanel)destinations).Children.Insert(0, hideDest);

            FillOrigins();
            FillDestinations();
            return Widgets.ColumnsSized(14, new[] { new GridLength(1, GridUnitType.Star), new GridLength(1.3, GridUnitType.Star), new GridLength(1, GridUnitType.Star) }, origin, properties, destinations);
        }

        private bool Fits(ViewRecord t, string? kind, string? discipline) => (kind == null || t.Kind == kind) && (discipline == null || t.Discipline == discipline);

        private void FillOrigins()
        {
            _origins.Clear();
            foreach (var t in Templates.Where(t => Fits(t, _originKind, _originDiscipline) && (_originSearch.IsEmpty || _originSearch.Matches(t.Name))))
                _origins.Add(new PickRow<ViewRecord>(t, t.Name, t.Kind));
        }

        private void FillDestinations()
        {
            var on = new HashSet<long>(_destinations.Where(d => d.On).Select(d => d.Item.Id));
            _destinations.Clear();
            foreach (var t in Templates.Where(t => t.Id != _origin?.Id && Fits(t, _destKind, _destDiscipline)))
            {
                if (_hideUncheckedDest && !on.Contains(t.Id)) continue;
                _destinations.Add(new PickRow<ViewRecord>(t, t.Name, t.Kind) { On = on.Contains(t.Id) });
            }
            Status(TransferStatus());
        }

        private void PickOrigin(ViewRecord t)
        {
            _origin = t;
            _allProperties = _model.TemplateProperties(t.Id);
            _properties.Clear();
            FillProperties();
            FillDestinations();
        }

        private void FillProperties()
        {
            var on = new HashSet<long>(_properties.Where(p => p.On).Select(p => p.Item.Id));
            _properties.Clear();
            foreach (var p in _allProperties)
            {
                if (_hideUncheckedProps && !on.Contains(p.Id)) continue;
                var name = p.Overrides.Length > 0 ? Tr.F("V/G Overrides: {0}", Tr.T(p.Overrides)) : p.Name;
                _properties.Add(new PickRow<TemplateProperty>(p, name, p.Value + (p.Included ? "" : "  ·  " + Tr.T("not included")),
                    dot: p.Overrides.Length > 0 ? Lists.KindBrush(Core.Data.ColumnKind.Type) : Lists.KindBrush(Core.Data.ColumnKind.Instance)) { On = on.Contains(p.Id) });
            }
            Status(TransferStatus());
        }

        private string TransferStatus()
        {
            if (_origin == null) return Tr.T("Highlight the origin template, tick its properties, then tick the destinations.");
            return Tr.F("{0} properties of {1} onto {2} templates.", _properties.Count(p => p.On), _origin.Name, _destinations.Count(d => d.On));
        }

        private void Transfer()
        {
            if (_origin == null) { Status("Highlight the origin template first.", Tone.Warn); return; }
            var props = _properties.Where(p => p.On).Select(p => p.Item.Id).ToList();
            var dest = _destinations.Where(d => d.On).Select(d => d.Item.Id).ToList();
            if (props.Count == 0 || dest.Count == 0) { Status("Tick at least one property and one destination template.", Tone.Warn); return; }
            if (_merge == FilterMerge.ReplaceAll && _properties.Any(p => p.On && p.Item.Overrides == "Filters")
                && !Confirm(Tr.F("Replace all filters takes off every filter of the {0} destination templates that the origin doesn't have. Go on?", dest.Count), "Transfer")) return;
            var r = _model.TransferTemplate(_origin.Id, props, dest, _merge);
            if (r.Failures.Count == 0) Status(Tr.F("Transferred {0} properties onto {1} templates.", props.Count, r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Transferred onto {0} templates; {1} need attention.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots View Manager", string.Join("\n", r.Failures.Take(60)));
            }
        }

        // ── View Range ───────────────────────────────────────────────────────

        private sealed class RangeRow : Notify
        {
            private readonly ViewManagerWindow _w;
            private bool _on;
            private readonly ViewRangeRecord _original;

            public RangeRow(ViewRangeRecord r, ViewManagerWindow w)
            {
                Record = r;
                _w = w;
                _original = new ViewRangeRecord { Top = r.Top, Cut = r.Cut, Bottom = r.Bottom, Depth = r.Depth };
            }

            public ViewRangeRecord Record { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Name => Record.Name;
            public string Kind => Record.Kind;
            public bool Locked => Record.FromTemplate;
            public StageState State => Same(Record.Top, _original.Top) && Same(Record.Cut, _original.Cut) && Same(Record.Bottom, _original.Bottom) && Same(Record.Depth, _original.Depth) ? StageState.Unchanged : StageState.Modified;
            public string Problem => Locked ? Tr.T("Set by its view template") : _w.RangeProblem(Record) ?? "";

            public string TopLevel { get => _w.LevelName(Record.Top.Level); set { Record.Top.Level = _w.LevelId(value); Changed(); } }
            public string TopOffset { get => Mm(Record.Top.OffsetMm); set { Record.Top.OffsetMm = Parse(value, Record.Top.OffsetMm); Changed(); } }
            public string CutLevel { get => _w.LevelName(Record.Cut.Level); set { Record.Cut.Level = _w.LevelId(value); Changed(); } }
            public string CutOffset { get => Mm(Record.Cut.OffsetMm); set { Record.Cut.OffsetMm = Parse(value, Record.Cut.OffsetMm); Changed(); } }
            public string BottomLevel { get => _w.LevelName(Record.Bottom.Level); set { Record.Bottom.Level = _w.LevelId(value); Changed(); } }
            public string BottomOffset { get => Mm(Record.Bottom.OffsetMm); set { Record.Bottom.OffsetMm = Parse(value, Record.Bottom.OffsetMm); Changed(); } }
            public string DepthLevel { get => _w.LevelName(Record.Depth.Level); set { Record.Depth.Level = _w.LevelId(value); Changed(); } }
            public string DepthOffset { get => Mm(Record.Depth.OffsetMm); set { Record.Depth.OffsetMm = Parse(value, Record.Depth.OffsetMm); Changed(); } }

            public void Revert()
            {
                Record.Top = _original.Top; Record.Cut = _original.Cut; Record.Bottom = _original.Bottom; Record.Depth = _original.Depth;
                Changed();
            }

            public void Changed()
            {
                foreach (var n in new[] { nameof(State), nameof(Problem), nameof(TopLevel), nameof(TopOffset), nameof(CutLevel), nameof(CutOffset), nameof(BottomLevel), nameof(BottomOffset), nameof(DepthLevel), nameof(DepthOffset) }) Raise(n);
            }

            private static bool Same(RangePlane a, RangePlane b) => a.Level == b.Level && Math.Abs(a.OffsetMm - b.OffsetMm) < 0.01;
            private static string Mm(double v) => Math.Round(v, 1).ToString("0.#", CultureInfo.CurrentCulture);
            private static double Parse(string s, double fallback) => double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out var v) ? v : fallback;
        }

        private readonly List<RangeRow> _ranges = new List<RangeRow>();
        private readonly ObservableCollection<RangeRow> _rangeRows = new ObservableCollection<RangeRow>();
        private Dictionary<long, double> _levelElevation = new Dictionary<long, double>();
        private List<KeyValuePair<string, long>> _levels = new List<KeyValuePair<string, long>>();
        private List<string> _levelChoices = new List<string>();
        private SearchQuery _rangeSearch = SearchQuery.Empty;
        private string? _rangeKind;
        private bool _hideUncheckedRanges;

        private void LoadRanges()
        {
            _levelElevation = _model.LevelElevations();
            _levels = _model.Levels();
            _levelChoices = new List<string> { Tr.T("Unlimited"), Tr.T("Level Above"), Tr.T("Level Below") };
            _levelChoices.AddRange(_levels.Select(l => l.Key));
            _ranges.Clear();
            foreach (var r in _model.ViewRanges())
            {
                var row = new RangeRow(r, this);
                row.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(RangeRow.State) || e.PropertyName == nameof(RangeRow.On)) RangeCounts(); };
                _ranges.Add(row);
            }
        }

        internal string LevelName(long id) => id == ViewRangeRules.Unlimited ? _levelChoices[0] : id == -2 ? _levelChoices[1] : id == -3 ? _levelChoices[2]
            : _levels.FirstOrDefault(l => l.Value == id).Key ?? "?";

        internal long LevelId(string name)
        {
            int i = _levelChoices.IndexOf(name);
            if (i == 0) return ViewRangeRules.Unlimited;
            if (i == 1) return -2;
            if (i == 2) return -3;
            var hit = _levels.FirstOrDefault(l => l.Key == name);
            return hit.Key == null ? ViewRangeRules.Unlimited : hit.Value;
        }

        /// <summary>The range's levels made absolute ("Level Above" is the next level up from the view's).</summary>
        internal string? RangeProblem(ViewRangeRecord r)
        {
            var ordered = _levelElevation.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToList();
            RangePlane Resolve(RangePlane p)
            {
                int at = ordered.IndexOf(r.Level);
                if (p.Level == -2) return new RangePlane(at >= 0 && at + 1 < ordered.Count ? ordered[at + 1] : ViewRangeRules.Unlimited, p.OffsetMm);
                if (p.Level == -3) return new RangePlane(at > 0 ? ordered[at - 1] : ViewRangeRules.Unlimited, p.OffsetMm);
                return p;
            }
            return ViewRangeRules.Check(Resolve(r.Top), Resolve(r.Cut), Resolve(r.Bottom), Resolve(r.Depth), _levelElevation);
        }

        private UIElement RangeTab()
        {
            var batch = Ui.Button("Batch View Range Change", BatchRange, Weight.Secondary, Glyphs.Pencil, "Set the range of every ticked view at once");
            var clear = Ui.Button("Clear all modifications", () => { foreach (var r in _ranges) r.Revert(); RangeCounts(); }, Weight.Secondary, Glyphs.Undo);
            var hide = Ui.Check("Hide unchecked views", false, v => { _hideUncheckedRanges = v; RefilterRanges(); });
            hide.VerticalAlignment = VerticalAlignment.Center;
            var kinds = Filter("View type", _ranges.Select(r => r.Kind), "All view types", k => { _rangeKind = k; RefilterRanges(); });
            var search = Ui.Search(q => { _rangeSearch = SearchQuery.Parse(q); RefilterRanges(); }, "Search views");
            var bar = Widgets.Toolbar(search, kinds, batch, hide, clear);

            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _rangeRows;
            g.Columns.Add(Ui.CheckColumn("On"));
            g.Columns.Add(Widgets.StateColumn());
            var nameCol = ReadOnly("View Name", nameof(RangeRow.Name), 1, star: true);
            nameCol.MinWidth = 150;
            g.Columns.Add(nameCol);
            g.Columns.Add(ReadOnly("View Type", nameof(RangeRow.Kind), 120));
            foreach (var (h, lv, off) in new[] { ("Top", nameof(RangeRow.TopLevel), nameof(RangeRow.TopOffset)), ("Cut Plane", nameof(RangeRow.CutLevel), nameof(RangeRow.CutOffset)), ("Bottom", nameof(RangeRow.BottomLevel), nameof(RangeRow.BottomOffset)), ("View Depth", nameof(RangeRow.DepthLevel), nameof(RangeRow.DepthOffset)) })
            {
                g.Columns.Add(new DataGridComboBoxColumn
                {
                    Header = Tr.T(h),
                    ItemsSource = _levelChoices,
                    SelectedItemBinding = new System.Windows.Data.Binding(lv) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                    Width = 112,
                    ElementStyle = Ui.CenteredCombo(),
                });
                g.Columns.Add(Ui.Column("Offset", off, 84));
            }
            var problem = ReadOnly("", nameof(RangeRow.Problem), 1, star: true);
            problem.MinWidth = 210;
            g.Columns.Add(problem);
            g.BeginningEdit += (s, e) => { if (e.Row.Item is RangeRow r && r.Locked) e.Cancel = true; };
            var note = Ui.Muted("Offsets are in millimetres from the level beside them. Revit keeps top over cut plane over bottom over view depth; a range that breaks that is flagged and left out. Views whose template sets the range are locked.");
            note.Margin = new Thickness(0, 0, 0, 8);
            RefilterRanges();
            return Widgets.Fill(g, bar, note);
        }

        private void RefilterRanges()
        {
            _rangeRows.Clear();
            foreach (var r in _ranges)
            {
                if (_rangeKind != null && r.Kind != _rangeKind) continue;
                if (_hideUncheckedRanges && !r.On) continue;
                if (!_rangeSearch.IsEmpty && !_rangeSearch.Matches(r.Name)) continue;
                _rangeRows.Add(r);
            }
        }

        private void RangeCounts()
        {
            if (_tab != 3) return;
            var c = StageCounts.Of(_ranges.Select(r => (r.State, r.On)));
            int bad = _ranges.Count(r => r.State == StageState.Modified && r.Problem.Length > 0);
            Status(StageText(c) + (bad > 0 ? " · " + Tr.F("{0} need attention", bad) : ""), bad > 0 ? Tone.Warn : Tone.Neutral);
        }

        private List<ViewRangeRecord> ChangedRanges(out List<string> problems)
        {
            problems = new List<string>();
            var list = new List<ViewRangeRecord>();
            foreach (var r in _ranges.Where(r => r.State == StageState.Modified && !r.Locked))
            {
                var why = RangeProblem(r.Record);
                if (why != null) { problems.Add(r.Name + ": " + Tr.T(why)); continue; }
                list.Add(r.Record);
            }
            return list;
        }

        private void BatchRange()
        {
            var ticked = _ranges.Where(r => r.On && !r.Locked).ToList();
            if (ticked.Count == 0) { Status("Tick the views to change. Views whose template sets the range can't be changed here.", Tone.Warn); return; }
            var fields = new List<(ComboBox Level, TextBox Offset, Func<RangeRow, string> Get, Action<RangeRow, string, string> Set)>();
            var body = new StackPanel();
            void Line(string label, Func<RangeRow, string> level, Func<RangeRow, string> offset, Action<RangeRow, string, string> set)
            {
                var keep = Tr.T("<keep>");
                var choices = new List<string> { keep };
                choices.AddRange(_levelChoices);
                var c = Ui.Combo(choices, keep, null, 180);
                var o = Ui.Field("", Tr.T("keep"), 100);
                fields.Add((c, o, level, set));
                var row = Widgets.Row(Ui.Label(label), c, o);
                ((FrameworkElement)row.Children[0]).Width = 110;
                o.Margin = new Thickness(8, 0, 0, 0);
                row.Margin = new Thickness(0, 8, 0, 0);
                body.Children.Add(row);
            }
            Line("Top", r => r.TopLevel, r => r.TopOffset, (r, l, o) => { if (l.Length > 0) r.TopLevel = l; if (o.Length > 0) r.TopOffset = o; });
            Line("Cut Plane", r => r.CutLevel, r => r.CutOffset, (r, l, o) => { if (l.Length > 0) r.CutLevel = l; if (o.Length > 0) r.CutOffset = o; });
            Line("Bottom", r => r.BottomLevel, r => r.BottomOffset, (r, l, o) => { if (l.Length > 0) r.BottomLevel = l; if (o.Length > 0) r.BottomOffset = o; });
            Line("View Depth", r => r.DepthLevel, r => r.DepthOffset, (r, l, o) => { if (l.Length > 0) r.DepthLevel = l; if (o.Length > 0) r.DepthOffset = o; });
            body.Children.Add(Ui.Muted("Leave a level on <keep> or an offset empty to keep each view's own."));
            var w = SmallWindow(480);
            var ok = Ui.Button("Change", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.F("View range of {0} views", ticked.Count), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            foreach (var r in ticked)
                foreach (var f in fields)
                    f.Set(r, f.Level.SelectedIndex > 0 ? (string)f.Level.SelectedItem : "", f.Offset.Text.Trim());
            RangeCounts();
        }
    }
}
