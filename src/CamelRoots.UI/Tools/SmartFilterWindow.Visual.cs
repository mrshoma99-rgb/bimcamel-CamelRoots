using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;
using CamelRoots.UI;

using ComboBox = System.Windows.Controls.ComboBox;

namespace CamelRoots.Tools
{
    internal sealed partial class SmartFilterWindow
    {
        // ── Contains ──

        private static readonly (ContainerKind Kind, string Caption)[] Kinds =
        {
            (ContainerKind.Rooms, "Rooms"), (ContainerKind.Spaces, "Spaces"), (ContainerKind.Mass, "Mass"),
            (ContainerKind.Zones, "Zones"), (ContainerKind.Areas, "Areas"), (ContainerKind.ScopeBox, "Scope Box"),
        };

        private readonly ObservableCollection<PickRow<ContainerItem>> _containers = new ObservableCollection<PickRow<ContainerItem>>();
        private ContainerKind _kind = ContainerKind.Rooms;
        private ComboBox? _defineValue;
        private Dictionary<long, List<string>> _containersOf = new Dictionary<long, List<string>>();

        private UIElement ContainsTab()
        {
            LoadCategories(TabContains, c => c.Count > 0);
            var cats = CategoryList(TabContains, LoadDefineValues);
            LoadContainers();
            var kind = Ui.Combo(Kinds.Select(k => k.Caption).ToList(), "Rooms", c => { _kind = Kinds.First(k => Tr.T(k.Caption) == c || k.Caption == c).Kind; LoadContainers(); }, 120);
            var list = Widgets.TickList("Select Container", _containers, () => Count(TabContains), out _, "Level", hideUnchecked: true);
            var left = Widgets.Fill(list, new UIElement[0]).WithTop(cats, 240);

            _defineValue = Ui.Combo(new[] { "Name" }, "Name", _ => ApplyDefineValue(), 170);
            _defineValue.ToolTip = Tr.T("Define Value: what the Define Value column shows");
            var right = Results(TabContains, container: true, value: true, lead: _defineValue);
            var p = P(TabContains);
            var scope = Ui.Segments(new[] { "Whole Model", "Active View" }, 0, i => { p.Scope = i == 1 ? Scope.ActiveView : Scope.WholeModel; Rescope(TabContains); });
            var top = Widgets.Row(kind, scope);
            top.Margin = new Thickness(0, 0, 0, 10);
            LoadDefineValues();
            return Widgets.Fill(Widgets.ColumnsSized(12, new[] { Left, new GridLength(1, GridUnitType.Star) }, left, right), top);
        }

        private void LoadContainers()
        {
            _containers.Clear();
            foreach (var c in _model.Containers(_kind, P(TabContains).Scope))
                _containers.Add(new PickRow<ContainerItem>(c, c.Label, c.Level));
        }

        private void LoadDefineValues()
        {
            if (_defineValue == null) return;
            var keep = _defineValue.SelectedItem as string;
            var names = new List<string> { "Name", Pseudo.Level };
            var set = new SortedSet<string>(Core.Text.NaturalComparer.Instance);
            foreach (var c in P(TabContains).Categories.Where(c => c.On))
                foreach (var prm in _model.Parameters(c.Item, sample: 100)) set.Add(prm.Name);
            names.AddRange(set.Where(n => !names.Contains(n)));
            _defineValue.ItemsSource = names;
            _defineValue.SelectedItem = keep != null && names.Contains(keep) ? keep : "Name";
        }

        private void FindContained()
        {
            var cats = Candidates(TabContains);
            var picked = _containers.Where(c => c.On).Select(c => c.Item).ToList();
            if (cats.Count == 0) { Status("Tick the categories to look for.", Tone.Warn); return; }
            if (picked.Count == 0) { Status(Tr.F("Tick the {0} to look in.", Tr.T(Kinds.First(k => k.Kind == _kind).Caption).ToLower(CultureInfo.CurrentCulture)), Tone.Warn); return; }
            var inside = _model.Contained(_kind, picked.Select(c => c.Id).ToList(), cats);
            var label = picked.ToDictionary(c => c.Id, c => c.Label);
            _containersOf = ContainValues.ByElement(inside.Select(kv => new KeyValuePair<string, IReadOnlyCollection<long>>(label[kv.Key], kv.Value)));
            var first = _containersOf.ToDictionary(kv => kv.Key, kv => kv.Value[0]);
            ShowResults(TabContains, _containersOf.Keys.ToList(), first);
            ApplyDefineValue();
            int multi = _containersOf.Count(kv => kv.Value.Count > 1);
            if (multi > 0) Status(Tr.F("{0} elements sit in more than one container; the grid shows each under the first.", multi), Tone.Info);
        }

        private void ApplyDefineValue()
        {
            var name = _defineValue?.SelectedItem as string;
            if (name == null) return;
            var reader = _model.Reader();
            foreach (var r in P(TabContains).All)
            {
                if (name == "Name") { r.Value = r.Container; continue; }
                var values = r.Group.Ids.Select(id => reader.For(id).TryGet(name, out var v) ? (v ?? "").Trim() : "").Distinct().ToList();
                r.Value = values.Count == 1 ? values[0] : Tr.F("<{0} values>", values.Count);
            }
        }

        /// <summary>Write each ticked element's container into a text parameter.</summary>
        private void SetContainerValue()
        {
            var ids = P(TabContains).Ticked();
            if (ids.Count == 0) { Status("Find and tick elements first.", Tone.Warn); return; }
            var texts = new SortedSet<string>(Core.Text.NaturalComparer.Instance);
            foreach (var c in P(TabContains).Categories.Where(c => c.On))
                foreach (var prm in _model.Parameters(c.Item, sample: 100))
                    if (!prm.OnType && prm.ValueKind == Core.Data.ValueKind.Text && prm.Kind != Core.Data.ColumnKind.ReadOnly) texts.Add(prm.Name);
            if (texts.Count == 0) { Status("These categories have no editable instance text parameter.", Tone.Warn); return; }

            var w = SmallWindow(460);
            var param = Ui.Combo(texts.ToList(), texts.Contains("Comments") ? "Comments" : texts.First(), width: 260);
            int mode = 0;
            var modes = Ui.Segments(new[] { "First container", "All, joined with ;", "Skip them" }, 0, i => mode = i, vertical: true);
            var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
            var form = Widgets.Stack(Ui.Labelled("Parameter", param), Ui.Muted("Elements inside more than one container:"), modes);
            w.Content = SmallBody(w, Ui.Text(Tr.F("Write the container of {0} elements", ids.Count), Ui.Body, "Text", FontWeights.SemiBold), form, ok);
            if (w.ShowDialog() != true) return;

            var ticked = new HashSet<long>(ids);
            var values = ContainValues.Resolve(_containersOf.Where(kv => ticked.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value), (MultipleContainers)mode);
            var r = _model.SetText(param.SelectedItem as string ?? "", values);
            Status(Tr.F("Wrote {0} values.", r.Written) + (r.Failures.Count > 0 ? " " + Tr.F("{0} could not.", r.Failures.Count) : ""), r.Failures.Count > 0 ? Tone.Warn : Tone.Good);
            if (r.Failures.Count > 0) _model.Report("Set Parameter Value", string.Join(Environment.NewLine, r.Failures));
        }

        // ── Visualize ──

        private sealed class ColourRow : Notify
        {
            private Rgb _colour;
            public ColourRow(string value, List<long> ids, Rgb colour) { Value = value; Ids = ids; _colour = colour; }
            public string Value { get; }
            public string Shown => Value.Length == 0 ? Tr.T("<no value>") : Value;
            public List<long> Ids { get; }
            public int Count => Ids.Count;
            public Rgb Colour { get => _colour; set { Set(ref _colour, value); Raise(nameof(Brush)); Raise(nameof(Hex)); } }
            public Brush Brush => new SolidColorBrush(Color.FromRgb(_colour.R, _colour.G, _colour.B));
            public string Hex => _colour.Hex;
        }

        private readonly ObservableCollection<PickRow<string>> _vizParams = new ObservableCollection<PickRow<string>>();
        private readonly ObservableCollection<ColourRow> _vizRows = new ObservableCollection<ColourRow>();
        private List<long>? _carried;
        private bool _gradient, _edges = true;
        private ComboBox? _ramp;
        private int _seed = 1;
        private TextBlock? _carriedNote;

        private UIElement VisualizeTab()
        {
            LoadCategories(TabVisualize, c => P(TabVisualize).Scope != Scope.WholeModel || c.Count > 0);
            if (P(TabVisualize).Scope == Scope.Selection) foreach (var c in P(TabVisualize).Categories) c.On = true;
            var cats = CategoryList(TabVisualize, () => { _carried = null; LoadVisualizeParams(); });
            var param = Widgets.TickList("Select Parameter", _vizParams, LoadColours, out var pg, "");
            pg.SelectionMode = DataGridSelectionMode.Single;
            var left = Widgets.Fill(param, new UIElement[0]).WithTop(cats, 240);

            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _vizRows;
            var swatch = new DataGridTemplateColumn { Header = Tr.T("Color"), Width = 70, IsReadOnly = true };
            var f = new FrameworkElementFactory(typeof(Border));
            f.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(ColourRow.Brush)));
            f.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            f.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 5, 8, 5));
            swatch.CellTemplate = new DataTemplate { VisualTree = f };
            g.Columns.Add(swatch);
            g.Columns.Add(ReadOnly("Value", nameof(ColourRow.Shown), star: true));
            g.Columns.Add(ReadOnly("Hex", nameof(ColourRow.Hex), 90));
            g.Columns.Add(ReadOnly("Count", nameof(ColourRow.Count), 80));
            var menu = new ContextMenu();
            g.SelectionMode = DataGridSelectionMode.Extended;
            g.ToolTip = Tr.T("Highlight one or more values (Ctrl or Shift for several), then Set Color, or double-click a value.");
            g.MouseDoubleClick += (s, e) => ColorizeHighlighted(g.SelectedItems.OfType<ColourRow>().ToList());
            var colorize = new MenuItem { Header = Tr.T("Set Color of Highlighted Values…") };
            colorize.Click += (s, e) => ColorizeHighlighted(g.SelectedItems.OfType<ColourRow>().ToList());
            menu.Items.Add(colorize);
            var sel = new MenuItem { Header = Tr.T("Select Highlighted Elements") };
            sel.Click += (s, e) => _model.Select(g.SelectedItems.OfType<ColourRow>().SelectMany(r => r.Ids).ToList());
            menu.Items.Add(sel);
            g.ContextMenu = menu;

            var setColour = Ui.Button("Set Color…", () => ColorizeHighlighted(g.SelectedItems.OfType<ColourRow>().ToList()), Weight.Secondary, Glyphs.Pencil, "One colour for every highlighted value");
            var random = Ui.Button("Randomize", () => { _seed++; _gradient = false; Recolour(); }, Weight.Secondary, Glyphs.Undo, "Give every value a new random colour");
            var grad = Ui.Check("Gradient Colors", _gradient, v => { _gradient = v; if (_ramp != null) _ramp.IsEnabled = v; Recolour(); });
            _ramp = Ui.Combo(ColorRamp.Defaults.Select(r => r.Name).ToList(), ColorRamp.Defaults[0].Name, _ => Recolour(), 170);
            _ramp.IsEnabled = false;
            var edges = Ui.Check("Visualize Edges", _edges, v => _edges = v, "Colour the elements' edges too");
            var views = Ui.Button("Apply to Views", () => ApplyColours(true), Weight.Secondary, Glyphs.Copy, "Colour the elements in other views too");
            var export = Widgets.MenuButton("Export", Glyphs.Table, ("Export to Excel", ExportColours), ("Element IDs to CSV", () => ExportIds(TabVisualize)));
            var box = Ui.Button("Section Box", () => SectionBoxFor(TabVisualize), Weight.Secondary, Glyphs.SectionBox, "Box the coloured elements in a 3D view, or in a copy of it");
            var save = Ui.Button("Save Selection", () => SaveSelection(TabVisualize), Weight.Secondary, Glyphs.Save);
            var bar = Widgets.Toolbar(null, export, box, save, views);
            var colours = Widgets.Toolbar(null, setColour, random, grad, _ramp, edges);
            _carriedNote = Ui.Muted("");
            _carriedNote.Visibility = Visibility.Collapsed;
            _carriedNote.Margin = new Thickness(0, 0, 0, 8);
            var right = Widgets.Fill(g, bar, colours, _carriedNote);

            LoadVisualizeParams();
            return Layout(TabVisualize, left, right);
        }

        private IEnumerable<long> VisualizeSource() => _carried ?? Candidates(TabVisualize);

        private List<long> VisualizeIds() => _vizRows.SelectMany(r => r.Ids).ToList();

        private void CarryIntoVisualize(List<long> ids)
        {
            _carried = ids;
            if (_carriedNote != null)
            {
                _carriedNote.Text = Tr.F("Colouring the {0} elements you sent from the other tab. Tick categories here to start over.", ids.Count);
                _carriedNote.Visibility = Visibility.Visible;
            }
            LoadVisualizeParams();
        }

        private void LoadVisualizeParams()
        {
            var keep = _vizParams.FirstOrDefault(p => p.On)?.Item;
            _vizParams.Clear();
            var names = new List<string> { Pseudo.FamilyAndType, Pseudo.Family, Pseudo.Type, Pseudo.Level };
            var set = new SortedSet<string>(Core.Text.NaturalComparer.Instance);
            var source = new HashSet<long>(VisualizeSource());
            foreach (var c in P(TabVisualize).Categories.Where(c => c.On || (_carried != null && c.Item.Elements.Any(source.Contains))))
                foreach (var p in _model.Parameters(c.Item, sample: 100)) set.Add(p.Name);
            names.AddRange(set.Where(n => !names.Contains(n)));
            foreach (var n in names) _vizParams.Add(new PickRow<string>(n, n) { On = n == (keep ?? Pseudo.Type) });
            foreach (var p in _vizParams) p.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName != nameof(PickRow<string>.On) || !((PickRow<string>)s!).On) return;
                foreach (var o in _vizParams) if (!ReferenceEquals(o, s) && o.On) o.On = false;
            };
            LoadColours();
        }

        /// <summary>Group the elements by the ticked parameter's value and give each value a colour.</summary>
        private void LoadColours()
        {
            var name = _vizParams.FirstOrDefault(p => p.On)?.Item;
            _vizRows.Clear();
            if (name != null)
            {
                var reader = _model.Reader();
                var by = new Dictionary<string, List<long>>(StringComparer.Ordinal);
                foreach (var id in VisualizeSource())
                {
                    reader.For(id).TryGet(name, out var v);
                    var key = (v ?? "").Trim();
                    if (!by.TryGetValue(key, out var list)) by[key] = list = new List<long>();
                    list.Add(id);
                }
                foreach (var kv in ValueColors.Assign(by.Keys)) _vizRows.Add(new ColourRow(kv.Key, by[kv.Key], kv.Value));
            }
            Recolour();
        }

        private void Recolour()
        {
            var rows = _vizRows.Where(r => r.Value.Length > 0).ToList();
            if (_gradient)
            {
                var ramp = ColorRamp.Defaults.FirstOrDefault(r => r.Name == _ramp?.SelectedItem as string) ?? ColorRamp.Defaults[0];
                var cols = ramp.Spread(rows.Select(r => r.Value).ToList());
                for (int i = 0; i < rows.Count; i++) rows[i].Colour = cols[i];
            }
            else if (_seed > 1)
            {
                var cols = ColorRamp.Random(rows.Count, _seed);
                for (int i = 0; i < rows.Count; i++) rows[i].Colour = cols[i];
            }
            else for (int i = 0; i < rows.Count; i++) rows[i].Colour = ValueColors.At(i);
            CountVisualize();
        }

        private void CountVisualize()
        {
            if (_tab != TabVisualize) return;
            Status(Tr.F("Total number of elements found {0}", VisualizeIds().Count.ToString("N0", CultureInfo.CurrentCulture)) + " · " + Tr.F("{0} values", _vizRows.Count));
        }

        private void ColorizeHighlighted(List<ColourRow> rows)
        {
            if (rows.Count == 0) { Status("Highlight one or more values first (Ctrl or Shift for several).", Tone.Warn); return; }
            var hex = PickColour(rows.Count == 1 ? Tr.F("Colour for {0}", rows[0].Shown) : Tr.F("One colour for the {0} highlighted values", rows.Count), rows[0].Hex);
            if (hex == null) return;
            var n = int.Parse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            foreach (var r in rows) r.Colour = new Rgb((byte)(n >> 16), (byte)(n >> 8), (byte)n);
        }

        private List<KeyValuePair<Rgb, List<long>>> Groups() => _vizRows.Select(r => new KeyValuePair<Rgb, List<long>>(r.Colour, r.Ids)).ToList();

        private void ApplyColours(bool pickViews)
        {
            if (_vizRows.Count == 0) { Status("Tick categories and a parameter first.", Tone.Warn); return; }
            var views = new List<long> { _model.ActiveViewId };
            if (pickViews)
            {
                var picked = PickViews();
                if (picked == null) return;
                views = picked;
            }
            var r = _model.ColourIn(views, Groups(), _edges);
            Status(Tr.F("Coloured {0} elements in {1} views.", VisualizeIds().Count, views.Count), r.Failures.Count > 0 ? Tone.Warn : Tone.Good);
        }

        private List<long>? PickViews()
        {
            var rows = new ObservableCollection<PickRow<long>>(_model.ColourableViews().Select(v => new PickRow<long>(v.Value, v.Key) { On = v.Value == _model.ActiveViewId }));
            var w = SmallWindow(520);
            var list = Widgets.TickList("Views", rows, null, out _, "");
            var box = new Border { Height = 360, Child = list, Margin = new Thickness(0, 8, 0, 0) };
            var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
            w.Content = SmallBody(w, Ui.Text(Tr.T("Apply the colours to these views"), Ui.Body, "Text", FontWeights.SemiBold), box, ok);
            if (w.ShowDialog() != true) return null;
            var ids = rows.Where(r => r.On).Select(r => r.Item).ToList();
            if (ids.Count == 0) { Status("Tick at least one view.", Tone.Warn); return null; }
            return ids;
        }

        private void ResetOverrides()
        {
            var ids = VisualizeIds();
            if (ids.Count == 0) return;
            _model.ResetColoursIn(new[] { _model.ActiveViewId }, ids);
            Status(Tr.F("Cleared overrides on {0} elements.", ids.Count), Tone.Good);
        }

        private void ResetVisualize()
        {
            _carried = null;
            _seed = 1;
            if (_carriedNote != null) _carriedNote.Visibility = Visibility.Collapsed;
            LoadVisualizeParams();
        }

        private void ExportColours()
        {
            if (_vizRows.Count == 0) { Status("There are no values to export.", Tone.Warn); return; }
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + " - colours.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                Core.Xlsx.XlsxWriter.WriteFile(dlg.FileName, w =>
                {
                    w.BeginSheet("Colours", new Core.Xlsx.SheetOptions { FreezeRows = 1, AutoFilterColumns = 4, ColumnWidths = new[] { 40.0, 12, 10, 60 } });
                    w.WriteRow(new List<Core.Xlsx.XlsxCell> { "Value", "Colour", "Count", "Element Ids" });
                    foreach (var r in _vizRows) w.WriteRow(new List<Core.Xlsx.XlsxCell> { r.Shown, r.Hex, new Core.Xlsx.XlsxCell(r.Count), string.Join(";", r.Ids) });
                });
                Status(Tr.F("Wrote {0} rows to {1}.", _vizRows.Count, System.IO.Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }
    }
}
