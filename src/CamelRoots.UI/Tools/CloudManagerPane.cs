using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CamelRoots.Core.Points;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Point Cloud Manager: a pane beside the view. "In View" holds the clouds and display of the
    /// active view; "Whole Model" holds the level range and boundaries that filter every cloud.
    /// Boundaries and presets are kept in the model, so the team shares them.
    /// </summary>
    internal sealed class CloudManagerPane : UserControl
    {
        private sealed class FilterState
        {
            public string Levels = "";
            public string Boundary = "";
        }

        private readonly Func<ICloudModel?> _modelOf;
        private readonly IModelRunner _runner;
        private readonly StackPanel _root = new StackPanel();
        private ICloudModel? _model;
        private CloudStore _store = new CloudStore();
        private LevelRange _range = new LevelRange(new List<LevelInfo>());
        private string _boundary = "";
        private CloudHistory<FilterState> _history = new CloudHistory<FilterState>(new FilterState());
        private bool[] _spaceHasPoints = Array.Empty<bool>();
        private int _dragFrom = -1;
        private readonly HashSet<string> _collapsed = new HashSet<string>(StringComparer.Ordinal);
        private string _unit = "mm";
        // What Build shows, read in Reload: Revit allows model reads only inside its API calls.
        private List<CloudItem> _clouds = new List<CloudItem>();
        private CloudDisplay _display = new CloudDisplay();
        private List<ScopeBoxInfo> _scopeBoxes = new List<ScopeBoxInfo>();
        private string _viewName = "";
        private bool _takesBox;

        public CloudManagerPane(Func<ICloudModel?> model, IModelRunner runner)
        {
            _modelOf = model;
            _runner = runner;
            Skin.Apply(this);
            SetResourceReference(BackgroundProperty, "Bg");
            FontSize = Ui.Body;
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _root };
            Reload();
        }

        /// <summary>Read the model again: on opening, on switching views or documents. Call it where the model may be read.</summary>
        public void Reload()
        {
            // The pane lives as long as Revit, so it follows a theme switch each time it reloads.
            Skin.UseDark(Core.Text.UserSettings.IsDark(UserSettings.Load().Theme, ToolWindow.HostIsDark?.Invoke()));
            Skin.Apply(this);
            _model = _modelOf();
            if (_model != null)
            {
                Snapshot();
                _store = _model.LoadCloudStore();
                var old = _range.ToText();
                _range = new LevelRange(_model.StoryLevels());
                LevelRange.Apply(_range, old);
                _unit = (_model as ISectionBoxModel)?.LengthUnit ?? "mm";
                SpaceCheck();
            }
            Build();
        }

        private void Snapshot()
        {
            _clouds = _model!.PointClouds();
            _display = _model.ReadCloudDisplay();
            _scopeBoxes = _model.ScopeBoxBounds();
            _viewName = _model.ActiveViewName();
            _takesBox = _model.ViewTakesBox();
        }

        /// <summary>Do model work, read what changed, then redraw.</summary>
        private void Work(Action work) => _runner.Run(() =>
        {
            work();
            if (_model != null) { Snapshot(); SpaceCheck(); }
            Dispatcher.Invoke(Build);
        });

        // ── Layout ───────────────────────────────────────────────────────────

        private void Build()
        {
            _root.Children.Clear();
            _root.Children.Add(Toolbar());
            if (_model == null)
            {
                var none = Ui.Muted("Open a project to manage its point clouds.");
                none.Margin = new Thickness(12);
                _root.Children.Add(none);
                return;
            }
            _root.Children.Add(Band("In View", _viewName));
            _root.Children.Add(Section("clouds", "Clouds", Glyphs.PointClouds, null, CloudList()));
            _root.Children.Add(Section("display", "Display Settings", Glyphs.Sliders, null, Display()));
            _root.Children.Add(Section("vpresets", "Presets", Glyphs.Save, Plus(NewViewPreset, "Save the cloud visibility and display as a preset"), ViewPresets()));
            _root.Children.Add(Band("Whole Model", ""));
            _root.Children.Add(Section("levels", "Levels", Glyphs.Levels, ClearLevels(), LevelBands()));
            _root.Children.Add(Section("bounds", "Boundaries", Glyphs.Boundary, null, Boundaries()));
            _root.Children.Add(Section("mpresets", "Presets", Glyphs.Save, Plus(NewModelPreset, "Save the levels and boundary as a preset"), ModelPresets()));
        }

        private UIElement Toolbar()
        {
            var bar = new WrapPanel { Margin = new Thickness(8, 8, 8, 6) };
            bar.Children.Add(Tool("New", Glyphs.Boundary, NewBoundary, "Drag a rectangle in the view: a new boundary"));
            bar.Children.Add(Tool("Batch", Glyphs.Copy, Batch, "Boundaries from scope boxes"));
            bar.Children.Add(Gap());
            bar.Children.Add(Tool("", Glyphs.Undo, () => Step(_history.Undo()), "Undo the last filter or display change", _history.CanUndo));
            bar.Children.Add(Tool("", Glyphs.Redo, () => Step(_history.Redo()), "Redo", _history.CanRedo));
            bar.Children.Add(Tool("", Glyphs.Sync, ResetAll, "Reset all: clear the filter, show every cloud, reset the display"));
            bar.Children.Add(Tool("", Glyphs.Hide, ShowHideAll, "Show or hide every point cloud in the active view"));
            var strip = new Border { Child = bar, BorderThickness = new Thickness(0, 0, 0, 1) };
            strip.SetResourceReference(Border.BorderBrushProperty, "Bd");
            strip.SetResourceReference(Border.BackgroundProperty, "Card");
            return strip;
        }

        private static UIElement Gap()
        {
            var b = new Border { Width = 1, Height = 22, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            b.SetResourceReference(Border.BackgroundProperty, "Bd");
            return b;
        }

        private static Button Tool(string caption, string glyph, Action run, string tip, bool enabled = true)
        {
            var b = Ui.Button(caption, run, glyph: glyph, tip: tip);
            // A dock pane is narrow: compact buttons keep the toolbar on one line.
            b.Padding = caption.Length == 0 ? new Thickness(7, 4, 7, 4) : new Thickness(9, 4, 10, 4);
            b.Margin = new Thickness(0, 0, 3, 0);
            b.IsEnabled = enabled;
            return b;
        }

        private static UIElement Band(string title, string detail)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Text(Tr.T(title), Ui.Body, "Text", FontWeights.SemiBold));
            if (detail.Length > 0)
            {
                var d = Ui.Text("· " + detail, Ui.Small, "Muted");
                d.Margin = new Thickness(6, 0, 0, 0);
                d.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(d);
            }
            var b = new Border { Child = row, Padding = new Thickness(12, 8, 12, 8), BorderThickness = new Thickness(0, 1, 0, 1), Margin = new Thickness(0, 6, 0, 0) };
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            b.SetResourceReference(Border.BorderBrushProperty, "Bd");
            return b;
        }

        /// <summary>A heading that folds its content, with an optional button at the right.</summary>
        private UIElement Section(string key, string title, string glyph, UIElement? extra, UIElement content)
        {
            bool open = !_collapsed.Contains(key);
            var chevron = Ui.Glyph(open ? Glyphs.Down : Glyphs.Right, 12, "Muted");
            var head = new DockPanel { Margin = new Thickness(10, 8, 10, 4), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            if (extra != null) { DockPanel.SetDock(extra, Dock.Right); head.Children.Add(extra); }
            var left = new StackPanel { Orientation = Orientation.Horizontal };
            left.Children.Add(chevron);
            var g = Ui.Glyph(glyph, 15, "Accent");
            g.Margin = new Thickness(6, 0, 6, 0);
            left.Children.Add(g);
            left.Children.Add(Ui.Text(Tr.T(title), Ui.Small, "Text", FontWeights.SemiBold));
            head.Children.Add(left);
            var body = new Border { Child = content, Padding = new Thickness(30, 0, 10, 6), Visibility = open ? Visibility.Visible : Visibility.Collapsed };
            left.MouseLeftButtonUp += (s, e) =>
            {
                if (!_collapsed.Remove(key)) _collapsed.Add(key);
                Build();
            };
            return Widgets.Stack(head, body);
        }

        private static Button Plus(Action run, string tip)
        {
            var b = Ui.Button("", run, glyph: Glyphs.Add, tip: tip);
            b.Padding = new Thickness(4, 2, 4, 2);
            return b;
        }

        private Button ClearLevels()
        {
            var b = Ui.Button("", () => { _range.Clear(); FilterChanged(); }, glyph: Glyphs.Close, tip: "Clear the level range");
            b.Padding = new Thickness(4, 2, 4, 2);
            b.IsEnabled = !_range.IsEmpty;
            return b;
        }

        // ── In View ──────────────────────────────────────────────────────────

        private UIElement CloudList()
        {
            var list = new StackPanel();
            var clouds = _clouds;
            if (clouds.Count == 0) list.Children.Add(Ui.Muted("The project has no point clouds."));
            foreach (var c in clouds)
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Background = Brushes.Transparent };
                var eye = Ui.Button("", () => { var id = c.Id; var vis = !c.Visible; Work(() => _model!.SetCloudVisibility(new[] { id }, vis)); }, glyph: c.Visible ? Glyphs.Eye : Glyphs.Hide, tip: c.Visible ? "Hide in the active view" : "Show in the active view");
                eye.Padding = new Thickness(4, 2, 4, 2);
                DockPanel.SetDock(eye, Dock.Right);
                row.Children.Add(eye);
                var name = Ui.Text(c.Name, Ui.Small, c.Visible ? "Text" : "Faint");
                name.VerticalAlignment = VerticalAlignment.Center;
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.ToolTip = c.Path.Length > 0 ? c.Path : null;
                row.Children.Add(name);
                var id0 = c.Id;
                row.ContextMenu = Menu(
                    ("Select", () => _runner.Run(() => _model!.SelectElements(new[] { id0 }))),
                    ("Isolate in View", () => Work(() => _model!.IsolateInView(id0))),
                    ("Zoom to cloud", () => _runner.Run(() => _model!.ZoomTo(id0))),
                    ("Show/Hide", () => Work(() => _model!.SetCloudVisibility(new[] { id0 }, !c.Visible))),
                    ("Export visible points…", () => _runner.Run(() => new CloudExportWindow((IModel)_model!, IntPtr.Zero, new[] { id0 }).ShowDialog())));
                list.Children.Add(row);
            }
            return list;
        }

        private static ContextMenu Menu(params (string Caption, Action Run)[] items)
        {
            var m = new ContextMenu();
            foreach (var (caption, run) in items)
            {
                var mi = new MenuItem { Header = Tr.T(caption) };
                mi.Click += (s, e) => run();
                m.Items.Add(mi);
            }
            return m;
        }

        private static readonly string[] ColorModes = { "No override", "By levels", "By scan", "Intensity", "Normals" };

        private UIElement Display()
        {
            var d = _display;
            var color = Ui.Combo(ColorModes.Select(Tr.T), Tr.T(ColorModes[(int)d.Color]), v =>
            {
                var mode = (CloudColorMode)Array.IndexOf(ColorModes.Select(Tr.T).ToArray(), v);
                if (mode == d.Color) return;
                d.Color = mode;
                ApplyDisplay(d);
            });
            if (d.Locked.Length > 0) { color.IsEnabled = false; color.ToolTip = Tr.T(d.Locked); }
            var halftone = Ui.Check("", d.Halftone, v => { d.Halftone = v; ApplyDisplay(d); });
            // Revit has no API for the point size, so the pane says where to set it instead of showing a dead slider.
            var sizeHost = Ui.Muted("Set in Visibility/Graphics");
            sizeHost.VerticalAlignment = VerticalAlignment.Center;
            sizeHost.ToolTip = Tr.T("Revit does not let add-ins change the point size. Set it in the view's Visibility/Graphics.");
            return Widgets.Stack(Ui.Labelled("Color", color, 110), Ui.Labelled("Halftone", halftone, 110), Ui.Labelled("Point size", sizeHost, 110));
        }

        private void ApplyDisplay(CloudDisplay d) => _runner.Run(() =>
        {
            var r = _model!.SetCloudDisplay(d, _range.Levels);
            _display = _model.ReadCloudDisplay();
            if (r.Failures.Count > 0) Dispatcher.Invoke(() => Note(r.Failures[0]));
        });

        private UIElement ViewPresets()
        {
            var list = new StackPanel();
            if (_store.ViewPresets.Count == 0) list.Children.Add(Ui.Muted("Click + to save the cloud visibility and display."));
            foreach (var p in _store.ViewPresets)
            {
                var preset = p;
                list.Children.Add(PresetRow(p.Name, () => UseViewPreset(preset), () => { SaveViewPreset(preset); }, () => Rename(preset.Name, n => preset.Name = n, _store.ViewPresets.Select(x => x.Name)), () => { _store.ViewPresets.Remove(preset); Save(); }));
            }
            return list;
        }

        private UIElement ModelPresets()
        {
            var list = new StackPanel();
            if (_store.ModelPresets.Count == 0) list.Children.Add(Ui.Muted("Click + to save the levels and boundary."));
            foreach (var p in _store.ModelPresets)
            {
                var preset = p;
                list.Children.Add(PresetRow(p.Name, () => UseModelPreset(preset), () => { preset.Levels = _range.ToText(); preset.Boundary = _boundary; Save(); }, () => Rename(preset.Name, n => preset.Name = n, _store.ModelPresets.Select(x => x.Name)), () => { _store.ModelPresets.Remove(preset); Save(); }));
            }
            return list;
        }

        private UIElement PresetRow(string name, Action use, Action save, Action rename, Action delete)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand };
            var s = Ui.Button("Save", save, tip: "Overwrite this preset with what is shown now");
            s.Padding = new Thickness(6, 1, 6, 1);
            DockPanel.SetDock(s, Dock.Right);
            row.Children.Add(s);
            var t = Ui.Text(name, Ui.Small, "Text");
            t.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(t);
            t.MouseLeftButtonUp += (x, e) => use();
            row.ContextMenu = Menu(("Rename", rename), ("Delete", delete));
            return row;
        }

        // ── Whole Model ──────────────────────────────────────────────────────

        private UIElement LevelBands()
        {
            var stack = new StackPanel();
            var levels = _range.Levels;
            if (levels.Count < 2)
            {
                stack.Children.Add(Ui.Muted("Mark at least two levels as Building Story to filter by height."));
                return stack;
            }
            // Top level first, as a section reads.
            for (int i = levels.Count - 1; i >= 0; i--)
            {
                var name = Ui.Text(levels[i].Name, Ui.Small, "Text");
                name.Margin = new Thickness(18, 0, 0, 0);
                stack.Children.Add(name);
                if (i == 0) break;
                int space = i - 1;
                bool on = _range.Selected(space);
                bool hasPoints = space >= _spaceHasPoints.Length || _spaceHasPoints[space];
                var band = new Border
                {
                    Height = 16,
                    Margin = new Thickness(0, 2, 0, 2),
                    CornerRadius = new CornerRadius(3),
                    Cursor = Cursors.Hand,
                    ToolTip = hasPoints ? Tr.F("Between {0} and {1}. Click, Shift+click or drag.", levels[space].Name, levels[space + 1].Name) : Tr.T("No points here inside the active boundary"),
                };
                if (on) band.SetResourceReference(Border.BackgroundProperty, "Accent");
                else band.SetResourceReference(Border.BackgroundProperty, hasPoints ? "Card" : "Bd");
                band.BorderThickness = new Thickness(1);
                band.SetResourceReference(Border.BorderBrushProperty, "Bd");
                band.MouseLeftButtonDown += (s, e) =>
                {
                    if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) _range.ShiftClick(space);
                    else _dragFrom = space;
                    e.Handled = true;
                };
                band.MouseLeftButtonUp += (s, e) =>
                {
                    if (_dragFrom < 0) { FilterChanged(); return; }
                    if (_dragFrom == space) _range.Click(space); else _range.Drag(_dragFrom, space);
                    _dragFrom = -1;
                    FilterChanged();
                };
                stack.Children.Add(band);
            }
            var top = Ui.Field(LengthText.Show(_range.TopOffset, _unit), width: 90);
            var bottom = Ui.Field(LengthText.Show(_range.BottomOffset, _unit), width: 90);
            top.LostFocus += (s, e) => { var v = LengthText.ToMm(top.Text, _unit); if (v != null && Math.Abs(v.Value - _range.TopOffset) > 1e-6) { _range.TopOffset = v.Value; FilterChanged(); } };
            bottom.LostFocus += (s, e) => { var v = LengthText.ToMm(bottom.Text, _unit); if (v != null && Math.Abs(v.Value - _range.BottomOffset) > 1e-6) { _range.BottomOffset = v.Value; FilterChanged(); } };
            top.ToolTip = Tr.T("Moves the top limit up (or down, below zero)");
            bottom.ToolTip = Tr.T("Moves the bottom limit up (or down, below zero)");
            var offsets = Widgets.Row(Ui.Labelled("Top", top, 64), Ui.Labelled("Bottom", bottom, 74));
            offsets.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(offsets);
            return stack;
        }

        private UIElement Boundaries()
        {
            var list = new StackPanel();
            if (_store.Boundaries.Count == 0) list.Children.Add(Ui.Muted("Click New, then drag a rectangle in a plan, section, elevation or orthographic 3D view."));
            foreach (var b in _store.Boundaries)
            {
                var boundary = b;
                bool active = string.Equals(b.Name, _boundary, StringComparison.OrdinalIgnoreCase);
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2), Cursor = Cursors.Hand };
                var bg = new Border { Child = row, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 3, 6, 3) };
                if (active) bg.SetResourceReference(Border.BackgroundProperty, "AccentWash"); else bg.Background = Brushes.Transparent;
                if (active)
                {
                    var redraw = Ui.Button("Redraw", () => Redraw(boundary), tip: "Draw a smaller rectangle inside this boundary");
                    redraw.Padding = new Thickness(6, 1, 6, 1);
                    DockPanel.SetDock(redraw, Dock.Right);
                    row.Children.Add(redraw);
                }
                var g = Ui.Glyph(Glyphs.Boundary, 13, b.Empty ? "Faint" : "Accent");
                g.Margin = new Thickness(0, 0, 6, 0);
                DockPanel.SetDock(g, Dock.Left);
                row.Children.Add(g);
                var t = Ui.Text(b.Name, Ui.Small, b.Empty ? "Faint" : "Text", active ? FontWeights.SemiBold : FontWeights.Normal);
                t.VerticalAlignment = VerticalAlignment.Center;
                if (b.Empty) t.ToolTip = Tr.T("No points inside it in the level range");
                row.Children.Add(t);
                bg.MouseLeftButtonUp += (s, e) =>
                {
                    _boundary = active ? "" : boundary.Name;
                    FilterChanged();
                };
                bg.ContextMenu = Menu(
                    ("Rename", () => Rename(boundary.Name, n => { if (_boundary == boundary.Name) _boundary = n; boundary.Name = n; }, _store.Boundaries.Select(x => x.Name))),
                    ("Duplicate", () => { _store.Duplicate(boundary); Save(); }),
                    ("Delete", () => { _store.Boundaries.Remove(boundary); if (active) { _boundary = ""; FilterChanged(); } Save(); }));
                list.Children.Add(bg);
            }
            return list;
        }

        // ── Filtering ────────────────────────────────────────────────────────

        private List<Plane3> Planes()
        {
            var b = _store.Boundaries.FirstOrDefault(x => string.Equals(x.Name, _boundary, StringComparison.OrdinalIgnoreCase));
            var band = _range.IsEmpty ? null : CloudFilter.Band(_range.Bottom!.Value, _range.Top!.Value);
            return CloudFilter.Combine(b?.Planes(), band);
        }

        private void FilterChanged(bool record = true)
        {
            if (record) _history.Push(new FilterState { Levels = _range.ToText(), Boundary = _boundary });
            var planes = Planes();
            _runner.Run(() =>
            {
                var r = _model!.FilterClouds(planes);
                SpaceCheck();
                Dispatcher.Invoke(() => { Build(); if (r.Failures.Count > 0) Note(r.Failures[0]); });
            });
        }

        /// <summary>Grey out the spaces between levels that hold no points inside the boundary.</summary>
        private void SpaceCheck()
        {
            if (_model == null) return;
            var b = _store.Boundaries.FirstOrDefault(x => string.Equals(x.Name, _boundary, StringComparison.OrdinalIgnoreCase));
            var levels = _range.Levels;
            _spaceHasPoints = new bool[Math.Max(0, levels.Count - 1)];
            for (int i = 0; i + 1 < levels.Count; i++)
                _spaceHasPoints[i] = _model.AnyPointInside(CloudFilter.Combine(b?.Planes(), CloudFilter.Band(levels[i].Elevation, levels[i + 1].Elevation)));
        }

        private void Step(FilterState s)
        {
            LevelRange.Apply(_range, s.Levels);
            _boundary = s.Boundary;
            FilterChanged(record: false);
        }

        private void ResetAll()
        {
            _range.Clear();
            _boundary = "";
            _history = new CloudHistory<FilterState>(new FilterState { Levels = _range.ToText() });
            var clouds = _clouds.Select(c => c.Id).ToList();
            Work(() =>
            {
                _model!.FilterClouds(new List<Plane3>());
                _model.SetCloudVisibility(clouds, true);
                _model.SetCloudDisplay(new CloudDisplay(), _range.Levels);
            });
        }

        private void ShowHideAll()
        {
            var clouds = _clouds;
            bool show = clouds.Any(c => !c.Visible);
            Work(() => _model!.SetCloudVisibility(clouds.Select(c => c.Id).ToList(), show));
        }

        private void NewBoundary()
        {
            if (!_takesBox) { Note("Open a plan, section, elevation or orthographic 3D view to draw a boundary."); return; }
            var keep = _boundary;
            // While drawing, the active boundary is lifted so the points around it show; the level range stays.
            _boundary = "";
            _runner.Run(() => _model.FilterClouds(Planes()));
            _runner.PickBox(box => Dispatcher.Invoke(() =>
            {
                if (box == null) { _boundary = keep; FilterChanged(false); return; }
                var v = box.Value;
                var b = new CloudBoundary { Name = CloudStore.UniqueName(Tr.T("Boundary"), _store.Boundaries.Select(x => x.Name)), MinX = v.MinX, MinY = v.MinY, MaxX = v.MaxX, MaxY = v.MaxY };
                if (v.MaxZ - v.MinZ > 1) { b.MinZ = v.MinZ; b.MaxZ = v.MaxZ; }
                var band = _range.IsEmpty ? null : CloudFilter.Band(_range.Bottom!.Value, _range.Top!.Value);
                b.Empty = !_model.AnyPointInside(CloudFilter.Combine(b.Planes(), band));
                _store.Boundaries.Add(b);
                _boundary = b.Name;
                Save();
                FilterChanged();
            }));
        }

        private void Redraw(CloudBoundary b)
        {
            _runner.PickBox(box => Dispatcher.Invoke(() =>
            {
                if (box == null) return;
                var v = box.Value;
                // Narrow only: the new rectangle is clipped to the old one.
                b.MinX = Math.Max(b.MinX, v.MinX); b.MinY = Math.Max(b.MinY, v.MinY);
                b.MaxX = Math.Min(b.MaxX, v.MaxX); b.MaxY = Math.Min(b.MaxY, v.MaxY);
                if (b.MaxX < b.MinX) b.MaxX = b.MinX;
                if (b.MaxY < b.MinY) b.MaxY = b.MinY;
                Save();
                FilterChanged();
            }));
        }

        private void Batch()
        {
            var boxes = _scopeBoxes;
            if (boxes.Count == 0) { Note("The project has no scope boxes."); return; }
            var w = Dialog(420);
            var checks = boxes.Select(b => Ui.Check(b.Name, true)).ToList();
            var height = Ui.Check("Take the height from each scope box", true, null, "Off: the boundary has no top or bottom, so the level range sets the height.");
            var list = new StackPanel();
            foreach (var c in checks) { c.Margin = new Thickness(0, 2, 0, 2); list.Children.Add(c); }
            var create = Ui.Button("Create", () => w.DialogResult = true, Weight.Primary);
            w.Content = DialogBody(w, Widgets.Stack(Ui.Text(Tr.T("From scope boxes"), Ui.Body, "Text", FontWeights.SemiBold), new ScrollViewer { MaxHeight = 300, Content = list, Margin = new Thickness(0, 8, 0, 8) }, height), create);
            if (w.ShowDialog() != true) return;
            var on = checks.Select(c => c.IsChecked == true).ToList();
            bool useHeight = height.IsChecked == true;
            Work(() =>
            {
            for (int i = 0; i < boxes.Count; i++)
            {
                if (!on[i]) continue;
                var s = boxes[i];
                var b = CloudStore.FromScopeBox(CloudStore.UniqueName(s.Name, _store.Boundaries.Select(x => x.Name)), s.MinX, s.MinY, s.MinZ, s.MaxX, s.MaxY, s.MaxZ, useHeight);
                b.Empty = !_model!.AnyPointInside(b.Planes());
                _store.Boundaries.Add(b);
            }
            _model!.SaveCloudStore(_store);
            });
        }

        private void NewViewPreset()
        {
            var p = new ViewPreset { Name = CloudStore.UniqueName(Tr.T("View preset"), _store.ViewPresets.Select(x => x.Name)) };
            SaveViewPreset(p);
            if (!_store.ViewPresets.Contains(p)) _store.ViewPresets.Add(p);
            Save();
        }

        private void SaveViewPreset(ViewPreset p)
        {
            p.Color = _display.Color;
            p.Halftone = _display.Halftone;
            p.Visible.Clear();
            foreach (var c in _clouds) p.Visible[c.Name] = c.Visible;
            Save();
        }

        private void UseViewPreset(ViewPreset p)
        {
            var clouds = _clouds;
            Work(() =>
            {
                foreach (var c in clouds)
                    if (p.Visible.TryGetValue(c.Name, out var v) && v != c.Visible) _model!.SetCloudVisibility(new[] { c.Id }, v);
                _model!.SetCloudDisplay(new CloudDisplay { Color = p.Color, Halftone = p.Halftone }, _range.Levels);
            });
        }

        private void NewModelPreset()
        {
            _store.ModelPresets.Add(new ModelPreset { Name = CloudStore.UniqueName(Tr.T("Model preset"), _store.ModelPresets.Select(x => x.Name)), Levels = _range.ToText(), Boundary = _boundary });
            Save();
        }

        private void UseModelPreset(ModelPreset p)
        {
            LevelRange.Apply(_range, p.Levels);
            _boundary = _store.Boundaries.Any(b => string.Equals(b.Name, p.Boundary, StringComparison.OrdinalIgnoreCase)) ? p.Boundary : "";
            FilterChanged();
        }

        private void Save()
        {
            var store = _store;
            _runner.Run(() =>
            {
                var r = _model!.SaveCloudStore(store);
                if (r.Failures.Count > 0) Dispatcher.Invoke(() => Note(r.Failures[0]));
            });
            Build();
        }

        private void Rename(string current, Action<string> set, IEnumerable<string> taken)
        {
            var w = Dialog(360);
            var field = Ui.Field(current);
            var ok = Ui.Button("Rename", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = DialogBody(w, Widgets.Stack(Ui.Text(Tr.T("New name"), Ui.Body, "Text", FontWeights.SemiBold), field), ok);
            w.Loaded += (s, e) => { field.Focus(); field.SelectAll(); };
            if (w.ShowDialog() != true) return;
            var name = field.Text.Trim();
            if (name.Length == 0 || name == current) return;
            set(CloudStore.UniqueName(name, taken.Where(t => t != current)));
            Save();
        }

        private Window Dialog(double width)
        {
            var w = new Window { Title = "CamelRoots", Width = width, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontSize = Ui.Body };
            Skin.Apply(w);
            w.SetResourceReference(BackgroundProperty, "Bg");
            return w;
        }

        private static UIElement DialogBody(Window w, UIElement content, Button ok)
        {
            var cancel = Ui.Button("Cancel", () => w.DialogResult = false);
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var buttons = Widgets.Row(cancel, ok);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 14, 0, 0);
            return new Border { Padding = new Thickness(16), Child = Widgets.Stack(content, buttons) };
        }

        private void Note(string text)
        {
            var t = Ui.Text(Tr.T(text), Ui.Small, "AmberTx", wrap: true);
            t.Margin = new Thickness(12, 8, 12, 8);
            _root.Children.Insert(Math.Min(1, _root.Children.Count), t);
        }

        // ── Studio ──

        internal void DemoState(int first, int last, string boundary)
        {
            _range.Drag(first, last);
            _boundary = boundary;
            SpaceCheck();
            Build();
        }
    }
}
