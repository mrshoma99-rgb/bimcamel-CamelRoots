using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Globalization;
using CamelRoots.Core.Sheets;
using CamelRoots.Model;
using CamelRoots.UI;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Sheet Maker: create many sheets (or placeholder sheets) at once, from a list pasted from
    /// Excel or as a numbered series, on a chosen title block, with every number checked against
    /// the project first. A second tab adds or removes revisions on many sheets at once.
    /// </summary>
    internal sealed partial class SheetMakerWindow : ToolWindow
    {
        private sealed class Line
        {
            public string Number { get; set; } = "";
            public string Name { get; set; } = "";
            public string View { get; set; } = "";
            public string Problem { get; set; } = "";
        }

        private readonly List<SheetView> _views;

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
        private bool _placeholders;
        private ComboBox? _titleBlockCombo;
        private Button? _createButton;
        private UIElement? _createTab;

        public SheetMakerWindow(IModel model, IntPtr owner)
            : base("Sheet Maker", "Many sheets at once, checked before they are made", "Fam.Views", Glyphs.SheetMaker, owner, 1000, 660)
        {
            _model = model;
            _titleBlocks = model.TitleBlocks().OrderBy(t => t.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (_titleBlocks.Count > 0) _titleBlock = _titleBlocks[0].Value;
            _existing = new HashSet<string>(model.SheetNumbers(), StringComparer.OrdinalIgnoreCase);
            _views = model.Views().Where(v => !v.IsSheet && !v.IsTemplate)
                .Select(v => new SheetView(v.Id, v.Name, v.Kind, v.Sheet, v.Kind == "Schedule" || v.Kind == "Legend")).ToList();

            AddTab("Create sheets", () => _createTab ??= Build());
            AddTab("Revisions on sheets", () => _revisionTab ??= BuildRevisions());
            _createButton = AddAction(Ui.Button("Create sheets", Create, Weight.Primary, Glyphs.Add), 0);
            AddAction(Ui.Button("Remove from ticked sheets", () => ChangeRevisions(false), glyph: Glyphs.Close, tip: "Take the ticked revisions off the ticked sheets. Revisions shown because of a cloud stay."), 1);
            AddAction(Ui.Button("Add to ticked sheets", () => ChangeRevisions(true), Weight.Primary, Glyphs.Add), 1);
            Preview();
        }

        protected override void OnTabShown(int index)
        {
            if (index == 1) LoadRevisions();
            else Preview();
        }

        private UIElement Build()
        {
            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("Number", "Number", 140));
            grid.Columns.Add(Ui.Column("Name", "Name", 1, star: true));
            grid.Columns.Add(Ui.Column("View to place", "View", 1, star: true));
            grid.Columns.Add(Ui.Column("", "Problem", 260));
            grid.ItemsSource = _lines;
            var data = Widgets.Fill(grid, ToolWindow.ListHeader("Sheets to create", _count));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Create as"));
            var placeholderNote = Ui.Muted("Placeholder sheets hold a number and name for the drawing list, with no title block or views. They show in sheet lists and schedules.");
            placeholderNote.Visibility = Visibility.Collapsed;
            o.Children.Add(Ui.Segments(new[] { "Sheets", "Placeholder sheets" }, 0, i =>
            {
                _placeholders = i == 1;
                if (_titleBlockCombo != null) _titleBlockCombo.IsEnabled = !_placeholders;
                placeholderNote.Visibility = _placeholders ? Visibility.Visible : Visibility.Collapsed;
                if (_createButton != null) Ui.SetCaption(_createButton, _placeholders ? "Create placeholders" : "Create sheets");
            }));
            o.Children.Add(placeholderNote);
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Title block"));
            var names = new List<string> { "None" };
            names.AddRange(_titleBlocks.Select(t => t.Key));
            _titleBlockCombo = Ui.Combo(names, names.Count > 1 ? names[1] : names[0], v =>
            {
                var hit = _titleBlocks.FirstOrDefault(t => t.Key == v);
                _titleBlock = hit.Key == null ? -1 : hit.Value;
            });
            o.Children.Add(_titleBlockCombo);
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
            listPanel.Children.Add(Ui.Muted("Paste columns from Excel (number, name, and a view to place), or type one sheet per line: A-101; Ground Floor; Level 0. The view goes in the middle of the sheet; when two views share a name, write the kind first: Floor Plan: Level 0."));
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

            return ToolWindow.DataWithOptions(data, o);
        }

        private static UIElement Spaced(FrameworkElement e)
        {
            e.Margin = new Thickness(0, 8, 0, 0);
            return e;
        }

        private void Preview()
        {
            _entries = _mode == 0 ? SheetList.Parse(_pasted) : SheetList.Series(_first, _seriesCount, _pattern, _existing);
            int ok = SheetList.Validate(_entries, _existing, _views);
            _lines.Clear();
            foreach (var e in _entries) _lines.Add(new Line { Number = e.Number, Name = e.Name, View = e.View, Problem = e.Problem ?? "" });
            _count.Text = Tr.F("{0} of {1} can be created", ok, _entries.Count);
            Status(_entries.Count == 0 ? "Paste a list or switch to a numbered series." : ok == _entries.Count ? "" : (_entries.Count - ok == 1 ? Tr.T("1 line has a problem and will be skipped.") : Tr.F("{0} lines have a problem and will be skipped.", _entries.Count - ok)), ok == _entries.Count ? Tone.Neutral : Tone.Warn);
        }

        private void Create()
        {
            var good = _entries.Where(e => e.Problem == null).ToList();
            if (good.Count == 0) { Status("Nothing to create.", Tone.Warn); return; }

            var r = _model.CreateSheets(good, _titleBlock, _placeholders, f => Progress(f));
            foreach (var e in good) _existing.Add(e.Number);
            // A placed view is now on a sheet: refresh what can still be placed.
            var placed = new HashSet<long>(good.Where(e => e.ViewId > 0).Select(e => e.ViewId));
            for (int i = 0; i < _views.Count; i++)
                if (placed.Contains(_views[i].Id) && !_views[i].Repeatable) _views[i] = new SheetView(_views[i].Id, _views[i].Name, _views[i].Kind, "new", false);
            Progress(-1);
            var made = Tr.F(_placeholders ? "Created {0} placeholder sheets." : "Created {0} sheets.", r.Made);
            if (r.Placed > 0) made += " " + Tr.F("Placed {0} views.", r.Placed);
            if (r.Failures.Count == 0) Status(made, Tone.Good);
            else
            {
                Status(made + " " + Tr.F("{0} views could not be placed.", r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Sheet Maker", string.Join("\n", r.Failures.Take(40)));
            }
            Preview();
        }

        // ── Revisions on sheets ──

        private readonly ObservableCollection<PickRow<SheetRevisions>> _sheets = new ObservableCollection<PickRow<SheetRevisions>>();
        private readonly ObservableCollection<PickRow<RevisionItem>> _revisions = new ObservableCollection<PickRow<RevisionItem>>();
        private Dictionary<long, RevisionItem> _revisionById = new Dictionary<long, RevisionItem>();
        private UIElement? _revisionTab;

        private UIElement BuildRevisions()
        {
            var sheets = Widgets.TickList("Sheets", _sheets, null, out var sheetGrid, "", showDetail: true, detailHeader: "Revisions on sheet");
            ((DataGridTextColumn)sheetGrid.Columns[sheetGrid.Columns.Count - 1]).Width = new DataGridLength(220);

            var revisions = Widgets.TickList("Revisions", _revisions, null, out _, "", showDetail: true, detailHeader: "Date");
            var note = Ui.Muted("Added revisions show in the sheet's revision schedule like clouded ones. Revisions a sheet shows because of a cloud on it can't be removed here: delete or change the cloud.");
            note.Margin = new Thickness(0, 8, 0, 0);
            var right = Widgets.Fill(revisions);
            DockPanel.SetDock(note, Dock.Bottom);
            ((DockPanel)right).Children.Insert(0, note);
            return Widgets.ColumnsSized(14, new[] { new GridLength(1, GridUnitType.Star), new GridLength(420) }, sheets, right);
        }

        private void LoadRevisions()
        {
            var keepSheets = new HashSet<long>(_sheets.Where(s => s.On).Select(s => s.Item.Id));
            var keepRevisions = new HashSet<long>(_revisions.Where(s => s.On).Select(s => s.Item.Id));
            var all = _model.Revisions();
            _revisionById = all.ToDictionary(r => r.Id);
            _revisions.Clear();
            foreach (var r in all)
            {
                var name = (r.Number.Length > 0 ? r.Number + " - " : "") + (r.Description.Length > 0 ? r.Description : Tr.F("Revision {0}", r.Sequence.ToString(CultureInfo.CurrentCulture)));
                _revisions.Add(new PickRow<RevisionItem>(r, name, r.Date + (r.Issued ? "  ·  issued" : "")) { On = keepRevisions.Contains(r.Id) });
            }
            _sheets.Clear();
            foreach (var s in _model.SheetRevisions().OrderBy(s => s.Number, Core.Text.NaturalComparer.Instance))
                _sheets.Add(new PickRow<SheetRevisions>(s, s.Number + " - " + s.Name + (s.IsPlaceholder ? "  (placeholder)" : ""), Summary(s)) { On = keepSheets.Contains(s.Id) });
            Status(all.Count == 0 ? "The project has no revisions yet. Add them in Sheet Issues/Revisions first." : Tr.F("{0} sheets, {1} revisions.", _sheets.Count, all.Count), all.Count == 0 ? Tone.Warn : Tone.Neutral);
        }

        private string Summary(SheetRevisions s)
        {
            string Name(long id) => _revisionById.TryGetValue(id, out var r) ? (r.Number.Length > 0 ? r.Number : r.Sequence.ToString(CultureInfo.CurrentCulture)) : "?";
            var parts = s.Additional.Select(Name).ToList();
            parts.AddRange(s.FromClouds.Select(id => Tr.F("{0} (cloud)", Name(id))));
            return string.Join(", ", parts);
        }

        private void ChangeRevisions(bool add)
        {
            var sheets = _sheets.Where(s => s.On).Select(s => s.Item).ToList();
            var revisions = _revisions.Where(r => r.On).Select(r => r.Item.Id).ToList();
            if (sheets.Count == 0 || revisions.Count == 0) { Status("Tick at least one sheet and one revision.", Tone.Warn); return; }

            var current = sheets.ToDictionary(s => s.Id, s => (IReadOnlyCollection<long>)s.Additional);
            var order = _revisionById.Values.OrderBy(r => r.Sequence).Select(r => r.Id).ToList();
            var plan = RevisionPlan.Plan(current, sheets.Select(s => s.Id), revisions, order, add);
            if (plan.Count == 0)
            {
                Status(add ? "Every ticked sheet already has those revisions." : "None of the ticked sheets has those revisions added. Clouded ones can't be removed here.", Tone.Warn);
                return;
            }
            var result = _model.SetSheetRevisions(plan);
            LoadRevisions();
            if (result.Failures.Count == 0) Status(Tr.F(add ? "Added to {0} sheets." : "Removed from {0} sheets.", result.Written), Tone.Good);
            else
            {
                Status(Tr.F("Changed {0} sheets; {1} could not be changed.", result.Written, result.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Sheet Maker", string.Join("\n", result.Failures.Take(40)));
            }
        }
    }
}
