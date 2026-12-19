using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Frame
{
    /// <summary>
    /// The discipline a Revit category belongs to, as Revit's own Filters dialog groups them,
    /// from the category's built-in name (OST_Walls). Built-in names are the same in every
    /// language and every Revit version, unlike the category's display name.
    /// </summary>
    public static class Disciplines
    {
        public const string All = "All disciplines";
        public const string Architecture = "Architecture";
        public const string Structure = "Structure";
        public const string Mechanical = "Mechanical";
        public const string Electrical = "Electrical";
        public const string Piping = "Piping";
        public const string Infrastructure = "Infrastructure";
        public const string General = "General";

        /// <summary>The choices of a discipline filter, in Revit's order.</summary>
        public static readonly string[] Choices = { All, Architecture, Structure, Mechanical, Electrical, Piping, Infrastructure, General };

        private static readonly Dictionary<string, string> Map = Build();

        /// <summary>The discipline of a built-in category name, or General when it has none.</summary>
        public static string Of(string? builtInName)
        {
            if (string.IsNullOrEmpty(builtInName)) return General;
            var n = builtInName!.StartsWith("OST_", StringComparison.Ordinal) ? builtInName.Substring(4) : builtInName;
            if (Map.TryGetValue(n, out var d)) return d;
            // Tags take their host's discipline: OST_DoorTags is Architecture like OST_Doors.
            if (n.EndsWith("Tags", StringComparison.Ordinal) && Map.TryGetValue(n.Substring(0, n.Length - 4), out d)) return d;
            if (n.EndsWith("Tags", StringComparison.Ordinal) && Map.TryGetValue(n.Substring(0, n.Length - 4) + "s", out d)) return d;
            if (n.StartsWith("Structural", StringComparison.Ordinal) || n.StartsWith("Rebar", StringComparison.Ordinal)) return Structure;
            if (n.StartsWith("Duct", StringComparison.Ordinal) || n.StartsWith("HVAC", StringComparison.Ordinal) || n.StartsWith("Fab", StringComparison.Ordinal)) return Mechanical;
            if (n.StartsWith("Pipe", StringComparison.Ordinal) || n.StartsWith("Plumbing", StringComparison.Ordinal) || n.StartsWith("Sprinkler", StringComparison.Ordinal)) return Piping;
            if (n.StartsWith("Electrical", StringComparison.Ordinal) || n.StartsWith("Cable", StringComparison.Ordinal) || n.StartsWith("Conduit", StringComparison.Ordinal) || n.StartsWith("Lighting", StringComparison.Ordinal)) return Electrical;
            if (n.StartsWith("Bridge", StringComparison.Ordinal) || n.StartsWith("Alignment", StringComparison.Ordinal)) return Infrastructure;
            return General;
        }

        /// <summary>Whether a category of this discipline shows under the chosen filter.</summary>
        public static bool Shows(string filter, string discipline) =>
            string.IsNullOrEmpty(filter) || filter == All || string.Equals(filter, discipline, StringComparison.Ordinal);

        private static Dictionary<string, string> Build()
        {
            var m = new Dictionary<string, string>(StringComparer.Ordinal);
            void Put(string d, params string[] names) { foreach (var n in names) m[n] = d; }
            Put(Architecture, "Walls", "Doors", "Windows", "Floors", "Roofs", "Ceilings", "Stairs", "StairsRailing", "Railings", "Ramps",
                "Columns", "CurtainWallPanels", "CurtainWallMullions", "Curtain_Systems", "CurtaSystem", "Furniture", "FurnitureSystems",
                "Casework", "Rooms", "Areas", "GenericModel", "Planting", "Entourage", "Site", "Topography", "Toposolid", "Parking",
                "Roads", "Mass", "SpecialityEquipment", "SpecialtyEquipment", "Signage", "Hardscape", "FoodServiceEquipment",
                "MedicalEquipment", "Parts", "Assemblies", "Furniture", "RoofSoffit", "Fascia", "Gutter", "Cornices", "EdgeSlab",
                "Reveals", "WallSweeps", "RoomSeparationLines", "AreaSchemeLines");
            Put(Structure, "StructuralFraming", "StructuralColumns", "StructuralFoundation", "StructuralStiffener", "StructuralTruss",
                "StructConnections", "StructuralConnections", "Rebar", "AreaRein", "PathRein", "FabricAreas", "FabricReinforcement",
                "Coupler", "StructuralBracePlanReps", "BeamSystem", "Joist", "AnalyticalNodes", "AnalyticalMember", "AnalyticalPanel");
            Put(Mechanical, "DuctCurves", "DuctFitting", "DuctAccessory", "DuctTerminal", "FlexDuctCurves", "DuctInsulations",
                "DuctLinings", "MechanicalEquipment", "MEPSpaces", "HVAC_Zones", "PlaceHolderDucts", "MechanicalControlDevices");
            Put(Electrical, "ElectricalEquipment", "ElectricalFixtures", "LightingFixtures", "LightingDevices", "CommunicationDevices",
                "DataDevices", "FireAlarmDevices", "NurseCallDevices", "SecurityDevices", "TelephoneDevices", "CableTray",
                "CableTrayFitting", "Conduit", "ConduitFitting", "Wire", "ElectricalCircuit", "SwitchSystem", "AudioVisualDevices");
            Put(Piping, "PipeCurves", "PipeFitting", "PipeAccessory", "FlexPipeCurves", "PipeInsulations", "PlumbingFixtures",
                "PlumbingEquipment", "Sprinklers", "PlaceHolderPipes", "FireProtection");
            Put(Infrastructure, "BridgeAbutments", "BridgePiers", "BridgeDecks", "BridgeGirders", "BridgeBearings", "BridgeCables",
                "BridgeFraming", "Alignments", "ExpansionJoints", "VibrationManagement", "Abutments", "Piers", "Bearings");
            return m;
        }
    }
}
