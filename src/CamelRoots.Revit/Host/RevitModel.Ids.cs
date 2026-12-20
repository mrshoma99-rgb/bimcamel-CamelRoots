using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Ids;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── IDS Checker ──

        /// <summary>Categories the IFC exporter never writes as elements.</summary>
        private static readonly HashSet<long> NotIfc = new HashSet<long>
        {
            (long)BuiltInCategory.OST_Lines,
            (long)BuiltInCategory.OST_SketchLines,
            (long)BuiltInCategory.OST_Cameras,
            (long)BuiltInCategory.OST_RvtLinks,
            (long)BuiltInCategory.OST_Matchline,
            (long)BuiltInCategory.OST_IOSModelGroups,
            (long)BuiltInCategory.OST_Assemblies,
            (long)BuiltInCategory.OST_PointClouds,
            (long)BuiltInCategory.OST_Viewers,
            (long)BuiltInCategory.OST_SectionBox,
        };

        public List<IdsElement> IdsElements(Scope scope, Action<double>? progress = null)
        {
            var source = ModelData.Elements(_doc, _isLink ? null : _uidoc, scope);
            var result = new List<IdsElement>(source.Count);
            // Types are shared by many elements: their values are read once each.
            var types = new Dictionary<long, (ElementType? Type, List<RevitValue> Values, string? ExportAs, string? Predefined)>();
            var materials = new Dictionary<long, string>();
            int n = 0;
            foreach (var e in source)
            {
                if (++n % 250 == 0) progress?.Invoke((double)n / source.Count);
                var cat = e.Category;
                if (cat == null || NotIfc.Contains(cat.Id.Value()) || e.ViewSpecific || e is CurveElement) continue;
                if (e.get_BoundingBox(null) == null) continue; // unplaced rooms, empty hosts: nothing to export

                long typeKey = e.GetTypeId().Value();
                if (!types.TryGetValue(typeKey, out var t))
                {
                    var type = _doc.GetElement(e.GetTypeId()) as ElementType;
                    t = (type, type == null ? new List<RevitValue>() : Values(type, true), Str(type, "IfcExportAs"), Predefined(type));
                    types[typeKey] = t;
                }

                var (entity, predefined) = IfcMapping.For(cat.BuiltIn().ToString(), Str(e, "IfcExportAs") ?? t.ExportAs);
                if (entity.Length == 0) continue; // set not to export

                var familyType = t.Type == null ? e.Name : t.Type.FamilyName + ":" + t.Type.Name;
                var item = new IdsElement
                {
                    Id = e.Id.Value(),
                    Label = familyType.Length > 0 ? familyType : cat.Name,
                    Entity = entity,
                    Category = cat.Name,
                    PredefinedType = predefined.Length > 0 ? predefined : (Predefined(e) ?? t.Predefined ?? "").ToUpperInvariant(),
                };

                bool spatial = entity == "IFCSPACE";
                string tag = e.Id.Value().ToString(CultureInfo.InvariantCulture);
                item.Attributes["Name"] = Str(e, "IfcName") ?? (spatial ? Builtin(e, BuiltInParameter.ROOM_NUMBER) : familyType + ":" + tag);
                if (spatial) item.Attributes["LongName"] = Str(e, "IfcLongName") ?? Builtin(e, BuiltInParameter.ROOM_NAME);
                item.Attributes["Description"] = Str(e, "IfcDescription") ?? Str(t.Type, "IfcDescription") ?? "";
                item.Attributes["ObjectType"] = Str(e, "IfcObjectType") ?? Str(t.Type, "IfcObjectType") ?? (t.Type?.Name ?? "");
                item.Attributes["Tag"] = tag;
                item.Attributes["GlobalId"] = Str(e, "IfcGUID") ?? "";
                if (spatial) item.Label = (item.Attributes["Name"] + " " + item.Attributes["LongName"]).Trim();

                IfcProperties.Fill(item, Values(e, false).Concat(t.Values));
                // The exporter fills IsExternal on walls from the type's Function.
                if (entity == "IFCWALL" && t.Type != null)
                {
                    var function = t.Type.get_Parameter(BuiltInParameter.FUNCTION_PARAM);
                    if (function != null && function.HasValue) item.Property("Pset_WallCommon", "IsExternal", function.AsInteger() == 1 ? "TRUE" : "FALSE");
                }

                Classify(item, e, t.Type);

                try
                {
                    foreach (var id in e.GetMaterialIds(false))
                    {
                        long k = id.Value();
                        if (!materials.TryGetValue(k, out var name)) materials[k] = name = _doc.GetElement(id)?.Name ?? "";
                        if (name.Length > 0) item.Materials.Add(name);
                    }
                }
                catch (Exception) { /* some elements have no material list */ }

                if (e.LevelId != ElementId.InvalidElementId) item.PartOf.Add("IFCBUILDINGSTOREY");
                if (e.GroupId != ElementId.InvalidElementId) item.PartOf.Add("IFCGROUP");
                if (e.AssemblyInstanceId != ElementId.InvalidElementId) item.PartOf.Add("IFCELEMENTASSEMBLY");
                if (e is FamilyInstance fi && fi.SuperComponent != null) item.PartOf.Add("IFCELEMENTASSEMBLY");

                result.Add(item);
            }
            progress?.Invoke(-1);
            return result;
        }

        /// <summary>Every parameter with a value: name, value as IFC writes it, group label.</summary>
        private static List<RevitValue> Values(Element e, bool onType)
        {
            var list = new List<RevitValue>();
            foreach (Parameter p in e.Parameters)
            {
                if (!p.HasValue) continue;
                var def = p.Definition;
                if (def == null) continue;
                string value;
                if (p.StorageType == StorageType.Double)
                {
                    var si = Compat.SiValue(p);
                    value = si.HasValue ? Math.Round(si.Value, 6).ToString("R", CultureInfo.InvariantCulture) : (p.AsValueString() ?? "");
                }
                else value = ModelData.Text(p);
                if (value.Length > 0) list.Add(new RevitValue(def.Name, value, Compat.GroupLabel(def), onType));
            }
            return list;
        }

        private static void Classify(IdsElement item, Element e, ElementType? type)
        {
#if REVIT2026_OR_GREATER
            // Revit 2026 folds Assembly Code and OmniClass into one classification code.
            var code = Builtin(type, BuiltInParameter.CLASSIFICATION_CODE);
            if (code.Length > 0) item.Classifications.Add(("Classification", code));
#else
            var assembly = Builtin(type, BuiltInParameter.UNIFORMAT_CODE);
            if (assembly.Length > 0) item.Classifications.Add(("Uniformat", assembly));
            var omni = Builtin(type, BuiltInParameter.OMNICLASS_CODE);
            if (omni.Length > 0) item.Classifications.Add(("OmniClass", omni));
#endif
            // The exporter's ClassificationCode parameters hold "[System]Code:Description".
            foreach (var owner in new[] { e, (Element?)type })
            {
                if (owner == null) continue;
                foreach (Parameter p in owner.Parameters)
                {
                    var name = p.Definition?.Name;
                    if (name == null || !name.StartsWith("ClassificationCode", StringComparison.OrdinalIgnoreCase) || p.StorageType != StorageType.String) continue;
                    var parsed = IfcProperties.ClassificationCode(p.AsString());
                    if (parsed.HasValue) item.Classifications.Add(parsed.Value);
                }
            }
        }

        private static string? Predefined(Element? e) => Str(e, "IfcExportType") ?? Str(e, "IfcPredefinedType") ?? Str(e, "IfcExportAsType");

        /// <summary>A text parameter by name, or null when missing or empty.</summary>
        private static string? Str(Element? e, string name)
        {
            var p = e?.LookupParameter(name);
            if (p == null || !p.HasValue) return null;
            var v = p.StorageType == StorageType.String ? p.AsString() : p.AsValueString();
            return string.IsNullOrWhiteSpace(v) ? null : v!.Trim();
        }

        private static string Builtin(Element? e, BuiltInParameter bip)
        {
            var p = e?.get_Parameter(bip);
            return p == null || !p.HasValue ? "" : (p.AsString() ?? p.AsValueString() ?? "");
        }
    }
}
