using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Tables;
using CamelRoots.Core.Xlsx;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Table Import: an Excel sheet (or pasted cells) becomes a drafting view holding the table
    /// as text and lines, sized to its content, ready to place on a sheet. No linked image, no
    /// lost formatting when the file moves.
    /// </summary>
    internal sealed partial class TableImportWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly DataGrid _grid = RowsGrid.Make();
        private readonly TextBlock _count = Ui.Text("", Ui.Small, "Faint");
        private List<XlsxSheetData> _book = new List<XlsxSheetData>();
        private List<string?[]> _rows = new List<string?[]>();
        private ComboBox? _sheetPick;
        private TextBox? _fileField, _viewName, _paste;
        private FrameworkElement? _filePanel, _pastePanel;
        private int _source;
        private long _textType = -1;
        private double _textHeight = 2.5;
        private const int Scale = 1;
        private readonly List<KeyValuePair<string, long>> _textTypes;
        private readonly List<KeyScheduleInfo> _keySchedules;
        private KeyScheduleInfo? _key;
        private KeyFillPlan _plan = new KeyFillPlan();
        private bool _intoKey;
        private FrameworkElement? _draftPanel, _keyPanel;
        private Button? _go;
        private readonly TextBlock _keyNote = Ui.Text("", Ui.Small, "Muted", wrap: true);

        public TableImportWindow(IModel model, IntPtr owner)
            : base("Table Import", "Excel tables as Revit drafting views", "Fam.Views", Glyphs.TableImport, owner, 1080, 680)
        {
            _model = model;
            _textTypes = model.TextTypes();
            _keySchedules = model.KeySchedules();
            _key = _keySchedules.FirstOrDefault();
            if (_textTypes.Count > 0) PickType(_textTypes[0].Value);
            SetBody(Build());
            _go = AddAction(Ui.Button("Create drafting view", Create, Weight.Primary, Glyphs.Add));
            Refresh();
        }

        private UIElement Build()
        {
            var data = Widgets.Fill(_grid, ToolWindow.ListHeader("Table", _count));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("From"));
            o.Children.Add(Ui.Segments(new[] { "An Excel file", "Pasted cells" }, 0, i =>
            {
                _source = i;
                if (_filePanel != null) _filePanel.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (_pastePanel != null) _pastePanel.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed;
                Refresh();
            }));

            _fileField = Ui.Field("", "No file chosen");
            _fileField.IsReadOnly = true;
            var browse = Ui.Button("", Browse, glyph: Glyphs.Folder, tip: "Choose an .xlsx file");
            browse.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(browse, Dock.Right);
            var fileRow = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            fileRow.Children.Add(browse);
            fileRow.Children.Add(_fileField);
            _sheetPick = Ui.Combo(Array.Empty<string>(), null, v => Refresh());
            _filePanel = Widgets.Stack(fileRow, Ui.Labelled("Sheet", _sheetPick, 80));

            _paste = Ui.Field();
            _paste.AcceptsReturn = true;
            _paste.AcceptsTab = true;
            _paste.Height = 160;
            _paste.TextWrapping = TextWrapping.NoWrap;
            _paste.VerticalContentAlignment = VerticalAlignment.Top;
            _paste.FontFamily = new System.Windows.Media.FontFamily("Consolas");
            _paste.TextChanged += (s, e) => Refresh();
            System.Windows.Automation.AutomationProperties.SetName(_paste, "Cells");
            _pastePanel = Widgets.Stack(Ui.Muted("Copy the cells in Excel and paste them here."), _paste);
            _pastePanel.Visibility = Visibility.Collapsed;
            ((FrameworkElement)_pastePanel).Margin = new Thickness(0, 8, 0, 0);
            o.Children.Add(_filePanel);
            o.Children.Add(_pastePanel);
            o.Children.Add(Ui.Divider());

            o.Children.Add(Ui.Eyebrow("Into"));
            o.Children.Add(Ui.Segments(new[] { "A drafting view", "A key schedule" }, 0, i =>
            {
                _intoKey = i == 1;
                if (_draftPanel != null) _draftPanel.Visibility = _intoKey ? Visibility.Collapsed : Visibility.Visible;
                if (_keyPanel != null) _keyPanel.Visibility = _intoKey ? Visibility.Visible : Visibility.Collapsed;
                if (_go != null) Ui.SetCaption(_go, _intoKey ? "Fill key schedule" : "Create drafting view");
                Refresh();
            }));

            _viewName = Ui.Field("Imported Table");
            var draft = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            draft.Children.Add(Ui.Labelled("Name", _viewName, 80));
            draft.Children.Add(Ui.Labelled("Text type", Ui.Combo(_textTypes.Select(t => t.Key), _textTypes.FirstOrDefault().Key, v => { PickType(_textTypes.FirstOrDefault(t => t.Key == v).Value); Refresh(); }), 80));
            draft.Children.Add(Ui.Muted("Columns are sized to the longest text in each, for the text type's size. Empty trailing columns are dropped. The table is drawn at paper size, so it prints the same on any sheet."));
            _draftPanel = draft;
            o.Children.Add(draft);

            var key = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
            if (_keySchedules.Count == 0) key.Children.Add(Ui.Banner("The project has no key schedules. Make one in Revit (View > Schedules, Schedule Key) first.", Tone.Info));
            else
            {
                key.Children.Add(Ui.Labelled("Schedule", Ui.Combo(_keySchedules.Select(k => k.Name), _key?.Name, v => { _key = _keySchedules.FirstOrDefault(k => k.Name == v); Refresh(); }), 80));
                key.Children.Add(Ui.Muted("The first row names the fields. The column headed like the key (Key Name), or else the first column, picks the row: a key the schedule has is updated, a new key adds a row."));
                _keyNote.Margin = new Thickness(0, 8, 0, 0);
                key.Children.Add(_keyNote);
            }
            _keyPanel = key;
            o.Children.Add(key);
            return ToolWindow.DataWithOptions(data, o);
        }

        private void PickType(long id)
        {
            _textType = id;
            var size = _model.TextSize(id);
            _textHeight = size > 0 ? size : 2.5;
        }

        private void Browse()
        {
            var dlg = new OpenFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            Load(dlg.FileName);
        }

        internal void Load(string path)
        {
            try { _book = XlsxReader.ReadAllFile(path); }
            catch (Exception ex) { Status(Tr.F("Could not read the workbook: {0}", ex.Message), Tone.Bad); return; }
            if (_fileField != null) _fileField.Text = path;
            if (_viewName != null) _viewName.Text = Path.GetFileNameWithoutExtension(path);
            if (_sheetPick != null)
            {
                _sheetPick.ItemsSource = _book.Select(b => b.Name).ToList();
                _sheetPick.SelectedIndex = _book.Count > 0 ? 0 : -1;
            }
            Refresh();
        }

        internal void LoadRows(string name, List<string?[]> rows)
        {
            _book = new List<XlsxSheetData> { new XlsxSheetData(name, rows) };
            if (_fileField != null) _fileField.Text = name + ".xlsx";
            if (_viewName != null) _viewName.Text = name;
            if (_sheetPick != null) { _sheetPick.ItemsSource = new List<string> { name }; _sheetPick.SelectedIndex = 0; }
            Refresh();
        }

        private void Refresh()
        {
            if (_source == 0)
            {
                var name = _sheetPick?.SelectedItem as string;
                _rows = _book.FirstOrDefault(b => b.Name == name)?.Rows ?? new List<string?[]>();
            }
            else
                _rows = (_paste?.Text ?? "").Replace("\r\n", "\n").Split('\n').Where(l => l.Length > 0).Select(l => l.Split('\t').Select(c => (string?)c).ToArray()).ToList();

            RowsGrid.Fill(_grid, _rows, false);
            var layout = TableLayout.Compute(_rows, _textHeight);
            _count.Text = Tr.F("{0} rows · {1} columns", _rows.Count, layout.ColumnWidths.Count);
            if (_intoKey) { PlanKeys(); return; }
            Status(_rows.Count == 0 ? (_source == 0 ? "Choose an Excel file." : "Paste cells from Excel.") : Tr.F("The table will be {0} x {1} mm on paper.", layout.Width.ToString("0", System.Globalization.CultureInfo.CurrentCulture), layout.Height.ToString("0", System.Globalization.CultureInfo.CurrentCulture)));
        }

        private void PlanKeys()
        {
            if (_key == null) { Status("The project has no key schedules.", Tone.Warn); return; }
            _plan = KeyFill.Plan(_rows, _key.KeyField, _key.Fields, _key.Keys);
            var notes = new List<string>();
            if (_plan.Matched.Count > 1) notes.Add(Tr.F("Columns written: {0}.", string.Join(", ", _plan.Matched.Skip(1))));
            if (_plan.Unknown.Count > 0) notes.Add(Tr.F("Not in the schedule, left out: {0}.", string.Join(", ", _plan.Unknown)));
            foreach (var bad in _plan.Rows.Where(r => r.Problem != null).Take(5)) notes.Add(Tr.F("Row {0}: {1}", bad.Line, Tr.T(bad.Problem!)));
            _keyNote.Text = string.Join("\n", notes);
            if (_rows.Count == 0) { Status(_source == 0 ? "Choose an Excel file." : "Paste cells from Excel."); return; }
            Status(Tr.F("{0} new rows and {1} updated in {2}.", _plan.New, _plan.Updated, _key.Name) + (_plan.Skipped > 0 ? " " + Tr.F("{0} rows skipped.", _plan.Skipped) : ""),
                _plan.Skipped > 0 || _plan.Matched.Count < 2 ? Tone.Warn : Tone.Neutral);
        }

        private void FillKeys()
        {
            if (_key == null || _plan.New + _plan.Updated == 0) { Status("Nothing to fill.", Tone.Warn); return; }
            if (_plan.Matched.Count < 2 && _plan.New == 0) { Status("No column matches a field of the schedule.", Tone.Warn); return; }
            var r = _model.FillKeySchedule(_key.Id, _plan.Rows, f => Progress(f));
            Progress(-1);
            _key.Keys.AddRange(_plan.Rows.Where(x => x.Problem == null && x.IsNew).Select(x => x.Key));
            if (r.Failures.Count == 0) Status(Tr.F("Filled {0}: {1} new rows, {2} values written.", _key.Name, _plan.New, r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Filled {0} with {1} problems.", _key.Name, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Table Import", string.Join("\n", r.Failures.Take(40)));
            }
            PlanKeys();
        }

        private void Create()
        {
            if (_intoKey) { FillKeys(); return; }
            if (_rows.Count == 0) { Refresh(); return; }
            var name = (_viewName?.Text ?? "").Trim();
            if (name.Length == 0) { Status("Name the drafting view.", Tone.Warn); return; }
            var layout = TableLayout.Compute(_rows, _textHeight);
            try
            {
                var made = _model.CreateTable(name, layout, _textType, Scale);
                Status(Tr.F("Created drafting view '{0}'.", made), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not create the table: {0}", ex.Message), Tone.Bad); }
        }
    }
}
