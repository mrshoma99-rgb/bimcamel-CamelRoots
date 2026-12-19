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
                try { application.CreateRibbonTab(TabName); }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { /* another BIMCamel add-in made it */ }

                var data = application.CreateRibbonPanel(TabName, "CamelRoots · Data");
                Add(data, "DataLink", "Data\nLink", typeof(Commands.DataLinkCommand), Glyphs.DataLink, "Fam.Data",
                    "Export parameters to Excel, edit them, and import them back.",
                    "Pick categories and parameters, then export one sheet per category. Instance, type and read-only " +
                    "parameters are colour coded. On import every change is listed for review before anything is " +
                    "written, and the whole import is one undo step. Parameters can also be edited in a grid without Excel.");
                Add(data, "Renumber", "Renumber", typeof(Commands.RenumberCommand), Glyphs.Renumber, "Fam.Data",
                    "Give elements sequential values: marks, room numbers, any text or integer parameter.",
                    "Number in reading order, left to right, bottom to top, along a picked line, or in selection order. " +
                    "Prefix, suffix, padding, letters, per-level runs. Values already used elsewhere are flagged.");

                var model = application.CreateRibbonPanel(TabName, "CamelRoots · Model");
                Add(model, "SmartFilter", "Smart\nFilter", typeof(Commands.SmartFilterCommand), Glyphs.SmartFilter, "Fam.Inspect",
                    "Find elements by category and parameter rules, then select, isolate or colour them by value.",
                    "Rules combine with all or any, compare numbers with units, and can be saved as presets.");
                Add(model, "Rename", "Rename", typeof(Commands.RenameCommand), Glyphs.Rename, "Fam.Model",
                    "Rename families, types, views and sheets in bulk.",
                    "Find and replace (with patterns), prefixes, suffixes, numbering tokens and case. Names that would " +
                    "clash or that Revit does not allow are flagged before anything is written.");
                Add(model, "SectionBox", "Section\nBox", typeof(Commands.SectionBoxCommand), Glyphs.SectionBox, "Fam.Inspect",
                    "Box the selection in a 3D view.",
                    "Uses the active 3D view, or a 'CamelRoots Section Box' view made once per project.");

                var views = application.CreateRibbonPanel(TabName, "CamelRoots · Sheets");
                Add(views, "SheetMaker", "Sheet\nMaker", typeof(Commands.SheetMakerCommand), Glyphs.SheetMaker, "Fam.Views",
                    "Create many sheets at once from a pasted list or a numbered series.",
                    "Pick a title block, paste number and name columns from Excel, and see every clash with existing " +
                    "sheet numbers before the sheets are made.");
                Add(views, "About", "About", typeof(Commands.AboutCommand), Glyphs.About, "Fam.Home",
                    "Version and links.", "CamelRoots is free and open source, from BIMCamel.");

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("CamelRoots", "CamelRoots could not build its ribbon.\n\n" + ex.Message);
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;

        private static void Add(RibbonPanel panel, string id, string text, Type command, string glyph, string family, string tip, string longTip)
        {
            var colour = ((SolidColorBrush)Skin.Of(family)).Color;
            var data = new PushButtonData("CamelRoots." + id, text, AssemblyPath, command.FullName)
            {
                ToolTip = tip,
                LongDescription = longTip,
                LargeImage = Glyphs.Bitmap(glyph, 32, colour),
                Image = Glyphs.Bitmap(glyph, 16, colour),
            };
            panel.AddItem(data);
        }
    }
}
