using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CamelRoots.Core.Ids;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>
    /// IDS Checker: open a buildingSMART IDS file and check the model against it before
    /// exporting to IFC. Elements are read as the IFC exporter writes them, each specification
    /// shows pass or fail, and the failing elements can be listed, selected and reported.
    /// </summary>
    internal sealed partial class IdsCheckerWindow : ToolWindow
    {
        internal sealed class SpecRow
        {
            public SpecRow(IdsSpecResult r)
            {
                Result = r;
                Dot = Skin.Of(r.Problem != null || r.Failures.Count > 0 ? "KindReadOnly" : r.Applicable == 0 ? "Faint" : "KindInstance");
            }
            public IdsSpecResult Result { get; }
            public Brush Dot { get; }
            public string Name => Result.Spec.Name.Length > 0 ? Result.Spec.Name : Tr.T("(no name)");
            public string AppliesTo => string.Join(", ", Result.Spec.Applicability.Select(f => f.Describe()));
            public string Checked => Result.Applicable.ToString("N0", CultureInfo.CurrentCulture);
            public string Failed => Result.Failures.Count.ToString("N0", CultureInfo.CurrentCulture);
            public string Status => Tr.T(Result.Status);
        }

        internal sealed class FailRow
        {
            public FailRow(IdsFailure f) { Failure = f; }
            public IdsFailure Failure { get; }
            public string Element => Failure.Element.Label;
            public string Entity => Failure.Element.Entity;
            public string Id => Failure.Element.Id.ToString(CultureInfo.InvariantCulture);
            public string Reason => Failure.Reason;
        }

        private readonly IModel _model;
        private readonly ObservableCollection<SpecRow> _specs = new ObservableCollection<SpecRow>();
        private readonly ObservableCollection<FailRow> _failures = new ObservableCollection<FailRow>();
        private readonly TextBlock _specCount = Ui.Text("", Ui.Caption, "Muted");
        private readonly TextBlock _failCount = Ui.Text("", Ui.Caption, "Muted");
        private readonly TextBlock _file = Ui.Text("", Ui.Body, "Text", FontWeights.SemiBold, wrap: true);
        private readonly TextBlock _fileInfo = Ui.Text("", Ui.Small, "Muted", wrap: true);
        private readonly TextBlock _summary = Ui.Text("", Ui.Body, "Text", wrap: true);
        private DataGrid? _specGrid;
        private IdsDocument? _doc;
        private string _path = "";
        private Scope _scope = Scope.WholeModel;
        private List<IdsSpecResult> _results = new List<IdsSpecResult>();
        private int _elements;

        public IdsCheckerWindow(IModel model, IntPtr owner)
            : base("IDS Checker", "Check the model against an IDS file before exporting to IFC", "Fam.Model", Glyphs.IdsChecker, owner, 1180, 700)
        {
            _model = model;
            _summary.LineHeight = 22;
            SetBody(Build());
            AddAction(Ui.Button("Save report…", SaveReport, glyph: Glyphs.Save, tip: "Save the results as an Excel workbook"));
            AddAction(Ui.Button("Select failing", SelectFailing, glyph: Glyphs.Find, tip: "Select the failing elements of the highlighted specification in Revit"));
            AddAction(Ui.Button("Check model", Check, Weight.Primary, Glyphs.Tick, "Read the elements in scope and check every specification"));
            ShowFile();
            Status("Open an IDS file, then Check model.");
        }

        private UIElement Build()
        {
            var specs = Ui.Grid();
            specs.Columns.Add(Widgets.DotColumn());
            var name = Ui.Column("Specification", "Name", 1, star: true);
            name.MinWidth = 140;
            specs.Columns.Add(name);
            var applies = Ui.Column("Applies to", "AppliesTo", 1, star: true);
            applies.MinWidth = 120;
            specs.Columns.Add(applies);
            specs.Columns.Add(Ui.Column("Checked", "Checked", 80));
            specs.Columns.Add(Ui.Column("Failed", "Failed", 70));
            specs.Columns.Add(Ui.Column("Result", "Status", 110));
            specs.ItemsSource = _specs;
            specs.SelectionMode = DataGridSelectionMode.Single;
            specs.SelectionChanged += (s, e) => ShowFailures();
            _specGrid = specs;

            var fails = Ui.Grid();
            var el = Ui.Column("Element", "Element", 1, star: true);
            el.MinWidth = 140;
            fails.Columns.Add(el);
            fails.Columns.Add(Ui.Column("IFC class", "Entity", 160));
            fails.Columns.Add(Ui.Column("Id", "Id", 80));
            var why = Ui.Column("Why it fails", "Reason", 2, star: true);
            why.MinWidth = 160;
            fails.Columns.Add(why);
            fails.ItemsSource = _failures;

            // Specifications above, the highlighted one's failures below; the gap between them drags.
            var data = new Grid();
            data.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 120 });
            data.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
            data.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 120 });
            var top = Widgets.Fill(specs, ToolWindow.ListHeader("Specifications", _specCount));
            var bottom = Widgets.Fill(fails, ToolWindow.ListHeader("Failing elements", _failCount));
            var split = new GridSplitter { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeNS };
            Grid.SetRow(top, 0);
            Grid.SetRow(split, 1);
            Grid.SetRow(bottom, 2);
            data.Children.Add(top);
            data.Children.Add(split);
            data.Children.Add(bottom);

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("IDS file"));
            o.Children.Add(_file);
            o.Children.Add(_fileInfo);
            var open = Ui.Button("Open IDS…", Open, glyph: Glyphs.Open, tip: "Open a buildingSMART .ids file");
            open.HorizontalAlignment = HorizontalAlignment.Left;
            open.Margin = new Thickness(0, 8, 0, 0);
            o.Children.Add(open);

            o.Children.Add(Ui.Eyebrow("Check elements in"));
            o.Children.Add(Ui.Segments(new[] { "Whole model", "Active view", "Current selection" }, (int)_scope, i => _scope = (Scope)i));

            o.Children.Add(Ui.Eyebrow("Result"));
            o.Children.Add(_summary);

            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("How elements are read"));
            o.Children.Add(Ui.Muted("As the IFC exporter writes them. The IFC class comes from IfcExportAs, or else from the category. " +
                "Properties come from parameters named like Pset_DoorCommon.FireRating, from the common properties the exporter fills " +
                "(FireRating, IsExternal…) and from every parameter under its Revit group. Lengths, areas and volumes are in metres, as IDS expects."));
            return ToolWindow.DataWithOptions(data, o);
        }

        private void Open()
        {
            var dlg = new OpenFileDialog { Filter = Tr.T("Information Delivery Specification") + " (*.ids;*.xml)|*.ids;*.xml" };
            if (dlg.ShowDialog(this) != true) return;
            try { Load(IdsReader.ReadFile(dlg.FileName), dlg.FileName); }
            catch (Exception ex) { Status(Tr.F("Could not read the IDS file: {0}", ex.Message), Tone.Bad); }
        }

        internal void Load(IdsDocument doc, string path)
        {
            _doc = doc;
            _path = path;
            _results = new List<IdsSpecResult>();
            _specs.Clear();
            foreach (var s in doc.Specifications) _specs.Add(new SpecRow(new IdsSpecResult(s)));
            _failures.Clear();
            ShowFile();
            Status(doc.Specifications.Count == 0 ? Tr.T("The file has no specifications.") : Tr.F("{0} specifications loaded. Check model to run them.", doc.Specifications.Count),
                doc.Specifications.Count == 0 ? Tone.Warn : Tone.Neutral);
        }

        private void ShowFile()
        {
            _file.Text = _doc == null ? Tr.T("No file open") : (_doc.Title.Length > 0 ? _doc.Title : Path.GetFileName(_path));
            var info = new List<string>();
            if (_doc != null)
            {
                info.Add(Path.GetFileName(_path));
                if (_doc.Author.Length > 0) info.Add(_doc.Author);
                if (_doc.Version.Length > 0) info.Add(Tr.F("Version {0}", _doc.Version));
                info.Add(Tr.F("{0} specifications", _doc.Specifications.Count));
            }
            _fileInfo.Text = string.Join(" · ", info);
            _specCount.Text = _doc == null ? "" : _results.Count == 0 ? _doc.Specifications.Count.ToString(CultureInfo.CurrentCulture)
                : Tr.F("{0} of {1} pass", _results.Count(r => r.Ok && r.Applicable > 0), _results.Count);
            if (_results.Count == 0) { _summary.Text = Tr.T("Not checked yet."); return; }
            int pass = _results.Count(r => r.Ok && r.Applicable > 0), fail = _results.Count(r => !r.Ok), none = _results.Count(r => r.Ok && r.Applicable == 0);
            int failing = _results.SelectMany(r => r.Failures).Select(f => f.Element.Id).Distinct().Count();
            _summary.Text = Tr.F("{0} specifications pass", pass) + "\n" + Tr.F("{0} fail", fail) + "\n" + Tr.F("{0} apply to nothing", none) + "\n" +
                            Tr.F("{0} of {1} elements fail at least once", failing.ToString("N0", CultureInfo.CurrentCulture), _elements.ToString("N0", CultureInfo.CurrentCulture));
        }

        private void Check()
        {
            if (_doc == null) { Status("Open an IDS file first.", Tone.Warn); return; }
            if (_scope == Scope.Selection && _model.Selection.Count == 0) { Status("Select the elements in Revit before opening the tool.", Tone.Warn); return; }
            Status("Reading the model…");
            var elements = _model.IdsElements(_scope, Progress);
            _elements = elements.Count;
            Run(elements);
        }

        internal void Run(IReadOnlyList<IdsElement> elements)
        {
            _elements = elements.Count;
            _results = IdsChecker.Check(_doc!, elements);
            _specs.Clear();
            foreach (var r in _results) _specs.Add(new SpecRow(r));
            ShowFile();
            int fail = _results.Count(r => !r.Ok);
            Status(fail == 0 ? Tr.F("Every specification passes on {0} elements.", _elements) : Tr.F("{0} of {1} specifications fail. Highlight one to see its elements.", fail, _results.Count),
                fail == 0 ? Tone.Good : Tone.Warn);
            // Show the first failing specification straight away.
            var first = _specs.FirstOrDefault(s => !s.Result.Ok) ?? _specs.FirstOrDefault();
            if (_specGrid != null && first != null) _specGrid.SelectedItem = first;
            ShowFailures();
        }

        private SpecRow? Highlighted => _specGrid?.SelectedItem as SpecRow;

        private void ShowFailures()
        {
            _failures.Clear();
            var row = Highlighted;
            if (row == null) { _failCount.Text = ""; return; }
            foreach (var f in row.Result.Failures) _failures.Add(new FailRow(f));
            _failCount.Text = row.Result.Problem != null ? row.Result.Problem
                : row.Result.Applicable == 0 ? Tr.T("no element applies")
                : Tr.F("{0} of {1} checked", row.Result.Failures.Count, row.Result.Applicable);
        }

        private void SelectFailing()
        {
            var row = Highlighted;
            var ids = (row == null ? _results.SelectMany(r => r.Failures) : row.Result.Failures).Select(f => f.Element.Id).Distinct().ToList();
            if (ids.Count == 0) { Status("No failing elements to select.", Tone.Warn); return; }
            _model.Select(ids);
            Close();
        }

        private void SaveReport()
        {
            if (_doc == null || _results.Count == 0) { Status("Check the model first.", Tone.Warn); return; }
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + " - IDS check.xlsx", OverwritePrompt = true };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                using var fs = new FileStream(dlg.FileName, FileMode.Create, FileAccess.Write, FileShare.None);
                IdsReport.Write(fs, _doc, _model.Title, _results);
            }
            catch (IOException ex) { Status(Tr.F("Could not write the file. Is it open in Excel? {0}", ex.Message), Tone.Bad); return; }
            Status(Tr.F("Saved {0}.", Path.GetFileName(dlg.FileName)), Tone.Good);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch (Exception) { }
        }
    }
}
