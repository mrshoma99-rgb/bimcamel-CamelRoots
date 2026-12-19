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

        public TableImportWindow(IModel model, IntPtr owner)
            : base("Table Import", "Excel tables as Revit drafting views", "Fam.Views", Glyphs.TableImport, owner, 1080, 680)
        {
            _model = model;
            _textTypes = model.TextTypes();
            if (_textTypes.Count > 0) PickType(_textTypes[0].Value);
            SetBody(Build());
            AddAction(Ui.Button("Create drafting view", Create, Weight.Primary, Glyphs.Add));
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

            o.Children.Add(Ui.Eyebrow("Drafting view"));
            _viewName = Ui.Field("Imported Table");
            o.Children.Add(Ui.Labelled("Name", _viewName, 80));
            o.Children.Add(Ui.Labelled("Text type", Ui.Combo(_textTypes.Select(t => t.Key), _textTypes.FirstOrDefault().Key, v => { PickType(_textTypes.FirstOrDefault(t => t.Key == v).Value); Refresh(); }), 80));
            o.Children.Add(Ui.Muted("Columns are sized to the longest text in each, for the text type's size. Empty trailing columns are dropped. The table is drawn at paper size, so it prints the same on any sheet."));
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
            Status(_rows.Count == 0 ? (_source == 0 ? "Choose an Excel file." : "Paste cells from Excel.") : string.Format(System.Globalization.CultureInfo.CurrentCulture, "The table will be {0:0} x {1:0} mm on paper.", layout.Width, layout.Height));
        }

        private void Create()
        {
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
