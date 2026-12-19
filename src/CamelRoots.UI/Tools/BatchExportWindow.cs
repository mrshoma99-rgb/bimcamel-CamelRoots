using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;
using CheckBox = System.Windows.Controls.CheckBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Batch Export: sheets and views to PDF, DWG, IFC, images and NWC in one run, each file
    /// named from a pattern. PDF can be one file per sheet or one combined set.
    /// </summary>
    internal sealed partial class BatchExportWindow : ToolWindow
    {
        private static readonly (ExportFormat Format, string Label, string Note)[] Formats =
        {
            (ExportFormat.Pdf, "PDF", "Revit 2022 and later"),
            (ExportFormat.Dwg, "DWG", "with an export setup"),
            (ExportFormat.Dwf, "DWF", ""),
            (ExportFormat.Dgn, "DGN", ""),
            (ExportFormat.Image, "Images (PNG)", ""),
            (ExportFormat.Ifc, "IFC", "3D views only"),
            (ExportFormat.Nwc, "Navisworks (NWC)", "3D views"),
        };

        private readonly IModel _model;
        private readonly ViewList _list;
        private ComboBox? _printSet;
        private const string ByHand = "None: tick by hand";
        private readonly ExportJob _job = new ExportJob { Formats = ExportFormat.Pdf };
        private string _pattern = "{number} - {name}";
        private readonly TextBlock _example = Ui.Text("", Ui.Small, "Muted", wrap: true);
        private TextBox? _folderField;

        public BatchExportWindow(IModel model, IntPtr owner)
            : base("Batch Export", "Sheets and views to PDF, DWG, DWF, DGN, IFC, images and NWC", "Fam.Views", Glyphs.BatchExport, owner, 1160, 720)
        {
            _model = model;
            _job.Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CamelRoots Export");
            if ((model.Available & ExportFormat.Pdf) == 0) _job.Formats = ExportFormat.Dwg;
            _list = new ViewList(v => v.CanPrint && !v.IsTemplate, Changed, sheetsFirst: true);
            _list.Load(model.Views());
            SetBody(Build());
            _list.Tick(v => v.IsSheet);
            AddAction(Ui.Button("Export", Export, Weight.Primary, Glyphs.BatchExport));
            Changed();
        }

        private List<ExportSetup> _setups = ExportSetups.Load(ExportSetups.DefaultPath);
        private ComboBox? _setupPick;
        private TokenBuilder? _patternField;
        private TextBox? _combinedField;
        private readonly List<(ExportFormat Format, CheckBox Box)> _formatBoxes = new List<(ExportFormat, CheckBox)>();
        private CheckBox? _combineBox;
        private ComboBox? _dwgPick;

        private UIElement SetupRow()
        {
            _setupPick = Ui.Combo(new[] { "Current settings" }.Concat(_setups.Select(x => x.Name)), "Current settings", v =>
            {
                var hit = _setups.FirstOrDefault(x => x.Name == v);
                if (hit != null) Use(hit);
            });
            System.Windows.Automation.AutomationProperties.SetName(_setupPick, "Setup");
            var save = Ui.Button("Save…", SaveSetup, Weight.Quiet, tip: "Save these settings under a name, to use again on any project");
            save.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(save, Dock.Right);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            row.Children.Add(save);
            row.Children.Add(_setupPick);
            return row;
        }

        private void Use(ExportSetup s)
        {
            foreach (var (f, box) in _formatBoxes) box.IsChecked = box.IsEnabled && (s.Formats & (int)f) != 0;
            if (s.Folder.Length > 0 && _folderField != null) _folderField.Text = s.Folder;
            if (_patternField != null) _patternField.SetPattern(s.Pattern);
            if (_combineBox != null) _combineBox.IsChecked = s.CombinePdf;
            if (_combinedField != null && s.CombinedName.Length > 0) _combinedField.Text = s.CombinedName;
            if (_dwgPick != null && s.DwgSetup.Length > 0) _dwgPick.SelectedItem = s.DwgSetup;
            _job.ImagePixels = s.ImagePixels;
            Status(Tr.F("Using the setup '{0}'.", s.Name));
        }

        private void SaveSetup()
        {
            var name = Ask("Name this export setup", (_setupPick?.SelectedItem as string) is string cur && cur != "Current settings" ? cur : "Issue set");
            if (string.IsNullOrWhiteSpace(name)) return;
            var s = new ExportSetup { Name = name!.Trim(), Formats = (int)_job.Formats, Folder = _job.Folder, Pattern = _pattern, CombinePdf = _job.CombinePdf, CombinedName = _job.CombinedName, DwgSetup = _job.DwgSetup, ImagePixels = _job.ImagePixels };
            try { _setups = ExportSetups.Save(ExportSetups.DefaultPath, s); }
            catch (Exception ex) { Status(Tr.F("Could not save the setup: {0}", ex.Message), Tone.Bad); return; }
            if (_setupPick != null)
            {
                _setupPick.ItemsSource = new[] { "Current settings" }.Concat(_setups.Select(x => x.Name)).ToList();
                _setupPick.SelectedItem = s.Name;
            }
            Status(Tr.F("Saved the setup '{0}'.", s.Name), Tone.Good);
        }

        /// <summary>A one-line question in a small window of the same design.</summary>
        private string? Ask(string question, string value)
        {
            var field = Ui.Field(value);
            var w = new Window { Title = "Batch Export", Owner = this, Width = 380, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false };
            Skin.Apply(w);
            w.SetResourceReference(BackgroundProperty, "Bg");
            var ok = Ui.Button("Save", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var cancel = Ui.Button("Cancel", () => w.DialogResult = false);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var buttons = Widgets.Row(cancel, ok);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 12, 0, 0);
            w.Content = new Border { Padding = new Thickness(16), Child = Widgets.Stack(Ui.Text(question, Ui.Body, "Text", FontWeights.SemiBold), field, buttons) };
            field.Margin = new Thickness(0, 8, 0, 0);
            w.Loaded += (s, e) => { field.Focus(); field.SelectAll(); };
            return w.ShowDialog() == true ? field.Text : null;
        }

        private UIElement Build()
        {
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Setup"));
            o.Children.Add(SetupRow());
            var sets = _model.PrintSets();
            if (sets.Count > 0)
            {
                // Revit's own View/Sheet Sets: picking one ticks exactly its sheets and views.
                o.Children.Add(Ui.Divider());
                o.Children.Add(Ui.Eyebrow("Print set"));
                var names = new List<string> { ByHand };
                names.AddRange(sets.Select(x => x.Key));
                _printSet = Ui.Combo(names, ByHand, v =>
                {
                    var hit = sets.FirstOrDefault(x => x.Key == v);
                    if (hit.Key == null) return;
                    var ids = new HashSet<long>(hit.Value);
                    _list.Tick(view => ids.Contains(view.Id));
                    int missing = ids.Count - _list.Ticked.Count;
                    Status(Tr.F("{0}: {1} sheets and views ticked.", v, _list.Ticked.Count) + (missing > 0 ? " " + Tr.F("{0} in the set can't be printed and were left out.", missing) : ""));
                });
                System.Windows.Automation.AutomationProperties.SetName(_printSet, "Print set");
                o.Children.Add(_printSet);
                o.Children.Add(Ui.Muted("Picking a set ticks its sheets and views. Tick more or fewer by hand afterwards if you need to."));
            }
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Formats"));
            var available = _model.Available;
            foreach (var (f, label, note) in Formats)
            {
                var on = (available & f) != 0;
                var c = Ui.Check(label + (note.Length > 0 ? "  ·  " + note : ""), (_job.Formats & f) != 0, v => { if (v) _job.Formats |= f; else _job.Formats &= ~f; Changed(); },
                    on ? null : "Not available in this Revit");
                c.IsEnabled = on;
                _formatBoxes.Add((f, c));
                o.Children.Add(c);
            }
            o.Children.Add(Ui.Divider());

            o.Children.Add(Ui.Eyebrow("Folder"));
            _folderField = Ui.Field(_job.Folder);
            _folderField.TextChanged += (s, e) => { _job.Folder = _folderField.Text.Trim(); };
            System.Windows.Automation.AutomationProperties.SetName(_folderField, "Folder");
            var browse = Ui.Button("", Browse, glyph: Glyphs.Folder, tip: "Choose the folder");
            browse.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(browse, Dock.Right);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(browse);
            row.Children.Add(_folderField);
            o.Children.Add(row);

            o.Children.Add(Ui.Eyebrow("File names"));
            var first = _list.All.FirstOrDefault(r => r.View.IsSheet)?.View;
            var firstValues = first == null ? new Dictionary<string, string>() : _model.ParameterValues(first.Id);
            var tokens = new List<(string, string)> { ("number", "Sheet number"), ("name", "Name"), ("kind", "Kind"), ("date", "Date"), ("project", "Project") };
            foreach (var k in firstValues.Keys.OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase))
                if (!tokens.Any(t => string.Equals(t.Item1, k, StringComparison.OrdinalIgnoreCase))) tokens.Add((k, k));
            var pattern = new TokenBuilder(_pattern, tokens, "File name");
            _patternField = pattern;
            pattern.Sample = p => first == null ? p : FileNameFor(first, p);
            pattern.Changed += p => { _pattern = p; Changed(); };
            o.Children.Add(pattern);
            o.Children.Add(_example);
            o.Children.Add(Ui.Divider());

            o.Children.Add(Ui.Eyebrow("PDF"));
            var combined = Ui.Field(_model.Title + " - Set");
            combined.TextChanged += (s, e) => _job.CombinedName = combined.Text.Trim();
            _job.CombinedName = combined.Text;
            combined.IsEnabled = false;
            _combinedField = combined;
            _combineBox = Ui.Check("Combine into one file", false, v => { _job.CombinePdf = v; combined.IsEnabled = v; Changed(); });
            o.Children.Add(_combineBox);
            o.Children.Add(Ui.Labelled("Set name", combined, 80));
            o.Children.Add(Ui.Muted("Each sheet prints on the paper its title block needs, shown in the Paper column."));

            o.Children.Add(Ui.Eyebrow("DWG export setup"));
            var setups = _model.DwgSetups();
            _job.DwgSetup = setups.FirstOrDefault() ?? "";
            _dwgPick = Ui.Combo(setups, _job.DwgSetup, v => _job.DwgSetup = v);
            o.Children.Add(_dwgPick);

            o.Children.Add(Ui.Eyebrow("Image size"));
            o.Children.Add(Ui.Segments(new[] { "2000 px", "3000 px", "5000 px" }, 1, i => _job.ImagePixels = new[] { 2000, 3000, 5000 }[i]));

            return ToolWindow.DataWithOptions(_list.Build("Sheets and views", showUnplaced: false, showTemplate: false, showPaper: true), o);
        }

        private void Browse()
        {
            // A save dialog doubles as a folder picker on every runtime the add-in loads in.
            var dlg = new SaveFileDialog { FileName = "Export here", Filter = "Folder|*.", Title = "Choose the export folder", CheckPathExists = true, OverwritePrompt = false };
            if (Directory.Exists(_job.Folder)) dlg.InitialDirectory = _job.Folder;
            if (dlg.ShowDialog(this) != true) return;
            var folder = Path.GetDirectoryName(dlg.FileName) ?? "";
            if (_folderField != null) _folderField.Text = folder;
        }

        private readonly Dictionary<long, Dictionary<string, string>> _values = new Dictionary<long, Dictionary<string, string>>();

        internal string FileFor(ViewItem v) => FileNameFor(v, _pattern);

        private string FileNameFor(ViewItem v, string pattern)
        {
            var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["number"] = v.IsSheet ? v.Sheet : "",
                ["name"] = v.Name,
                ["kind"] = v.Kind,
                ["date"] = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["project"] = _model.Title,
            };
            // Parameter tokens ({Current Revision}) are read only when the pattern uses one.
            if (pattern.IndexOf('{') >= 0 && Uses(pattern, tokens))
            {
                if (!_values.TryGetValue(v.Id, out var own)) _values[v.Id] = own = _model.ParameterValues(v.Id);
                foreach (var kv in own) if (!tokens.ContainsKey(kv.Key)) tokens[kv.Key] = kv.Value;
            }
            return NamePattern.FileName(NamePattern.Format(pattern, tokens).Trim(' ', '-'));
        }

        private static bool Uses(string pattern, Dictionary<string, string> builtIn)
        {
            for (int i = pattern.IndexOf('{'); i >= 0; i = pattern.IndexOf('{', i + 1))
            {
                int end = pattern.IndexOf('}', i + 1);
                if (end < 0) break;
                var key = pattern.Substring(i + 1, end - i - 1);
                if (key.Length > 0 && key.Trim('n').Length > 0 && !builtIn.ContainsKey(key)) return true;
            }
            return false;
        }

        private void Changed()
        {
            var ticked = _list.Ticked;
            var first = ticked.FirstOrDefault();
            _example.Text = first == null ? "" : Tr.F("For example: {0}", FileFor(first) + Extension());
            int files = Count(ticked);
            Status(ticked.Count == 0 ? "Tick the sheets and views to export." : _job.Formats == ExportFormat.None ? "Tick at least one format." : files == 1 ? Tr.F("1 file from {0} sheets and views.", ticked.Count) : Tr.F("{0} files from {1} sheets and views.", files, ticked.Count));
        }

        private string Extension()
        {
            foreach (var (f, _, _) in Formats)
                if ((_job.Formats & f) != 0) return f switch { ExportFormat.Pdf => ".pdf", ExportFormat.Dwg => ".dwg", ExportFormat.Dwf => ".dwf", ExportFormat.Dgn => ".dgn", ExportFormat.Image => ".png", ExportFormat.Ifc => ".ifc", _ => ".nwc" };
            return "";
        }

        private int Count(List<ViewItem> ticked)
        {
            int n = 0;
            if ((_job.Formats & ExportFormat.Pdf) != 0) n += _job.CombinePdf ? (ticked.Count > 0 ? 1 : 0) : ticked.Count;
            if ((_job.Formats & ExportFormat.Dwg) != 0) n += ticked.Count(v => v.Kind != "Schedule");
            if ((_job.Formats & ExportFormat.Dwf) != 0) n += ticked.Count(v => v.Kind != "Schedule");
            if ((_job.Formats & ExportFormat.Dgn) != 0) n += ticked.Count(v => v.Kind != "Schedule");
            if ((_job.Formats & ExportFormat.Image) != 0) n += ticked.Count;
            if ((_job.Formats & ExportFormat.Ifc) != 0) n += ticked.Count(v => v.Kind.StartsWith("3D", StringComparison.Ordinal));
            if ((_job.Formats & ExportFormat.Nwc) != 0) n += ticked.Count(v => v.Kind.StartsWith("3D", StringComparison.Ordinal));
            return n;
        }

        private void Export()
        {
            var ticked = _list.Ticked;
            if (ticked.Count == 0 || _job.Formats == ExportFormat.None) { Changed(); return; }
            if (_job.Folder.Length == 0) { Status("Choose the export folder.", Tone.Warn); return; }
            try { Directory.CreateDirectory(_job.Folder); }
            catch (Exception ex) { Status(Tr.F("Cannot use that folder: {0}", ex.Message), Tone.Bad); return; }

            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _job.Items = ticked.Select(v => new KeyValuePair<long, string>(v.Id, NamePattern.Unique(FileFor(v), taken))).ToList();
            var r = _model.Export(_job, (f, name) => { Progress(f); Status(Tr.F("Exporting {0}…", name)); });
            Progress(-1);
            if (r.Failures.Count == 0) Status(Tr.F("Exported {0} files to {1}.", r.Written, _job.Folder), Tone.Good);
            else
            {
                Status(Tr.F("Exported {0} files; {1} failed.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Batch Export", string.Join("\n", r.Failures.Take(40)));
            }
        }
    }
}
