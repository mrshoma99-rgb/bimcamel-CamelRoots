using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// View Maker: plan views for many levels at once, duplicates of many views at once (plain,
    /// with detailing, or as dependents), and a view template applied to many views at once.
    /// Every new name is checked against the project before anything is made.
    /// </summary>
    internal sealed partial class ViewMakerWindow : ToolWindow
    {
        private sealed class NameLine
        {
            public string Name { get; set; } = "";
            public string From { get; set; } = "";
            public string Problem { get; set; } = "";
        }

        private readonly IModel _model;
        private List<ViewItem> _views;

        // Plans
        private readonly ObservableCollection<PickRow<long>> _levels = new ObservableCollection<PickRow<long>>();
        private readonly ObservableCollection<PickRow<long>> _types = new ObservableCollection<PickRow<long>>();
        private readonly ObservableCollection<NameLine> _planLines = new ObservableCollection<NameLine>();
        private readonly TextBlock _planCount = Ui.Text("", Ui.Small, "Faint");
        private string _planPattern = "{level} - {type}";
        private long _planTemplate = -1;
        private List<PlanRequest> _plans = new List<PlanRequest>();

        // Duplicate
        private readonly ViewList _dupList;
        private DuplicateMode _mode = DuplicateMode.Plain;
        private string _dupPattern = "{name} - Copy";
        private int _copies = 1;

        // Templates
        private readonly ViewList _tplList;
        private long _template = -1;
        private readonly List<KeyValuePair<string, long>> _templates;

        public ViewMakerWindow(IModel model, IntPtr owner)
            : base("View Maker", "Plans, duplicates and templates in bulk", "Fam.Views", Glyphs.ViewMaker, owner)
        {
            _model = model;
            _views = model.Views();
            _templates = model.Templates().OrderBy(t => t.Key, NaturalComparer.Instance).ToList();
            _dupList = new ViewList(v => !v.IsSheet && !v.IsTemplate && v.Kind != "Schedule", () => Status(DupStatus()));
            _tplList = new ViewList(v => !v.IsSheet && !v.IsTemplate && v.Kind != "Schedule");

            AddTab("Plans per level", PlansTab);
            AddTab("Duplicate views", DuplicateTab);
            AddTab("Apply a template", TemplateTab);
            AddTab("Dependents by scope box", ScopeTab);
            AddTab("Views per room", RoomTab);
            AddAction(Ui.Button("Create views", CreatePlans, Weight.Primary, Glyphs.Add), 0);
            AddAction(Ui.Button("Duplicate", Duplicate, Weight.Primary, Glyphs.Copy), 1);
            AddAction(Ui.Button("Apply template", ApplyTemplate, Weight.Primary, Glyphs.Tick), 2);
            AddAction(Ui.Button("Create dependents", CreateDependents, Weight.Primary, Glyphs.Add), 3);
            AddAction(Ui.Button("Create room views", CreateRoomViews, Weight.Primary, Glyphs.Add), 4);
        }

        protected override void OnTabShown(int index)
        {
            if (index == 0) PreviewPlans();
            if (index == 1) Status(DupStatus());
            if (index == 2) Status("Tick the views, then pick the template.");
            if (index == 3) Status(ScopeStatus());
        }

        private List<string> TemplateNames(bool none)
        {
            var names = new List<string>();
            if (none) names.Add("None");
            names.AddRange(_templates.Select(t => t.Key));
            return names;
        }

        private long TemplateId(string name) => _templates.FirstOrDefault(t => t.Key == name) is var hit && hit.Key != null ? hit.Value : -1;

        // ── Plans per level ──

        private UIElement PlansTab()
        {
            foreach (var l in _model.Levels()) _levels.Add(new PickRow<long>(l.Value, l.Key));
            foreach (var t in _model.PlanTypes()) _types.Add(new PickRow<long>(t.Value, t.Key) { On = _types.Count == 0 });
            var levels = Widgets.TickList("Levels", _levels, PreviewPlans, out _, "");
            var types = Widgets.TickList("View types", _types, PreviewPlans, out _, "");

            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("New view", "Name", 1, star: true));
            grid.Columns.Add(Ui.Column("", "Problem", 200));
            grid.ItemsSource = _planLines;
            var preview = Widgets.Fill(grid, ToolWindow.ListHeader("Views to create", _planCount));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Name"));
            var pattern = new TokenBuilder(_planPattern, new[] { ("level", "Level"), ("type", "View type"), ("n", "Position") }, "Name pattern");
            pattern.SampleFrom(new Dictionary<string, string> { ["level"] = "Level 01", ["type"] = "Floor Plan" });
            pattern.Changed += p => { _planPattern = p; PreviewPlans(); };
            o.Children.Add(pattern);
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("View template"));
            o.Children.Add(Ui.Combo(TemplateNames(true), "None", v => _planTemplate = TemplateId(v)));

            var lists = Widgets.ColumnsSized(14, new[] { new GridLength(0.8, GridUnitType.Star), new GridLength(0.9, GridUnitType.Star), new GridLength(1.8, GridUnitType.Star) }, levels, types, preview);
            return ToolWindow.DataWithOptions(lists, o);
        }

        private void PreviewPlans()
        {
            if (_levels.Count == 0) return;
            var taken = new Dictionary<string, HashSet<string>>();
            HashSet<string> TakenFor(string kind)
            {
                if (!taken.TryGetValue(kind, out var set))
                    taken[kind] = set = new HashSet<string>(_views.Where(v => v.Kind == kind && !v.IsTemplate).Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
                return set;
            }
            _plans = new List<PlanRequest>();
            _planLines.Clear();
            int n = 0, ok = 0;
            foreach (var t in _types.Where(x => x.On))
                foreach (var l in _levels.Where(x => x.On))
                {
                    n++;
                    var name = NamePattern.Format(_planPattern, new Dictionary<string, string> { ["level"] = l.Name, ["type"] = t.Name }, n).Trim();
                    var kind = t.Name.StartsWith("Ceiling", StringComparison.OrdinalIgnoreCase) ? "Ceiling Plan" : t.Name.StartsWith("Structural", StringComparison.OrdinalIgnoreCase) ? "Structural Plan" : t.Name.StartsWith("Area", StringComparison.OrdinalIgnoreCase) ? "Area Plan" : "Floor Plan";
                    var set = TakenFor(kind);
                    var problem = ViewNames.Problem(name, set);
                    if (problem == null) { set.Add(name); _plans.Add(new PlanRequest(l.Item, t.Item, name)); ok++; }
                    _planLines.Add(new NameLine { Name = name, Problem = problem ?? "" });
                }
            _planCount.Text = Tr.F("{0} of {1} can be created", ok, n);
            Status(n == 0 ? "Tick the levels and the view types." : ok == n ? Tr.F("{0} views ready.", ok) : Tr.F("{0} names clash or are not allowed and will be skipped.", n - ok), ok == n ? Tone.Neutral : Tone.Warn);
        }

        private void CreatePlans()
        {
            if (_plans.Count == 0) { Status("Nothing to create.", Tone.Warn); return; }
            var r = _model.CreatePlans(_plans, _planTemplate);
            _views = _model.Views();
            Done(r, "Created", "views");
            PreviewPlans();
        }

        // ── Duplicate ──

        private UIElement DuplicateTab()
        {
            _dupList.Load(_views);
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Duplicate as"));
            var modes = new[] { "Duplicate", "With detailing", "As dependent" };
            foreach (var (m, i) in modes.Select((m, i) => (m, i)))
            {
                var rb = new RadioButton { Content = m, IsChecked = i == 0, Margin = new Thickness(0, 0, 0, 6), GroupName = "dup", FontSize = Ui.Small };
                rb.SetResourceReference(ForegroundProperty, "Text");
                rb.Checked += (s, e) => { _mode = (DuplicateMode)i; Status(DupStatus()); };
                o.Children.Add(rb);
            }
            o.Children.Add(Ui.Muted("With detailing copies dimensions, tags and detail lines. Dependents follow the parent's crop and annotation."));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Name"));
            var pattern = new TokenBuilder(_dupPattern, new[] { ("name", "Original name"), ("n", "Copy number") }, "Copy name");
            pattern.SampleFrom(new Dictionary<string, string> { ["name"] = "Level 01 - Floor Plan" });
            pattern.Changed += p => { _dupPattern = p; Status(DupStatus()); };
            o.Children.Add(pattern);
            var copies = Ui.Field("1");
            copies.TextChanged += (s, e) => { _copies = int.TryParse(copies.Text, out var c) ? Math.Max(1, Math.Min(20, c)) : 1; Status(DupStatus()); };
            copies.Margin = new Thickness(0, 10, 0, 0);
            o.Children.Add(Ui.Labelled("Copies of each", copies, 110));
            return ToolWindow.DataWithOptions(_dupList.Build("Views to duplicate", showUnplaced: true), o);
        }

        private List<KeyValuePair<long, string>> DupNames(out int skipped)
        {
            skipped = 0;
            var result = new List<KeyValuePair<long, string>>();
            var taken = _views.GroupBy(v => v.Kind).ToDictionary(g => g.Key, g => new HashSet<string>(g.Select(v => v.Name), StringComparer.OrdinalIgnoreCase));
            foreach (var v in _dupList.Ticked)
            {
                if (_mode == DuplicateMode.AsDependent && !v.CanHaveDependents) { skipped++; continue; }
                if (!taken.TryGetValue(v.Kind, out var set)) taken[v.Kind] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i <= _copies; i++)
                {
                    var name = NamePattern.Format(_dupPattern, new Dictionary<string, string> { ["name"] = v.Name, ["level"] = v.Level }, i).Trim();
                    if (name.Length == 0) name = v.Name;
                    result.Add(new KeyValuePair<long, string>(v.Id, NamePattern.Unique(name, set)));
                }
            }
            return result;
        }

        private string DupStatus()
        {
            var names = DupNames(out int skipped);
            if (names.Count == 0 && skipped == 0) return "Tick the views to duplicate.";
            return (skipped > 0 ? Tr.F("{0} new views; {1} cannot have dependents and will be skipped.", names.Count, skipped) : Tr.F("{0} new views.", names.Count)) + " " + Tr.T("Clashing names get (2), (3)…");
        }

        private void Duplicate()
        {
            var names = DupNames(out _);
            if (names.Count == 0) { Status("Tick the views to duplicate.", Tone.Warn); return; }
            var r = _model.Duplicate(names, _mode);
            _views = _model.Views();
            _dupList.Load(_views);
            Done(r, "Made", "views");
        }

        // ── Apply a template ──

        private UIElement TemplateTab()
        {
            _tplList.Load(_views);
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("View template"));
            var names = TemplateNames(true);
            names[0] = "None (remove the template)";
            _template = _templates.Count > 0 ? _templates[0].Value : -1;
            o.Children.Add(Ui.Combo(names, names.Count > 1 ? names[1] : names[0], v => _template = TemplateId(v)));
            o.Children.Add(Ui.Muted("Revit only applies a template to views of a kind the template is made for. Other views are reported, not changed."));
            return ToolWindow.DataWithOptions(_tplList.Build("Views", showUnplaced: true), o);
        }

        private void ApplyTemplate()
        {
            var ids = _tplList.Ticked.Select(v => v.Id).ToList();
            if (ids.Count == 0) { Status("Tick the views first.", Tone.Warn); return; }
            var r = _model.ApplyTemplate(ids, _template);
            _tplList.RefreshRows();
            Done(r, "Updated", "views");
        }

        // ── Dependents by scope box ──

        private ViewList? _scopeList;
        private readonly ObservableCollection<PickRow<long>> _boxes = new ObservableCollection<PickRow<long>>();
        private string _scopePattern = "{name} - {box}";

        private UIElement ScopeTab()
        {
            _scopeList = new ViewList(v => v.CanHaveDependents && !v.IsTemplate && !v.IsSheet, () => Status(ScopeStatus()));
            _scopeList.Load(_views);
            foreach (var b in _model.ScopeBoxes()) _boxes.Add(new PickRow<long>(b.Value, b.Key));
            var boxes = Widgets.TickList("Scope boxes", _boxes, () => Status(ScopeStatus()), out _, "");
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Name"));
            var pattern = new TokenBuilder(_scopePattern, new[] { ("name", "Parent view"), ("box", "Scope box"), ("level", "Level") }, "Dependent name");
            pattern.SampleFrom(new Dictionary<string, string> { ["name"] = "Level 01 - Floor Plan", ["box"] = "Zone A", ["level"] = "Level 01" });
            pattern.Changed += p => { _scopePattern = p; Status(ScopeStatus()); };
            o.Children.Add(pattern);
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Muted("Each ticked view gets one dependent per ticked scope box, cropped to the box. Annotation stays with the parent."));
            var lists = Widgets.ColumnsSized(14, new[] { new GridLength(1, GridUnitType.Star), new GridLength(230) }, _scopeList.Build("Parent views", showUnplaced: true, showSheet: false), boxes);
            return ToolWindow.DataWithOptions(lists, o);
        }

        private List<(long View, long ScopeBox, string Name)> ScopeItems()
        {
            var list = new List<(long, long, string)>();
            if (_scopeList == null) return list;
            var taken = _views.GroupBy(v => v.Kind).ToDictionary(g => g.Key, g => new HashSet<string>(g.Select(v => v.Name), StringComparer.OrdinalIgnoreCase));
            foreach (var v in _scopeList.Ticked)
                foreach (var b in _boxes.Where(x => x.On))
                {
                    if (!taken.TryGetValue(v.Kind, out var set)) taken[v.Kind] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var name = NamePattern.Format(_scopePattern, new Dictionary<string, string> { ["name"] = v.Name, ["box"] = b.Name, ["level"] = v.Level }).Trim();
                    list.Add((v.Id, b.Item, NamePattern.Unique(name.Length == 0 ? v.Name : name, set)));
                }
            return list;
        }

        private string ScopeStatus()
        {
            if (_boxes.Count == 0 && _scopeList != null) return "The project has no scope boxes.";
            int n = ScopeItems().Count;
            return n == 0 ? "Tick the parent views and the scope boxes." : Tr.F("{0} dependent views will be made.", n);
        }

        private void CreateDependents()
        {
            var items = ScopeItems();
            if (items.Count == 0) { Status(ScopeStatus(), Tone.Warn); return; }
            var r = _model.DependentsByScopeBox(items);
            _views = _model.Views();
            _scopeList?.Load(_views);
            Done(r, "Made", "dependent views");
        }

        // ── Views per room ──

        private readonly ObservableCollection<PickRow<Core.Views.RoomRef>> _rooms = new ObservableCollection<PickRow<Core.Views.RoomRef>>();
        private Core.Views.RoomViewKinds _roomKinds = Core.Views.RoomViewKinds.Elevations;
        private string _roomPattern = "{number} {name}";
        private double _roomOffset = 300;
        private long _roomTemplate = -1;

        private UIElement RoomTab()
        {
            foreach (var r in _model.Rooms().OrderBy(r => r.Level, NaturalComparer.Instance).ThenBy(r => r.Number, NaturalComparer.Instance))
                _rooms.Add(new PickRow<Core.Views.RoomRef>(r, (r.Number + " " + r.Name).Trim(), r.Level));
            var list = Widgets.TickList("Rooms", _rooms, () => Status(RoomStatus()), out _, "", showDetail: true, detailHeader: "Level");

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Make for each room"));
            foreach (var (caption, kind) in new[] { ("Interior elevations (four)", Core.Views.RoomViewKinds.Elevations), ("A plan callout", Core.Views.RoomViewKinds.Callout), ("A 3D view boxed to the room", Core.Views.RoomViewKinds.ThreeD) })
            {
                var k = kind;
                var c = Ui.Check(caption, (_roomKinds & k) != 0, on => { _roomKinds = on ? _roomKinds | k : _roomKinds & ~k; Status(RoomStatus()); });
                c.Margin = new Thickness(0, 4, 0, 2);
                o.Children.Add(c);
            }
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Name"));
            var pattern = new TokenBuilder(_roomPattern, new[] { ("number", "Room number"), ("name", "Room name"), ("level", "Level") }, "Room view name");
            pattern.SampleFrom(new Dictionary<string, string> { ["number"] = "101", ["name"] = "Office", ["level"] = "Level 1" });
            pattern.Changed += p => { _roomPattern = p; Status(RoomStatus()); };
            o.Children.Add(pattern);
            o.Children.Add(Ui.Muted("Each view adds what it is: \u201c - Elevation A\u201d to \u201cD\u201d, \u201c - Plan\u201d, \u201c - 3D\u201d."));
            o.Children.Add(Ui.Divider());
            var offset = Ui.Field(_roomOffset.ToString(System.Globalization.CultureInfo.CurrentCulture));
            offset.TextChanged += (s, e) => _roomOffset = double.TryParse(offset.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var v) && v >= 0 ? v : 300;
            o.Children.Add(Ui.Labelled("Offset (mm)", offset, 110));
            var names = TemplateNames(true);
            o.Children.Add(Ui.Labelled("View template", Ui.Combo(names, names[0], v => _roomTemplate = TemplateId(v)), 110));
            o.Children.Add(Ui.Muted("Elevations and callouts are drawn from the room's floor plan, cropped to the room plus the offset. The template goes on elevations and callouts that accept it."));
            return ToolWindow.DataWithOptions(list, o);
        }

        private List<Core.Views.RoomViewName> RoomPlan()
        {
            var rooms = _rooms.Where(r => r.On).Select(r => r.Item).ToList();
            var taken = _views.GroupBy(v => v.Kind).ToDictionary(g => g.Key, g => new HashSet<string>(g.Select(v => v.Name), StringComparer.OrdinalIgnoreCase));
            return Core.Views.RoomViews.Plan(rooms, _roomPattern, _roomKinds, taken);
        }

        private string RoomStatus()
        {
            if (_rooms.Count == 0) return "The project has no placed rooms.";
            int rooms = _rooms.Count(r => r.On);
            if (rooms == 0) return "Tick the rooms.";
            if (_roomKinds == Core.Views.RoomViewKinds.None) return "Tick at least one kind of view.";
            return Tr.F("{0} views for {1} rooms will be made.", RoomPlan().Count, rooms);
        }

        private void CreateRoomViews()
        {
            var plan = RoomPlan();
            if (plan.Count == 0) { Status(RoomStatus(), Tone.Warn); return; }
            var r = _model.ViewsPerRoom(plan, _roomOffset, _roomTemplate);
            _views = _model.Views();
            Done(r, "Made", "views");
        }

        private void Done(WriteResult r, string verb, string what)
        {
            if (r.Failures.Count == 0) Status(Tr.T(verb) + " " + r.Written + " " + Tr.T(what) + ".", Tone.Good);
            else
            {
                Status(Tr.T(verb) + " " + r.Written + " " + Tr.T(what) + "; " + Tr.F("{0} failed.", r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots View Maker", string.Join("\n", r.Failures.Take(40)));
            }
        }
    }
}
