using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Gltf;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>
    /// glTF Export: pick the active view or the selection, tick categories and families, and write a
    /// .gltf or .glb that opens in web viewers, game engines and the Windows 3D viewer.
    /// </summary>
    internal sealed class GltfExportWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly CheckTreeView _tree = new CheckTreeView();
        private readonly CheckBox _links;
        private readonly Button _export;
        private Scope _scope = Scope.ActiveView;
        private string _search = "";
        private readonly GltfConfig _config = GltfConfig.Load();

        public GltfExportWindow(IModel model, IntPtr owner)
            : base("glTF Export", "The active view or the selection as a glTF or GLB model", "Fam.Model", Glyphs.Gltf, owner, 760, 680)
        {
            _model = model;
            MinWidth = 640;
            var scope = Ui.Segments(new[] { "Active View", "Current Selection" }, 0, i => { _scope = i == 0 ? Scope.ActiveView : Scope.Selection; Reload(); });
            System.Windows.Automation.AutomationProperties.SetName(scope, "Scope");
            var search = Ui.Search(t => { _search = t; _tree.UseFilter(Filter()); Counts(); }, "Search categories and families");
            var head = Widgets.Toolbar(search, Ui.Eyebrow("Elements"), scope);
            _tree.Changed += Counts;
            SetBody(Widgets.Fill(Ui.Card(_tree, new Thickness(4)), head));

            _links = Ui.Check("Include linked files", _config.Links, v => _config.Links = v, "Loaded Revit links in the view are exported too, each as its own group.");
            AddFooterOption(_links);
            AddAction(Ui.Button("Configuration", () => ConfigWindow().ShowDialog(), glyph: Glyphs.Sliders, tip: "Grouping, format, normals and the default folder"));
            _export = Ui.Button("Export", Export, Weight.Primary, Glyphs.Gltf, "Write the ticked elements to a glTF or GLB file");
            AddAction(_export);
            Reload();
        }

        private CheckTreeFilter Filter() => new CheckTreeFilter { Search = _search };

        private void Reload()
        {
            var roots = _model.GltfTree(_scope);
            foreach (var r in roots) r.SetChecked(true);
            _tree.Show(roots, Filter());
            Counts();
        }

        private void Counts()
        {
            int cats = 0, elements = 0;
            foreach (var r in _tree.Roots)
            {
                bool any = false;
                foreach (var l in r.Leaves())
                    if (l.Checked == true && _tree.Filter.Shows(l)) { any = true; elements += Count(l); }
                if (any) cats++;
            }
            _export.IsEnabled = elements > 0;
            Status(Tr.F("Selected {0} elements of {1} categories", elements, cats));
        }

        private static int Count(CheckNode leaf) => int.TryParse(leaf.Detail, out var n) ? n : 1;

        private void Export()
        {
            var families = _tree.Ticked();
            if (families.Count == 0) return;
            var dlg = new SaveFileDialog
            {
                Filter = _config.Binary ? "GLB (*.glb)|*.glb|glTF (*.gltf)|*.gltf" : "glTF (*.gltf)|*.gltf|GLB (*.glb)|*.glb",
                FileName = "Model" + (_config.Binary ? ".glb" : ".gltf"),
                OverwritePrompt = true,
            };
            if (Directory.Exists(_config.Folder)) dlg.InitialDirectory = _config.Folder;
            if (dlg.ShowDialog(this) != true) return;
            _config.Folder = Path.GetDirectoryName(dlg.FileName) ?? "";
            _config.Save();
            Progress(0);
            var r = _model.ExportGltf(families, _scope, _links.IsChecked == true, _config.Options(), dlg.FileName, Progress);
            Progress(-1);
            if (r.Failures.Count > 0) Status(Tr.F("Wrote {0} elements; {1} were skipped: {2}", r.Written, r.Failures.Count, r.Failures[0]), Tone.Warn);
            else Status(Tr.F("Wrote {0} elements to {1}.", r.Written, Path.GetFileName(dlg.FileName)), Tone.Good);
        }

        /// <summary>The configuration: grouping, format, 2D elements, normals and their precision, folder.</summary>
        internal Window ConfigWindow()
        {
            var w = SmallWindow(440);
            var group = Ui.Segments(new[] { "Elements", "Materials" }, _config.ByMaterial ? 1 : 0, i => _config.ByMaterial = i == 1);
            var format = Ui.Segments(new[] { "glTF (text and .bin)", "GLB (one binary file)" }, _config.Binary ? 1 : 0, i => _config.Binary = i == 1);
            var precision = Ui.Combo(new[] { "Low (8-bit)", "Medium (16-bit)", "High (full)" }, null, null, 160);
            precision.SelectedIndex = _config.Precision;
            precision.SelectionChanged += (s, e) => _config.Precision = Math.Max(0, precision.SelectedIndex);
            precision.IsEnabled = _config.Normals;
            var normals = Ui.Check("Export normals", _config.Normals, v => { _config.Normals = v; precision.IsEnabled = v; }, "Smooth shading in viewers; makes the file larger.");
            var folder = Ui.Field(_config.Folder, "Default export folder");
            var browse = Ui.Button("", () => { var f = PickFolder("Default export folder", folder.Text); if (f != null) folder.Text = f; }, glyph: Glyphs.Folder, tip: "Choose the folder");
            var folderRow = new DockPanel();
            DockPanel.SetDock(browse, Dock.Right);
            browse.Margin = new Thickness(6, 0, 0, 0);
            folderRow.Children.Add(browse);
            folderRow.Children.Add(folder);
            var body = Widgets.Stack(
                Ui.Labelled("Group meshes by", group, 130),
                Ui.Labelled("Format", format, 130),
                normals,
                Ui.Labelled("Normal precision", precision, 130),
                Ui.Labelled("Export folder", folderRow, 130),
                Ui.Muted("Model elements are exported as triangles; 2D elements are left out. Draco compression is not offered: GLB with quantised normals keeps files small and opens everywhere."));
            foreach (FrameworkElement c in body.Children) c.Margin = new Thickness(0, 4, 0, 6);
            var ok = Ui.Button("Save", () => { _config.Folder = folder.Text.Trim(); _config.Save(); w.DialogResult = true; Reload(); }, Weight.Primary, Glyphs.Tick);
            w.Title = Tr.T("Configuration");
            w.Content = SmallBody(w, Ui.Text(Tr.T("glTF configuration"), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            return w;
        }

        internal void DemoUntick(params string[] labels)
        {
            foreach (var r in _tree.Roots) if (labels.Contains(r.Label)) r.SetChecked(false);
            _tree.Refresh();
            Counts();
        }
    }

    /// <summary>The glTF settings, kept next to the user settings between sessions.</summary>
    internal sealed class GltfConfig
    {
        public bool ByMaterial, Binary = true, Normals = true, Links;
        public int Precision = 1;
        public string Folder = "";

        private static string FilePath => Path.Combine(Path.GetDirectoryName(Core.Text.UserSettings.DefaultPath) ?? "", "gltf.ini");

        public GltfOptions Options() => new GltfOptions
        {
            Grouping = ByMaterial ? GltfGrouping.ByMaterial : GltfGrouping.ByElement,
            Binary = Binary,
            Normals = Normals,
            NormalPrecision = Precision,
        };

        public static GltfConfig Load()
        {
            var c = new GltfConfig();
            try
            {
                if (!File.Exists(FilePath)) return c;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    bool b = v == "1";
                    switch (k)
                    {
                        case "byMaterial": c.ByMaterial = b; break;
                        case "binary": c.Binary = b; break;
                        case "normals": c.Normals = b; break;
                        case "links": c.Links = b; break;
                        case "precision": if (int.TryParse(v, out var p)) c.Precision = Math.Max(0, Math.Min(2, p)); break;
                        case "folder": c.Folder = v; break;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return c;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? ".");
                string B(bool b) => b ? "1" : "0";
                File.WriteAllLines(FilePath, new[]
                {
                    "byMaterial=" + B(ByMaterial), "binary=" + B(Binary), "normals=" + B(Normals),
                    "links=" + B(Links), "precision=" + Precision, "folder=" + Folder,
                });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
