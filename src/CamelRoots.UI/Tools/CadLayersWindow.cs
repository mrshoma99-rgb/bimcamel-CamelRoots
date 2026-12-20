using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CamelRoots.Core.Cad;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>
    /// CAD Layers: Manage Layers shows every CAD import with its layers (colour, show or hide in the view);
    /// CAD Tracing redraws chosen layers as Revit detail lines in a legend or drafting view, so the CAD can go.
    /// </summary>
    internal sealed class CadLayersWindow : ToolWindow
    {
        private static readonly string[] Palette =
        {
            "#000000", "#404040", "#808080", "#C0C0C0", "#FFFFFF", "#FF0000", "#FF7F00", "#FFFF00",
            "#7FFF00", "#00FF00", "#00FFFF", "#007FFF", "#0000FF", "#7F00FF", "#FF00FF", "#7F3F00",
        };
        private readonly IModel _model;
        private List<CadLinkInfo> _links = new List<CadLinkInfo>();
        private readonly HashSet<long> _closed = new HashSet<long>();
        private readonly StackPanel _layerList = new StackPanel();
        private string _layerSearch = "";

        // Tracing
        private readonly ObservableCollection<TraceRow> _rows = new ObservableCollection<TraceRow>();
        private ComboBox? _cad, _sort, _target;
        private TextBox? _name;
        private bool _legend = true;
        private TracingMap _map = new TracingMap();
        private List<string> _styles = new List<string>();
        private string _traceSearch = "";

        public CadLayersWindow(IModel model, IntPtr owner)
            : base("CAD Layers", "Layers of imported and linked CAD, and tracing them into Revit lines", "Fam.Views", Glyphs.Hide, owner, 1000, 680)
        {
            _model = model;
            _links = _model.CadLinks(shapes: false);
            AddTab("Manage Layers", LayersTab);
            AddTab("CAD Tracing", TracingTab);
            AddAction(Ui.Button("Create", Create, Weight.Primary, Glyphs.Add, "Draw the ticked layers as detail lines"), 1);
        }

        internal void DemoTab(int i) => ShowTab(i);

        // ── Manage Layers ────────────────────────────────────────────────────

        private UIElement LayersTab()
        {
            var search = Ui.Search(t => { _layerSearch = t; FillLayers(); }, "Search layers");
            var showAll = Ui.Button("Show all", () => SetVisible(true), glyph: Glyphs.Eye, tip: "Show every layer of the expanded files in the active view");
            var hideAll = Ui.Button("Hide all", () => SetVisible(false), glyph: Glyphs.Hide, tip: "Hide every layer of the expanded files in the active view");
            var head = new DockPanel { Margin = new Thickness(8, 4, 8, 4) };
            var vis = Ui.Muted("Visible");
            DockPanel.SetDock(vis, Dock.Right);
            head.Children.Add(vis);
            head.Children.Add(Ui.Muted("Layer"));
            var card = Ui.Card(Widgets.Fill(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _layerList }, head, Ui.Divider()), new Thickness(4));
            FillLayers();
            Status(Tr.F("{0} CAD files, {1} layers. Visibility is for the active view; colours are for the project.", _links.Count, _links.Sum(l => l.Layers.Count)));
            return Widgets.Fill(card, Widgets.Toolbar(search, showAll, hideAll));
        }

        private void FillLayers()
        {
            _layerList.Children.Clear();
            if (_links.Count == 0) { var none = Ui.Muted("The project has no imported or linked CAD files."); none.Margin = new Thickness(12); _layerList.Children.Add(none); return; }
            foreach (var link in _links)
            {
                var layers = link.Layers.Where(l => _layerSearch.Length == 0 || l.Name.IndexOf(_layerSearch, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (layers.Count == 0 && _layerSearch.Length > 0) continue;
                bool open = !_closed.Contains(link.Id) || _layerSearch.Length > 0;
                var head = Row(0, open ? Glyphs.Down : Glyphs.Right, link.Name + (link.IsLinked ? "" : "  " + Tr.T("(imported)")), null, null, FontWeights.SemiBold);
                var id = link.Id;
                head.MouseLeftButtonUp += (s, e) => { if (!_closed.Remove(id)) _closed.Add(id); FillLayers(); };
                _layerList.Children.Add(head);
                if (!open) continue;
                foreach (var layer in layers) _layerList.Children.Add(Row(1, null, layer.Name, layer, link, FontWeights.Normal));
            }
        }

        private FrameworkElement Row(int depth, string? arrow, string text, CadLayerInfo? layer, CadLinkInfo? link, FontWeight weight)
        {
            var row = new DockPanel { Margin = new Thickness(8 + depth * 22, 0, 8, 0), Height = 34, Background = Brushes.Transparent, Cursor = arrow != null ? Cursors.Hand : null };
            if (arrow != null)
            {
                var a = Ui.Glyph(arrow, 10, "Muted");
                a.Margin = new Thickness(0, 0, 8, 0);
                a.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(a);
            }
            if (layer != null)
            {
                var eye = Ui.Button("", () => { layer.Visible = !layer.Visible; Write(_model.SetLayersVisible(new[] { layer.Id }, layer.Visible)); FillLayers(); },
                    glyph: layer.Visible ? Glyphs.Eye : Glyphs.Hide, tip: layer.Visible ? "Hide in the active view" : "Show in the active view");
                eye.Padding = new Thickness(6, 3, 6, 3);
                DockPanel.SetDock(eye, Dock.Right);
                row.Children.Add(eye);
                var swatch = new Border
                {
                    Width = 28, Height = 18, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 12, 0),
                    Background = layer.Color.Length == 7 ? Skin.Brush(layer.Color) : Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = Tr.T("Change the layer's colour"),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                swatch.SetResourceReference(Border.BorderBrushProperty, "Bd");
                swatch.MouseLeftButtonUp += (s, e) => PickColor(layer);
                DockPanel.SetDock(swatch, Dock.Right);
                row.Children.Add(swatch);
            }
            var t = Ui.Text(text, Ui.Body, layer != null && !layer.Visible ? "Muted" : "Text", weight);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            row.Children.Add(t);
            return row;
        }

        private void SetVisible(bool visible)
        {
            var ids = _links.Where(l => !_closed.Contains(l.Id)).SelectMany(l => l.Layers).Where(l => l.Visible != visible).ToList();
            if (ids.Count == 0) return;
            foreach (var l in ids) l.Visible = visible;
            Write(_model.SetLayersVisible(ids.Select(l => l.Id).ToList(), visible));
            FillLayers();
        }

        private void PickColor(CadLayerInfo layer)
        {
            var w = SmallWindow(360);
            string chosen = layer.Color;
            var grid = new UniformGridPanel(8);
            var hex = Ui.Field(chosen, "#RRGGBB");
            foreach (var c in Palette)
            {
                var b = new Border { Width = 30, Height = 24, Margin = new Thickness(2), CornerRadius = new CornerRadius(3), Background = Skin.Brush(c), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
                b.SetResourceReference(Border.BorderBrushProperty, "Bd");
                var colour = c;
                b.MouseLeftButtonUp += (s, e) => hex.Text = colour;
                grid.Children.Add(b);
            }
            var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
            hex.Margin = new Thickness(0, 8, 0, 0);
            w.Content = SmallBody(w, Widgets.Stack(Ui.Text(Tr.F("Colour of {0}", layer.Name), Ui.Body, "Text", FontWeights.SemiBold), grid), hex, ok);
            if (w.ShowDialog() != true) return;
            var text = hex.Text.Trim();
            if (text.Length != 7 || text[0] != '#') { Status(Tr.T("Type the colour as #RRGGBB."), Tone.Warn); return; }
            layer.Color = text.ToUpperInvariant();
            Write(_model.SetLayerColor(layer.Id, layer.Color));
            FillLayers();
        }

        private void Write(WriteResult r)
        {
            if (r.Failures.Count > 0) Status(r.Failures[0], Tone.Bad);
        }

        /// <summary>A plain wrap of fixed-width cells, for the colour palette.</summary>
        private sealed class UniformGridPanel : WrapPanel
        {
            public UniformGridPanel(int columns) { MaxWidth = columns * 34; Margin = new Thickness(0, 8, 0, 0); }
        }

        // ── CAD Tracing ──────────────────────────────────────────────────────

        private UIElement TracingTab()
        {
            _links = _model.CadLinks(shapes: true);
            _styles = new List<string> { TracingMap.Skip };
            _styles.AddRange(_model.LineStyleNames());
            _cad = Ui.Combo(_links.Select(l => l.Name), _links.FirstOrDefault()?.Name, v => FillTrace());
            _sort = Ui.Combo(new[] { Tr.T("Layers"), Tr.T("Element Type") }, Tr.T("Layers"), v => FillTrace());
            _cad.Name = "cad"; _sort.Name = "sortBy";
            var top = Widgets.ColumnsSized(16, new[] { new GridLength(1, GridUnitType.Star), new GridLength(260) },
                Ui.Labelled("CAD Link", _cad, 80), Ui.Labelled("Sort list by", _sort, 90));
            top.Margin = new Thickness(0, 0, 0, 8);

            var grid = Ui.Grid(readOnly: false);
            grid.Columns.Add(Ui.CheckColumn(nameof(TraceRow.On)));
            var layer = Ui.Column("Layer", nameof(TraceRow.Key), 1, star: true);
            layer.MinWidth = 160;
            layer.IsReadOnly = true;
            grid.Columns.Add(layer);
            var count = Ui.Column("Elements", nameof(TraceRow.Detail), 130);
            count.IsReadOnly = true;
            grid.Columns.Add(count);
            grid.Columns.Add(GridCells.ComboColumn("Tracing", nameof(TraceRow.Choices), nameof(TraceRow.Style), 200, null));
            grid.ItemsSource = _rows;
            var search = Ui.Search(t => { _traceSearch = t; FillTrace(); }, "Search layers");
            var bar = Widgets.Toolbar(search,
                Ui.Button("Export Mapping", () => SaveMap(), glyph: Glyphs.Up, tip: "Export the mapping to a file, to use in other projects"),
                Ui.Button("Import Mapping", () => LoadMap(), glyph: Glyphs.Down, tip: "Import a mapping file"));

            var kind = Ui.Segments(new[] { Tr.T("Legend"), Tr.T("Drafting View") }, 0, i => { _legend = i == 0; FillTargets(); });
            _target = Ui.Combo(new string[0], null, v => { if (_name != null) _name.IsEnabled = _target!.SelectedIndex <= 0; });
            _name = Ui.Field("CAD trace", "View name");
            var create = Widgets.ColumnsSized(12, new[] { new GridLength(230), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) },
                Widgets.Stack(Ui.Eyebrow("Create drawing as"), kind), Widgets.Stack(Ui.Eyebrow("View"), _target), Widgets.Stack(Ui.Eyebrow("New view name"), _name));
            create.Margin = new Thickness(0, 10, 0, 0);
            FillTargets();
            FillTrace();
            return Widgets.Fill(grid, top, bar).WithBottom(create);
        }

        private bool ByShape => _sort?.SelectedIndex == 1;

        private void FillTargets()
        {
            if (_target == null) return;
            var items = new List<string> { Tr.T(_legend ? "New Legend View" : "New Drafting View") };
            items.AddRange(_model.TraceTargets(_legend).Select(t => t.Name));
            _target.ItemsSource = items;
            _target.SelectedIndex = 0;
        }

        private CadLinkInfo? Cad => _links.FirstOrDefault(l => l.Name == _cad?.SelectedItem as string);

        private void FillTrace()
        {
            foreach (var r in _rows) _map[r.Key] = r.Style;
            var ticked = new HashSet<string>(_rows.Where(r => r.On).Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
            _rows.Clear();
            var cad = Cad;
            if (cad == null) { Status(Tr.T("The project has no CAD to trace."), Tone.Warn); return; }
            if (ByShape)
            {
                foreach (CadShape s in Enum.GetValues(typeof(CadShape)))
                {
                    int n = cad.Layers.Sum(l => l.Shapes.TryGetValue(s, out var c) ? c : 0);
                    if (n == 0) continue;
                    var key = CadTracing.Label(s);
                    if (!Match(key)) continue;
                    _rows.Add(new TraceRow(key, Tr.F("{0} in {1} layers", n, cad.Layers.Count(l => l.Shapes.ContainsKey(s))), _styles, _map[key], ticked.Contains(key)));
                }
            }
            else
                foreach (var l in cad.Layers.Where(l => Match(l.Name)))
                {
                    var detail = string.Join(", ", l.Shapes.Where(k => k.Value > 0).Select(k => k.Value + " " + CadTracing.Label(k.Key).ToLowerInvariant()));
                    _rows.Add(new TraceRow(l.Name, detail, _styles, _map[l.Name], ticked.Contains(l.Name)));
                }
            Status(Tr.F("{0} rows. Tick the ones to draw and choose a line style for each.", _rows.Count));
        }

        private bool Match(string key) => _traceSearch.Length == 0 || key.IndexOf(_traceSearch, StringComparison.OrdinalIgnoreCase) >= 0;

        private void SaveMap()
        {
            foreach (var r in _rows) _map[r.Key] = r.Style;
            var dlg = new SaveFileDialog { Filter = "CAD tracing map (*.txt)|*.txt", FileName = "CAD tracing.txt" };
            if (dlg.ShowDialog() != true) return;
            File.WriteAllText(dlg.FileName, _map.ToText());
            Status(Tr.F("Saved {0} mappings.", _map.Count), Tone.Good);
        }

        private void LoadMap()
        {
            var dlg = new OpenFileDialog { Filter = "CAD tracing map (*.txt)|*.txt|All files (*.*)|*.*" };
            if (dlg.ShowDialog() != true) return;
            _map = TracingMap.Parse(File.ReadAllText(dlg.FileName), new HashSet<string>(_styles));
            _rows.Clear();
            FillTrace();
            Status(Tr.F("Read {0} mappings.", _map.Count), Tone.Good);
        }

        private void Create()
        {
            var cad = Cad;
            if (cad == null || _target == null || _name == null) return;
            foreach (var r in _rows) _map[r.Key] = r.Style;
            var keys = _rows.Where(r => r.On && r.Style != TracingMap.Skip).Select(r => r.Key).ToList();
            if (keys.Count == 0) { Status(Tr.T("Tick at least one row with a line style."), Tone.Warn); return; }
            // By shape every layer is drawn; the ticked shapes and their styles decide what comes out.
            var layers = ByShape ? cad.Layers.Select(l => l.Name).ToList() : keys;
            var targets = _model.TraceTargets(_legend);
            long target = _target.SelectedIndex <= 0 ? -1 : targets[_target.SelectedIndex - 1].Id;
            if (ByShape) foreach (var r in _rows.Where(r => !r.On)) _map[r.Key] = TracingMap.Skip;
            var res = _model.TraceCad(cad.Id, layers, _map, ByShape, _legend, target, _name.Text);
            if (res.Failures.Count > 0) Status(Tr.F("Drew {0} lines; {1} failed: {2}", res.Written, res.Failures.Count, res.Failures[0]), Tone.Warn);
            else Status(Tr.F("Drew {0} lines.", res.Written), Tone.Good);
            FillTargets();
        }

        internal sealed class TraceRow : Notify
        {
            private bool _on;
            private string _style;

            public TraceRow(string key, string detail, List<string> choices, string style, bool on)
            {
                Key = key; Detail = detail; Choices = choices; _style = choices.Contains(style) ? style : TracingMap.Skip; _on = on;
            }

            public string Key { get; }
            public string Detail { get; }
            public List<string> Choices { get; }
            public bool On { get => _on; set => Set(ref _on, value); }

            /// <summary>Choosing a style ticks the row; choosing Skip clears it.</summary>
            public string Style
            {
                get => _style;
                set { Set(ref _style, value ?? TracingMap.Skip); On = _style != TracingMap.Skip; }
            }
        }
    }
}
