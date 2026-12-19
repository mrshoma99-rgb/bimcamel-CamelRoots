using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Sheets;
using CamelRoots.Model;
using CamelRoots.UI;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Sheet Maker: create many sheets at once, from a list pasted from Excel or as a numbered
    /// series, on a chosen title block. Every number is checked against the project first.
    /// </summary>
    internal sealed partial class SheetMakerWindow : ToolWindow
    {
        private sealed class Line
        {
            public string Number { get; set; } = "";
            public string Name { get; set; } = "";
            public string Problem { get; set; } = "";
        }

        private readonly IModel _model;
        private readonly ObservableCollection<Line> _lines = new ObservableCollection<Line>();
        private readonly TextBlock _count = Ui.Text("", Ui.Small, "Faint");
        private readonly List<KeyValuePair<string, long>> _titleBlocks;
        private readonly HashSet<string> _existing;
        private List<SheetEntry> _entries = new List<SheetEntry>();
        private long _titleBlock = -1;
        private int _mode;
        private string _pasted = "";
        private string _first = "A-101", _pattern = "Sheet {n}";
        private int _seriesCount = 10;

        public SheetMakerWindow(IModel model, IntPtr owner)
            : base("Sheet Maker", "Many sheets at once, checked before they are made", "Fam.Views", Glyphs.SheetMaker, owner, 1000, 660)
        {
            _model = model;
            _titleBlocks = model.TitleBlocks().OrderBy(t => t.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (_titleBlocks.Count > 0) _titleBlock = _titleBlocks[0].Value;
            _existing = new HashSet<string>(model.SheetNumbers(), StringComparer.OrdinalIgnoreCase);

            SetBody(Build());
            Preview();
            AddAction(Ui.Button("Create sheets", Create, Weight.Primary, Glyphs.Add));
        }

        private UIElement Build()
        {
            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("Number", "Number", 140));
            grid.Columns.Add(Ui.Column("Name", "Name", 1, star: true));
            grid.Columns.Add(Ui.Column("", "Problem", 260));
            grid.ItemsSource = _lines;
            var data = Widgets.Fill(grid, ToolWindow.ListHeader("Sheets to create", _count));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Title block"));
            var names = new List<string> { "None" };
            names.AddRange(_titleBlocks.Select(t => t.Key));
            o.Children.Add(Ui.Combo(names, names.Count > 1 ? names[1] : names[0], v =>
            {
                var hit = _titleBlocks.FirstOrDefault(t => t.Key == v);
                _titleBlock = hit.Key == null ? -1 : hit.Value;
            }));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Sheets from"));

            var listPanel = new StackPanel();
            var paste = Ui.Field("", null);
            paste.AcceptsReturn = true;
            paste.AcceptsTab = true;
            paste.TextWrapping = TextWrapping.NoWrap;
            paste.Height = 220;
            paste.VerticalContentAlignment = VerticalAlignment.Top;
            paste.FontFamily = new System.Windows.Media.FontFamily("Consolas");
            paste.TextChanged += (s, e) => { _pasted = paste.Text; Preview(); };
            listPanel.Children.Add(Ui.Muted("Paste two columns from Excel (number, name), or type one sheet per line: A-101, Ground Floor"));
            listPanel.Children.Add(Spaced(paste));

            var seriesPanel = new StackPanel { Visibility = System.Windows.Visibility.Collapsed };
            var first = Ui.Field(_first); first.TextChanged += (s, e) => { _first = first.Text; Preview(); };
            var count = Ui.Field(_seriesCount.ToString()); count.TextChanged += (s, e) => { _seriesCount = int.TryParse(count.Text, out var n) ? Math.Max(0, Math.Min(500, n)) : 0; Preview(); };
            var pattern = new TokenBuilder(_pattern, new[] { ("n", "Position"), ("number", "Sheet number") }, "Sheet name");
            pattern.SampleFrom(new Dictionary<string, string> { ["number"] = "A101" });
            pattern.Changed += p => { _pattern = p; Preview(); };
            seriesPanel.Children.Add(Ui.Labelled("First number", first, 96));
            seriesPanel.Children.Add(Ui.Labelled("How many", count, 96));
            seriesPanel.Children.Add(Ui.Eyebrow("Name"));
            seriesPanel.Children.Add(pattern);
            seriesPanel.Children.Add(Ui.Muted("Numbers already in the project are skipped."));

            o.Children.Add(Ui.Segments(new[] { "A list", "A numbered series" }, 0, i =>
            {
                _mode = i;
                listPanel.Visibility = i == 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
                seriesPanel.Visibility = i == 1 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
                Preview();
            }));
            o.Children.Add(Spaced(listPanel));
            o.Children.Add(seriesPanel);

            return ToolWindow.DataWithOptions(data, o, 340);
        }

        private static UIElement Spaced(FrameworkElement e)
        {
            e.Margin = new Thickness(0, 8, 0, 0);
            return e;
        }

        private void Preview()
        {
            _entries = _mode == 0 ? SheetList.Parse(_pasted) : SheetList.Series(_first, _seriesCount, _pattern, _existing);
            int ok = SheetList.Validate(_entries, _existing);
            _lines.Clear();
            foreach (var e in _entries) _lines.Add(new Line { Number = e.Number, Name = e.Name, Problem = e.Problem ?? "" });
            _count.Text = ok + " of " + _entries.Count + " can be created";
            Status(_entries.Count == 0 ? "Paste a list or switch to a numbered series." : ok == _entries.Count ? "" : (_entries.Count - ok) + (_entries.Count - ok == 1 ? " line has a problem and will be skipped." : " lines have a problem and will be skipped."), ok == _entries.Count ? Tone.Neutral : Tone.Warn);
        }

        private void Create()
        {
            var good = _entries.Where(e => e.Problem == null).ToList();
            if (good.Count == 0) { Status("Nothing to create.", Tone.Warn); return; }

            int made = _model.CreateSheets(good, _titleBlock, f => Progress(f));
            foreach (var e in good) _existing.Add(e.Number);
            Progress(-1);
            Status("Created " + made + " sheets.", Tone.Good);
            Preview();
        }
    }
}
