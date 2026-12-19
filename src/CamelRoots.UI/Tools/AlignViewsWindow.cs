using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using CamelRoots.Core.Sheets;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Align Views: line viewports up across many sheets. Highlight the viewport that is right,
    /// tick the ones that should match it, pick which point lines up, and every ticked viewport
    /// moves in one undo step. The preview shows where each one will land.
    /// </summary>
    internal sealed partial class AlignViewsWindow : ToolWindow
    {
        private sealed class VpRow : Notify
        {
            private bool _on;
            private string _move = "";
            public VpRow(SheetItem s, ViewportItem v) { Sheet = s; Vp = v; }
            public SheetItem Sheet { get; }
            public ViewportItem Vp { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string SheetName => Sheet.Number + " - " + Sheet.Name;
            public string View => Vp.View;
            public string Kind => Vp.Kind;
            public string Move { get => _move; set => Set(ref _move, value); }
        }

        private static readonly string[] Anchors = { "Centre", "Top left", "Top right", "Bottom left", "Bottom right", "Model position" };
        private bool _byModel;

        private readonly IModel _model;
        private readonly ObservableCollection<VpRow> _rows = new ObservableCollection<VpRow>();
        private readonly TextBlock _count = Ui.Text("", Ui.Small, "Faint");
        private readonly TextBlock _refText = Ui.Text("Highlight a viewport and press Use as reference.", Ui.Body, "Muted", wrap: true);
        private readonly Canvas _preview = new Canvas { ClipToBounds = true };
        private DataGrid? _grid;
        private VpRow? _reference;
        private Anchor _anchor = Anchor.Centre;
        private bool _sameKind = true;

        public AlignViewsWindow(IModel model, IntPtr owner)
            : base("Align Views", "Viewports in the same place on every sheet", "Fam.Views", Glyphs.AlignViews, owner, 1120, 700)
        {
            _model = model;
            SetBody(Build());
            Load();
            AddAction(Ui.Button("Align", Align, Weight.Primary, Glyphs.AlignViews));
        }

        private UIElement Build()
        {
            var g = Ui.Grid(readOnly: false);
            g.Columns.Add(Ui.CheckColumn("On"));
            foreach (var (h, b, w) in new[] { ("Sheet", "SheetName", 0.0), ("View", "View", 0.0), ("Kind", "Kind", 100.0), ("Move", "Move", 150.0) })
            {
                var c = w == 0 ? Ui.Column(h, b, 1, star: true) : Ui.Column(h, b, w);
                c.IsReadOnly = true;
                g.Columns.Add(c);
            }
            g.ItemsSource = _rows;
            g.SelectionMode = DataGridSelectionMode.Single;
            _grid = g;
            var useRef = Ui.Button("Use as reference", UseReference, Weight.Quiet, tip: "The highlighted viewport is the one the others line up with");
            var matching = Ui.Button("Tick matching", TickMatching, Weight.Quiet, tip: "Tick every viewport of the same kind as the reference");
            var list = Widgets.Fill(g, ToolWindow.ListHeader("Viewports on sheets", _count, useRef, matching));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Reference"));
            o.Children.Add(_refText);
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Line up the"));
            var anchor = Ui.Combo(Anchors, Anchors[0], v =>
            {
                int i = Array.IndexOf(Anchors, v);
                _byModel = i == 5;
                if (!_byModel) _anchor = (Anchor)i;
                Preview();
            });
            System.Windows.Automation.AutomationProperties.SetName(anchor, "Anchor");
            o.Children.Add(anchor);
            o.Children.Add(Ui.Muted("of each viewport's box with the same point of the reference. Model position puts the same point of the building in the same place on every sheet (views at the same scale)."));
            o.Children.Add(Ui.Check("Only viewports of the same kind", true, v => { _sameKind = v; Preview(); }));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Preview"));
            var frame = new Border { Height = 210, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = _preview, Margin = new Thickness(0, 4, 0, 0) };
            frame.SetResourceReference(Border.BorderBrushProperty, "Bd");
            frame.SetResourceReference(Border.BackgroundProperty, "Card");
            o.Children.Add(frame);
            o.Children.Add(Ui.Muted("Reference in colour, each ticked viewport outlined where it will land."));
            return ToolWindow.DataWithOptions(list, o);
        }

        private void Load()
        {
            _rows.Clear();
            foreach (var s in _model.Sheets().OrderBy(s => s.Number, Core.Text.NaturalComparer.Instance))
                foreach (var v in s.Viewports)
                {
                    var r = new VpRow(s, v);
                    r.PropertyChanged += (o, e) => { if (e.PropertyName == nameof(VpRow.On)) Preview(); };
                    _rows.Add(r);
                }
            Preview();
        }

        private void UseReference()
        {
            if (_grid?.SelectedItem is VpRow r) SetReference(r);
            else Status("Highlight the viewport that is in the right place.", Tone.Warn);
        }

        private void SetReference(VpRow r)
        {
            _reference = r;
            r.On = false;
            _refText.Text = Tr.F("{0}\non {1}", r.View, r.SheetName);
            _refText.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            Preview();
        }

        private void TickMatching()
        {
            if (_reference == null) { Status("Choose the reference first.", Tone.Warn); return; }
            foreach (var r in _rows) r.On = r != _reference && r.Kind == _reference.Kind && r.Sheet.Id != _reference.Sheet.Id;
        }

        private List<(VpRow Row, double DX, double DY)> Moves()
        {
            var list = new List<(VpRow, double, double)>();
            if (_reference == null) return list;
            foreach (var r in _rows)
            {
                if (!r.On || r == _reference || (_sameKind && r.Kind != _reference.Kind)) continue;
                if (_byModel)
                {
                    var a = _reference.Vp; var b = r.Vp;
                    if (a.OriginX == null || b.OriginX == null || (a.Scale != 0 && b.Scale != 0 && a.Scale != b.Scale)) continue;
                    list.Add((r, a.OriginX.Value - b.OriginX.Value, a.OriginY!.Value - b.OriginY!.Value));
                    continue;
                }
                var m = Alignment.Move(_reference.Vp.Box, r.Vp.Box, _anchor);
                list.Add((r, m.DX, m.DY));
            }
            return list;
        }

        private void Preview()
        {
            var moves = Moves();
            var moving = new HashSet<VpRow>(moves.Select(m => m.Row));
            foreach (var r in _rows) r.Move = "";
            foreach (var (r, dx, dy) in moves)
                r.Move = Alignment.IsNoMove((dx, dy)) ? "already aligned" : string.Format(CultureInfo.CurrentCulture, "{0:+0.#;-0.#;0}, {1:+0.#;-0.#;0} mm", dx, dy);
            _count.Text = Tr.F("{0} to align · {1} viewports", moves.Count, _rows.Count);
            Status(_reference == null ? "Highlight the viewport that is in the right place, then Use as reference." : moves.Count == 0 ? "Tick the viewports to line up with the reference." : Tr.F("{0} viewports will move.", moves.Count(m => !Alignment.IsNoMove((m.DX, m.DY)))));
            Draw(moves);
        }

        private void Draw(List<(VpRow Row, double DX, double DY)> moves)
        {
            _preview.Children.Clear();
            if (_reference == null) return;
            // Sheet extent from every box involved, so the preview fits whatever the sheet size.
            var boxes = new List<Box2> { _reference.Vp.Box };
            foreach (var m in moves) { var b = m.Row.Vp.Box; boxes.Add(b); boxes.Add(new Box2(b.MinX + m.DX, b.MinY + m.DY, b.MaxX + m.DX, b.MaxY + m.DY)); }
            double minX = boxes.Min(b => b.MinX), minY = boxes.Min(b => b.MinY), maxX = boxes.Max(b => b.MaxX), maxY = boxes.Max(b => b.MaxY);
            double w = 286, h = 206, pad = 12;
            double s = Math.Min((w - 2 * pad) / Math.Max(1, maxX - minX), (h - 2 * pad) / Math.Max(1, maxY - minY));
            Rect R(Box2 b) => new Rect(pad + (b.MinX - minX) * s, pad + (maxY - b.MaxY) * s, (b.MaxX - b.MinX) * s, (b.MaxY - b.MinY) * s);

            foreach (var m in moves.Take(30))
            {
                var b = m.Row.Vp.Box;
                Add(R(b), "Faint", 1, new DoubleCollection { 2, 2 }, 0.0);
                Add(R(new Box2(b.MinX + m.DX, b.MinY + m.DY, b.MaxX + m.DX, b.MaxY + m.DY)), "Muted", 1, null, 0.0);
            }
            Add(R(_reference.Vp.Box), "Fam.Views", 2, null, 0.12);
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
            var moves = Moves().Where(m => !Alignment.IsNoMove((m.DX, m.DY))).ToList();
            if (moves.Count == 0) { Status(_reference == null ? "Choose the reference first." : "Nothing needs to move.", Tone.Warn); return; }
            var r = _model.MoveViewports(moves.Select(m => (m.Row.Vp.Id, m.DX, m.DY)).ToList());
            Load();
            if (_reference != null)
            {
                var again = _rows.FirstOrDefault(x => x.Vp.Id == _reference.Vp.Id);
                if (again != null) SetReference(again);
            }
            if (r.Failures.Count == 0) Status(Tr.F("Moved {0} viewports.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Moved {0}; {1} could not move.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Align Views", string.Join("\n", r.Failures.Take(40)));
            }
        }
    }
}
