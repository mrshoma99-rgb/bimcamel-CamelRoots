using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Align Views: pick the source sheet and its reference view on the left, tick the sheets
    /// and views to line up on the right, and Align moves every ticked viewport in one undo
    /// step. Viewport placement works for every kind of view; model coordinates line plans up
    /// on the building itself. The scope box and the view title can follow the reference too.
    /// </summary>
    internal sealed partial class AlignViewsWindow : ToolWindow
    {
        /// <summary>One line of the sheet tree: a sheet, or a viewport under it.</summary>
        private sealed class TreeRow : Notify
        {
            private bool? _on = false;
            private bool _expanded = true;
            private string _move = "";
            private bool _busy;

            public TreeRow(SheetItem sheet, ViewportItem? vp, TreeRow? parent) { Sheet = sheet; Vp = vp; Parent = parent; }
            public SheetItem Sheet { get; }
            public ViewportItem? Vp { get; }
            public TreeRow? Parent { get; }
            public List<TreeRow> Children { get; } = new List<TreeRow>();
            public bool IsSheet => Vp == null;
            public bool Similar { get; set; } = true;
            public string Text => IsSheet ? Sheet.Number + " - " + Sheet.Name : Tr.T(Vp!.Kind) + ": " + Vp.View;
            public string Kind => IsSheet ? "" : Tr.T(Vp!.Kind);
            public string Scale => IsSheet || Vp!.Scale <= 0 ? "" : "1:" + Vp.Scale.ToString(CultureInfo.InvariantCulture);
            public Thickness Indent => new Thickness(IsSheet ? 2 : 26, 0, 0, 0);
            public FontWeight Weight => IsSheet ? FontWeights.SemiBold : FontWeights.Normal;
            public string Toggle => !IsSheet || Children.Count == 0 ? "" : _expanded ? "\u25BE" : "\u25B8";
            public bool Expanded { get => _expanded; set { Set(ref _expanded, value); Raise(nameof(Toggle)); } }
            public string Move { get => _move; set => Set(ref _move, value); }

            public bool? On
            {
                get => _on;
                set
                {
                    if (_busy) return;
                    _busy = true;
                    if (IsSheet)
                    {
                        bool v = value ?? false;
                        foreach (var c in Children) if (c.Similar || !v) c.On = v;
                        _on = SheetState();
                    }
                    else _on = value ?? false;
                    Raise(nameof(On));
                    _busy = false;
                    Parent?.Refresh();
                }
            }

            public void Refresh() { if (_busy) return; _on = SheetState(); Raise(nameof(On)); }

            private bool? SheetState()
            {
                if (Children.Count == 0) return false;
                int n = Children.Count(c => c._on == true);
                return n == 0 ? false : n == Children.Count ? true : (bool?)null;
            }

            public bool Ticked => !IsSheet && _on == true;
        }

        private static readonly string[] Anchors = { "Centre", "Top left", "Top right", "Bottom left", "Bottom right" };

        private readonly IModel _model;
        private readonly List<SheetItem> _sheets;
        private readonly List<TreeRow> _tree = new List<TreeRow>();
        private readonly ObservableCollection<TreeRow> _rows = new ObservableCollection<TreeRow>();
        private readonly List<KeyValuePair<string, List<long>>> _sets;
        private readonly Canvas _preview = new Canvas { ClipToBounds = true };
        private ComboBox? _sheetCombo, _viewCombo;
        private RadioButton? _byModelRadio;
        private CheckBox? _scopeCheck, _titleCheck;
        private TextBlock? _scopeName;
        private SheetItem? _refSheet;
        private ViewportItem? _ref;
        private bool _byModel, _scopeBox, _titles, _similarOnly = true, _hideUnchecked;
        private Anchor _anchor = Anchor.Centre;
        private HashSet<long>? _set;
        private SearchQuery _search = SearchQuery.Empty;

        public AlignViewsWindow(IModel model, IntPtr owner)
            : base("Align Views", "Line views up across sheets from a reference view", "Fam.Views", Glyphs.AlignViews, owner, 1120, 720)
        {
            MinWidth = 960;
            MinHeight = 620;
            _model = model;
            _sheets = model.Sheets().OrderBy(s => s.Number, NaturalComparer.Instance).ToList();
            _sets = model.PrintSets();
            foreach (var s in _sheets)
            {
                var sheet = new TreeRow(s, null, null);
                foreach (var v in s.Viewports)
                {
                    var row = new TreeRow(s, v, sheet);
                    row.PropertyChanged += (o, e) => { if (e.PropertyName == nameof(TreeRow.On)) { if (_hideUnchecked) Refilter(); Preview(); } };
                    sheet.Children.Add(row);
                }
                _tree.Add(sheet);
            }
            SetBody(Build());
            var active = _sheets.FirstOrDefault(s => s.Id == model.ActiveView && s.Viewports.Count > 0) ?? _sheets.FirstOrDefault(s => s.Viewports.Count > 0);
            if (active != null) PickSheet(active);
            AddAction(Ui.Button("Align", Align, Weight.Primary, Glyphs.AlignViews, "Move every ticked view to line up with the reference"));
        }

        private UIElement Build()
        {
            var source = SourcePane();
            var targets = TargetPane();
            return Widgets.ColumnsSized(12, new[] { new GridLength(340), new GridLength(1, GridUnitType.Star) }, source, targets);
        }

        // ── Source View ──

        private UIElement SourcePane()
        {
            var sheets = _sheets.Where(s => s.Viewports.Count > 0).Select(s => s.Number + " - " + s.Name).ToList();
            _sheetCombo = Ui.Combo(sheets, null, v => { var s = _sheets.FirstOrDefault(x => x.Number + " - " + x.Name == v); if (s != null && s != _refSheet) PickSheet(s); });
            System.Windows.Automation.AutomationProperties.SetName(_sheetCombo, "Sheet");
            _viewCombo = Ui.Combo(new string[0], null, v => { var vp = _refSheet?.Viewports.FirstOrDefault(x => Label(x) == v); if (vp != null) PickView(vp); });
            System.Windows.Automation.AutomationProperties.SetName(_viewCombo, "View");

            var alignment = Ui.Segments(new[] { "By viewport placement", "By model coordinates" }, 0, i => { _byModel = i == 1; Preview(); }, vertical: true);
            if (alignment is Panel radios)
            {
                if (radios.Children[0] is RadioButton place) place.ToolTip = Tr.T("Lines up the chosen point of each viewport on the sheet. Works for every kind of view.");
                if (radios.Children[1] is RadioButton coords) coords.ToolTip = Tr.T("Puts the building in the same place on every sheet. Views that are not similar plans fall back to placement.");
            }
            _byModelRadio = (alignment as Panel)?.Children.OfType<RadioButton>().LastOrDefault();
            var anchor = Ui.Combo(Anchors, Anchors[0], v => { _anchor = (Anchor)Array.IndexOf(Anchors, v); Preview(); }, 160);
            System.Windows.Automation.AutomationProperties.SetName(anchor, "Point");

            _scopeCheck = Ui.Check("Apply scope box", false, on => _scopeBox = on, "Give every target view the reference view's scope box");
            _scopeName = Ui.Text("", Ui.Small, "Faint");
            _scopeName.Margin = new Thickness(24, 0, 0, 6);
            _titleCheck = Ui.Check("Align view titles", false, on => _titles = on, "The same viewport type, title position and line length as the reference");
            if (!_model.CanAlignTitles) { _titleCheck.IsEnabled = false; _titleCheck.ToolTip = Tr.T("View titles can be aligned from Revit 2022."); }

            _preview.SizeChanged += (_, __) => Draw(_drawn);
            var frame = new Border { Height = 170, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = _preview, Margin = new Thickness(0, 4, 0, 0) };
            frame.SetResourceReference(Border.BorderBrushProperty, "Bd");
            frame.SetResourceReference(Border.BackgroundProperty, "Card");

            var body = Widgets.Stack(
                Ui.Labelled("Sheet", _sheetCombo, 60),
                Ui.Labelled("View", _viewCombo, 60),
                Ui.Divider(),
                Ui.Eyebrow("Alignment"),
                alignment,
                Ui.Labelled("Point", anchor, 60),
                Ui.Divider(),
                _scopeCheck, _scopeName, _titleCheck,
                Ui.Divider(),
                Ui.Eyebrow("Preview"),
                frame,
                Ui.Muted("The reference in colour, each ticked view outlined where it will land."));
            return Pane("Source View", new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body });
        }

        private static string Label(ViewportItem v) => Tr.T(v.Kind) + ": " + v.View;

        private void PickSheet(SheetItem s)
        {
            _refSheet = s;
            if (_sheetCombo != null) _sheetCombo.SelectedItem = s.Number + " - " + s.Name;
            if (_viewCombo != null)
            {
                _viewCombo.ItemsSource = s.Viewports.Select(Label).ToList();
                _viewCombo.SelectedIndex = s.Viewports.Count > 0 ? 0 : -1;
            }
            if (s.Viewports.Count > 0) PickView(s.Viewports[0]);
        }

        private void PickView(ViewportItem v)
        {
            _ref = v;
            bool plan = Alignment.IsPlan(v.Kind) && v.OriginX != null;
            if (_byModelRadio != null)
            {
                _byModelRadio.IsEnabled = plan;
                _byModelRadio.ToolTip = plan ? Tr.T("Puts the building in the same place on every sheet. Views that are not similar plans fall back to placement.") : Tr.T("Model coordinates need a plan view with an active crop as the reference.");
                if (!plan && _byModelRadio.IsChecked == true && _byModelRadio.Parent is Panel p && p.Children[0] is RadioButton first) first.IsChecked = true;
            }
            if (_scopeCheck != null && _scopeName != null)
            {
                _scopeCheck.IsEnabled = v.ScopeBox.Length > 0;
                if (v.ScopeBox.Length == 0) _scopeCheck.IsChecked = false;
                _scopeName.Text = Tr.T("Scope box") + ": " + (v.ScopeBox.Length > 0 ? v.ScopeBox : Tr.T("None"));
            }
            foreach (var sheet in _tree)
                foreach (var c in sheet.Children)
                {
                    c.Similar = c.Vp != v && Alignment.IsSimilar(v.Kind, v.Scale, c.Vp!.Kind, c.Vp.Scale);
                    if (c.Vp == v) c.On = false;
                }
            Refilter();
            Preview();
        }

        // ── Views to align ──

        private UIElement TargetPane()
        {
            var setNames = new List<string> { Tr.T("All sheets") };
            setNames.AddRange(_sets.Select(s => s.Key));
            var set = Ui.Combo(setNames, setNames[0], v => { var hit = _sets.FirstOrDefault(s => s.Key == v); _set = hit.Key == null ? null : new HashSet<long>(hit.Value); Refilter(); }, 200);
            System.Windows.Automation.AutomationProperties.SetName(set, "View/Sheet Set");
            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search");
            var bar = Widgets.Toolbar(search, set);

            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _rows;
            g.SelectionMode = DataGridSelectionMode.Single;
            g.Columns.Add(TreeColumn());
            foreach (var (h, b, w) in new[] { ("Type", nameof(TreeRow.Kind), 120.0), ("Scale", nameof(TreeRow.Scale), 80.0), ("Move", nameof(TreeRow.Move), 130.0) })
            {
                var c = Ui.Column(h, b, w);
                c.IsReadOnly = true;
                g.Columns.Add(c);
            }

            var similar = Ui.Check("Similar views only", true, on => { _similarOnly = on; Refilter(); }, "Only views of the same type and scale as the reference; plans of every kind count as one type");
            var hide = Ui.Check("Hide Unchecked", false, on => { _hideUnchecked = on; Refilter(); });
            similar.Margin = new Thickness(0, 0, 16, 0);
            var foot = Widgets.Row(similar, hide);
            foot.HorizontalAlignment = HorizontalAlignment.Right;
            foot.Margin = new Thickness(0, 8, 0, 0);

            var dock = new DockPanel();
            DockPanel.SetDock(foot, Dock.Bottom);
            dock.Children.Add(foot);
            dock.Children.Add(g);
            return Pane("Views to align", Widgets.Fill(dock, bar));
        }

        private DataGridTemplateColumn TreeColumn()
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.SetBinding(FrameworkElement.MarginProperty, new Binding(nameof(TreeRow.Indent)));

            var toggle = new FrameworkElementFactory(typeof(TextBlock));
            toggle.SetBinding(TextBlock.TextProperty, new Binding(nameof(TreeRow.Toggle)));
            toggle.SetValue(FrameworkElement.WidthProperty, 16.0);
            toggle.SetValue(FrameworkElement.CursorProperty, Cursors.Hand);
            toggle.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            toggle.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            toggle.AddHandler(UIElement.MouseLeftButtonDownEvent, new MouseButtonEventHandler((s, e) =>
            {
                if ((s as FrameworkElement)?.DataContext is TreeRow r && r.IsSheet) { r.Expanded = !r.Expanded; Refilter(); e.Handled = true; }
            }));
            row.AppendChild(toggle);

            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetValue(Control.TemplateProperty, Ui.CheckTemplate());
            check.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            check.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(TreeRow.On)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            row.AppendChild(check);

            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(nameof(TreeRow.Text)));
            text.SetBinding(TextBlock.FontWeightProperty, new Binding(nameof(TreeRow.Weight)));
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            row.AppendChild(text);

            return new DataGridTemplateColumn
            {
                Header = Tr.T("Sheets"),
                CellTemplate = new DataTemplate { VisualTree = row },
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                IsReadOnly = true,
                MinWidth = 180,
            };
        }

        private static UIElement Pane(string title, UIElement body)
        {
            var head = Ui.Text(Tr.T(title), Ui.Small, "Muted", FontWeights.SemiBold);
            head.HorizontalAlignment = HorizontalAlignment.Center;
            head.Margin = new Thickness(0, 0, 0, 10);
            var dock = Widgets.Fill(body, head);
            var b = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 10, 12, 10), Child = dock };
            b.SetResourceReference(Border.BorderBrushProperty, "Bd");
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            return b;
        }

        private void Refilter()
        {
            _rows.Clear();
            foreach (var sheet in _tree)
            {
                if (_set != null && !_set.Contains(sheet.Sheet.Id)) continue;
                var kids = sheet.Children.Where(c =>
                    c.Vp != _ref
                    && (!_similarOnly || c.Similar)
                    && (!_hideUnchecked || c.Ticked)
                    && (_search.IsEmpty || _search.Matches(sheet.Text + " " + c.Text))).ToList();
                if (kids.Count == 0) continue;
                _rows.Add(sheet);
                if (sheet.Expanded) foreach (var k in kids) _rows.Add(k);
            }
        }

        // ── Moves ──

        private List<(TreeRow Row, double DX, double DY, bool Fallback)> Moves()
        {
            var list = new List<(TreeRow, double, double, bool)>();
            if (_ref == null) return list;
            foreach (var sheet in _tree)
                foreach (var r in sheet.Children)
                {
                    if (!r.Ticked || r.Vp == _ref) continue;
                    var b = r.Vp!;
                    bool model = _byModel && _ref.OriginX != null && b.OriginX != null && Alignment.IsPlan(b.Kind)
                        && Alignment.IsSimilar(_ref.Kind, _ref.Scale, b.Kind, b.Scale);
                    if (model) { list.Add((r, _ref.OriginX!.Value - b.OriginX!.Value, _ref.OriginY!.Value - b.OriginY!.Value, false)); continue; }
                    var m = Alignment.Move(_ref.Box, b.Box, _anchor);
                    list.Add((r, m.DX, m.DY, _byModel));
                }
            return list;
        }

        private void Preview()
        {
            var moves = Moves();
            foreach (var sheet in _tree) foreach (var r in sheet.Children) r.Move = "";
            foreach (var (r, dx, dy, fallback) in moves)
                r.Move = Alignment.IsNoMove((dx, dy)) ? Tr.T("already aligned") : string.Format(CultureInfo.CurrentCulture, "{0:+0.#;-0.#;0}, {1:+0.#;-0.#;0} mm", dx, dy) + (fallback ? " *" : "");
            int sheets = moves.Select(m => m.Row.Sheet.Id).Distinct().Count();
            string text = _ref == null ? Tr.T("The project has no views on sheets.")
                : Tr.F("Selected sheets {0}", sheets) + " · " + Tr.F("Selected views {0}", moves.Count)
                  + (moves.Any(m => m.Fallback) ? " · " + Tr.T("* aligned by placement, not similar to the reference") : "");
            Status(text);
            Draw(moves);
        }

        private List<(TreeRow Row, double DX, double DY, bool Fallback)> _drawn = new List<(TreeRow Row, double DX, double DY, bool Fallback)>();

        private void Draw(List<(TreeRow Row, double DX, double DY, bool Fallback)> moves)
        {
            _drawn = moves;
            _preview.Children.Clear();
            if (_ref == null) return;
            var boxes = new List<Box2> { _ref.Box };
            foreach (var m in moves) { var b = m.Row.Vp!.Box; boxes.Add(b); boxes.Add(new Box2(b.MinX + m.DX, b.MinY + m.DY, b.MaxX + m.DX, b.MaxY + m.DY)); }
            double minX = boxes.Min(b => b.MinX), minY = boxes.Min(b => b.MinY), maxX = boxes.Max(b => b.MaxX), maxY = boxes.Max(b => b.MaxY);
            // Fit the drawing to the frame's real size and centre it, so nothing is cut at the edges.
            double w = _preview.ActualWidth > 20 ? _preview.ActualWidth : 290, h = _preview.ActualHeight > 20 ? _preview.ActualHeight : 166, pad = 8;
            double s = Math.Min((w - 2 * pad) / Math.Max(1e-9, maxX - minX), (h - 2 * pad) / Math.Max(1e-9, maxY - minY));
            double ox = (w - (maxX - minX) * s) / 2, oy = (h - (maxY - minY) * s) / 2;
            Rect R(Box2 b) => new Rect(ox + (b.MinX - minX) * s, oy + (maxY - b.MaxY) * s, (b.MaxX - b.MinX) * s, (b.MaxY - b.MinY) * s);
            foreach (var m in moves.Take(30))
            {
                var b = m.Row.Vp!.Box;
                Add(R(b), "Faint", 1, new DoubleCollection { 2, 2 }, 0.0);
                Add(R(new Box2(b.MinX + m.DX, b.MinY + m.DY, b.MaxX + m.DX, b.MaxY + m.DY)), "Muted", 1, null, 0.0);
            }
            Add(R(_ref.Box), "Fam.Views", 2, null, 0.12);
        }

        private void Add(Rect r, string brush, double thickness, DoubleCollection? dash, double fill)
        {
            var rect = new Rectangle { Width = Math.Max(2, r.Width), Height = Math.Max(2, r.Height), StrokeThickness = thickness };
            rect.SetResourceReference(Shape.StrokeProperty, brush);
            if (dash != null) rect.StrokeDashArray = dash;
            if (fill > 0 && Skin.Of(brush) is SolidColorBrush sb) rect.Fill = new SolidColorBrush(Color.FromArgb((byte)(fill * 255), sb.Color.R, sb.Color.G, sb.Color.B));
            Canvas.SetLeft(rect, r.X);
            Canvas.SetTop(rect, r.Y);
            _preview.Children.Add(rect);
        }

        private void Align()
        {
            if (_ref == null) { Status("Pick the reference view first.", Tone.Warn); return; }
            var all = Moves();
            if (all.Count == 0) { Status("Tick the views to line up with the reference.", Tone.Warn); return; }
            var moves = all.Where(m => !Alignment.IsNoMove((m.DX, m.DY))).ToList();
            var r = moves.Count > 0 ? _model.MoveViewports(moves.Select(m => (m.Row.Vp!.Id, m.DX, m.DY)).ToList()) : new WriteResult();
            var report = new List<string>(r.Failures);
            report.AddRange(all.Where(m => m.Fallback).Select(m => Tr.F("{0} on {1}: aligned by viewport placement, not similar to the reference.", m.Row.Vp!.View, m.Row.Sheet.Number)));
            if (_scopeBox || _titles)
            {
                var extra = _model.MatchReference(_ref.Id, all.Select(m => m.Row.Vp!.Id).ToList(), _scopeBox, _titles);
                report.AddRange(extra.Failures);
            }
            foreach (var m in moves)
            {
                var b = m.Row.Vp!.Box;
                m.Row.Vp.Box = new Box2(b.MinX + m.DX, b.MinY + m.DY, b.MaxX + m.DX, b.MaxY + m.DY);
                if (m.Row.Vp.OriginX != null) { m.Row.Vp.OriginX += m.DX; m.Row.Vp.OriginY += m.DY; }
            }
            Preview();
            if (report.Count == 0) Status(Tr.F("Aligned {0} views.", all.Count), Tone.Good);
            else
            {
                Status(Tr.F("Aligned {0} views; see the report.", all.Count - r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Align Views", string.Join("\n", report.Take(60)));
            }
        }

        internal void DemoTick(Func<ViewportItem, bool> which)
        {
            foreach (var sheet in _tree) foreach (var c in sheet.Children) if (c.Similar && which(c.Vp!)) c.On = true;
            Preview();
        }
    }
}
