using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Ids
{
    /// <summary>The IDS check as an Excel workbook: one summary row per specification, then every failure.</summary>
    public static class IdsReport
    {
        public static void Write(Stream output, IdsDocument doc, string model, IReadOnlyList<IdsSpecResult> results)
        {
            using var w = new XlsxWriter(output);
            var c = CultureInfo.InvariantCulture;
            w.BeginSheet("Summary", new SheetOptions { FreezeRows = 6, ColumnWidths = new double[] { 48, 16, 14, 12, 12, 60 } });
            w.WriteRow(new[] { new XlsxCell("CamelRoots IDS Checker", CellStyle.Bold), new XlsxCell("A BIMCamel tool. https://bimcamel.com") });
            w.WriteRow(new XlsxCell[] { "Model", model });
            w.WriteRow(new XlsxCell[] { "IDS", doc.Title + (doc.Version.Length > 0 ? " (" + doc.Version + ")" : "") });
            w.WriteRow(new XlsxCell[] { "Checked", DateTime.Now.ToString("yyyy-MM-dd HH:mm", c) });
            w.WriteRow(new XlsxCell[0]);
            w.WriteRow(new[] { "Specification", "Status", "Applicable", "Passed", "Failed", "Note" }.Select(h => new XlsxCell(h, CellStyle.Header)).ToArray());
            foreach (var r in results)
                w.WriteRow(new[] { new XlsxCell(r.Spec.Name), new XlsxCell(r.Status), new XlsxCell(r.Applicable), new XlsxCell(r.Passed), new XlsxCell(r.Failures.Count), new XlsxCell(r.Problem ?? "", CellStyle.Wrap) });

            w.BeginSheet("Failures", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 5, ColumnWidths = new double[] { 40, 12, 44, 22, 80 } });
            w.WriteRow(new[] { "Specification", "Element Id", "Element", "IFC class", "Why" }.Select(h => new XlsxCell(h, CellStyle.Header)).ToArray());
            foreach (var r in results)
                foreach (var f in r.Failures)
                    w.WriteRow(new[] { new XlsxCell(r.Spec.Name), new XlsxCell(f.Element.Id, CellStyle.Identity), new XlsxCell(f.Element.Label), new XlsxCell(f.Element.Entity), new XlsxCell(f.Reason, CellStyle.Wrap) });
        }
    }

    /// <summary>
    /// The IFC class a Revit category exports as when nothing overrides it, following the
    /// default export mapping of Revit's IFC exporter. "IfcExportAs" on an element or type wins.
    /// </summary>
    public static class IfcMapping
    {
        private static readonly Dictionary<string, string> Defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Walls"] = "IFCWALL", ["Floors"] = "IFCSLAB", ["Roofs"] = "IFCROOF", ["Ceilings"] = "IFCCOVERING",
            ["Doors"] = "IFCDOOR", ["Windows"] = "IFCWINDOW", ["Stairs"] = "IFCSTAIR", ["Railings"] = "IFCRAILING",
            ["Ramps"] = "IFCRAMP", ["Columns"] = "IFCCOLUMN", ["Structural Columns"] = "IFCCOLUMN",
            ["Structural Framing"] = "IFCBEAM", ["Structural Foundations"] = "IFCFOOTING", ["Curtain Panels"] = "IFCPLATE",
            ["Curtain Wall Mullions"] = "IFCMEMBER", ["Furniture"] = "IFCFURNITURE", ["Furniture Systems"] = "IFCFURNITURE",
            ["Casework"] = "IFCFURNITURE", ["Generic Models"] = "IFCBUILDINGELEMENTPROXY", ["Rooms"] = "IFCSPACE",
            ["Areas"] = "IFCSPACE", ["Spaces"] = "IFCSPACE", ["Plumbing Fixtures"] = "IFCSANITARYTERMINAL",
            ["Lighting Fixtures"] = "IFCLIGHTFIXTURE", ["Electrical Fixtures"] = "IFCOUTLET", ["Electrical Equipment"] = "IFCELECTRICDISTRIBUTIONBOARD",
            ["Mechanical Equipment"] = "IFCUNITARYEQUIPMENT", ["Ducts"] = "IFCDUCTSEGMENT", ["Duct Fittings"] = "IFCDUCTFITTING",
            ["Air Terminals"] = "IFCAIRTERMINAL", ["Pipes"] = "IFCPIPESEGMENT", ["Pipe Fittings"] = "IFCPIPEFITTING",
            ["Pipe Accessories"] = "IFCVALVE", ["Sprinklers"] = "IFCFIRESUPPRESSIONTERMINAL", ["Cable Trays"] = "IFCCABLECARRIERSEGMENT",
            ["Conduits"] = "IFCCABLECARRIERSEGMENT", ["Topography"] = "IFCGEOGRAPHICELEMENT", ["Toposolid"] = "IFCGEOGRAPHICELEMENT",
            ["Site"] = "IFCSITE", ["Parking"] = "IFCBUILDINGELEMENTPROXY", ["Planting"] = "IFCGEOGRAPHICELEMENT",
            ["Levels"] = "IFCBUILDINGSTOREY", ["Grids"] = "IFCGRIDAXIS", ["Structural Rebar"] = "IFCREINFORCINGBAR",
            ["Mass"] = "IFCBUILDINGELEMENTPROXY", ["Specialty Equipment"] = "IFCBUILDINGELEMENTPROXY",
        };

        /// <summary>Revit's built-in category names (language independent) for the categories above.</summary>
        private static readonly Dictionary<string, string> BuiltIn = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["OST_Walls"] = "Walls", ["OST_Floors"] = "Floors", ["OST_Roofs"] = "Roofs", ["OST_Ceilings"] = "Ceilings",
            ["OST_Doors"] = "Doors", ["OST_Windows"] = "Windows", ["OST_Stairs"] = "Stairs", ["OST_StairsRailing"] = "Railings",
            ["OST_Ramps"] = "Ramps", ["OST_Columns"] = "Columns", ["OST_StructuralColumns"] = "Structural Columns",
            ["OST_StructuralFraming"] = "Structural Framing", ["OST_StructuralFoundation"] = "Structural Foundations",
            ["OST_CurtainWallPanels"] = "Curtain Panels", ["OST_CurtainWallMullions"] = "Curtain Wall Mullions",
            ["OST_Furniture"] = "Furniture", ["OST_FurnitureSystems"] = "Furniture Systems", ["OST_Casework"] = "Casework",
            ["OST_GenericModel"] = "Generic Models", ["OST_Rooms"] = "Rooms", ["OST_Areas"] = "Areas", ["OST_MEPSpaces"] = "Spaces",
            ["OST_PlumbingFixtures"] = "Plumbing Fixtures", ["OST_LightingFixtures"] = "Lighting Fixtures",
            ["OST_ElectricalFixtures"] = "Electrical Fixtures", ["OST_ElectricalEquipment"] = "Electrical Equipment",
            ["OST_MechanicalEquipment"] = "Mechanical Equipment", ["OST_DuctCurves"] = "Ducts", ["OST_DuctFitting"] = "Duct Fittings",
            ["OST_DuctTerminal"] = "Air Terminals", ["OST_PipeCurves"] = "Pipes", ["OST_PipeFitting"] = "Pipe Fittings",
            ["OST_PipeAccessory"] = "Pipe Accessories", ["OST_Sprinklers"] = "Sprinklers", ["OST_CableTray"] = "Cable Trays",
            ["OST_Conduit"] = "Conduits", ["OST_Topography"] = "Topography", ["OST_Toposolid"] = "Toposolid", ["OST_Site"] = "Site",
            ["OST_Parking"] = "Parking", ["OST_Planting"] = "Planting", ["OST_Levels"] = "Levels", ["OST_Grids"] = "Grids",
            ["OST_Rebar"] = "Structural Rebar", ["OST_Mass"] = "Mass", ["OST_SpecialityEquipment"] = "Specialty Equipment",
        };

        /// <summary>
        /// The IFC class for an element. <paramref name="category"/> is the English category name
        /// or Revit's built-in name ("OST_Doors"), which is the same in every language. <paramref name="exportAs"/> is the "IfcExportAs" value
        /// ("IfcWallType", "IfcDoor.GATE", "DontExport"); <paramref name="category"/> the Revit category.
        /// Returns the class upper case, and the predefined type when the override names one.
        /// </summary>
        public static (string Entity, string PredefinedType) For(string category, string? exportAs)
        {
            if (!string.IsNullOrWhiteSpace(exportAs))
            {
                var v = exportAs!.Trim();
                if (v.Equals("DontExport", StringComparison.OrdinalIgnoreCase) || v.Equals("Not Exported", StringComparison.OrdinalIgnoreCase)) return ("", "");
                string predefined = "";
                int dot = v.IndexOf('.');
                if (dot > 0) { predefined = v.Substring(dot + 1).ToUpperInvariant(); v = v.Substring(0, dot); }
                if (v.EndsWith("Type", StringComparison.OrdinalIgnoreCase) && v.Length > 7) v = v.Substring(0, v.Length - 4);
                return (v.ToUpperInvariant(), predefined);
            }
            if (BuiltIn.TryGetValue(category, out var english)) category = english;
            return (Defaults.TryGetValue(category, out var e) ? e : "IFCBUILDINGELEMENTPROXY", "");
        }
    }
}
