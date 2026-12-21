using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Text;
using CamelRoots.Core.Views;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    // Room Views: one grid of rooms with a status per kind of view, the kinds ticked above
    // it with their settings behind a button each, Create and Update below.
    internal sealed partial class ViewMakerWindow
    {
        private sealed class RoomRow : Notify
        {
            private bool _on;
            private string _callout = "", _elevation = "", _threeD = "";
            public RoomRow(RoomRef room, int position) { Room = room; Position = position; }
            public RoomRef Room { get; }
            public int Position { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Level => Room.Level;
            public string Number => Room.Number;
            public string Name => Room.Name;
            public string Category => Tr.T("Rooms");
            public string Callout { get => _callout; set => Set(ref _callout, value); }
            public string Elevation { get => _elevation; set => Set(ref _elevation, value); }
            public string ThreeD { get => _threeD; set => Set(ref _threeD, value); }
        }

        private readonly List<RoomRow> _allRooms = new List<RoomRow>();
        private readonly ObservableCollection<RoomRow> _roomRows = new ObservableCollection<RoomRow>();
        private bool _roomCallout, _roomElevation = true, _room3D;
        private bool _roomActiveOnly, _roomHideUnchecked;
        private int _roomStatusFilter;
        private SearchQuery _roomSearch = SearchQuery.Empty;
        private string _roomPattern = "{number} {name}";
        private double _roomOffset = 300;
        private long _roomTemplate = -1;
        private DataGrid? _roomGrid;

        private static readonly string[] StatusFilters = { "All statuses", "Created", "Not created", "Partly created" };

        private RoomViewKinds RoomKinds =>
            (_roomCallout ? RoomViewKinds.Callout : 0) | (_roomElevation ? RoomViewKinds.Elevations : 0) | (_room3D ? RoomViewKinds.ThreeD : 0);

        private UIElement RoomTab()
        {
            int position = 0;
            foreach (var r in _model.Rooms().OrderBy(r => r.Level, NaturalComparer.Instance).ThenBy(r => r.Number, NaturalComparer.Instance))
            {
                var row = new RoomRow(r, ++position);
                row.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(RoomRow.On)) { if (_roomHideUnchecked) RefilterRooms(); Status(RoomStatus()); } };
                _allRooms.Add(row);
            }
            RefreshRoomStatus();

            var scope = Ui.Segments(new[] { "Whole Model", "Active View" }, 0, i => { _roomActiveOnly = i == 1; RefilterRooms(); Status(RoomStatus()); });
            var callout = KindCheck("Callout View", _roomCallout, on => _roomCallout = on);
            var elevation = KindCheck("Elevation Views", _roomElevation, on => _roomElevation = on);
            var threeD = KindCheck("3D View", _room3D, on => _room3D = on);
            var settings = Ui.Button("Settings", RoomSettings, Weight.Secondary, Glyphs.Pencil, "Name, offset and view template for the views made per room");
            var search = Ui.Search(q => { _roomSearch = SearchQuery.Parse(q); RefilterRooms(); }, "Search");
            var top = Widgets.Toolbar(search, scope, callout, elevation, threeD, settings);

            var g = Ui.Grid(readOnly: false);
            _roomGrid = g;
            g.ItemsSource = _roomRows;
            g.Columns.Add(Ui.CheckColumn("On"));
            foreach (var (h, b, w, star) in new[]
            {
                ("Level", nameof(RoomRow.Level), 1.2, true), ("Number", nameof(RoomRow.Number), 0.8, true), ("Name", nameof(RoomRow.Name), 1.6, true),
                ("Category", nameof(RoomRow.Category), 0.8, true), ("Callout Status", nameof(RoomRow.Callout), 1.0, true),
                ("Elevation Status", nameof(RoomRow.Elevation), 1.0, true), ("3D Status", nameof(RoomRow.ThreeD), 0.8, true),
            })
            {
                var c = Ui.Column(h, b, w, star: star);
                c.IsReadOnly = true;
                c.MinWidth = h.EndsWith("Status") ? 110 : 80;
                g.Columns.Add(c);
            }
            g.ContextMenu = RoomMenu();

            var status = Ui.Combo(StatusFilters.Select(Tr.T).ToList(), Tr.T(StatusFilters[0]), v => { _roomStatusFilter = Array.IndexOf(StatusFilters.Select(Tr.T).ToArray(), v); RefilterRooms(); }, 160);
            System.Windows.Automation.AutomationProperties.SetName(status, "Status");
            var hide = Ui.Check("Hide Unchecked", false, on => { _roomHideUnchecked = on; RefilterRooms(); });
            var bottom = Widgets.Row(Ui.Label("Show"), status, hide);
            bottom.Margin = new Thickness(0, 8, 0, 0);

            RefilterRooms();
            var dock = new DockPanel();
            DockPanel.SetDock(bottom, Dock.Bottom);
            dock.Children.Add(bottom);
            dock.Children.Add(g);
            return Widgets.Fill(dock, top);
        }

        private CheckBox KindCheck(string caption, bool value, Action<bool> set)
        {
            var c = Ui.Check(caption, value, on => { set(on); Status(RoomStatus()); });
            c.VerticalAlignment = VerticalAlignment.Center;
            return c;
        }

        private ContextMenu RoomMenu()
        {
            var m = new ContextMenu();
            void Item(string caption, Action run)
            {
                var i = new MenuItem { Header = Tr.T(caption) };
                i.Click += (s, e) => run();
                m.Items.Add(i);
            }
            Item("Open Callout View", () => OpenRoomView(RoomViewKinds.Callout));
            Item("Open Elevation Views", () => OpenRoomView(RoomViewKinds.Elevations));
            Item("Open 3D View", () => OpenRoomView(RoomViewKinds.ThreeD));
            m.Items.Add(new Separator());
            Item("Delete Callout View", () => DeleteRoomViews(RoomViewKinds.Callout));
            Item("Delete Elevation Views", () => DeleteRoomViews(RoomViewKinds.Elevations));
            Item("Delete 3D View", () => DeleteRoomViews(RoomViewKinds.ThreeD));
            return m;
        }

        private IEnumerable<RoomRow> Highlighted() =>
            _roomGrid?.SelectedItems.OfType<RoomRow>().ToList() ?? new List<RoomRow>();

        /// <summary>The existing views this tool made for a room, by the names it gives them.</summary>
        private List<ViewItem> ViewsOf(RoomRow row, RoomViewKinds kind)
        {
            var names = RoomViews.Plan(new[] { row.Room }, _roomPattern, kind, new Dictionary<string, HashSet<string>>())
                .Select(v => v.Name).ToList();
            string revitKind = kind == RoomViewKinds.Elevations ? "Elevation" : kind == RoomViewKinds.Callout ? "Floor Plan" : "3D View";
            return _views.Where(v => v.Kind == revitKind && names.Contains(v.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        }

        private void OpenRoomView(RoomViewKinds kind)
        {
            var view = Highlighted().SelectMany(r => ViewsOf(r, kind)).FirstOrDefault();
            if (view == null) { Status("The highlighted room has no such view yet.", Tone.Warn); return; }
            _model.OpenLater(view.Id);
            Close();
        }

        private void DeleteRoomViews(RoomViewKinds kind)
        {
            var views = Highlighted().SelectMany(r => ViewsOf(r, kind)).Select(v => v.Id).Distinct().ToList();
            if (views.Count == 0) { Status("The highlighted rooms have no such views.", Tone.Warn); return; }
            if (!Confirm(Tr.F("Delete {0} views? Details and dimensions in them are lost.", views.Count), "Delete")) return;
            var r = _model.DeleteViews(views);
            _views = _model.Views();
            RefreshRoomStatus();
            Done(r, "Deleted", "views");
        }

        private void RoomSettings()
        {
            var w = SmallWindow(520);
            var pattern = new TokenBuilder(_roomPattern, new[] { ("number", "Room number"), ("name", "Room name"), ("level", "Level") }, "Room view name");
            pattern.SampleFrom(new Dictionary<string, string> { ["number"] = "101", ["name"] = "Office", ["level"] = "Level 1" });
            string newPattern = _roomPattern;
            pattern.Changed += p => newPattern = p;
            var offset = Ui.Field(_roomOffset.ToString(System.Globalization.CultureInfo.CurrentCulture), width: 120);
            var names = TemplateNames(true);
            string current = _templates.FirstOrDefault(t => t.Value == _roomTemplate).Key ?? names[0];
            string template = current;
            var tpl = Ui.Combo(names, current, v => template = v, 260);

            var body = Widgets.Stack(
                Ui.Eyebrow("View"),
                Ui.Labelled("Offset from boundary (mm)", offset, 190),
                Ui.Labelled("View Template", tpl, 190),
                Ui.Muted("Callouts and elevations are cropped to the room plus the offset. A template, when chosen, overrides the view's own settings."),
                Ui.Divider(),
                Ui.Eyebrow("Naming Configuration"),
                pattern,
                Ui.Muted("Each view adds what it is: \u201c - Elevation A\u201d to \u201cD\u201d, \u201c - Plan\u201d, \u201c - 3D\u201d."));
            var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.T("Room view settings"), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            _roomPattern = newPattern;
            if (double.TryParse(offset.Text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var v) && v >= 0) _roomOffset = v;
            _roomTemplate = TemplateId(template);
            RefreshRoomStatus();
            Status(RoomStatus());
        }

        private void RefreshRoomStatus()
        {
            var taken = Taken();
            string Mark(RoomRow r, RoomViewKinds k, int full)
            {
                int n = RoomViews.Existing(r.Room, _roomPattern, k, taken, r.Position);
                return n == 0 ? "\u2014" : n >= full ? "\u2713 " + Tr.T("Created") : Tr.F("{0} of {1}", n, full);
            }
            foreach (var r in _allRooms)
            {
                r.Callout = Mark(r, RoomViewKinds.Callout, 1);
                r.Elevation = Mark(r, RoomViewKinds.Elevations, 4);
                r.ThreeD = Mark(r, RoomViewKinds.ThreeD, 1);
            }
        }

        private Dictionary<string, HashSet<string>> Taken() =>
            _views.GroupBy(v => v.Kind).ToDictionary(g => g.Key, g => new HashSet<string>(g.Select(v => v.Name), StringComparer.OrdinalIgnoreCase));

        private string ActiveLevel() => _views.FirstOrDefault(v => v.Id == _model.ActiveView)?.Level ?? "";

        private void RefilterRooms()
        {
            string level = _roomActiveOnly ? ActiveLevel() : "";
            _roomRows.Clear();
            foreach (var r in _allRooms)
            {
                if (_roomActiveOnly && r.Level != level) continue;
                if (_roomHideUnchecked && !r.On) continue;
                if (!_roomSearch.IsEmpty && !_roomSearch.Matches(r.Number + " " + r.Name + " " + r.Level)) continue;
                if (_roomStatusFilter > 0)
                {
                    var marks = new List<string>();
                    if (_roomCallout) marks.Add(r.Callout);
                    if (_roomElevation) marks.Add(r.Elevation);
                    if (_room3D) marks.Add(r.ThreeD);
                    if (marks.Count == 0) marks.AddRange(new[] { r.Callout, r.Elevation, r.ThreeD });
                    bool all = marks.All(m => m.StartsWith("\u2713")), none = marks.All(m => m == "\u2014");
                    if (_roomStatusFilter == 1 && !all) continue;
                    if (_roomStatusFilter == 2 && !none) continue;
                    if (_roomStatusFilter == 3 && (all || none)) continue;
                }
                _roomRows.Add(r);
            }
        }

        private List<RoomViewName> RoomPlan()
        {
            var rooms = _allRooms.Where(r => r.On).Select(r => r.Room).ToList();
            return RoomViews.Plan(rooms, _roomPattern, RoomKinds, Taken());
        }

        private string RoomStatus()
        {
            if (_allRooms.Count == 0) return "The project has no placed rooms.";
            int rooms = _allRooms.Count(r => r.On);
            string found = Tr.F("Found Items: {0}", _roomRows.Count) + " · " + Tr.F("Selected Items: {0}", rooms);
            if (rooms == 0) return found;
            if (RoomKinds == RoomViewKinds.None) return found + " · " + Tr.T("Tick Callout, Elevation or 3D above.");
            return found + " · " + Tr.F("{0} views will be made.", RoomPlan().Count);
        }

        private void CreateRoomViews() => MakeRoomViews(false);

        /// <summary>Update deletes the ticked rooms' existing views of the ticked kinds and makes them again.</summary>
        private void UpdateRoomViews() => MakeRoomViews(true);

        private void MakeRoomViews(bool update)
        {
            var ticked = _allRooms.Where(r => r.On).ToList();
            if (ticked.Count == 0 || RoomKinds == RoomViewKinds.None) { Status(RoomStatus(), Tone.Warn); return; }
            if (update)
            {
                var old = new List<long>();
                foreach (var k in new[] { RoomViewKinds.Callout, RoomViewKinds.Elevations, RoomViewKinds.ThreeD })
                    if ((RoomKinds & k) != 0) old.AddRange(ticked.SelectMany(r => ViewsOf(r, k)).Select(v => v.Id));
                if (old.Count > 0)
                {
                    if (!Confirm(Tr.F("Update deletes {0} existing views and makes them again. Details and dimensions in them are lost.", old.Count), "Update")) return;
                    _model.DeleteViews(old.Distinct().ToList());
                    _views = _model.Views();
                }
            }
            var plan = RoomPlan();
            var r = _model.ViewsPerRoom(plan, _roomOffset, _roomTemplate);
            _views = _model.Views();
            RefreshRoomStatus();
            RefilterRooms();
            Done(r, update ? "Updated" : "Made", "views");
        }

        internal void DemoRooms(Func<RoomRef, bool> tick)
        {
            foreach (var r in _allRooms) r.On = tick(r.Room);
            Status(RoomStatus());
        }
    }
}
