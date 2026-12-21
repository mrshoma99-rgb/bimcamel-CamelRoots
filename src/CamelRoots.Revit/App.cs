using System;
using System.Reflection;
using System.Windows.Media;
using Autodesk.Revit.UI;
using CamelRoots.UI;

namespace CamelRoots
{
    /// <summary>
    /// Builds the ribbon. CamelRoots shares the BIMCamel tab with the other BIMCamel add-ins and
    /// adds its own panels to it.
    /// </summary>
    public sealed class App : IExternalApplication
    {
        internal const string TabName = "BIMCamel";

        private static string AssemblyPath => Assembly.GetExecutingAssembly().Location;

        internal static string ShortVersion
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v == null ? "0.0.0" : v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                CamelRoots.UI.ToolWindow.HostIsDark = Host.Compat.RevitIsDark;
                application.ControlledApplication.DocumentOpened += SyncTables;
                Host.AsciiCloudEngine.Register();
                Commands.CloudPaneHost.Register(application);
                try { application.CreateRibbonTab(TabName); }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { /* another BIMCamel add-in made it */ }

                var data = Panel(application, "Data");
                Add(data, "DataLink", "Data\nLink", typeof(Commands.DataLinkCommand), Glyphs.DataLink, "Fam.Data",
                    "Export parameters to Excel, edit them, and import them back.",
                    "Pick categories and parameters, then export one sheet per category. Instance, type and read-only " +
                    "parameters are colour coded. On import every change is listed for review before anything is " +
                    "written, and the whole import is one undo step. Parameters can also be edited in a grid without Excel, " +
                    "schedules exported, and loaded links read (read only).");
                Add(data, "Renumber", "Renumber", typeof(Commands.RenumberCommand), Glyphs.Renumber, "Fam.Data",
                    "Give elements sequential values: marks, room numbers, any text or integer parameter.",
                    "Number in reading order, left to right, bottom to top, along a picked line, or in selection order. " +
                    "Prefix, suffix, padding, letters, per-level runs. Values already used elsewhere are flagged.");

                Add(data, "BulkEdit", "Bulk\nEdit", typeof(Commands.BulkEditCommand), Glyphs.BulkEdit, "Fam.Data",
                    "Change one parameter on many elements at once.",
                    "Set, find and replace, prefix and suffix, add or multiply numbers (units kept), copy from another " +
                    "parameter, build from other parameters, change case or clear, optionally only where conditions match. " +
                    "Every change is listed for review first; type parameters are written once per type.");
                Add(data, "ParameterManager", "Parameter\nManager", typeof(Commands.ParameterManagerCommand), Glyphs.Parameters, "Fam.Data",
                    "Add, create and remove project and shared parameters in bulk.",
                    "See every project parameter with its categories, add shared parameters to many categories at once, " +
                    "create shared parameters from a pasted list, and remove parameters together.");
                Add(data, "ParameterJoin", "Parameter\nJoin", typeof(Commands.ParameterJoinCommand), Glyphs.Parameters, "Fam.Data",
                    "Fill a parameter from other parameters, text and separators.",
                    "Links are saved and can be run again on the whole model, the active view or the selection.");
                Add(data, "ParameterFill", "Parameter\nFill", typeof(Commands.ParameterFillCommand), Glyphs.Table, "Fam.Data",
                    "Write element properties, such as coordinates, ids and orientation, into parameters.",
                    "Coordinates can be read from the internal origin, the project base point or the survey point.");

                Flush(data, 3);

                var model = Panel(application, "Model");
                Add(model, "SmartFilter", "Smart\nFilter", typeof(Commands.SmartFilterCommand), Glyphs.SmartFilter, "Fam.Model",
                    "Find elements by category and parameter rules, then select, isolate or colour them by value.",
                    "Rules combine with all or any, compare numbers with units, and can be saved as presets.");
                Add(model, "Rename", "Rename", typeof(Commands.RenameCommand), Glyphs.Rename, "Fam.Model",
                    "Rename families, types, views and sheets in bulk.",
                    "Find and replace (with patterns), prefixes, suffixes, numbering tokens and case. Names that would " +
                    "clash or that Revit does not allow are flagged before anything is written.");
                Add(model, "FamilyEditor", "Family\nEditor", typeof(Commands.FamilyEditorCommand), Glyphs.FamilyEditor, "Fam.Model",
                    "Keep a family library: export, import, rename, set worksets and check family health.",
                    "Export loaded families to library folders, load them back by folder, rename families and types in bulk, " +
                    "place them on worksets by rules, check each family for problems, and edit or rename family parameters.");
                Add(model, "FamilyPreviews", "Family\nPreviews", typeof(Commands.FamilyPreviewsCommand), Glyphs.Picture, "Fam.Model",
                    "Set the preview image of the family being edited, or of many families at once.",
                    "Choose the view, display style and detail level, per category if needed. Families are saved with a backup or to another folder.");
                Add(model, "ProjectStandards", "Project\nStandards", typeof(Commands.ProjectStandardsCommand), Glyphs.Copy, "Fam.Model",
                    "Copy families, templates, sheets and styles from one open project into others.",
                    "Pick a source project, tick what to copy and the target projects, rename on the way if needed, " +
                    "and choose per item whether to overwrite or skip what the target already has.");
                Add(model, "StyleMerge", "Style\nMerge", typeof(Commands.StyleMergeCommand), Glyphs.Sync, "Fam.Model",
                    "Move everything from one line style, pattern, filled region, text or dimension style, material or family to another.",
                    "Look-alike styles are marked with the same colour. Sync moves the users; Delete then clears the styles nothing uses.");
                Add(model, "ModelPurge", "Model\nPurge", typeof(Commands.ModelPurgeCommand), Glyphs.Bin, "Fam.Model",
                    "Delete unused views, sheets, templates, filters, links, imports, images, families and styles in one go.",
                    "Tick the kinds on the left, review the elements on the right, type DELETE to clean. One undo step.");
                Add(model, "ModelAudit", "Model\nAudit", typeof(Commands.ModelAuditCommand), Glyphs.ModelAudit, "Fam.Model",
                    "Unused families, views on no sheet and warnings, in one report.",
                    "Purge unused families and types, delete loose views, select the elements behind each kind of warning, " +
                    "and save everything as an Excel report.");
                Add(model, "IdsChecker", "IDS\nChecker", typeof(Commands.IdsCheckerCommand), Glyphs.IdsChecker, "Fam.Model",
                    "Check the model against a buildingSMART IDS file before exporting to IFC.",
                    "Elements are read as the IFC exporter writes them. Every specification shows pass or fail, the failing " +
                    "elements can be selected in Revit, and the results saved as an Excel report.");
                Add(model, "SectionBox", "Section\nBox", typeof(Commands.SectionBoxCommand), Glyphs.SectionBox, "Fam.Model",
                    "Box the selection in a 3D view.",
                    "Pick the 3D view and the offset; the view can be copied first and the selection isolated in it.");
                Add(model, "Measure3D", "Measure\n3D", typeof(Commands.MeasureCommand), Glyphs.Measure, "Fam.Model",
                    "Distances between two points, one point's coordinates or an edge's length, in 2D and 3D views.",
                    "From the internal origin, the project base point or the survey point. Copy the result, or export every measurement to Excel.");

                Flush(model, 3, 2, 2);

                var views = Panel(application, "Views and Sheets");
                Add(views, "SheetMaker", "Sheet\nMaker", typeof(Commands.SheetMakerCommand), Glyphs.SheetMaker, "Fam.Views",
                    "Sheets, placeholders, views on sheets and revisions on staging grids, applied at once.",
                    "Make sheets from a template sheet or from placeholders, rename and number them by rule, place views, " +
                    "add revisions, and round-trip the lists through Excel. Apply is one undo step.");
                Add(views, "ViewMaker", "View\nMaker", typeof(Commands.ViewMakerCommand), Glyphs.ViewMaker, "Fam.Views",
                    "Plans for many levels, duplicates of many views, and a template on many views, at once.",
                    "Names come from a pattern and are checked against the project before anything is made.");
                Add(views, "ViewManager", "View\nManager", typeof(Commands.ViewManagerCommand), Glyphs.ViewManager, "Fam.Views",
                    "Views, view templates, template transfer and view ranges on staging grids.",
                    "Rename, duplicate and delete views and templates, edit their values and round-trip them through Excel, " +
                    "copy template properties onto other templates, and set plan view ranges in bulk.");
                Add(views, "HideAcrossViews", "Hide Across\nViews", typeof(Commands.HideAcrossViewsCommand), Glyphs.Hide, "Fam.Views",
                    "Hide or unhide the selected elements, or their categories, in many views at once.",
                    "Elements mode hides only the selection; Category mode turns its categories off in Visibility/Graphics.");
                Add(views, "AlignViews", "Align\nViews", typeof(Commands.AlignViewsCommand), Glyphs.AlignViews, "Fam.Views",
                    "Put viewports in the same place on every sheet.",
                    "Pick a reference viewport, tick the others, choose the point that lines up. One undo step.");
                Add(views, "RevisionCleanup", "Revision\nCleanup", typeof(Commands.RevisionCleanupCommand), Glyphs.Bin, "Fam.Views",
                    "Delete revision clouds in bulk.", "Optionally keep their revisions on the sheets, so revision schedules don't change.");
                Add(views, "CadLayers", "CAD\nLayers", typeof(Commands.CadLayersCommand), Glyphs.Hide, "Fam.Views",
                    "Show, hide and recolour the layers of imported and linked CAD, and trace them into Revit lines.",
                    "Tracing draws the ticked layers as detail lines in a legend or drafting view, with a line style per layer or per shape.");
                Add(views, "BatchExport", "Batch\nExport", typeof(Commands.BatchExportCommand), Glyphs.BatchExport, "Fam.Views",
                    "Export sheets and views to PDF, DWG, DWF, DGN, images, IFC and NWC in one run.",
                    "File names from tokens with sheet parameters, combined or separate PDFs, saved export setups, Revit print sets.");
                Add(views, "GltfExport", "glTF\nExport", typeof(Commands.GltfExportCommand), Glyphs.Gltf, "Fam.Views",
                    "Export the active view or the selection as a glTF or GLB model.",
                    "Pick categories and families, group meshes by element or material, and include loaded links. Opens in web viewers, game engines and the Windows 3D viewer.");
                Add(views, "TableImport", "Table\nImport", typeof(Commands.TableImportCommand), Glyphs.TableImport, "Fam.Views",
                    "Turn an Excel sheet into a drafting view, ready to place on a sheet.",
                    "Drawn as Revit text and lines, sized to the content, so it prints sharp and needs no link.");

                Flush(views, 3, 3);

                var clouds = Panel(application, "Site and Point Clouds");
                Add(clouds, "Points", "Points", typeof(Commands.PointsCommand), Glyphs.Points, "Fam.Inspect",
                    "Export element coordinates, place setting-out points from a CSV, and show or hide point clouds.",
                    "Coordinates are shared (survey) coordinates, in millimetres, metres or feet.");
                Add(clouds, "CloudManager", "Cloud\nManager", typeof(Commands.CloudManagerCommand), Glyphs.PointClouds, "Fam.Inspect",
                    "Show or hide the Cloud Manager pane: clouds in the view, display, levels, boundaries and presets.",
                    "Filters work on every point cloud in the model. Boundaries and presets are saved in the project.");
                Add(clouds, "CloudBox", "Select\nPoints", typeof(Commands.CloudBoxCommand), Glyphs.SelectPoints, "Fam.Inspect",
                    "Drag a rectangle; only the points inside it stay visible.",
                    "Works in plans, sections, elevations and orthographic 3D views. Undo and Reset step back.");
                Add(clouds, "CloudLevels", "Between\nLevels", typeof(Commands.CloudLevelsCommand), Glyphs.Levels, "Fam.Inspect",
                    "Keep only the points between two levels, each moved by an offset.", "");
                Add(clouds, "CloudReset", "Reset", typeof(Commands.CloudResetCommand), Glyphs.Sync, "Fam.Inspect", "Show every point again.", "");
                Add(clouds, "CloudUndo", "Undo", typeof(Commands.CloudUndoCommand), Glyphs.Undo, "Fam.Inspect", "Undo the last point filter.", "");
                Add(clouds, "CloudRedo", "Redo", typeof(Commands.CloudRedoCommand), Glyphs.Redo, "Fam.Inspect", "Redo the point filter.", "");
                Add(clouds, "CloudExport", "Export\nPoints", typeof(Commands.CloudExportCommand), Glyphs.ExportPoints, "Fam.Inspect",
                    "Save the visible points, or a mesh made from them, as PTS, XYZ or DXF.",
                    "A DXF can be opened straight away in a new family made from your template.");
                Add(clouds, "AsciiCloud", "Link\nASCII", typeof(Commands.AsciiCloudCommand), Glyphs.PointFile, "Fam.Inspect",
                    "Link a .pts, .xyz, .txt or .csv point file as a point cloud.", "Read in place: nothing is converted or copied.");
                Add(clouds, "DxfFamily", "DXF to\nFamily", typeof(Commands.DxfFamilyCommand), Glyphs.Folder, "Fam.Inspect",
                    "Import a DXF into a new family made from your template.", "");

                Flush(clouds, 3, 2, 3);

                var help = Panel(application, "CamelRoots");
                Add(help, "Settings", "Settings", typeof(Commands.SettingsCommand), Glyphs.Sliders, "Fam.Home",
                    "Theme and language for every CamelRoots window.", "Light, dark or match Revit; English or Italian.");
                Add(help, "About", "About", typeof(Commands.AboutCommand), Glyphs.About, "Fam.Home",
                    "Version, links and licence.", "CamelRoots is free and open source (MIT), part of the BIMCamel toolset.");

                Flush(help, 2);

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("CamelRoots", "CamelRoots could not build its ribbon.\n\n" + ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            application.ControlledApplication.DocumentOpened -= SyncTables;
            return Result.Succeeded;
        }

        /// <summary>
        /// Table Import's Auto Sync: when a project opens, tables whose files changed are rewritten.
        /// A project with no imported tables costs one schema lookup.
        /// </summary>
        private static void SyncTables(object sender, Autodesk.Revit.DB.Events.DocumentOpenedEventArgs e)
        {
            var doc = e.Document;
            if (doc == null || doc.IsFamilyDocument || doc.IsLinked || doc.IsReadOnly) return;
            if (Autodesk.Revit.DB.ExtensibleStorage.Schema.Lookup(Host.RevitModel.TableLinkSchema) == null) return;
            try { new Host.RevitModel(new Autodesk.Revit.UI.UIDocument(doc)).AutoSyncTables(CamelRoots.Tools.TableImportWindow.SharedSettings); }
            catch (Exception) { /* a sync problem never blocks opening the project */ }
        }

        // ── Ribbon layout ────────────────────────────────────────────────────
        // The BIMCamel tab is shared with the other BIMCamel add-ins, so width is scarce. The main
        // tool of each group is a large button; the rest are stacked three (or two) high with a
        // one-line caption. Panel names are short, so a panel that Revit has to collapse on a
        // narrow screen still says what it holds.

        /// <summary>Tools shown as large buttons; every other tool goes into a stack.</summary>
        private static readonly System.Collections.Generic.HashSet<string> LargeTools = new System.Collections.Generic.HashSet<string>
        {
            "DataLink", "BulkEdit", "ParameterManager",
            "SmartFilter", "FamilyEditor", "ProjectStandards", "IdsChecker",
            "SheetMaker", "ViewMaker", "ViewManager", "BatchExport",
            "Points", "CloudManager",
        };

        private static readonly System.Collections.Generic.Dictionary<RibbonPanel, System.Collections.Generic.List<(string Id, PushButtonData Data)>> Pending
            = new System.Collections.Generic.Dictionary<RibbonPanel, System.Collections.Generic.List<(string Id, PushButtonData Data)>>();

        /// <summary>A panel on the BIMCamel tab. Falls back to a prefixed name if another add-in already uses the short one.</summary>
        private static RibbonPanel Panel(UIControlledApplication application, string name)
        {
            try { return application.CreateRibbonPanel(TabName, name); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { return application.CreateRibbonPanel(TabName, "CamelRoots " + name); }
        }

        private static void Add(RibbonPanel panel, string id, string text, Type command, string glyph, string family, string tip, string longTip)
        {
            var colour = ((SolidColorBrush)Skin.Of(family)).Color;
            bool large = LargeTools.Contains(id);
            var data = new PushButtonData("CamelRoots." + id, large ? text : text.Replace("\n", " "), AssemblyPath, command.FullName)
            {
                ToolTip = tip,
                LongDescription = longTip,
                LargeImage = Glyphs.Bitmap(glyph, 32, colour),
                Image = Glyphs.Bitmap(glyph, 16, colour),
            };
            if (!Pending.TryGetValue(panel, out var list)) Pending[panel] = list = new System.Collections.Generic.List<(string Id, PushButtonData Data)>();
            list.Add((id, data));
        }

        /// <summary>Places a panel's buttons: large ones first, then the rest in stacks of the given sizes (2 or 3).</summary>
        private static void Flush(RibbonPanel panel, params int[] stacks)
        {
            if (!Pending.TryGetValue(panel, out var list)) return;
            Pending.Remove(panel);
            foreach (var item in list) if (LargeTools.Contains(item.Id)) panel.AddItem(item.Data);
            var small = list.FindAll(item => !LargeTools.Contains(item.Id));
            int at = 0;
            foreach (int size in stacks)
            {
                int n = Math.Min(size, small.Count - at);
                if (n >= 3) panel.AddStackedItems(small[at].Data, small[at + 1].Data, small[at + 2].Data);
                else if (n == 2) panel.AddStackedItems(small[at].Data, small[at + 1].Data);
                else if (n == 1) panel.AddItem(small[at].Data);
                at += Math.Max(0, n);
            }
            for (; at < small.Count; at++) panel.AddItem(small[at].Data);
        }
    }
}
