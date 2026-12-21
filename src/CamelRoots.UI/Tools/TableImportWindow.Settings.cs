using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Tables;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    internal sealed partial class TableImportWindow
    {
        internal const string MakeNew = "<Create new>";
        private static readonly string[] Updates = { "Data only", "Data and formatting", "Recreate view" };
        private static readonly string[] TextLineModes = { "Keep colors", "Convert all colors to black" };
        private static readonly string[] BackgroundModes = { "Keep all", "Keep grays, remove colors", "Remove all" };

        private void OpenSettings() => SettingsDialog(true).ShowDialog();

        /// <summary>General, Line Styles and Text Styles, as one small window.</summary>
        internal Window SettingsDialog(bool owned, int page = 0)
        {
            var w = owned ? SmallWindow(640) : Loose(640);
            var keys = StyleKeys();

            var general = new StackPanel();
            general.Children.Add(Widgets.Group("Table Formatting",
                Ui.Check("Use advanced mapping", Settings.AdvancedMapping, v => Settings.AdvancedMapping = v, "Fonts, sizes, colors, fills and borders become text types, filled regions and line styles. Off: one text type and thin lines."),
                Ui.Labelled("Update behavior", Ui.Combo(Updates.Select(Tr.T), Tr.T(Updates[(int)Settings.Update]), v => Settings.Update = (UpdateBehavior)Array.IndexOf(Updates.Select(Tr.T).ToArray(), v)), 210),
                Ui.Muted("Data only keeps edits made to the view in Revit and rewrites the text. Data and formatting redraws the table. Recreate view deletes the view and makes it again, so its view type can change.")));
            general.Children.Add(Widgets.Group("Black and White",
                Ui.Labelled("Text/Lines", Ui.Combo(TextLineModes.Select(Tr.T), Tr.T(TextLineModes[(int)Settings.TextLines]), v => Settings.TextLines = (TextLineMode)Array.IndexOf(TextLineModes.Select(Tr.T).ToArray(), v)), 210),
                Ui.Labelled("Backgrounds", Ui.Combo(BackgroundModes.Select(Tr.T), Tr.T(BackgroundModes[(int)Settings.Backgrounds]), v => Settings.Backgrounds = (BackgroundMode)Array.IndexOf(BackgroundModes.Select(Tr.T).ToArray(), v)), 210),
                Ui.Muted("Used by the tables with Black and White ticked.")));
            general.Children.Add(Widgets.Group("Decimal symbol/Digit grouping",
                Ui.Segments(new[] { "Use system settings", "Use document settings" }, Settings.SystemDecimal ? 0 : 1, i => Settings.SystemDecimal = i == 0, vertical: true)));
            general.Children.Add(Widgets.Group("Without advanced mapping",
                Ui.Labelled("Text type", Ui.Combo(_textTypes.Select(t => t.Key), _textTypes.FirstOrDefault(t => t.Value == Settings.PlainTextType).Key, v => Settings.PlainTextType = _textTypes.FirstOrDefault(t => t.Key == v).Value), 210)));

            var lineNames = new List<string> { MakeNew };
            lineNames.AddRange(_model.LineStyleNames());
            var lineRows = new ObservableCollection<MapRow>(keys.Lines.Select(k => new MapRow(k, Settings.LineMap.TryGetValue(k, out var v) && v.Length > 0 ? v : MakeNew, lineNames)));
            foreach (var r in lineRows) r.Picked = v => Settings.LineMap[r.Key] = v == MakeNew ? "" : v;
            var lines = MapGrid(lineRows, "Excel border", "Revit line style",
                "Each border style in the tables, and the line style it draws with. Create new makes a CamelRoots line style with the border's weight and color.");

            var textNames = new List<string> { MakeNew };
            textNames.AddRange(_textTypes.Select(t => t.Key));
            var textRows = new ObservableCollection<MapRow>(keys.Texts.Select(k => new MapRow(k, Settings.TextMap.TryGetValue(k, out var id) && id >= 0 ? _textTypes.FirstOrDefault(t => t.Value == id).Key ?? MakeNew : MakeNew, textNames)));
            foreach (var r in textRows) r.Picked = v => Settings.TextMap[r.Key] = v == MakeNew ? -1 : _textTypes.FirstOrDefault(t => t.Key == v).Value;
            var texts = MapGrid(textRows, "Excel font", "Revit text type",
                "Each font, size and style in the tables, and the text type it writes with. Create new makes a CamelRoots text type to match.");

            var pages = new UIElement[] { general, lines, texts };
            var host = new Border { Height = 600, Child = pages[page] };
            var tabs = Ui.Segments(new[] { "General", "Line Styles", "Text Styles" }, page, i => host.Child = pages[i]);
            ((FrameworkElement)tabs).Margin = new Thickness(0, 0, 0, 10);

            var ok = Ui.Button("Ok", () => { if (owned) w.DialogResult = true; else w.Close(); }, Weight.Primary);
            ok.IsDefault = true;
            ok.HorizontalAlignment = HorizontalAlignment.Right;
            ok.Margin = new Thickness(0, 10, 0, 0);
            w.Content = new Border { Padding = new Thickness(16), Child = Widgets.Stack(tabs, host, ok) };
            return w;
        }

        private Window Loose(double width)
        {
            var w = new Window { Title = Title, Width = width, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, FontFamily = FontFamily, FontSize = Ui.Body };
            Skin.Apply(w);
            w.SetResourceReference(BackgroundProperty, "Bg");
            return w;
        }

        private static UIElement MapGrid(ObservableCollection<MapRow> rows, string from, string to, string note)
        {
            var grid = Ui.Grid(false);
            grid.ItemsSource = rows;
            grid.CanUserAddRows = false;
            grid.Columns.Add(TextCol(from, nameof(MapRow.Key), 300));
            grid.Columns.Add(new DataGridTemplateColumn { Header = Tr.T(to), Width = new DataGridLength(1, DataGridLengthUnitType.Star), CellTemplate = new DataTemplate { VisualTree = Combo(nameof(MapRow.Choices), nameof(MapRow.Value), null) } });
            var n = Ui.Muted(rows.Count == 0 ? "Add Excel tables first: the styles they use are listed here." : note);
            n.Margin = new Thickness(0, 0, 0, 8);
            return Widgets.Fill(grid, n);
        }

        /// <summary>The border and font styles the Excel and CSV tables use.</summary>
        private (List<string> Lines, List<string> Texts) StyleKeys()
        {
            var lines = new SortedSet<string>(StringComparer.Ordinal);
            var texts = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var r in _rows.Where(r => r.IsTable))
            {
                var job = Job(r, out _);
                if (job?.Table == null) continue;
                lines.UnionWith(job.Table.LineStyles);
                texts.UnionWith(job.Table.TextStyles);
            }
            return (lines.ToList(), texts.ToList());
        }

        private sealed class MapRow : Notify
        {
            private string _value;
            public MapRow(string key, string value, List<string> choices) { Key = key; _value = value; Choices = choices; }
            public string Key { get; }
            public List<string> Choices { get; }
            public Action<string>? Picked { get; set; }
            public string Value { get => _value; set { if (value == null) return; Set(ref _value, value); Picked?.Invoke(value); } }
        }

        // ── Key schedules ────────────────────────────────────────────────────

        /// <summary>Write the ticked table's rows into a key schedule: a key it has is updated, a new key adds a row.</summary>
        private void FillKeySchedule()
        {
            var row = Ticked().FirstOrDefault(r => r.IsTable);
            if (row == null) { Status("Tick one Excel or CSV table to fill a key schedule from.", Tone.Warn); return; }
            if (_keySchedules.Count == 0) { Status("The project has no key schedules. Make one in Revit (View > Schedules, Schedule Key) first.", Tone.Warn); return; }
            var cells = PlainRows(row);
            if (cells == null || cells.Count == 0) { Status("The table is empty.", Tone.Warn); return; }

            var key = _keySchedules[0];
            var note = Ui.Text("", Ui.Small, "Muted", wrap: true);
            KeyFillPlan plan = new KeyFillPlan();
            void Plan()
            {
                plan = KeyFill.Plan(cells, key.KeyField, key.Fields, key.Keys);
                var lines = new List<string> { Tr.F("{0} new rows and {1} updated in {2}.", plan.New, plan.Updated, key.Name) };
                if (plan.Matched.Count > 1) lines.Add(Tr.F("Columns written: {0}.", string.Join(", ", plan.Matched.Skip(1))));
                if (plan.Unknown.Count > 0) lines.Add(Tr.F("Not in the schedule, left out: {0}.", string.Join(", ", plan.Unknown)));
                foreach (var bad in plan.Rows.Where(r => r.Problem != null).Take(5)) lines.Add(Tr.F("Row {0}: {1}", bad.Line, Tr.T(bad.Problem!)));
                note.Text = string.Join("\n", lines);
            }
            Plan();
            var w = SmallWindow(520);
            var ok = Ui.Button("Fill", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var pick = Ui.Labelled("Schedule", Ui.Combo(_keySchedules.Select(k => k.Name), key.Name, v => { key = _keySchedules.First(k => k.Name == v); Plan(); }), 90);
            var head = Widgets.Stack(Ui.Text(Tr.F("Fill a key schedule from {0}", row.Name), Ui.Body, "Text", FontWeights.SemiBold),
                Ui.Muted("The first row names the fields. The column headed like the key (Key Name), or else the first column, picks the row."));
            w.Content = SmallBody(w, head, Widgets.Stack(pick, note), ok);
            if (w.ShowDialog() != true) return;
            if (plan.New + plan.Updated == 0) { Status("Nothing to fill.", Tone.Warn); return; }
            var res = _model.FillKeySchedule(key.Id, plan.Rows, f => Progress(f));
            Progress(-1);
            key.Keys.AddRange(plan.Rows.Where(x => x.Problem == null && x.IsNew).Select(x => x.Key));
            Report(res, "Filled the key schedule: {0} values written.");
        }
    }
}
