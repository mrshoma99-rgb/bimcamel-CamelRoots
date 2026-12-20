using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Points;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Points: element locations out to CSV in survey coordinates, setting-out points placed
    /// from a CSV, and point cloud visibility in one list.
    /// </summary>
    internal sealed partial class PointsWindow : ToolWindow
    {
        private sealed class PointLine
        {
            public string Name { get; set; } = "";
            public string Category { get; set; } = "";
            public string X { get; set; } = "";
            public string Y { get; set; } = "";
            public string Z { get; set; } = "";
            public string Problem { get; set; } = "";
        }

        private sealed class CloudLine : Notify
        {
            private bool _on;
            public CloudLine(CloudItem c) { Cloud = c; }
            public CloudItem Cloud { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Name => Cloud.Name;
            public string Shown => Cloud.Visible ? "Shown" : "Hidden";
            public string Status => Cloud.Status;
            public string Path => Cloud.Path;
            public void Refresh() { Raise(nameof(Shown)); Raise(nameof(Status)); Raise(nameof(Path)); }
        }

        private static readonly string[] Units = { "mm", "m", "ft" };

        private readonly IModel _model;
        // Export
        private readonly ObservableCollection<PickRow<CategoryInfo>> _categories = new ObservableCollection<PickRow<CategoryInfo>>();
        private readonly ObservableCollection<PointLine> _outLines = new ObservableCollection<PointLine>();
        private readonly TextBlock _outCount = Ui.Text("", Ui.Small, "Faint");
        private List<PlacedPoint> _out = new List<PlacedPoint>();
        private LengthUnit _outUnit = LengthUnit.Metres;
        private int _decimals = 3;
        // Import
        private readonly ObservableCollection<PointLine> _inLines = new ObservableCollection<PointLine>();
        private readonly TextBlock _inCount = Ui.Text("", Ui.Small, "Faint");
        private List<SurveyPoint> _in = new List<SurveyPoint>();
        private LengthUnit _inUnit = LengthUnit.Metres;
        private TextBox? _paste;
        private long _marker = -1;
        private string _nameParam = "Mark";
        // Clouds
        private readonly ObservableCollection<CloudLine> _clouds = new ObservableCollection<CloudLine>();

        public PointsWindow(IModel model, IntPtr owner)
            : base("Points", "Survey coordinates in and out, point clouds linked and shown", "Fam.Inspect", Glyphs.Points, owner)
        {
            _model = model;
            AddTab("Export coordinates", ExportTab);
            AddTab("Place points", ImportTab);
            AddTab("Point clouds", CloudTab);
            AddAction(Ui.Button("Copy", CopyOut, glyph: Glyphs.Copy, tip: "Copy the coordinates, ready to paste into Excel"), 0);
            AddAction(Ui.Button("Save CSV…", SaveOut, Weight.Primary, Glyphs.Save), 0);
            AddAction(Ui.Button("Place points", Place, Weight.Primary, Glyphs.Add), 1);
            AddAction(Ui.Button("Remove ticked", RemoveClouds, Weight.Quiet, tip: "Remove the ticked point clouds from the project. One undo step."), 2);
            AddAction(Ui.Button("Relink…", Relink, glyph: Glyphs.Open, tip: "Point a missing point cloud at its new file"), 2);
            AddAction(Ui.Button("Hide ticked", () => Clouds(false), glyph: Glyphs.Hide), 2);
            AddAction(Ui.Button("Show ticked", () => Clouds(true), Weight.Primary, Glyphs.Tick), 2);
        }

        protected override void OnTabShown(int index)
        {
            if (index == 0) Collect();
            if (index == 1) Parse();
            if (index == 2) Status(_clouds.Count == 0 ? "There are no point clouds in this project." : Tr.F("{0} of {1} point clouds shown in the active view.", _clouds.Count(c => c.Cloud.Visible), _clouds.Count));
        }

        private static string F(double v, int d) => v.ToString("F" + d.ToString(CultureInfo.InvariantCulture), CultureInfo.CurrentCulture);

        private static DataGrid PointGrid(ObservableCollection<PointLine> rows, bool category)
        {
            var g = Ui.Grid();
            var name = Ui.Column("Name", "Name", 1, star: true);
            name.MinWidth = 60;
            g.Columns.Add(name);
            if (category)
            {
                // Category names run to "Structural Columns" (about 110 px); a star column keeps them whole.
                var cat = Ui.Column("Category", "Category", 1, star: true);
                cat.MinWidth = 120;
                g.Columns.Add(cat);
            }
            g.Columns.Add(Ui.Column("East (X)", "X", 80));
            g.Columns.Add(Ui.Column("North (Y)", "Y", 80));
            g.Columns.Add(Ui.Column("Elevation (Z)", "Z", 96));
            if (!category)
            {
                var problem = Ui.Column("Problem", "Problem", 1, star: true);
                problem.MinWidth = 120;
                g.Columns.Add(problem);
            }
            g.ItemsSource = rows;
            return g;
        }

        // ── Export ──

        private UIElement ExportTab()
        {
            foreach (var c in _model.Categories(Scope.WholeModel, false)) _categories.Add(new PickRow<CategoryInfo>(c, c.Name, count: c.Count));
            var cats = Widgets.TickList("Categories", _categories, Collect, out _, "Elements");
            var preview = Widgets.Fill(PointGrid(_outLines, true), ToolWindow.ListHeader("Points in survey coordinates", _outCount));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Units"));
            o.Children.Add(Ui.Segments(Units, 1, i => { _outUnit = (LengthUnit)i; Show(); }));
            o.Children.Add(Ui.Eyebrow("Decimals"));
            o.Children.Add(Ui.Segments(new[] { "0", "1", "2", "3", "4" }, 3, i => { _decimals = i; Show(); }));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Muted("Coordinates are the shared (survey) coordinates Revit reports at the survey point: east, north and elevation. Points come from each element's insertion point, the middle of a line-based element, or the centre of its box."));
            var lists = Widgets.ColumnsSized(14, new[] { new GridLength(260), new GridLength(1, GridUnitType.Star) }, cats, preview);
            return ToolWindow.DataWithOptions(lists, o);
        }

        private void Collect()
        {
            _out = new List<PlacedPoint>();
            foreach (var c in _categories.Where(c => c.On)) _out.AddRange(_model.Points(c.Item));
            Show();
        }

        private void Show()
        {
            _outLines.Clear();
            foreach (var p in _out.Take(1000))
                _outLines.Add(new PointLine { Name = p.Name, Category = p.Category, X = F(Coordinates.FromFeet(p.X, _outUnit), _decimals), Y = F(Coordinates.FromFeet(p.Y, _outUnit), _decimals), Z = F(Coordinates.FromFeet(p.Z, _outUnit), _decimals) });
            _outCount.Text = Tr.F(_out.Count > 1000 ? "{0} points (first 1000 shown)" : "{0} points", _out.Count);
            Status(_out.Count == 0 ? "Tick the categories to export." : Tr.F("{0} points ready.", _out.Count));
        }

        private string OutText() => Coordinates.Csv(_out.Select(p => (p.Name, p.X, p.Y, p.Z)), _outUnit, _decimals);

        private void CopyOut()
        {
            if (_out.Count == 0) { Show(); return; }
            Clipboard.SetText(OutText().Replace(',', '\t'));
            Status(Tr.F("Copied {0} points.", _out.Count), Tone.Good);
        }

        private void SaveOut()
        {
            if (_out.Count == 0) { Show(); return; }
            var dlg = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = _model.Title + " - Points.csv" };
            if (dlg.ShowDialog(this) != true) return;
            File.WriteAllText(dlg.FileName, OutText(), new UTF8Encoding(true));
            Status(Tr.F("Saved {0} points to {1}.", _out.Count, Path.GetFileName(dlg.FileName)), Tone.Good);
        }

        // ── Place points ──

        private UIElement ImportTab()
        {
            var preview = Widgets.Fill(PointGrid(_inLines, false), ToolWindow.ListHeader("Points to place", _inCount));
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Points"));
            var open = Ui.Button("Open a CSV…", OpenCsv, glyph: Glyphs.Folder);
            open.HorizontalAlignment = HorizontalAlignment.Left;
            o.Children.Add(open);
            o.Children.Add(Ui.Muted("or paste name, X, Y, Z lines (a header row is skipped, Z is optional):"));
            _paste = Ui.Field();
            _paste.AcceptsReturn = true;
            _paste.AcceptsTab = true;
            _paste.Height = 150;
            _paste.TextWrapping = TextWrapping.NoWrap;
            _paste.VerticalContentAlignment = VerticalAlignment.Top;
            _paste.FontFamily = new System.Windows.Media.FontFamily("Consolas");
            _paste.Margin = new Thickness(0, 6, 0, 8);
            _paste.TextChanged += (s, e) => Parse();
            System.Windows.Automation.AutomationProperties.SetName(_paste, "Points");
            o.Children.Add(_paste);
            o.Children.Add(Ui.Eyebrow("Units in the file"));
            o.Children.Add(Ui.Segments(Units, 1, i => { _inUnit = (LengthUnit)i; Parse(); }));
            o.Children.Add(Ui.Divider());
            var markers = _model.MarkerTypes();
            if (markers.Count > 0) _marker = markers[0].Value;
            o.Children.Add(Ui.Labelled("Place", Ui.Combo(markers.Select(m => m.Key), markers.FirstOrDefault().Key, v => _marker = markers.FirstOrDefault(m => m.Key == v).Value), 90));
            o.Children.Add(Ui.Labelled("Name into", Ui.Combo(new[] { "Mark", "Comments" }, _nameParam, v => _nameParam = v), 90));
            o.Children.Add(Ui.Muted("Any point-based family can mark a point. Coordinates are read as shared (survey) coordinates."));
            return ToolWindow.DataWithOptions(preview, o);
        }

        private void OpenCsv()
        {
            var dlg = new OpenFileDialog { Filter = "Points (*.csv;*.txt)|*.csv;*.txt|All files|*.*" };
            if (dlg.ShowDialog(this) != true) return;
            if (_paste != null) _paste.Text = File.ReadAllText(dlg.FileName);
        }

        private void Parse()
        {
            _in = Coordinates.Parse(_paste?.Text);
            _inLines.Clear();
            foreach (var p in _in)
                _inLines.Add(new PointLine { Name = p.Name, X = p.Problem == null ? F(p.X, 3) : "", Y = p.Problem == null ? F(p.Y, 3) : "", Z = p.Problem == null ? F(p.Z, 3) : "", Problem = p.Problem ?? "" });
            int ok = _in.Count(p => p.Problem == null);
            _inCount.Text = Tr.F("{0} of {1} can be placed", ok, _in.Count);
            Status(_in.Count == 0 ? "Open or paste a list of points." : ok == _in.Count ? Tr.F("{0} points ready.", ok) : Tr.F("{0} lines have a problem and will be skipped.", _in.Count - ok), ok == _in.Count ? Tone.Neutral : Tone.Warn);
        }

        private void Place()
        {
            var good = _in.Where(p => p.Problem == null).ToList();
            if (good.Count == 0) { Parse(); return; }
            if (_marker < 0) { Status("Load a point-based family to mark the points with.", Tone.Warn); return; }
            var r = _model.PlacePoints(good, _inUnit, _marker, _nameParam);
            if (r.Failures.Count == 0) Status(Tr.F("Placed {0} points.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Placed {0}; {1} failed.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Points", string.Join("\n", r.Failures.Take(40)));
            }
        }

        // ── Point clouds ──

        private CloudPlacement _placement = CloudPlacement.SharedCoordinates;
        private TextBlock _cloudCount = Ui.Text("", Ui.Small, "Faint");
        private readonly StackPanel _linkNotes = new StackPanel();

        private readonly ObservableCollection<PickRow<ViewItem>> _cloudViews = new ObservableCollection<PickRow<ViewItem>>();
        private bool _inTickedViews;

        private UIElement CloudTab()
        {
            LoadClouds();
            foreach (var v in _model.Views().Where(v => !v.IsSheet && !v.IsTemplate && v.CanHide)
                         .OrderBy(v => v.Kind, Core.Text.NaturalComparer.Instance).ThenBy(v => v.Name, Core.Text.NaturalComparer.Instance))
                _cloudViews.Add(new PickRow<ViewItem>(v, v.Name, Tr.T(v.Kind)));
            var g = Ui.Grid(readOnly: false);
            g.Columns.Add(Ui.CheckColumn("On"));
            foreach (var (h, b, w) in new[] { ("Point cloud", "Name", 0.0), ("In view", "Shown", 90.0), ("File", "Status", 90.0), ("Path", "Path", 0.0) })
            {
                var c = w == 0 ? Ui.Column(h, b, 1, star: true) : Ui.Column(h, b, w);
                if (w == 0) c.MinWidth = 140;
                c.IsReadOnly = true;
                g.Columns.Add(c);
            }
            g.ItemsSource = _clouds;
            var list = Widgets.Fill(g, ToolWindow.ListHeader("Point clouds", _cloudCount));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Link point clouds"));
            o.Children.Add(Ui.Muted("ReCap project (.rcp) or scan (.rcs) files.", wrap: true));
            o.Children.Add(Ui.Eyebrow("Placement"));
            var placement = Ui.Segments(new[] { "Shared coordinates", "Origin to origin" }, 0, i => _placement = i == 0 ? CloudPlacement.SharedCoordinates : CloudPlacement.OriginToOrigin);
            System.Windows.Automation.AutomationProperties.SetName(placement, "Placement");
            o.Children.Add(placement);
            o.Children.Add(Ui.Muted("Shared coordinates suits survey scans registered to site coordinates.", wrap: true));
            var link = Ui.Button("Link files…", LinkFiles, Weight.Secondary, Glyphs.Add, "Pick ReCap files to link");
            link.Margin = new Thickness(0, 10, 0, 6);
            link.HorizontalAlignment = HorizontalAlignment.Left;
            o.Children.Add(link);
            o.Children.Add(_linkNotes);

            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Show and hide in"));
            var views = Widgets.TickList("Views", _cloudViews, null, out _, "", showDetail: true, detailHeader: "Kind");
            views.Height = 260;
            views.Margin = new Thickness(0, 8, 0, 0);
            views.IsEnabled = false;
            o.Children.Add(Ui.Segments(new[] { "Active view", "Ticked views" }, 0, i => { _inTickedViews = i == 1; views.IsEnabled = _inTickedViews; }));
            o.Children.Add(views);
            return ToolWindow.DataWithOptions(list, o);
        }

        private void LoadClouds()
        {
            _clouds.Clear();
            foreach (var c in _model.PointClouds()) _clouds.Add(new CloudLine(c));
            int missing = _clouds.Count(c => c.Cloud.Status == "Not found");
            _cloudCount.Text = missing > 0 ? Tr.F("{0} in the project · {1} not found", _clouds.Count, missing) : Tr.F("{0} in the project", _clouds.Count);
        }

        private void LinkFiles()
        {
            var dlg = new OpenFileDialog { Filter = CloudFiles.DialogFilter, Multiselect = true, Title = "Link point clouds" };
            if (dlg.ShowDialog(this) != true) return;
            LinkPaths(dlg.FileNames);
        }

        internal void LinkPaths(IEnumerable<string> paths)
        {
            var plans = CloudFiles.Plan(paths, _clouds.Select(c => c.Cloud.Path.Length > 0 ? c.Cloud.Path : c.Cloud.Name));
            _linkNotes.Children.Clear();
            foreach (var p in plans.Where(p => !p.WillLink))
            {
                var b = Ui.Banner(p.Name + ": " + p.Problem, Tone.Warn);
                b.Margin = new Thickness(0, 0, 0, 4);
                _linkNotes.Children.Add(b);
            }
            var go = plans.Where(p => p.WillLink).Select(p => p.Path).ToList();
            if (go.Count == 0) { Status("Nothing to link.", Tone.Warn); return; }
            var r = _model.LinkClouds(go, _placement);
            LoadClouds();
            Status(Tr.F(r.Written == 1 ? "Linked {0} point cloud" : "Linked {0} point clouds", r.Written) + (r.Failures.Count > 0 ? ". " + r.Failures[0] : "."), r.Failures.Count == 0 ? Tone.Good : Tone.Warn);
        }

        private void Relink()
        {
            var ticked = _clouds.Where(c => c.On).ToList();
            if (ticked.Count != 1) { Status("Tick the one point cloud to relink.", Tone.Warn); return; }
            var c = ticked[0];
            var dlg = new OpenFileDialog { Filter = CloudFiles.DialogFilter, Title = Tr.F("New file for {0}", c.Name), FileName = c.Cloud.Name };
            if (dlg.ShowDialog(this) != true) return;
            var r = _model.RelinkCloud(c.Cloud.Id, dlg.FileName);
            LoadClouds();
            Status(r.Failures.Count == 0 ? Tr.F("Relinked {0}.", c.Name) : r.Failures[0], r.Failures.Count == 0 ? Tone.Good : Tone.Bad);
        }

        private void RemoveClouds()
        {
            var ids = _clouds.Where(c => c.On).Select(c => c.Cloud.Id).ToList();
            if (ids.Count == 0) { Status("Tick the point clouds first.", Tone.Warn); return; }
            var r = _model.RemoveClouds(ids);
            LoadClouds();
            Status(Tr.F(r.Written == 1 ? "Removed {0} point cloud. Undo in Revit brings it back." : "Removed {0} point clouds. Undo in Revit brings them back.", r.Written), r.Failures.Count == 0 ? Tone.Good : Tone.Warn);
        }

        private void Clouds(bool show)
        {
            var ids = _clouds.Where(c => c.On).Select(c => c.Cloud.Id).ToList();
            if (ids.Count == 0) { Status("Tick the point clouds first.", Tone.Warn); return; }
            if (_inTickedViews)
            {
                var views = _cloudViews.Where(v => v.On).Select(v => v.Item.Id).ToList();
                if (views.Count == 0) { Status("Tick the views to show or hide the point clouds in.", Tone.Warn); return; }
                var rv = _model.SetCloudVisibility(ids, show, views);
                Status(Tr.F(show ? "Shown {0} point clouds in {1} views." : "Hidden {0} point clouds in {1} views.", ids.Count, rv.Written) +
                       (rv.Failures.Count > 0 ? " " + Tr.F("{0} views refused.", rv.Failures.Count) : ""), rv.Failures.Count == 0 ? Tone.Good : Tone.Warn);
                if (rv.Failures.Count > 0) _model.Report("CamelRoots Points", string.Join("\n", rv.Failures.Take(40)));
                return;
            }
            var r = _model.SetCloudVisibility(ids, show);
            foreach (var c in _clouds) c.Refresh();
            Status(Tr.F(show ? "Shown {0} point clouds in the active view." : "Hidden {0} point clouds in the active view.", r.Written), r.Failures.Count == 0 ? Tone.Good : Tone.Warn);
        }
    }
}
