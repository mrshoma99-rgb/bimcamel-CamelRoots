using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Sheets;

namespace CamelRoots.UI
{
    /// <summary>
    /// The Build Name / Build Number editor: a default separator, then parts (a parameter,
    /// custom text or a counter, each with its own separator) in order, with a live preview.
    /// </summary>
    internal sealed class BuildRule
    {
        private readonly IReadOnlyList<string> _parameters;
        private readonly ObservableCollection<PartRow> _parts = new ObservableCollection<PartRow>();
        private readonly TextBox _separator = Ui.Field("-", width: 80);
        private readonly TextBlock _preview = Ui.Text("", Ui.Small, "Faint");

        public BuildRule(IReadOnlyList<string> parameters, params BuildPart[] start)
        {
            _parameters = parameters;
            foreach (var p in start) _parts.Add(new PartRow(p));
        }

        /// <summary>Gives the preview text for the parts and the default separator.</summary>
        public Func<IReadOnlyList<BuildPart>, string, string>? Preview { get; set; }
        public List<BuildPart> Parts => _parts.Select(p => p.Part).ToList();
        public string Separator => _separator.Text;

        public UIElement Build()
        {
            var grid = Ui.Grid(readOnly: false);
            grid.ItemsSource = _parts;
            grid.Height = 200;
            var kind = Ui.Column("Part", nameof(PartRow.Kind), 110);
            kind.IsReadOnly = true;
            grid.Columns.Add(kind);
            grid.Columns.Add(Ui.Column("Value", nameof(PartRow.Text), 1, star: true));
            grid.Columns.Add(Ui.Column("Separator", nameof(PartRow.Separator), 90));
            grid.Columns.Add(Ui.Column("Start", nameof(PartRow.Start), 60));
            grid.Columns.Add(Ui.Column("Digits", nameof(PartRow.Digits), 60));
            var pick = Ui.Combo(_parameters, _parameters.FirstOrDefault(), null, 200);
            var addParam = Ui.Button("Parameter", () => Add(BuildPart.Parameter(pick.SelectedItem as string ?? "")), Weight.Secondary, Glyphs.Add, "Add the chosen parameter");
            var addCustom = Ui.Button("Custom field", () => Add(BuildPart.Custom("Text")), Weight.Secondary, Glyphs.Add, "Add fixed text");
            var addCounter = Ui.Button("Counter", () => Add(BuildPart.Counter()), Weight.Secondary, Glyphs.Add, "Add a number that counts up row by row");
            var remove = Ui.Button("", () => { if (grid.SelectedItem is PartRow p) { _parts.Remove(p); Show(); } }, Weight.Quiet, Glyphs.Bin, "Remove the highlighted part");
            var up = Ui.Button("", () => Move(grid, -1), Weight.Quiet, Glyphs.Up, "Move up");
            var down = Ui.Button("", () => Move(grid, 1), Weight.Quiet, Glyphs.Down, "Move down");
            grid.CellEditEnding += (s, e) => grid.Dispatcher.BeginInvoke(new Action(Show));
            _separator.TextChanged += (s, e) => Show();
            Show();
            var body = Widgets.Stack(Ui.Labelled("Default field separator", _separator, 170), Widgets.Row(pick, addParam, addCustom, addCounter, remove, up, down), grid, _preview);
            foreach (FrameworkElement c in body.Children) c.Margin = new Thickness(0, 8, 0, 0);
            return body;
        }

        private void Add(BuildPart p)
        {
            _parts.Add(new PartRow(p));
            Show();
        }

        private void Move(DataGrid grid, int delta)
        {
            if (!(grid.SelectedItem is PartRow p)) return;
            int i = _parts.IndexOf(p), j = i + delta;
            if (j < 0 || j >= _parts.Count) return;
            _parts.Move(i, j);
            grid.SelectedItem = p;
            Show();
        }

        private void Show()
        {
            if (Preview != null) _preview.Text = Tr.T("Preview") + ": " + Preview(Parts, Separator);
        }

        private sealed class PartRow : Notify
        {
            public PartRow(BuildPart p) { Part = p; }
            public BuildPart Part { get; }
            public string Kind => Tr.T(Part.Type == BuildPart.Kind.Parameter ? "Parameter" : Part.Type == BuildPart.Kind.Custom ? "Custom field" : "Counter");
            public string Text { get => Part.Type == BuildPart.Kind.Counter ? "" : Part.Text; set { if (Part.Type != BuildPart.Kind.Counter) Part.Text = value ?? ""; } }
            public string Separator { get => Part.Separator ?? ""; set => Part.Separator = string.IsNullOrEmpty(value) ? null : value; }
            public string Start { get => Part.Type == BuildPart.Kind.Counter ? Part.Start.ToString(CultureInfo.CurrentCulture) : ""; set { if (int.TryParse(value, out var v)) Part.Start = v; } }
            public string Digits { get => Part.Type == BuildPart.Kind.Counter ? Part.Digits.ToString(CultureInfo.CurrentCulture) : ""; set { if (int.TryParse(value, out var v)) Part.Digits = Math.Max(1, Math.Min(6, v)); } }
        }
    }
}
