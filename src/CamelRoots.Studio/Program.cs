using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;
using CamelRoots.Tools;
using CamelRoots.UI;

using Condition = CamelRoots.Core.Filtering.Condition;

namespace CamelRoots.Studio
{
    internal static class Program
    {
        /// <summary>Every screen the Studio can open, by id, in the order a launcher or a shoot lists them.</summary>
        private static readonly (string Id, string Caption, Func<Window> Open)[] Screens =
        {
            ("data-link", "Data Link: model categories", DataLink),
            ("data-link-annotation", "Data Link: annotation categories", DataLinkAnnotation),
            ("data-link-edit", "Data Link: edit in Revit", DataLinkEdit),
            ("data-link-review", "Data Link: review before writing", DataLinkReview),
            ("smart-filter", "Smart Filter: filter", SmartFilter),
            ("smart-filter-rules", "Smart Filter: rules and sets", SmartFilterRules),
            ("smart-filter-contains", "Smart Filter: contains", SmartFilterContains),
            ("smart-filter-visualize", "Smart Filter: visualize", SmartFilterVisualize),
            ("smart-filter-selections", "Smart Filter: selections", SmartFilterSelections),
            ("smart-filter-rule-filters", "Smart Filter: rule filters", SmartFilterRuleFilters),
            ("smart-filter-levels", "Smart Filter: levels", SmartFilterLevels),
            ("renumber", "Renumber", Renumber),
            ("renumber-rule", "Renumber: numbering rule", RenumberRule),
            ("rename", "Rename", Rename),
            ("sheet-maker", "Sheet Maker: sheet list", () => SheetMakerAt(0)),
            ("sheet-maker-views", "Sheet Maker: view list", () => SheetMakerAt(1)),
            ("sheet-maker-revisions", "Sheet Maker: revision list", () => SheetMakerAt(2)),
            ("sheet-maker-placeholders", "Sheet Maker: placeholder sheets", () => SheetMakerAt(3)),
            ("data-link-schedules", "Data Link: schedules", DataLinkSchedules),
            ("data-link-elements", "Data Link: elements by family type", DataLinkElements),
            ("data-link-spatial", "Data Link: rooms", DataLinkSpatial),
            ("bulk-edit", "Bulk Edit", BulkEdit),
            ("bulk-edit-where", "Bulk Edit: only where conditions match", BulkEditWhere),
            ("data-link-linked", "Data Link: reading a linked model", DataLinkLinked),
            ("parameter-manager", "Parameter Manager: staged parameters", ParamsProject),
            ("parameter-manager-add", "Parameter Manager: categories", ParamsAdd),
            ("parameter-manager-create", "Parameter Manager: shared editor", ParamsCreate),
            ("view-maker", "View Maker: plans per level", ViewMaker),
            ("view-manager", "View Manager: views", () => ViewManagerAt(0)),
            ("view-manager-templates", "View Manager: view templates", () => ViewManagerAt(1)),
            ("view-manager-transfer", "View Manager: template transfer", () => ViewManagerAt(2)),
            ("view-manager-range", "View Manager: view range", () => ViewManagerAt(3)),
            ("hide-across-views", "Hide Across Views: elements", () => HideAcross(false)),
            ("hide-across-views-category", "Hide Across Views: categories", () => HideAcross(true)),
            ("align-views", "Align Views", AlignViews),
            ("batch-export", "Batch Export", BatchExport),
            ("batch-export-print-set", "Batch Export: from a print set", BatchExportPrintSet),
            ("batch-export-format", "Batch Export: PDF settings", () => BatchExportAt(1, null)),
            ("batch-export-dwg", "Batch Export: DWG settings", () => BatchExportAt(1, CamelRoots.Core.Export.ExportKind.Dwg)),
            ("batch-export-ifc", "Batch Export: IFC settings", () => BatchExportAt(1, CamelRoots.Core.Export.ExportKind.Ifc)),
            ("batch-export-nwc", "Batch Export: NWC settings", () => BatchExportAt(1, CamelRoots.Core.Export.ExportKind.Nwc)),
            ("batch-export-img", "Batch Export: image settings", () => BatchExportAt(1, CamelRoots.Core.Export.ExportKind.Img)),
            ("batch-export-create", "Batch Export: the queue", () => BatchExportAt(2, null)),
            ("table-import", "Table Import", TableImport),
            ("points", "Points: export coordinates", PointsExport),
            ("point-cloud-manager", "Point Cloud Manager", () => CloudPane(false)),
            ("point-cloud-manager-filtered", "Point Cloud Manager: levels and a boundary", () => CloudPane(true)),
            ("cloud-levels", "Select Between Levels", () => new CloudLevelsWindow(NoSelection(), IntPtr.Zero)),
            ("cloud-export", "Point Cloud Export", CloudExport),
            ("dxf-family", "Import DXF File", DxfFamily),
            ("points-place", "Points: place points", PointsPlace),
            ("point-clouds", "Points: point clouds", PointClouds),
            ("family-editor", "Family Editor: export to library", FamilyEditorExport),
            ("family-editor-import", "Family Editor: import from library", FamilyEditorImport),
            ("family-editor-edit", "Family Editor: edit names", FamilyEditorEdit),
            ("family-editor-worksets", "Family Editor: worksets", FamilyEditorWorksets),
            ("family-editor-health", "Family Editor: health check", FamilyEditorHealth),
            ("family-editor-values", "Family Editor: parameter values", FamilyEditorValues),
            ("family-editor-rename", "Family Editor: rename parameters", FamilyEditorRename),
            ("project-standards", "Project Standards", ProjectStandards),
            ("project-standards-modify", "Project Standards: modify names", ProjectStandardsModify),
            ("table-import-sync", "Table Import: a file changed", () => TableImportDemo(true)),
            ("table-import-settings", "Table Import: settings", () => TableImportSettings(0)),
            ("table-import-lines", "Table Import: line styles", () => TableImportSettings(1)),
            ("table-import-texts", "Table Import: text styles", () => TableImportSettings(2)),
            ("model-audit", "Model Audit: unused families", ModelAudit),
            ("model-audit-warnings", "Model Audit: warnings", ModelAuditWarnings),
            ("ids-checker", "IDS Checker: pre-validation results", IdsChecker),
            ("ids-checker-details", "IDS Checker: specification details", IdsCheckerWalls),
            ("ids-checker-open", "IDS Checker: file loaded", IdsCheckerOpen),
            ("ids-checker-map", "IDS Checker: map properties", IdsCheckerMap),
            ("ids-checker-create", "IDS Checker: create parameters", IdsCheckerCreate),
            ("it-data-link", "In Italian: Data Link", () => Italian(DataLink)),
            ("it-bulk-edit-where", "In Italian: Bulk Edit", () => Italian(BulkEditWhere)),
            ("it-sheet-maker-revisions", "In Italian: Sheet Maker", () => Italian(() => SheetMakerAt(2))),
            ("view-maker-scope", "View Maker: dependents by scope box", ViewMakerScope),
            ("view-maker-rooms", "View Maker: views per room", ViewMakerRooms),
            ("section-box", "Section Box", SectionBox),
            ("model-purge", "Model Purge", () => new ModelPurgeWindow(NoSelection(), IntPtr.Zero)),
            ("model-purge-open", "Model Purge: groups open", PurgeOpen),
            ("model-purge-confirm", "Model Purge: type DELETE", PurgeConfirm),
            ("revision-cleanup", "Revision Cleanup", RevisionCleanup),
            ("cad-layers", "CAD Layers: manage layers", () => new CadLayersWindow(NoSelection(), IntPtr.Zero)),
            ("cad-tracing", "CAD Layers: tracing", CadTracing),
            ("parameter-join", "Parameter Join", () => new ParameterJoinWindow(NoSelection(), IntPtr.Zero, JoinDemo())),
            ("parameter-join-settings", "Parameter Join: link settings", JoinSettings),
            ("parameter-fill", "Parameter Fill: select", ParameterFillSelect),
            ("parameter-fill-map", "Parameter Fill: map", ParameterFillMap),
            ("gltf-export", "glTF Export", () => new GltfExportWindow(NoSelection(), IntPtr.Zero)),
            ("gltf-config", "glTF Export: configuration", GltfConfig),
            ("measure", "Measure 3D: two points", () => Measure(Core.Data.RefPoint.InternalOrigin)),
            ("measure-survey", "Measure 3D: from the survey point", () => Measure(Core.Data.RefPoint.SurveyPoint)),
            ("family-previews", "Family Previews: appearance", FamilyPreviews),
            ("family-previews-general", "Family Previews: general", () => { var w = new FamilyPreviewsWindow(NoSelection(), IntPtr.Zero); w.DemoTab(1); return w; }),
            ("family-previews-batch", "Family Previews: batch", FamilyPreviewsBatch),
            ("style-merge", "Style Merge: line styles", () => StyleMerge(Core.Styles.StyleKind.LineStyles)),
            ("style-merge-text", "Style Merge: text styles", () => StyleMerge(Core.Styles.StyleKind.TextStyles)),
            ("style-merge-families", "Style Merge: families", () => StyleMerge(Core.Styles.StyleKind.Families)),
            ("about", "About", () => AboutDialog.Create(IntPtr.Zero)),
            ("settings", "Settings", () => new SettingsWindow("2027", IntPtr.Zero)),
        };

        /// <summary>Open a screen as it looks when Revit is in its dark theme.</summary>
        private static Window Dark(Func<Window> open)
        {
            var before = CamelRoots.UI.ToolWindow.HostIsDark;
            CamelRoots.UI.ToolWindow.HostIsDark = () => true;
            try { return open(); }
            finally { CamelRoots.UI.ToolWindow.HostIsDark = before; }
        }

        private static Window Italian(Func<Window> open)
        {
            CamelRoots.UI.ToolWindow.LanguageOverride = "it";
            try { return open(); }
            finally { CamelRoots.UI.ToolWindow.LanguageOverride = null; }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // The Studio never touches the user's own profiles or window places.
            CamelRoots.UI.ToolWindow.ProfileFolder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CamelRoots-Studio-profiles");
            CamelRoots.UI.ToolWindow.RememberPlace = false;
            if (args.Length >= 2 && args[0] == "shoot")
            {
                var only = args.Length >= 3 && args[2] != "all" ? new HashSet<string>(args[2].Split(',').Select(s => s.Trim())) : null;
                return Shoot(args[1], only);
            }
            Launcher();
            return 0;
        }

        // ── Sample screens ──

        private static SampleModel NoSelection()
        {
            var m = new SampleModel();
            m.SelectionIds.Clear();
            return m;
        }

        private static DataLinkWindow DataLinkOpen()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.Demo(new[] { "Doors", "Windows" },
                   new[] { "Mark", "Comments", "Type Mark", "Fire Rating", "Width", "Height", "Head Height", "Frame Material", "Workset" },
                   new[] { "Finish", "Cost" });
            return w;
        }

        private static Window DataLink() => DataLinkOpen();

        private static Window DataLinkAnnotation()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.DemoAnnotation(new[] { "Room Tags", "Text Notes" });
            return w;
        }

        private static Window DataLinkEdit()
        {
            var tables = DataLinkOpen().DemoTables();
            return new TableEditor(tables, null!);
        }

        private static Window DataLinkReview()
        {
            var model = NoSelection();
            var tables = DataLinkOpen().DemoTables();
            var edited = tables.Select(t => Edit(t)).ToList();
            var current = edited.Select(model.CurrentFor).ToList();
            var set = TableDiff.Compute(current, edited);
            return ChangeReview.Demo(set, new[] { "Sheet 'Notes' has no Element Id column and was skipped." });
        }

        /// <summary>The kind of edits a user makes in Excel: marks, a type value, a typo, a read-only cell.</summary>
        private static ParamTable Edit(ParamTable t)
        {
            var copy = new ParamTable(t.Name);
            copy.Columns.AddRange(t.Columns);
            int mark = t.IndexOfKey("i:bip:-1001203"), fire = t.IndexOfKey("t:bip:-1001103"), head = t.IndexOfKey("i:bip:-1001125"), work = t.IndexOfKey("i:bip:-1002068");
            long fireType = t.Rows.Count > 0 ? t.Rows[0].TypeId : -1;
            for (int r = 0; r < t.Rows.Count; r++)
            {
                var src = t.Rows[r];
                var values = new string?[t.Columns.Count];
                for (int c = 0; c < values.Length; c++) values[c] = src[c];
                if (mark >= 0 && r < 12) values[mark] = (t.Name == "Doors" ? "D-" : "W-") + (101 + r);
                if (fire >= 0 && src.TypeId == fireType) values[fire] = "FD90";
                if (head >= 0 && r == 5) values[head] = "2l00";
                if (work >= 0 && r == 2) values[work] = "Architecture";
                copy.Rows.Add(new ParamRow(src.ElementId, src.TypeId, values, r + 2));
            }
            return copy;
        }

        private static SmartFilterWindow NewSmartFilter() => new SmartFilterWindow(NoSelection(), IntPtr.Zero);
        private static Window SmartFilter() { var w = NewSmartFilter(); w.DemoFilter(); return w; }
        private static Window SmartFilterRules()
        {
            var w = NewSmartFilter();
            w.DemoRules(new[] { new Condition("Fire Rating", Op.BeginsWith, "FD"), new Condition("Frame Material", Op.Equals, "Timber") });
            return w;
        }
        private static Window SmartFilterContains() { var w = NewSmartFilter(); w.DemoContains(); return w; }
        private static Window SmartFilterVisualize() { var w = NewSmartFilter(); w.DemoVisualize(); return w; }
        private static Window SmartFilterSelections() { var w = NewSmartFilter(); w.DemoSelections(); return w; }
        private static Window SmartFilterRuleFilters() { var w = NewSmartFilter(); w.DemoRuleFilters(); return w; }
        private static Window SmartFilterLevels() { var w = NewSmartFilter(); w.DemoLevels(); return w; }

        private static Window Renumber()
        {
            var s = RenumberState.Current;
            s.Scope = Scope.WholeModel;
            s.Categories = new HashSet<string> { "Doors" };
            s.Families = new HashSet<string> { "Single-Flush", "Single-Flush Vision" };
            s.Types = new HashSet<string>(new[] { "Single-Flush: 0864 x 2032mm", "Single-Flush: 0915 x 2134mm", "Single-Flush Vision: 0915 x 2134mm" });
            s.Format.Prefix = "D-";
            s.Format.Digits = 3;
            s.PerLevel = true;
            s.PreviewColours = true;
            s.Mode = RenumberMode.Auto;
            return new RenumberWindow(new SampleModel(), IntPtr.Zero);
        }

        private static Window RenumberRule()
        {
            var s = RenumberState.Current;
            s.Rules = new List<CamelRoots.Core.Numbering.NumberRule>
            {
                new CamelRoots.Core.Numbering.NumberRule
                {
                    Parts =
                    {
                        new CamelRoots.Core.Numbering.RulePart { Kind = CamelRoots.Core.Numbering.RulePartKind.Parameter, Text = "Level" },
                        new CamelRoots.Core.Numbering.RulePart { Kind = CamelRoots.Core.Numbering.RulePartKind.Custom, Text = "D" },
                        new CamelRoots.Core.Numbering.RulePart { Kind = CamelRoots.Core.Numbering.RulePartKind.Counter },
                    },
                    CounterDigits = 2,
                    ResetOn = { "Level" },
                },
            };
            s.UseRule = true;
            s.RuleIndex = 0;
            var w = (RenumberWindow)Renumber();
            return w;
        }

        private static Window Rename()
        {
            var w = new RenameWindow(new SampleModel(), IntPtr.Zero);
            w.DemoTickAll();
            Set(w, "Find", "-");
            Set(w, "Replace", " ");
            Set(w, "Prefix", "BC_");
            return w;
        }

        private static Window SheetMakerAt(int tab)
        {
            var w = new SheetMakerWindow(new SampleModel(), IntPtr.Zero);
            w.DemoStage(tab);
            return w;
        }

        private static Window BatchExportPrintSet()
        {
            var w = (BatchExportWindow)BatchExport();
            Set(w, "Print set", "Stage 4 issue");
            return w;
        }

        private static Window DataLinkSchedules()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.DemoSchedules(new[] { "Door Schedule", "Room Schedule" });
            return w;
        }

        private static Window DataLinkElements()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.DemoElements(new[] { "Doors" }, 3, new[] { "Mark", "Comments", "Type Mark", "Fire Rating" });
            return w;
        }

        private static Window DataLinkSpatial()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.DemoSpatial(6, new[] { "Number", "Name", "Area", "Department" });
            return w;
        }

        private static Window BulkEdit()
        {
            var w = new BulkEditWindow(NoSelection(), IntPtr.Zero);
            w.Demo(new[] { "Doors", "Windows" }, "Mark");
            Set(w, "Operation", "Add prefix and suffix");
            Set(w, "Prefix", "L1-");
            w.DemoPreview();
            return w;
        }

        private static Window BulkEditWhere()
        {
            var w = new BulkEditWindow(NoSelection(), IntPtr.Zero);
            w.Demo(new[] { "Doors" }, "Comments");
            Set(w, "Operation", "Set to");
            Set(w, "Value", "Check fire rating");
            w.DemoWhere(true,
                new Core.Filtering.Condition("Level", Core.Filtering.Op.Equals, "Level 1"),
                new Core.Filtering.Condition("Fire Rating", Core.Filtering.Op.HasNoValue));
            w.DemoPreview();
            return w;
        }

        private static Window DataLinkLinked()
        {
            var w = new DataLinkWindow(NoSelection(), IntPtr.Zero);
            w.DemoLink("Riverside Office - Structure");
            w.Demo(new[] { "Structural Columns" }, new[] { "Mark", "Comments", "Type Mark", "Description" }, Array.Empty<string>());
            return w;
        }

        private static Window ParamsProject()
        {
            var w = new ParameterManagerWindow(NoSelection(), IntPtr.Zero);
            w.DemoStage();
            return w;
        }

        private static Window ParamsAdd()
        {
            var w = new ParameterManagerWindow(NoSelection(), IntPtr.Zero);
            w.DemoStage();
            w.DemoTab(1);
            return w;
        }

        private static Window ParamsCreate()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CamelRoots sample shared parameters.txt");
            var file = new CamelRoots.Core.Params.SharedParameterFile();
            CamelRoots.Core.Params.ParamDefinitions.AddTo(file, CamelRoots.Core.Params.ParamDefinitions.Parse("BC_Status\tText\tBIMCamel\nBC_Reviewer\tText\tBIMCamel\nBC_Review_Date\tText\tBIMCamel\nBC_Fire_Door\tYes/No\tDoors\nBC_Door_Leaf_Width\tLength\tDoors\nBC_Acoustic_Rating\tInteger\tDoors\nBC_Room_Finish\tText\tRooms", "BIMCamel"));
            file.Save(path);
            var w = new ParameterManagerWindow(NoSelection(), IntPtr.Zero);
            w.DemoShared(path);
            return w;
        }

        private static Window ViewMaker()
        {
            var w = new ViewMakerWindow(NoSelection(), IntPtr.Zero);
            w.DemoPlans(new[] { "Level 0", "Level 1", "Level 2", "Level 3" }, new[] { "Floor Plan", "Ceiling Plan" });
            Set(w, "Name pattern", "{level} - {type} - Coordination");
            return w;
        }

        private static Window ViewManagerAt(int tab)
        {
            var w = new ViewManagerWindow(NoSelection(), IntPtr.Zero);
            w.DemoStage(tab);
            return w;
        }

        private static Window HideAcross(bool categories)
        {
            var w = new HideAcrossViewsWindow(new SampleModel(), IntPtr.Zero);
            w.DemoTick(v => v.Kind == "Floor Plan" || v.Kind == "Ceiling Plan", categories);
            return w;
        }

        private static Window AlignViews()
        {
            var w = new AlignViewsWindow(NoSelection(), IntPtr.Zero);
            w.Demo("A-101");
            return w;
        }

        private static Window BatchExport() => BatchExportAt(0, null);

        private static Window BatchExportAt(int tab, CamelRoots.Core.Export.ExportKind? show)
        {
            var w = new BatchExportWindow(NoSelection(), IntPtr.Zero);
            w.Demo(tab, new[] { CamelRoots.Core.Export.ExportKind.Pdf, CamelRoots.Core.Export.ExportKind.Dwg, CamelRoots.Core.Export.ExportKind.Ifc }, 6, show);
            return w;
        }

        private static readonly string[] Templates = { "Generic Model.rft", "Generic Model face based.rft", "Metric Generic Model.rft", "Metric Generic Model Adaptive.rft", "Metric Mass.rft" };

        private static Window PurgeOpen()
        {
            var w = new ModelPurgeWindow(NoSelection(), IntPtr.Zero);
            var tree = FindChild<CamelRoots.UI.CheckTreeView>(w);
            if (tree != null)
            {
                foreach (var r in tree.Roots.Take(3)) { r.Expanded = true; foreach (var c in r.Children) c.Expanded = true; }
                tree.Refresh();
            }
            return w;
        }

        private static Window PurgeConfirm()
        {
            var w = new ModelPurgeWindow(NoSelection(), IntPtr.Zero) { ShowActivated = false, Left = -4000 };
            // The confirmation is owned by the tool window, which has to have been shown once.
            w.Show();
            w.Hide();
            return w.ConfirmWindow(new[] { "Views: 9", "Legends: 1", "Schedules: 1", "View Templates: 2", "Families: 4" });
        }

        private static Window StyleMerge(Core.Styles.StyleKind kind)
        {
            var w = new StyleMergeWindow(NoSelection(), IntPtr.Zero);
            w.DemoTab((int)kind);
            var tab = w.Tab(kind);
            var rows = tab.Rows.ToList();
            // A merge in progress: look-alikes pointed at the style they copy.
            if (kind == Core.Styles.StyleKind.LineStyles) { rows[7].Replace = "<Thin Lines>"; rows[9].Replace = "Overhead"; rows[4].Replace = "<Thin Lines>"; }
            if (kind == Core.Styles.StyleKind.TextStyles) { rows[1].Replace = "2.5mm Arial"; rows[2].Replace = "2.5mm Arial"; }
            if (kind == Core.Styles.StyleKind.Families) { rows.First(r => r.Name == "Single-Flush 2").Replace = "Single-Flush"; }
            return w;
        }

        private static List<Core.Data.JoinLink> JoinDemo()
        {
            Core.Data.JoinPart P(string v) => new Core.Data.JoinPart { Kind = Core.Data.JoinPartKind.Parameter, Value = v };
            Core.Data.JoinPart T(string v) => new Core.Data.JoinPart { Kind = Core.Data.JoinPartKind.Text, Value = v };
            return new List<Core.Data.JoinLink>
            {
                new Core.Data.JoinLink { Id = 1, Name = "Door tag", Categories = { "Doors" }, Target = "Comments", Separator = "-", Parts = { P("Level"), P("Mark") } },
                new Core.Data.JoinLink { Id = 2, Name = "Room code", Categories = { "Rooms" }, Target = "Comments", Parts = { T("RM "), P("Number"), T(" / "), P("Name") } },
                new Core.Data.JoinLink { Id = 3, Name = "Window type code", OnType = true, Categories = { "Windows" }, Target = "Type Comments", Separator = "x", Parts = { P("Width"), P("Height") } },
                new Core.Data.JoinLink { Id = 4, Name = "Wall finish", Categories = { "Walls" }, Target = "Comments", Separator = " | ", Parts = { P("Type Name"), P("Base Constraint") }, Enabled = false },
            };
        }

        private static Window JoinSettings()
        {
            var main = new ParameterJoinWindow(NoSelection(), IntPtr.Zero, JoinDemo());
            main.Show(); main.Hide();
            return main.SettingsPreview(JoinDemo()[0]);
        }

        private static Window ParameterFillSelect()
        {
            var w = new ParameterFillWindow(NoSelection(), IntPtr.Zero);
            w.DemoTick(3, "LocationPoint_InternalOrigin_X", "LocationPoint_InternalOrigin_Y", "LocationPoint_InternalOrigin_Z", "ElementId", "Mirrored");
            return w;
        }

        private static Window ParameterFillMap()
        {
            var w = new ParameterFillWindow(NoSelection(), IntPtr.Zero);
            w.DemoTick(3, "LocationPoint_InternalOrigin_X", "LocationPoint_InternalOrigin_Y", "LocationPoint_InternalOrigin_Z", "ElementId", "Mirrored");
            w.DemoTab(1);
            w.DemoMap(("ElementId", "Comments"), ("Mirrored", "Mark"));
            return w;
        }

        private static Window GltfConfig()
        {
            var main = new GltfExportWindow(NoSelection(), IntPtr.Zero);
            main.Show(); main.Hide();
            return main.ConfigWindow();
        }

        private static Window Measure(Core.Data.RefPoint origin)
        {
            MeasureSession.Results.Clear();
            MeasureSession.Results.Add(new Core.Measure.MeasureResult { Pt1 = new Core.Measure.Point3(14250, 8120, 0), Pt2 = new Core.Measure.Point3(17553, 8120, 3303) });
            MeasureSession.Origin = origin;
            return new MeasureWindow(NoSelection(), IntPtr.Zero);
        }

        private static Window FamilyPreviews()
        {
            var w = new FamilyPreviewsWindow(NoSelection(), IntPtr.Zero);
            w.DemoOverride("Front", "Hidden Line", "Medium", "Doors", "Windows");
            w.DemoOverride("3D View: Front, Left", "Shaded", "Fine", "Furniture");
            return w;
        }

        private static Window FamilyPreviewsBatch()
        {
            var w = new FamilyPreviewsWindow(NoSelection(), IntPtr.Zero);
            w.DemoTab(2);
            w.DemoFiles(@"C:\Library\Doors\Single-Flush.rfa", @"C:\Library\Doors\Double-Glass.rfa", @"C:\Library\Doors\Sliding.rfa",
                @"C:\Library\Furniture\Desk.rfa", @"C:\Library\Furniture\Chair-Task.rfa", @"C:\Library\Windows\Fixed.rfa", @"C:\Library\Windows\Casement.rfa");
            return w;
        }

        private static Window CadTracing()
        {
            var w = new CadLayersWindow(NoSelection(), IntPtr.Zero);
            w.DemoTab(1);
            var grid = FindChild<System.Windows.Controls.DataGrid>(w);
            if (grid?.ItemsSource is System.Collections.IEnumerable rows)
            {
                var styles = new[] { "Medium Lines", "", "Thin Lines", "Wide Lines", "Thin Lines", "Dash 1mm" };
                int i = 0;
                foreach (var r in rows) if (r is CadLayersWindow.TraceRow t && i < styles.Length) { if (styles[i].Length > 0) t.Style = styles[i]; i++; }
            }
            return w;
        }

        private static Window RevisionCleanup()
        {
            var w = new RevisionCleanupWindow(NoSelection(), IntPtr.Zero);
            var grid = FindChild<System.Windows.Controls.DataGrid>(w);
            if (grid?.ItemsSource is System.Collections.IEnumerable rows)
            {
                int i = 0;
                foreach (var r in rows) if (r is CamelRoots.UI.PickRow<RevisionCloudItem> p && i++ % 3 != 2) p.On = true;
            }
            return w;
        }

        private static T? FindChild<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
        {
            if (root is Window win && win.Content is System.Windows.DependencyObject c) root = c;
            foreach (var o in System.Windows.LogicalTreeHelper.GetChildren(root))
            {
                if (o is T t) return t;
                if (o is System.Windows.DependencyObject d && FindChild<T>(d) is T found) return found;
            }
            return null;
        }

        private static Window CloudPane(bool filtered)
        {
            var model = NoSelection();
            var pane = new CloudManagerPane(() => model, new StudioRunner());
            if (filtered) pane.DemoState(1, 2, "East wing");
            var w = new Window { Title = "Point Cloud Manager", Width = 380, Height = 900, Content = pane };
            CamelRoots.UI.Skin.Apply(w);
            return w;
        }

        private static Window CloudExport()
        {
            var w = new CloudExportWindow(NoSelection(), IntPtr.Zero);
            w.Templates.UseTemplates(@"C:\ProgramData\Autodesk\RVT 2027\Family Templates\English", Templates);
            return w;
        }

        private static Window DxfFamily()
        {
            var w = new DxfFamilyWindow(NoSelection(), IntPtr.Zero);
            w.Templates.UseTemplates(@"C:\ProgramData\Autodesk\RVT 2027\Family Templates\English", Templates);
            return w;
        }

        private static Window TableImport() => TableImportDemo(false);

        private static Window TableImportDemo(bool synced)
        {
            var w = new TableImportWindow(NoSelection(), IntPtr.Zero) { Demoing = true };
            var folder = SampleModel.SampleFolder;
            var doors = folder + @"\Tables\Door Types.xlsx";
            var windows = folder + @"\Tables\Window Schedule.xlsx";
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { doors };
            w.TicksOverride = p => changed.Contains(p) && synced ? SampleModel.SampleTicks + TimeSpan.FromDays(3).Ticks : SampleModel.SampleTicks + (p == windows ? TimeSpan.FromHours(2).Ticks : 0);
            w.UseBook(doors, DemoBooks.DoorTypes(), w.TicksOverride(doors));
            w.UseBook(windows, DemoBooks.Windows(), w.TicksOverride(windows));
            w.AddFiles(new[] { windows, folder + @"\Tables\Area Summary.csv", folder + @"\Notes\Fire Strategy.pdf" });
            if (synced) w.DemoSync();
            return w;
        }

        private static Window TableImportSettings(int page)
        {
            var w = (TableImportWindow)TableImportDemo(false);
            return w.SettingsDialog(false, page);
        }

        private static Window PointsExport()
        {
            var w = new PointsWindow(NoSelection(), IntPtr.Zero);
            w.DemoExport(new[] { "Structural Columns" });
            return w;
        }

        private static Window PointsPlace()
        {
            var w = new PointsWindow(NoSelection(), IntPtr.Zero);
            w.DemoPlace("Name,East,North,Level\nSP01,530412.250,181215.100,12.000\nSP02,530440.800,181215.100,12.000\nSP03,530440.800,181251.650,12.000\nSP04,530412.250,181251.650\nSP05,530426.5,north,12\nSP02,530450.000,181230.000,12.000");
            return w;
        }

        private static Window ModelAudit()
        {
            var w = new ModelAuditWindow(NoSelection(), IntPtr.Zero);
            w.DemoTickUnused(4);
            return w;
        }

        private static Window IdsChecker()
        {
            var w = new IdsCheckerWindow(NoSelection(), IntPtr.Zero);
            w.DemoLoad(true);
            return w;
        }

        private static Window IdsCheckerWalls()
        {
            var w = new IdsCheckerWindow(NoSelection(), IntPtr.Zero);
            w.DemoLoad(true, 2);
            return w;
        }

        private static Window IdsCheckerOpen()
        {
            var w = new IdsCheckerWindow(NoSelection(), IntPtr.Zero);
            w.DemoLoad(false, map: false);
            return w;
        }

        private static Window IdsCheckerMap()
        {
            var w = new IdsCheckerWindow(NoSelection(), IntPtr.Zero);
            w.DemoLoad(false);
            w.DemoTab(1);
            return w;
        }

        private static Window IdsCheckerCreate()
        {
            var main = new IdsCheckerWindow(NoSelection(), IntPtr.Zero);
            main.DemoLoad(false);
            main.Show(); main.Hide();
            return main.DemoCreate();
        }

        private static Window ModelAuditWarnings()
        {
            var w = new ModelAuditWindow(NoSelection(), IntPtr.Zero);
            w.DemoWarnings();
            return w;
        }

        private static FamilyEditorWindow NewFamilyEditor() => new FamilyEditorWindow(NoSelection(), IntPtr.Zero);
        private static Window FamilyEditorExport() { var w = NewFamilyEditor(); w.DemoExport(); return w; }
        private static Window FamilyEditorImport() { var w = NewFamilyEditor(); w.DemoImport(); return w; }
        private static Window FamilyEditorEdit() { var w = NewFamilyEditor(); w.DemoEdit(); return w; }
        private static Window FamilyEditorWorksets() { var w = NewFamilyEditor(); w.DemoWorksets(); return w; }
        private static Window FamilyEditorHealth() { var w = NewFamilyEditor(); w.DemoHealth(); return w; }
        private static Window FamilyEditorValues()
        {
            var w = NewFamilyEditor();
            w.DemoValues(new[] { "Single-Flush", "Single-Flush Vision", "Double-Glass" }, new[] { "Width", "Height", "Fire Rating", "Manufacturer" });
            return w;
        }
        private static Window ProjectStandards() { var w = new ProjectStandardsWindow(NoSelection(), IntPtr.Zero); w.Demo(); return w; }
        private static Window ProjectStandardsModify() { var w = new ProjectStandardsWindow(NoSelection(), IntPtr.Zero); w.DemoModify(); return w; }

        private static Window FamilyEditorRename()
        {
            var w = new FamilyEditorWindow(NoSelection(), IntPtr.Zero);
            w.DemoRename(new[] { "Single-Flush", "Single-Flush Vision", "Double-Glass" }, "Width", "Leaf Width");
            return w;
        }

        private static Window ViewMakerRooms()
        {
            var w = new ViewMakerWindow(NoSelection(), IntPtr.Zero);
            w.DemoRooms(6);
            return w;
        }

        private static Window SectionBox()
        {
            var w = new SectionBoxWindow(new SampleModel(), IntPtr.Zero);
            w.DemoCopy();
            return w;
        }

        private static Window ViewMakerScope()
        {
            var w = new ViewMakerWindow(NoSelection(), IntPtr.Zero);
            w.DemoScope(v => v.Kind == "Floor Plan" && !v.Name.Contains("Furniture") && v.Level != "Roof");
            return w;
        }

        private static Window PointClouds()
        {
            var w = new PointsWindow(NoSelection(), IntPtr.Zero);
            w.DemoClouds();
            return w;
        }

        // ── Driving controls the way a user would ──

        private static void Set(DependencyObject root, string label, string text)
        {
            var e = Find<FrameworkElement>(root, f => AutomationProperties.GetName(f) == label);
            switch (e)
            {
                case TextBox tb: tb.Text = text; break;
                case CamelRoots.UI.TokenBuilder t: t.SetPattern(text, raise: true); break;
                case ComboBox cb: cb.Text = text; cb.SelectedItem = text; break;
            }
        }

        private static T? Find<T>(DependencyObject root, Func<T, bool> match) where T : DependencyObject
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is T t && match(t)) return t;
                var deeper = Find(child, match);
                if (deeper != null) return deeper;
            }
            return null;
        }

        // ── Launcher ──

        private static void Launcher()
        {
            var w = new Window { Title = "CamelRoots Studio", Width = 360, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            Skin.Apply(w);
            w.SetResourceReference(Control.BackgroundProperty, "Bg");
            var stack = new StackPanel { Margin = new Thickness(16) };
            stack.Children.Add(Ui.Text("CamelRoots Studio", 16, "Text", FontWeights.SemiBold));
            stack.Children.Add(Ui.Muted("Every tool window over sample data. Nothing here touches Revit."));
            foreach (var s in Screens)
            {
                var open = s.Open;
                var b = Ui.Button(s.Caption, () => { var t = open(); t.Show(); });
                b.Margin = new Thickness(0, 8, 0, 0);
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                stack.Children.Add(b);
            }
            w.Content = stack;
            w.Closed += (s, e) => Application.Current.Shutdown();
            w.Show();
            Application.Current.Run();
        }

        // ── Shoot ──

        private static int Shoot(string dir, HashSet<string>? only)
        {
            Directory.CreateDirectory(dir);
            var log = new List<string>();
            int failed = 0;
            var report = new List<string>();
            int hits = 0;
            // Every screen three ways: light, dark (dark-<id>) and Italian at the window's smallest
            // size (itmin-<id>), the worst case for clipping. The layout check runs on light and itmin.
            foreach (var s in Screens)
                foreach (var variant in new[] { "", "dark-", "itmin-" })
                {
                    if (only != null && !only.Contains(s.Id)) continue;
                    if (variant == "itmin-" && s.Id.StartsWith("it-", StringComparison.Ordinal)) continue;
                    var id = variant + s.Id;
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        var w = variant == "dark-" ? Dark(s.Open) : variant == "itmin-" ? Italian(s.Open) : s.Open();
                        w.WindowStartupLocation = WindowStartupLocation.Manual;
                        w.Left = 0;
                        w.Top = 0;
                        w.ShowActivated = false;
                        if (variant == "itmin-")
                        {
                            w.SizeToContent = SizeToContent.Manual;
                            if (w.MinWidth > 0) w.Width = w.MinWidth;
                            if (w.MinHeight > 0) w.Height = w.MinHeight;
                        }
                        w.Show();
                        for (int i = 0; i < 6; i++) ToolWindow.DoEvents();
                        w.UpdateLayout();
                        ToolWindow.DoEvents();
                        var root = (FrameworkElement)w.Content;
                        Save(root, Path.Combine(dir, id + ".png"));
                        if (variant != "dark-")
                        {
                            var issues = LayoutCheck.Run(root);
                            hits += issues.Count;
                            report.Add("== " + id + "  " + issues.Count + " issues  " + (int)root.ActualWidth + "x" + (int)root.ActualHeight);
                            foreach (var i in issues)
                                report.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                    "  {0,-16} {1,-12} \"{2}\"  {3}  at {4:0},{5:0} {6:0}x{7:0}",
                                    i.Kind, i.Element, i.Text.Length > 60 ? i.Text.Substring(0, 60) + "…" : i.Text, i.Detail, i.X, i.Y, i.W, i.H));
                        }
                        w.Close();
                        log.Add("ok    " + id + "  " + sw.ElapsedMilliseconds + " ms  " + (int)root.ActualWidth + "x" + (int)root.ActualHeight);
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        log.Add("FAIL  " + id + "  " + ex);
                    }
                }
            report.Insert(0, "Layout check: " + hits + " issues (text-clipped, cut-by-container, overlap)");
            File.WriteAllLines(Path.Combine(dir, "_layout.txt"), report);
            if (only != null)
                foreach (var id in only.Where(id => Screens.All(s => s.Id != id)))
                {
                    failed++;
                    log.Add("FAIL  " + id + "  no such screen. Known: " + string.Join(", ", Screens.Select(s => s.Id)));
                }
            File.WriteAllLines(Path.Combine(dir, "_log.txt"), log);
            return failed == 0 ? 0 : 1;
        }

        /// <summary>Render at twice the pixel density, so text stays sharp when the image is zoomed.</summary>
        private static void Save(FrameworkElement root, string path)
        {
            const double scale = 2;
            int w = (int)Math.Ceiling(root.ActualWidth * scale), h = (int)Math.Ceiling(root.ActualHeight * scale);
            var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            bmp.Render(visual);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(path);
            enc.Save(f);
        }
    }
}
