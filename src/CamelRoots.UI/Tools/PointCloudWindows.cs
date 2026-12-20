using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Points;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>Select Between Levels: keep only the points between two levels, each limit moved by an offset.</summary>
    internal sealed class CloudLevelsWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly List<LevelInfo> _levels;
        private readonly ComboBox _start, _end;
        private readonly TextBox _startOffset, _endOffset;
        private readonly string _unit;

        public CloudLevelsWindow(IModel model, IntPtr owner)
            : base("Select Between Levels", "Keep only the points between two levels", "Fam.Inspect", Glyphs.PointClouds, owner, 760, 500)
        {
            _model = model;
            _unit = model.LengthUnit;
            _levels = model.StoryLevels().OrderBy(l => l.Elevation).ToList();
            if (_levels.Count == 0) _levels = new List<LevelInfo>();
            var names = _levels.Select(l => l.Name).ToList();
            _start = Ui.Combo(names, names.FirstOrDefault(), v => Check());
            _end = Ui.Combo(names, names.Count > 1 ? names[1] : names.FirstOrDefault(), v => Check());
            _startOffset = Ui.Field(LengthText.Show(0, _unit));
            _endOffset = Ui.Field(LengthText.Show(0, _unit));
            _startOffset.TextChanged += (s, e) => Check();
            _endOffset.TextChanged += (s, e) => Check();

            // One row per limit: level and its offset side by side, the same height.
            UIElement Limit(string label, ComboBox level, TextBox offset)
            {
                offset.MinHeight = 0;
                offset.VerticalContentAlignment = VerticalAlignment.Center;
                offset.Padding = new Thickness(10, 0, 10, 0);
                offset.SetBinding(HeightProperty, new System.Windows.Data.Binding("ActualHeight") { Source = level });
                var row = Widgets.ColumnsSized(16, new[] { new GridLength(1, GridUnitType.Star), new GridLength(180) },
                    Widgets.Stack(Ui.Eyebrow(label), level), Widgets.Stack(Ui.Eyebrow(Tr.F("Offset ({0})", _unit)), offset));
                return row;
            }
            var end = Limit("End level", _end, _endOffset);
            ((FrameworkElement)end).Margin = new Thickness(0, 12, 0, 0);
            var grid = Widgets.Stack(Limit("Start level", _start, _startOffset), end);
            var body = Widgets.Stack(
                Widgets.Group("Select start and end levels", grid),
                Ui.Muted("Works in a view that shows the point cloud: a plan, section, elevation or orthographic 3D view. The filter applies to every point cloud in the project; Reset clears it."));
            if (_levels.Count < 2) body.Children.Insert(0, Ui.Banner("Mark at least two levels as Building Story to pick a range.", Tone.Warn));
            SetBody(body);
            AddAction(Ui.Button("Isolate", Isolate, Weight.Primary, Glyphs.Filter, "Keep only the points between the levels"));
            Check();
        }

        private (double Bottom, double Top)? Band()
        {
            var a = _levels.FirstOrDefault(l => l.Name == _start.SelectedItem as string);
            var b = _levels.FirstOrDefault(l => l.Name == _end.SelectedItem as string);
            var oa = LengthText.ToMm(_startOffset.Text, _unit);
            var ob = LengthText.ToMm(_endOffset.Text, _unit);
            if (a == null || b == null || oa == null || ob == null) return null;
            double bottom = a.Elevation + oa.Value, top = b.Elevation + ob.Value;
            if (bottom > top) { var t = bottom; bottom = top; top = t; }
            return (bottom, top);
        }

        private void Check()
        {
            var band = Band();
            if (band == null) { Status("Pick two levels and type the offsets as lengths.", Tone.Warn); return; }
            if (band.Value.Top - band.Value.Bottom < 1) { Status("The range is empty: pick two different levels or move an offset.", Tone.Warn); return; }
            Status(Tr.F("Points from {0} to {1} are kept.", LengthText.Show(band.Value.Bottom, _unit), LengthText.Show(band.Value.Top, _unit)));
        }

        private void Isolate()
        {
            var band = Band();
            if (band == null || band.Value.Top - band.Value.Bottom < 1) { Check(); return; }
            var planes = CloudFilter.Band(band.Value.Bottom, band.Value.Top);
            var r = _model.FilterClouds(planes);
            CloudSession.Push(planes);
            if (r.Failures.Count > 0) Status(string.Join(" ", r.Failures.Take(2)), Tone.Bad);
            else { Status(Tr.F("Isolated the points between the levels in {0} point clouds.", r.Written), Tone.Good); Close(); }
        }
    }

    /// <summary>The filter history the ribbon's Undo, Redo and Reset step through, for the session.</summary>
    internal static class CloudSession
    {
        public static CloudHistory<List<Plane3>> History { get; } = new CloudHistory<List<Plane3>>(new List<Plane3>());
        public static void Push(IReadOnlyList<Plane3> planes) => History.Push(planes.ToList());
    }

    /// <summary>Export the filtered points, or the whole cloud, as points and an optional mesh.</summary>
    internal sealed class CloudExportWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly CheckBox _points, _mesh, _family;
        private readonly ComboBox _density;
        private readonly TemplatePicker _templates;
        private readonly IReadOnlyList<long>? _clouds;
        private static readonly string[] Densities = { "Low Density", "Medium Density", "High Density" };

        public CloudExportWindow(IModel model, IntPtr owner, IReadOnlyList<long>? clouds = null)
            : base("Point Cloud Export", "The isolated points, or the whole cloud, as a file", "Fam.Inspect", Glyphs.PointClouds, owner, 760, 620)
        {
            _model = model;
            _clouds = clouds;
            _points = Ui.Check("Export Points", true, v => Check());
            _mesh = Ui.Check("Export Mesh", false, v => Check(), "A surface seen from above, as 3D faces in a DXF. Flat clouds have no mesh.");
            _density = Ui.Combo(Densities.Select(Tr.T), Tr.T(Densities[0]), v => Check());
            _family = Ui.Check("Open Family After Export (Only For DXF Files)", true, v => { _templates!.IsEnabled = v; Check(); });
            _templates = new TemplatePicker(model.FamilyTemplateFolder(), Check);

            var body = Widgets.Stack(
                Widgets.Group("What to export", Widgets.Row(_points, _mesh), _density,
                    Ui.Muted("Low keeps about 200 000 points, Medium a million, High five million.")),
                Widgets.Group("Family", _family, _templates));
            _mesh.Margin = new Thickness(24, 0, 0, 0);
            _points.VerticalAlignment = _mesh.VerticalAlignment = VerticalAlignment.Center;
            SetBody(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body });
            AddAction(Ui.Button("Export", Export, Weight.Primary, Glyphs.Save, "Choose where to save the file"));
            Check();
        }

        internal TemplatePicker Templates => _templates;

        private CloudDensity Density => (CloudDensity)Math.Max(0, Densities.Select(Tr.T).ToList().IndexOf(_density.SelectedItem as string ?? ""));

        private bool Dxf => _mesh.IsChecked == true;

        private void Check()
        {
            if (_points.IsChecked != true && _mesh.IsChecked != true) { Status("Tick Export Points, Export Mesh or both.", Tone.Warn); return; }
            if (_family.IsChecked == true && _templates.Template == null) { Status("Choose a family template, or clear Open Family After Export.", Tone.Warn); return; }
            Status(Dxf ? "The file is saved as DXF, in metres, at the cloud's position in the model." : "Points can be saved as PTS, XYZ or DXF.");
        }

        private void Export()
        {
            if (_points.IsChecked != true && _mesh.IsChecked != true) { Check(); return; }
            var dlg = new SaveFileDialog
            {
                Filter = Dxf ? "DXF (*.dxf)|*.dxf" : "PTS (*.pts)|*.pts|XYZ (*.xyz)|*.xyz|DXF (*.dxf)|*.dxf",
                FileName = "Point cloud",
            };
            if (dlg.ShowDialog(this) != true) return;
            var path = dlg.FileName;
            List<CloudPoint> pts;
            try { pts = _model.ReadCloudPoints(_clouds, Density); }
            catch (Exception ex) { Status(Tr.F("Could not read the points: {0}", ex.Message), Tone.Bad); return; }
            if (pts.Count == 0) { Status("No points to export: the clouds are hidden or the filter keeps nothing.", Tone.Warn); return; }

            // The file is in metres, as point cloud tools expect.
            var metres = pts.Select(p => new CloudPoint(p.X / 1000, p.Y / 1000, p.Z / 1000, p.Color, p.Intensity)).ToList();
            Mesh? mesh = null;
            string note = "";
            if (_mesh.IsChecked == true)
            {
                mesh = CloudMesh.HeightField(metres, Density);
                if (mesh.Triangles.Count == 0) { mesh = null; note = " " + Tr.T("The cloud is flat, so it has no mesh."); }
            }
            try
            {
                using (var w = new StreamWriter(path, false, new System.Text.UTF8Encoding(false), 1 << 16))
                {
                    var format = CloudWriters.FormatOf(path);
                    if (format == CloudFormat.Pts) CloudWriters.WritePts(w, metres);
                    else if (format == CloudFormat.Xyz) CloudWriters.WriteXyz(w, metres);
                    else CloudWriters.WriteDxf(w, _points.IsChecked == true ? metres : null, mesh);
                }
            }
            catch (Exception ex) { Status(Tr.F("Could not save the file: {0}", ex.Message), Tone.Bad); return; }

            if (_family.IsChecked == true && CloudWriters.FormatOf(path) == CloudFormat.Dxf && _templates.Template != null)
            {
                var r = _model.DxfToFamily(_templates.Template, path, _templates.OriginToOrigin);
                if (r.Failures.Count > 0) { Status(Tr.F("Saved {0} points, but the family failed: {1}", metres.Count, r.Failures[0]), Tone.Warn); return; }
            }
            Status(Tr.F("Saved {0} points to {1}.", metres.Count, Path.GetFileName(path)) + note, Tone.Good);
        }
    }

    /// <summary>Import DXF File: a new family from a template, with the DXF imported into it.</summary>
    internal sealed class DxfFamilyWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly TemplatePicker _templates;

        public DxfFamilyWindow(IModel model, IntPtr owner)
            : base("Import DXF File", "A DXF in a new family, made from your template", "Fam.Inspect", Glyphs.PointClouds, owner, 760, 520)
        {
            _model = model;
            _templates = new TemplatePicker(model.FamilyTemplateFolder(), Check);
            SetBody(Widgets.Stack(Widgets.Group("Family template", _templates),
                Ui.Muted("The family is created from the template, opened, and the DXF is imported into it. Save it and load it into the project when it looks right.")));
            AddAction(Ui.Button("Import", Import, Weight.Primary, Glyphs.Open, "Choose the DXF file"));
            Check();
        }

        internal TemplatePicker Templates => _templates;

        private void Check() => Status(_templates.Template == null ? "Choose the family templates folder and a template." : Tr.F("New families start from {0}.", Path.GetFileName(_templates.Template)), _templates.Template == null ? Tone.Warn : Tone.Neutral);

        private void Import()
        {
            if (_templates.Template == null) { Check(); return; }
            var dlg = new OpenFileDialog { Filter = "DXF (*.dxf)|*.dxf" };
            if (dlg.ShowDialog(this) != true) return;
            var r = _model.DxfToFamily(_templates.Template, dlg.FileName, _templates.OriginToOrigin);
            if (r.Failures.Count > 0) Status(r.Failures[0], Tone.Bad);
            else { Status("The family is open in Revit.", Tone.Good); Close(); }
        }
    }

    /// <summary>Folder, template and placement, as the export and DXF import share them. The folder is remembered.</summary>
    internal sealed class TemplatePicker : StackPanel
    {
        private readonly TextBlock _folderText = Ui.Text("", Ui.Small, "Muted");
        private readonly ComboBox _pick;
        private readonly RadioButton _center, _origin;
        private readonly Action _changed;
        private string _folder;
        private bool _ready;

        public TemplatePicker(string defaultFolder, Action changed)
        {
            _changed = changed;
            var settings = UserSettings.Load();
            _folder = settings.Get("pointclouds.templates", defaultFolder);
            var browse = Ui.Button("Browse", Browse, glyph: Glyphs.Folder, tip: "Choose the family templates folder");
            _folderText.Margin = new Thickness(10, 0, 0, 0);
            _folderText.VerticalAlignment = VerticalAlignment.Center;
            _folderText.TextTrimming = TextTrimming.CharacterEllipsis;
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(browse, Dock.Left);
            row.Children.Add(browse);
            row.Children.Add(_folderText);
            _pick = Ui.Combo(Array.Empty<string>(), null, v => { if (_ready) _changed(); });
            _center = new RadioButton { Content = Tr.T("Import Center to Center"), IsChecked = settings.Get("pointclouds.origin") != "1", Margin = new Thickness(0, 10, 0, 4), GroupName = "place" + GetHashCode() };
            _origin = new RadioButton { Content = Tr.T("Import Origin to Internal Origin"), IsChecked = settings.Get("pointclouds.origin") == "1", GroupName = "place" + GetHashCode() };
            _center.Style = Themed.Radio();
            _origin.Style = Themed.Radio();
            _center.SetResourceReference(Control.ForegroundProperty, "Text");
            _origin.SetResourceReference(Control.ForegroundProperty, "Text");
            var folderLabel = Ui.Muted("Family templates folder");
            folderLabel.Margin = new Thickness(0, 0, 0, 4);
            var pickLabel = Ui.Muted("Select Family Template");
            pickLabel.Margin = new Thickness(0, 0, 0, 4);
            Children.Add(folderLabel);
            Children.Add(row);
            Children.Add(pickLabel);
            Children.Add(_pick);
            Children.Add(_center);
            Children.Add(_origin);
            // No change callback while the window that owns the picker is still being built.
            Fill(notify: false);
            _ready = true;
        }

        public string? Template => _pick.SelectedItem is string name && _folder.Length > 0 ? Path.Combine(_folder, name) : null;
        public bool OriginToOrigin => _origin.IsChecked == true;

        /// <summary>Studio: a made-up folder and templates.</summary>
        internal void UseTemplates(string folder, IEnumerable<string> names)
        {
            _folder = folder;
            _folderText.Text = folder;
            _pick.ItemsSource = names.ToList();
            _pick.SelectedIndex = 0;
            _changed();
        }

        private void Browse()
        {
            var dlg = new OpenFileDialog { Filter = "Family template (*.rft)|*.rft", Title = Tr.T("Choose any template in the folder") };
            if (Directory.Exists(_folder)) dlg.InitialDirectory = _folder;
            if (dlg.ShowDialog() != true) return;
            _folder = Path.GetDirectoryName(dlg.FileName) ?? "";
            var settings = UserSettings.Load();
            settings.Set("pointclouds.templates", _folder);
            settings.Save();
            Fill(Path.GetFileName(dlg.FileName));
        }

        private void Fill(string? select = null, bool notify = true)
        {
            _folderText.Text = _folder.Length == 0 ? Tr.T("No folder chosen") : _folder;
            List<string> names;
            try { names = Directory.Exists(_folder) ? Directory.GetFiles(_folder, "*.rft").Select(Path.GetFileName).Where(n => n != null).Select(n => n!).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>(); }
            catch (Exception) { names = new List<string>(); }
            _pick.ItemsSource = names;
            _pick.SelectedItem = select != null && names.Contains(select) ? select : names.FirstOrDefault(n => n.IndexOf("Generic Model", StringComparison.OrdinalIgnoreCase) >= 0) ?? names.FirstOrDefault();
            if (notify) _changed();
        }
    }
}
