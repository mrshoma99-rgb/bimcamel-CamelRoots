using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>Sheet List and Placeholder Sheets: the two number-and-name staging grids.</summary>
    internal sealed partial class SheetMakerWindow
    {
        private readonly ObservableCollection<SheetRow> _sheetRows = new ObservableCollection<SheetRow>();
        private readonly ObservableCollection<SheetRow> _placeholderRows = new ObservableCollection<SheetRow>();
        private DataGrid? _sheetGrid, _placeholderGrid;
        private readonly SearchQuery[] _search = { SearchQuery.Empty, SearchQuery.Empty, SearchQuery.Empty, SearchQuery.Empty };
        private readonly HashSet<long>?[] _set = new HashSet<long>?[4];
        private bool _lockNames, _lockPlaceholderNames;

        private UIElement SheetsTab(bool placeholders)
        {
            int tab = placeholders ? 3 : 0;
            var add = Ui.Button(placeholders ? "New Placeholder" : "New Sheet", placeholders ? (Action)NewPlaceholder : NewSheet, Weight.Secondary, Glyphs.Add,
                placeholders ? "Add a placeholder sheet to the grid" : "Add sheets made from a template sheet or from placeholders");
            var batch = Widgets.MenuButton("Batch Actions", null,
                ("Duplicate ticked…", (Action)DuplicateTicked),
                ("Delete ticked", DeleteTicked),
                ("Undo changes on ticked", UndoTicked));
            var io = Widgets.MenuButton("Import/Export", null,
                ("Export to Excel…", (Action)ExportExcel),
                ("Import from Excel…", ImportExcel));
            var rename = Widgets.MenuButton("Rename", null,
                ("Rename ticked…", (Action)RenameTicked),
                ("Build Number…", () => BuildTicked(true)),
                ("Build Name…", () => BuildTicked(false)));
            var columns = Ui.Button("Parameters", () => PickColumns(placeholders), Weight.Secondary, Glyphs.Table, "Choose the parameter columns of the grid");
            var clear = Widgets.MenuButton("Clear", Glyphs.Undo,
                ("Clear all modifications", (Action)ClearModifications),
                ("Clear staging", ClearStaging));
            var search = Ui.Search(q => { _search[tab] = SearchQuery.Parse(q); Refilter(); }, "Search");
            var items = new List<UIElement> { add, batch, io, rename, columns };
            if (!placeholders)
            {
                items.Add(Ui.Button("Save V/S Set", SaveSet, Weight.Secondary, Glyphs.Save, "Save the ticked sheets as a sheet set Batch Export can use"));
                items.Add(SetFilter(s => { _set[0] = s; Refilter(); }));
            }
            items.Add(clear);
            var bar = Widgets.Toolbar(search, items.ToArray());

            var grid = Ui.Grid(readOnly: false);
            grid.ItemsSource = placeholders ? _placeholderRows : _sheetRows;
            grid.SelectionMode = DataGridSelectionMode.Extended;
            if (placeholders) _placeholderGrid = grid; else _sheetGrid = grid;
            BuildColumns(placeholders);
            grid.BeginningEdit += (s, e) =>
            {
                if (e.Row.Item is SheetRow r && (string)e.Column.SortMemberPath == nameof(SheetRow.Name) && (placeholders ? _lockPlaceholderNames : _lockNames) && r.Sheet.Id > 0) e.Cancel = true;
                if (e.Row.Item is SheetRow d && d.Sheet.MarkedForDelete) e.Cancel = true;
            };
            grid.ContextMenu = RowMenu(placeholders);
            Refilter();
            return Widgets.Fill(grid, bar);
        }

        private ContextMenu RowMenu(bool placeholders)
        {
            var m = new ContextMenu();
            void Item(string caption, Action run)
            {
                var i = new MenuItem { Header = Tr.T(caption) };
                i.Click += (s, e) => run();
                m.Items.Add(i);
            }
            Item("Duplicate…", () => { TickHighlighted(placeholders); DuplicateTicked(); });
            Item("Delete", () => { TickHighlighted(placeholders); DeleteTicked(); });
            if (!placeholders) Item("Create sheets from this template…", () => { var r = Highlighted(false).FirstOrDefault(); if (r != null) NewSheet(r); });
            Item("Undo changes", () => { TickHighlighted(placeholders); UndoTicked(); });
            return m;
        }

        private IEnumerable<SheetRow> Highlighted(bool placeholders) =>
            ((placeholders ? _placeholderGrid : _sheetGrid)?.SelectedItems.OfType<SheetRow>() ?? Enumerable.Empty<SheetRow>()).ToList();

        private void TickHighlighted(bool placeholders)
        {
            var hi = Highlighted(placeholders).ToList();
            if (hi.Count == 0) return;
            foreach (var r in Scope) r.On = hi.Contains(r);
        }

        private void BuildColumns(bool placeholders)
        {
            var grid = placeholders ? _placeholderGrid : _sheetGrid;
            if (grid == null) return;
            grid.Columns.Clear();
            grid.Columns.Add(Ui.CheckColumn("On"));
            grid.Columns.Add(Widgets.StateColumn());
            var number = Ui.Column("Sheet Number", nameof(SheetRow.Number), 130);
            number.SortMemberPath = nameof(SheetRow.Number);
            grid.Columns.Add(number);
            var name = Ui.Column("Sheet Name", nameof(SheetRow.Name), 1, star: true);
            name.MinWidth = 220;
            name.SortMemberPath = nameof(SheetRow.Name);
            name.Header = LockHeader(placeholders);
            grid.Columns.Add(name);
            if (!placeholders) grid.Columns.Add(ReadOnly("Template", nameof(SheetRow.Template), 150));
            foreach (var p in placeholders ? _placeholderColumns : _columns)
            {
                var c = Ui.Column(p, "[" + p + "]", 140);
                ((Binding)c.Binding).UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
                c.SortMemberPath = "[" + p + "]";
                grid.Columns.Add(c);
            }
        }

        /// <summary>"Sheet Name" with a lock that stops edits to the names of existing sheets.</summary>
        private FrameworkElement LockHeader(bool placeholders)
        {
            var text = Ui.Text(Tr.T("Sheet Name"), Ui.Small, "Text");
            text.VerticalAlignment = VerticalAlignment.Center;
            var lockButton = new ToggleButton
            {
                Content = Ui.Glyph(Glyphs.Hide, 12),
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(3),
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = Tr.T("Lock the names of existing sheets: Rename, Build Name and Excel import leave them alone"),
                IsChecked = placeholders ? _lockPlaceholderNames : _lockNames,
            };
            System.Windows.Automation.AutomationProperties.SetName(lockButton, placeholders ? "Lock placeholder names" : "Lock sheet names");
            lockButton.Checked += (s, e) => { if (placeholders) _lockPlaceholderNames = true; else _lockNames = true; };
            lockButton.Unchecked += (s, e) => { if (placeholders) _lockPlaceholderNames = false; else _lockNames = false; };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(text);
            sp.Children.Add(lockButton);
            return sp;
        }

        private void SetColumns(bool placeholders, IEnumerable<string> names)
        {
            var list = placeholders ? _placeholderColumns : _columns;
            list.Clear();
            list.AddRange(names.Where(n => _paramNames.Contains(n)));
            BuildColumns(placeholders);
        }

        private void PickColumns(bool placeholders)
        {
            var current = placeholders ? _placeholderColumns : _columns;
            var rows = new ObservableCollection<PickRow<string>>(_paramNames.Select(n => new PickRow<string>(n, n) { On = current.Contains(n) }));
            var list = Widgets.TickList("Sheet parameters", rows, null, out _, "");
            list.Height = 380;
            var w = SmallWindow(420);
            var ok = Ui.Button("Show columns", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.T("Parameter columns"), Ui.Body, "Text", FontWeights.SemiBold), list, ok);
            if (w.ShowDialog() != true) return;
            SetColumns(placeholders, rows.Where(r => r.On).Select(r => r.Item));
        }

        private void Refilter()
        {
            void Fill(ObservableCollection<SheetRow> target, bool placeholders, int tab, Func<SheetRow, bool>? extra = null)
            {
                target.Clear();
                var q = _search[tab];
                var set = _set[tab];
                var cols = placeholders ? _placeholderColumns : _columns;
                foreach (var r in _all.Where(r => r.Sheet.IsPlaceholder == placeholders))
                {
                    if (set != null && r.Sheet.Id > 0 && !set.Contains(r.Sheet.Id)) continue;
                    if (extra != null && !extra(r)) continue;
                    if (!q.IsEmpty && !q.Matches(r.Number + " " + r.Name + " " + string.Join(" ", cols.Select(c => r[c])))) continue;
                    target.Add(r);
                }
            }
            Fill(_sheetRows, false, 0);
            Fill(_placeholderRows, true, 3);
            Fill(_viewRows, false, 1, r => _showExisting || r.Sheet.Id == 0);
            Fill(_revRows, false, 2);
        }

        // ── New, duplicate, delete ───────────────────────────────────────────

        private void NewPlaceholder()
        {
            var taken = new HashSet<string>(_all.Select(r => r.Number), StringComparer.OrdinalIgnoreCase);
            var last = _all.Where(r => r.Sheet.IsPlaceholder).Select(r => r.Number).OrderBy(n => n, NaturalComparer.Instance).LastOrDefault() ?? "X-000";
            var row = Add(StagedSheet.New(SheetStage.NextFree(last, taken), Tr.T("Unnamed"), true));
            row.On = true;
            Refilter();
            _placeholderGrid?.ScrollIntoView(row);
            Status("New placeholder added. Edit its number and name in the grid, then Apply.");
        }

        private void NewSheet() => NewSheet(null);

        /// <summary>New sheets from a template sheet, or from placeholders turned into sheets.</summary>
        private void NewSheet(SheetRow? template)
        {
            var sheets = _all.Where(r => !r.Sheet.IsPlaceholder && r.Sheet.Id > 0).ToList();
            var templateNames = new List<string> { Tr.T("<None>") };
            templateNames.AddRange(sheets.Select(s => s.Number + " - " + s.Name));
            var templateCombo = Ui.Combo(templateNames, template == null ? templateNames[0] : template.Number + " - " + template.Name, null, double.NaN);
            var count = Ui.Field("1", width: 80);
            var options = CopyOptionsPanel(out var read);
            var blockNames = _titleBlocks.Select(t => t.Key).ToList();
            var block = Ui.Combo(blockNames.Count > 0 ? blockNames : new List<string> { Tr.T("None") }, blockNames.FirstOrDefault(), null);

            var fromTemplate = Widgets.Stack(
                Ui.Labelled("Sheet to use as template", templateCombo, 170),
                Ui.Labelled("Number of sheets", count, 170),
                Ui.Labelled("Title block when no template", block, 170),
                options);
            foreach (FrameworkElement c in fromTemplate.Children) c.Margin = new Thickness(0, 8, 0, 0);

            var placeholders = new ObservableCollection<PickRow<SheetRow>>(_all.Where(r => r.Sheet.IsPlaceholder && !r.Sheet.MarkedForDelete)
                .Select(r => new PickRow<SheetRow>(r, r.Number + " - " + r.Name)));
            var phList = Widgets.TickList("Placeholders to turn into sheets", placeholders, null, out _, "");
            phList.Height = 220;
            var fromPlaceholders = Widgets.Stack(phList, Ui.Muted("Apply makes each one a sheet, with the template and options above, and deletes the placeholder."));

            int mode = 0;
            var pane = new ContentControl { Content = fromTemplate };
            var seg = Ui.Segments(new[] { "From Sheet Template", "From Placeholder Sheets" }, 0, i => { mode = i; pane.Content = i == 0 ? fromTemplate : Widgets.Stack(Ui.Labelled("Sheet to use as template", templateCombo, 170), options, fromPlaceholders); });
            var w = SmallWindow(620);
            var ok = Ui.Button("Add to the grid", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.T("New sheets"), Ui.Body, "Text", FontWeights.SemiBold), Widgets.Stack(seg, pane), ok);
            if (w.ShowDialog() != true) return;

            int ti = templateNames.IndexOf(templateCombo.SelectedItem as string ?? "");
            var t = ti > 0 ? sheets[ti - 1] : null;
            var copy = read();
            var hit = _titleBlocks.FirstOrDefault(b => b.Key == (block.SelectedItem as string));
            if (hit.Key != null) _titleBlock = hit.Value;
            var taken = new HashSet<string>(_all.Select(r => r.Number), StringComparer.OrdinalIgnoreCase);
            var made = new List<SheetRow>();
            if (mode == 0)
            {
                int n = int.TryParse(count.Text, out var c) ? Math.Max(1, Math.Min(200, c)) : 1;
                var number = t?.Number ?? _all.Where(r => !r.Sheet.IsPlaceholder).Select(r => r.Number).OrderBy(x => x, NaturalComparer.Instance).LastOrDefault() ?? "A-100";
                for (int i = 0; i < n; i++)
                {
                    number = SheetStage.NextFree(number, taken);
                    taken.Add(number);
                    made.Add(Add(StagedSheet.New(number, t?.Name ?? Tr.T("Unnamed"), false, t?.Sheet.Id ?? 0, copy), t?.Number ?? ""));
                }
            }
            else
            {
                foreach (var p in placeholders.Where(p => p.On).Select(p => p.Item))
                {
                    // The placeholder goes away on Apply; its number passes to the new sheet.
                    p.Sheet.MarkedForDelete = true;
                    p.Changed();
                    var s = StagedSheet.New(p.Number, p.Name, false, t?.Sheet.Id ?? 0, copy);
                    s.FromPlaceholder = p.Sheet.Id;
                    foreach (var k in _paramNames) s.Values[k] = p[k];
                    made.Add(Add(s, t?.Number ?? ""));
                }
            }
            foreach (var r in _all) r.On = made.Contains(r);
            Refilter();
            if (made.Count > 0) _sheetGrid?.ScrollIntoView(made[made.Count - 1]);
            Status(Tr.F("{0} new sheets staged. Edit them in the grid, then Apply.", made.Count), Tone.Good);
        }

        /// <summary>What a new sheet copies from its template; read() gives the choices.</summary>
        private FrameworkElement CopyOptionsPanel(out Func<SheetCopyOptions> read)
        {
            var views = Ui.Check("Populate views from template", true);
            var how = Ui.Combo(new[] { Tr.T("Duplicate"), Tr.T("Duplicate with Detailing"), Tr.T("Duplicate as a Dependent") }, Tr.T("Duplicate"), null, 220);
            var legends = Ui.Check("Keep legends", true);
            var schedules = Ui.Check("Keep schedules", true);
            var revisions = Ui.Check("Copy revisions", false);
            var block = Ui.Check("Copy title block parameter values", true);
            views.Checked += (s, e) => how.IsEnabled = true;
            views.Unchecked += (s, e) => how.IsEnabled = false;
            read = () => new SheetCopyOptions
            {
                Views = views.IsChecked != true ? ViewCopy.None : how.SelectedIndex == 1 ? ViewCopy.WithDetailing : how.SelectedIndex == 2 ? ViewCopy.AsDependent : ViewCopy.Duplicate,
                Legends = legends.IsChecked == true,
                Schedules = schedules.IsChecked == true,
                Revisions = revisions.IsChecked == true,
                TitleBlockValues = block.IsChecked == true,
            };
            var row = Widgets.Row(views, how);
            how.Margin = new Thickness(12, 0, 0, 0);
            var g = Widgets.Group("Options", row, legends, schedules, revisions, block);
            return g;
        }

        private void DuplicateTicked()
        {
            var ticked = Ticked;
            if (ticked.Count == 0) { Status("Tick the sheets to duplicate.", Tone.Warn); return; }
            var count = Ui.Field("1", width: 80);
            var options = CopyOptionsPanel(out var read);
            var w = SmallWindow(520);
            var ok = Ui.Button("Duplicate", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var body = Widgets.Stack(Ui.Labelled("Number of copies", count, 150), options);
            foreach (FrameworkElement c in body.Children) c.Margin = new Thickness(0, 8, 0, 0);
            w.Content = SmallBody(w, Ui.Text(Tr.F("Duplicate {0} sheets", ticked.Count), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            int n = int.TryParse(count.Text, out var c2) ? Math.Max(1, Math.Min(50, c2)) : 1;
            var copy = read();
            var made = new List<SheetRow>();
            foreach (var r in ticked)
                foreach (var s in SheetStage.Duplicate(r.Sheet, n, copy, _all.Select(a => a.Sheet)))
                    made.Add(Add(s, r.Sheet.Id > 0 ? r.Number : r.Template));
            foreach (var r in _all) r.On = made.Contains(r);
            Refilter();
            Status(Tr.F("{0} copies staged.", made.Count), Tone.Good);
        }

        private void DeleteTicked()
        {
            var ticked = Ticked;
            if (ticked.Count == 0) { Status("Tick the sheets to delete.", Tone.Warn); return; }
            foreach (var r in ticked)
            {
                if (r.Sheet.Id == 0) { _all.Remove(r); continue; }
                r.Sheet.MarkedForDelete = true;
                r.Changed();
            }
            Refilter();
            Counts();
        }

        private void UndoTicked()
        {
            foreach (var r in Ticked)
            {
                if (r.Sheet.Id == 0) { _all.Remove(r); continue; }
                if (r.Sheet.FromPlaceholder > 0) continue;
                r.Sheet.Revert();
                r.Changed();
            }
            // A placeholder brought back undoes the sheet that was to replace it.
            foreach (var orphan in _all.Where(a => a.Sheet.FromPlaceholder > 0 && !_all.Any(p => p.Sheet.Id == a.Sheet.FromPlaceholder && p.Sheet.MarkedForDelete)).ToList())
                _all.Remove(orphan);
            Refilter();
            Counts();
        }

        private void ClearModifications()
        {
            foreach (var r in Scope.Where(r => r.Sheet.Id > 0))
            {
                foreach (var k in r.Sheet.Values.ChangedKeys().ToList()) r.Sheet.Values[k] = r.Sheet.Values.Original(k);
                r.Changed();
            }
            Status("Names, numbers and values are back to the model's.");
        }

        private void ClearStaging()
        {
            foreach (var r in _all.ToList())
            {
                if (r.Sheet.Id == 0) { _all.Remove(r); continue; }
                r.Sheet.Revert();
                r.Changed();
            }
            Refilter();
            Counts();
            Status("Staging cleared: nothing is waiting for Apply.");
        }

        // ── Rename and build ─────────────────────────────────────────────────

        private void RenameTicked()
        {
            var ticked = Ticked;
            if (ticked.Count == 0) { Status("Tick the sheets to rename.", Tone.Warn); return; }
            int which = 0;
            var field = Ui.Segments(new[] { "Sheet Name", "Sheet Number" }, 0, i => which = i);
            var prefix = Ui.Field("");
            var suffix = Ui.Field("");
            var find = Ui.Field("");
            var with = Ui.Field("");
            var w = SmallWindow(460);
            var ok = Ui.Button("Rename", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var body = Widgets.Stack(field, Ui.Labelled("Prefix", prefix, 100), Ui.Labelled("Suffix", suffix, 100), Ui.Labelled("Find", find, 100), Ui.Labelled("Replace with", with, 100));
            foreach (FrameworkElement c in body.Children) c.Margin = new Thickness(0, 8, 0, 0);
            w.Content = SmallBody(w, Ui.Text(Tr.F("Rename {0} sheets", ticked.Count), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            bool number = which == 1;
            var targets = number ? ticked : ticked.Where(r => !(NamesLocked && r.Sheet.Id > 0)).ToList();
            int n = SheetStage.Rename(targets.Select(r => r.Sheet), number, prefix.Text, suffix.Text, find.Text, with.Text);
            foreach (var r in targets) r.Changed();
            Status(Tr.F("{0} sheets changed.", n), Tone.Good);
        }

        private bool NamesLocked => PlaceholderTab ? _lockPlaceholderNames : _lockNames;

        /// <summary>Build Number or Build Name from parameters, custom text and a counter.</summary>
        private void BuildTicked(bool number)
        {
            var ticked = Ticked;
            if (ticked.Count == 0) { Status(number ? "Tick the sheets to number." : "Tick the sheets to name.", Tone.Warn); return; }
            if (!number && NamesLocked) ticked = ticked.Where(r => r.Sheet.Id == 0).ToList();
            var parts = new ObservableCollection<PartRow>();
            if (number) parts.Add(new PartRow(BuildPart.Counter(1, 1, 3)));
            else parts.Add(new PartRow(BuildPart.Parameter(StagedSheet.NameKey)));
            var separator = Ui.Field("-", width: 80);
            var grid = Ui.Grid(readOnly: false);
            grid.ItemsSource = parts;
            grid.Height = 200;
            grid.Columns.Add(ReadOnly("Part", nameof(PartRow.Kind), 110));
            grid.Columns.Add(Ui.Column("Value", nameof(PartRow.Text), 1, star: true));
            grid.Columns.Add(Ui.Column("Separator", nameof(PartRow.Separator), 90));
            grid.Columns.Add(Ui.Column("Start", nameof(PartRow.Start), 60));
            grid.Columns.Add(Ui.Column("Digits", nameof(PartRow.Digits), 60));
            var preview = Ui.Text("", Ui.Small, "Faint");
            void Show()
            {
                var list = parts.Select(p => p.Part).ToList();
                preview.Text = Tr.T("Preview") + ": " + string.Join("   ", ticked.Take(3).Select((r, i) => SheetStage.Build(r.Sheet, list, separator.Text, i)));
            }
            var paramChoices = new List<string> { StagedSheet.NumberKey, StagedSheet.NameKey };
            paramChoices.AddRange(_paramNames);
            var pick = Ui.Combo(paramChoices, paramChoices[0], null, 200);
            var addParam = Ui.Button("Add parameter", () => { parts.Add(new PartRow(BuildPart.Parameter(pick.SelectedItem as string ?? ""))); Show(); }, Weight.Secondary, Glyphs.Add);
            var addCustom = Ui.Button("Add custom field", () => { parts.Add(new PartRow(BuildPart.Custom("Text"))); Show(); }, Weight.Secondary, Glyphs.Add);
            var addCounter = Ui.Button("Add counter", () => { parts.Add(new PartRow(BuildPart.Counter())); Show(); }, Weight.Secondary, Glyphs.Add);
            var remove = Ui.Button("", () => { if (grid.SelectedItem is PartRow p) { parts.Remove(p); Show(); } }, Weight.Quiet, Glyphs.Bin, "Remove the highlighted part");
            var up = Ui.Button("", () => MovePart(grid, parts, -1, Show), Weight.Quiet, Glyphs.Up, "Move up");
            var down = Ui.Button("", () => MovePart(grid, parts, 1, Show), Weight.Quiet, Glyphs.Down, "Move down");
            grid.CellEditEnding += (s, e) => Dispatcher.BeginInvoke(new Action(Show));
            separator.TextChanged += (s, e) => Show();
            Show();
            var w = SmallWindow(640);
            var ok = Ui.Button(number ? "Build Number" : "Build Name", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var body = Widgets.Stack(Ui.Labelled("Default field separator", separator, 170), Widgets.Row(pick, addParam, addCustom, addCounter, remove, up, down), grid, preview);
            foreach (FrameworkElement c in body.Children) c.Margin = new Thickness(0, 8, 0, 0);
            w.Content = SmallBody(w, Ui.Text(Tr.F(number ? "Build the number of {0} sheets" : "Build the name of {0} sheets", ticked.Count), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            int n = SheetStage.BuildAll(ticked.Select(r => r.Sheet).ToList(), number, parts.Select(p => p.Part).ToList(), separator.Text);
            foreach (var r in ticked) r.Changed();
            Status(Tr.F("{0} sheets changed.", n), Tone.Good);
        }

        private static void MovePart(DataGrid grid, ObservableCollection<PartRow> parts, int delta, Action show)
        {
            if (!(grid.SelectedItem is PartRow p)) return;
            int i = parts.IndexOf(p), j = i + delta;
            if (j < 0 || j >= parts.Count) return;
            parts.Move(i, j);
            grid.SelectedItem = p;
            show();
        }

        /// <summary>One part of a Build rule, as a grid row.</summary>
        private sealed class PartRow : Notify
        {
            public PartRow(BuildPart p) { Part = p; }
            public BuildPart Part { get; }
            public string Kind => Tr.T(Part.Type == BuildPart.Kind.Parameter ? "Parameter" : Part.Type == BuildPart.Kind.Custom ? "Custom field" : "Counter");
            public string Text { get => Part.Type == BuildPart.Kind.Counter ? "" : Part.Text; set { if (Part.Type != BuildPart.Kind.Counter) Part.Text = value ?? ""; } }
            public string Separator { get => Part.Separator ?? ""; set => Part.Separator = string.IsNullOrEmpty(value) ? null : value; }
            public string Start { get => Part.Type == BuildPart.Kind.Counter ? Part.Start.ToString(System.Globalization.CultureInfo.CurrentCulture) : ""; set { if (int.TryParse(value, out var v)) Part.Start = v; } }
            public string Digits { get => Part.Type == BuildPart.Kind.Counter ? Part.Digits.ToString(System.Globalization.CultureInfo.CurrentCulture) : ""; set { if (int.TryParse(value, out var v)) Part.Digits = Math.Max(1, Math.Min(6, v)); } }
        }

        // ── Excel and sets ───────────────────────────────────────────────────

        private void ExportExcel()
        {
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + (PlaceholderTab ? " - placeholder sheets" : " - sheets") + ".xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            var cols = PlaceholderTab ? _placeholderColumns : _columns;
            try
            {
                SheetStage.WriteExcel(dlg.FileName, Scope.Select(r => r.Sheet), cols, PlaceholderTab ? "Placeholder Sheets" : "Sheets");
                Status(Tr.F("Wrote {0} rows to {1}.", Scope.Count(r => !r.Sheet.MarkedForDelete), System.IO.Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private void ImportExcel()
        {
            var dlg = new OpenFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            var problems = new List<string>();
            var staged = _all.Select(r => r.Sheet).ToList();
            int before = staged.Count;
            (int Changed, int Added) result;
            try { result = SheetStage.ReadExcel(dlg.FileName, staged, PlaceholderTab, NamesLocked, problems); }
            catch (Exception ex) { Status(Tr.F("Could not read the file: {0}", ex.Message), Tone.Bad); return; }
            foreach (var s in staged.Skip(before)) Add(s);
            foreach (var r in _all) r.Changed();
            Refilter();
            Status(Tr.F("{0} sheets changed and {1} new from Excel.", result.Changed, result.Added), problems.Count > 0 ? Tone.Warn : Tone.Good);
            if (problems.Count > 0) _model.Report("CamelRoots Sheet Maker", string.Join("\n", problems.Take(60)));
        }

        private void SaveSet()
        {
            var ids = Ticked.Where(r => r.Sheet.Id > 0).Select(r => r.Sheet.Id).ToList();
            if (ids.Count == 0) { Status("Tick sheets already in the model to save them as a set. Apply new sheets first.", Tone.Warn); return; }
            var name = Ask("Name the sheet set", "Sheets " + DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
            if (string.IsNullOrWhiteSpace(name)) return;
            var r = _model.SavePrintSet(name!.Trim(), ids);
            _sets = _model.PrintSets();
            Status(r.Failures.Count == 0 ? Tr.F("Saved {0} sheets as {1}.", ids.Count, name) : r.Failures[0], r.Failures.Count == 0 ? Tone.Good : Tone.Bad);
        }
    }
}
