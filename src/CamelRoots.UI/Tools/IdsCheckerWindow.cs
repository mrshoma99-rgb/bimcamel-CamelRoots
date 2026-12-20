using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Ids;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>
    /// IDS Checker: open a buildingSMART IDS file, map the properties it asks for to Revit
    /// parameters (or create them), pre-validate the model against it and export IFC with the
    /// mapping. Two tabs: Pre-validation and Map Properties. Elements are read the way the IFC
    /// exporter writes them, so the check predicts the check of the exported file.
    /// </summary>
    internal sealed partial class IdsCheckerWindow : ToolWindow
    {
        private readonly IModel _model;
        private IdsDocument? _doc;
        private IdsMapping _mapping = new IdsMapping();
        private string _path = "";
        private Scope _scope = Scope.ActiveView;
        private int _setup;
        private List<IdsSpecResult> _results = new List<IdsSpecResult>();
        private DateTime? _checked;
        private int _elements;
        private Dictionary<string, List<string>>? _ifcCategories;
        private List<string>? _parameters;

        // The header row (scope, IDS file, IFC setup) shows on both tabs; each tab has its own
        // copy of the controls, and these keep the copies in step.
        private readonly List<TextBox> _fileBoxes = new List<TextBox>();
        private readonly List<ComboBox> _setupBoxes = new List<ComboBox>();
        private readonly List<Action> _scopeSync = new List<Action>();

        public IdsCheckerWindow(IModel model, IntPtr owner)
            : base("IDS Checker", "Check the model against an IDS file, map its properties, export IFC", "Fam.Model", Glyphs.IdsChecker, owner, 1180, 700)
        {
            _model = model;
            AddTab("Pre-validation", BuildValidation);
            AddTab("Map Properties", BuildMapping);
            AddAction(Ui.Button("Save report…", SaveReport, glyph: Glyphs.Save, tip: "Save the pre-validation results as an Excel workbook"));
            AddAction(Ui.Button("Export IFC", ExportIfc, Weight.Primary, Glyphs.BatchExport, "Export IFC with the setup and the property mapping"));
            Status("Select an IDS file, review the mapping, then Run Pre-validation.");
        }

        // ── Header row ──

        private UIElement Header()
        {
            var scope = Ui.Segments(new[] { "Whole Model", "Active View" }, _scope == Scope.WholeModel ? 0 : 1, i =>
            {
                var next = i == 0 ? Scope.WholeModel : Scope.ActiveView;
                if (next == _scope) return;
                _scope = next;
                foreach (var a in _scopeSync) a();
            });
            // Keep the other tab's copy in step without re-raising.
            _scopeSync.Add(() =>
            {
                if (scope is Panel p && p.Children.Count == 2 && p.Children[_scope == Scope.WholeModel ? 0 : 1] is RadioButton rb) rb.IsChecked = true;
            });

            var file = Ui.Field(_path, "Select an IDS file (.ids)");
            file.IsReadOnly = true;
            file.MinWidth = 100;
            file.ToolTip = Tr.T("The IDS file being checked");
            _fileBoxes.Add(file);
            var browse = Ui.Button("…", Open, tip: "Select an IDS file");
            browse.Margin = new Thickness(4, 0, 0, 0);
            var fileRow = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(browse, Dock.Right);
            fileRow.Children.Add(browse);
            fileRow.Children.Add(file);

            var setup = Ui.Combo(IfcSettings.Versions, IfcSettings.Versions[_setup], v =>
            {
                int i = Array.IndexOf(IfcSettings.Versions, v);
                if (i < 0 || i == _setup) return;
                _setup = i;
                foreach (var c in _setupBoxes) if (!Equals(c.SelectedItem, v)) c.SelectedItem = v;
            }, 170);
            setup.ToolTip = Tr.T("The IFC export setup used as the base of the export");
            _setupBoxes.Add(setup);

            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var fileLabel = Ui.Label("IDS file");
            var setupLabel = Ui.Label("IFC export setup");
            foreach (var (el, col) in new (FrameworkElement, int)[] { ((FrameworkElement)scope, 0), (fileLabel, 1), (fileRow, 2), (setupLabel, 3), (setup, 4) })
            {
                el.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(el, col);
                g.Children.Add(el);
            }
            fileLabel.Margin = new Thickness(8, 0, 8, 0);
            setupLabel.Margin = new Thickness(10, 0, 8, 0);
            setupLabel.TextTrimming = TextTrimming.CharacterEllipsis;
            setupLabel.MaxWidth = 170;
            return g;
        }

        private void Open()
        {
            var dlg = new OpenFileDialog { Filter = Tr.T("Information Delivery Specification") + " (*.ids;*.xml)|*.ids;*.xml" };
            if (dlg.ShowDialog(this) != true) return;
            try { Load(IdsReader.ReadFile(dlg.FileName), dlg.FileName); }
            catch (Exception ex) { Status(Tr.F("This file is not a valid IDS file: {0}", ex.Message), Tone.Bad); }
        }

        /// <summary>Show a loaded IDS: its specifications on Pre-validation, its properties on Map Properties.</summary>
        internal void Load(IdsDocument doc, string path)
        {
            var keep = _mapping.Save();
            _doc = doc;
            _path = path;
            _results = new List<IdsSpecResult>();
            _checked = null;
            _mapping = IdsMapping.From(doc);
            _mapping.Load(keep);
            if (_pendingMapping != null) { _mapping.Load(_pendingMapping); _pendingMapping = null; }
            FillCategories();
            foreach (var f in _fileBoxes) { f.Text = path; f.ToolTip = path; }
            RebuildMapping();
            RebuildValidation();
            Status(doc.Specifications.Count == 0 ? Tr.T("The file has no specifications.")
                : Tr.F("{0} specifications and {1} properties to map. Review Map Properties, then Run Pre-validation.", doc.Specifications.Count, _mapping.Rows.Count),
                doc.Specifications.Count == 0 ? Tone.Warn : Tone.Neutral);
        }

        private Dictionary<string, List<string>> IfcCategories() => _ifcCategories ??= _model.IfcCategories();

        /// <summary>The Revit categories the exporter writes as the spec's IFC class.</summary>
        private string CategoriesFor(string entityUpper)
        {
            if (entityUpper.Length == 0) return "";
            return IfcCategories().TryGetValue(entityUpper.ToUpperInvariant(), out var cats) ? string.Join(", ", cats) : Tr.T("(none)");
        }

        private static string EntityOf(IdsSpecification s)
        {
            var f = s.Applicability.FirstOrDefault(x => x.Kind == FacetKind.Entity);
            return f?.Name?.Simple?.ToUpperInvariant() ?? (f?.Name?.Enumeration.FirstOrDefault()?.ToUpperInvariant() ?? "");
        }

        private void FillCategories()
        {
            if (_doc == null) return;
            foreach (var r in _mapping.Rows)
                r.Categories = r.Spec >= 0 && r.Spec < _doc.Specifications.Count ? CategoriesFor(EntityOf(_doc.Specifications[r.Spec])) : "";
        }

        // ── Profiles: the IDS file, scope, setup and the mapping ──

        private string? _pendingMapping;

        protected override void SaveProfile(IDictionary<string, string> values)
        {
            values["ids"] = _path;
            values["scope"] = _scope == Scope.WholeModel ? "model" : "view";
            values["setup"] = _setup.ToString(CultureInfo.InvariantCulture);
            values["mapping"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(_mapping.Save()));
        }

        protected override void LoadProfile(IReadOnlyDictionary<string, string> values)
        {
            if (values.TryGetValue("scope", out var sc)) { _scope = sc == "model" ? Scope.WholeModel : Scope.ActiveView; foreach (var a in _scopeSync) a(); }
            if (values.TryGetValue("setup", out var st) && int.TryParse(st, out var i) && i >= 0 && i < IfcSettings.Versions.Length)
            {
                _setup = i;
                foreach (var c in _setupBoxes) c.SelectedItem = IfcSettings.Versions[i];
            }
            string? mapping = null;
            if (values.TryGetValue("mapping", out var m) && m.Length > 0)
                try { mapping = Encoding.UTF8.GetString(Convert.FromBase64String(m)); } catch (FormatException) { }
            if (values.TryGetValue("ids", out var p) && p.Length > 0 && File.Exists(p))
            {
                _pendingMapping = mapping;
                try { Load(IdsReader.ReadFile(p), p); } catch (Exception) { _pendingMapping = null; }
            }
            else if (mapping != null) { _mapping.Load(mapping); RebuildMapping(); }
        }

        // ── Export ──

        private void ExportIfc()
        {
            if (_doc == null) { Status("Select an IDS file first.", Tone.Warn); return; }
            if (_results.Any(r => r.Problem != null))
                Status("Some specifications need elements the scope doesn't have. The export goes ahead, but it won't meet them.", Tone.Warn);
            var dlg = new SaveFileDialog { Filter = "IFC (*.ifc)|*.ifc", FileName = _model.Title + ".ifc", OverwritePrompt = true };
            if (dlg.ShowDialog(this) != true) return;
            var psets = Path.Combine(Path.GetTempPath(), "CamelRoots IDS property sets.txt");
            try { File.WriteAllText(psets, IdsPsetFile.Write(_mapping)); }
            catch (IOException ex) { Status(Tr.F("Could not write the property set file: {0}", ex.Message), Tone.Bad); return; }
            var settings = new IfcSettings { Version = _setup, VisibleOnly = _scope == Scope.ActiveView, CommonPsets = true };
            Status("Exporting IFC…");
            var r = _model.ExportIdsIfc(settings, _scope == Scope.ActiveView, psets, dlg.FileName);
            if (r.Failures.Count > 0) { Status(Tr.F("The export failed: {0}", r.Failures[0]), Tone.Bad); return; }
            Status(Tr.F("Exported {0} with {1} mapped properties.", Path.GetFileName(dlg.FileName), _mapping.Count(MapState.Mapped)), Tone.Good);
        }

        private void SaveReport()
        {
            if (_doc == null || _results.Count == 0) { Status("Run Pre-validation first.", Tone.Warn); return; }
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
