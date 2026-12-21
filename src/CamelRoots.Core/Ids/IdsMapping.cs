using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CamelRoots.Core.Ids
{
    /// <summary>How an IDS property is filled when the model is exported.</summary>
    public enum MapState { Mapped, Default, NotMapped }

    /// <summary>One property the IDS asks for, and the Revit parameter chosen to fill it.</summary>
    public sealed class IdsMapRow
    {
        /// <summary>0-based specification index.</summary>
        public int Spec { get; set; }
        /// <summary>0-based requirement index.</summary>
        public int Requirement { get; set; }
        /// <summary>"2.1": 1-based specification, then 1-based requirement.</summary>
        public string Id { get; set; } = "";
        /// <summary>The IFC class in IfcDoor form, or "" when the specification names none.</summary>
        public string Entity { get; set; } = "";
        public string PropertySet { get; set; } = "";
        public string Property { get; set; } = "";
        public string DataType { get; set; } = "";
        /// <summary>The Revit categories the property applies to; filled by the caller.</summary>
        public string Categories { get; set; } = "";
        /// <summary>The chosen Revit parameter; "" when none is chosen.</summary>
        public string Parameter { get; set; } = "";

        /// <summary>
        /// True when the exporter writes this property without a mapping: the model has a
        /// parameter of the same name, which "Revit property sets" export under its group.
        /// </summary>
        public bool ExporterFills { get; set; }

        public MapState State =>
            Parameter.Length > 0 ? MapState.Mapped
            : ExporterFills || PropertySet.StartsWith("Pset_", StringComparison.OrdinalIgnoreCase) ? MapState.Default
            : MapState.NotMapped;

        /// <summary>What to show in the mapping column.</summary>
        public string Shown =>
            State == MapState.Default ? "<Default> - " + Property : State == MapState.Mapped ? Parameter : "Not mapped";

        public string Key => (PropertySet + "|" + Property + "|" + Entity).ToLowerInvariant();
    }

    /// <summary>The list of properties an IDS asks for, and which Revit parameter fills each.</summary>
    public sealed class IdsMapping
    {
        public List<IdsMapRow> Rows { get; } = new List<IdsMapRow>();

        internal static string EntityOf(IdsSpecification spec)
        {
            foreach (var f in spec.Applicability)
                if (f.Kind == FacetKind.Entity && f.Name?.Simple != null && f.Name.Enumeration.Count == 0 && f.Name.Patterns.Count == 0)
                    return IdsText.EntityName(f.Name.Simple);
            return "";
        }

        public static IdsMapping From(IdsDocument doc)
        {
            var m = new IdsMapping();
            var seen = new HashSet<string>();
            for (int si = 0; si < doc.Specifications.Count; si++)
            {
                var spec = doc.Specifications[si];
                string entity = EntityOf(spec);
                for (int ri = 0; ri < spec.Requirements.Count; ri++)
                {
                    var f = spec.Requirements[ri];
                    if (f.Kind != FacetKind.Property) continue;
                    var set = f.PropertySet?.Simple; var name = f.Name?.Simple;
                    if (set == null || name == null) continue;
                    var row = new IdsMapRow
                    {
                        Spec = si, Requirement = ri, Id = (si + 1) + "." + (ri + 1), Entity = entity,
                        PropertySet = set, Property = name, DataType = f.DataType ?? "",
                    };
                    if (seen.Add(row.Key)) m.Rows.Add(row);
                }
            }
            return m;
        }

        /// <summary>The row for a property on an IFC class (upper case or not); a row with no entity matches any class.</summary>
        public IdsMapRow? Find(string set, string property, string entityUpper)
        {
            string entity = IdsText.EntityName(entityUpper ?? "");
            IdsMapRow? any = null;
            foreach (var r in Rows)
            {
                if (!r.PropertySet.Equals(set, StringComparison.OrdinalIgnoreCase) || !r.Property.Equals(property, StringComparison.OrdinalIgnoreCase)) continue;
                if (r.Entity.Length == 0) { if (any == null) any = r; }
                else if (r.Entity.Equals(entity, StringComparison.OrdinalIgnoreCase)) return r;
            }
            return any;
        }

        /// <summary>One line per chosen parameter: key, tab, parameter.</summary>
        public string Save()
        {
            var sb = new StringBuilder();
            foreach (var r in Rows.Where(r => r.Parameter.Length > 0)) sb.Append(r.Key).Append('\t').Append(r.Parameter).Append('\n');
            return sb.ToString();
        }

        public void Load(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string key = line.Substring(0, tab), param = line.Substring(tab + 1);
                foreach (var r in Rows) if (r.Key == key) r.Parameter = param;
            }
        }

        /// <summary>Copies each mapped parameter's value into its IFC property on the element.</summary>
        public void Apply(IdsElement e)
        {
            string entity = IdsText.EntityName(e.Entity);
            foreach (var r in Rows)
            {
                if (r.State != MapState.Mapped) continue;
                if (r.Entity.Length > 0 && !r.Entity.Equals(entity, StringComparison.OrdinalIgnoreCase)) continue;
                if (e.Raw.TryGetValue(r.Parameter, out var value) && value.Length > 0)
                    e.Property(r.PropertySet, r.Property, IfcProperties.Bool(value));
            }
        }

        public int Count(MapState s) => Rows.Count(r => r.State == s);
    }

    /// <summary>The user-defined property set file that Revit's IFC exporter reads.</summary>
    public static class IdsPsetFile
    {
        public static string Write(IdsMapping m)
        {
            var sb = new StringBuilder();
            sb.Append("# User Defined PropertySet Definition File\n");
            sb.Append("# Written by BIMCamel CamelRoots from an IDS mapping\n");
            sb.Append("#\n");
            var mapped = m.Rows.Where(r => r.State == MapState.Mapped).ToList();
            var sets = new List<string>();
            foreach (var r in mapped) if (!sets.Any(s => s.Equals(r.PropertySet, StringComparison.OrdinalIgnoreCase))) sets.Add(r.PropertySet);
            foreach (var set in sets)
            {
                var rows = mapped.Where(r => r.PropertySet.Equals(set, StringComparison.OrdinalIgnoreCase)).ToList();
                var entities = rows.Any(r => r.Entity.Length == 0)
                    ? new List<string> { "IfcBuildingElement" }
                    : rows.Select(r => r.Entity).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                sb.Append("PropertySet:\t").Append(set).Append("\tI\t").Append(string.Join(",", entities)).Append('\n');
                var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in rows)
                    if (done.Add(r.Property))
                        sb.Append('\t').Append(r.Property).Append('\t').Append(ExporterType(r.DataType)).Append('\t').Append(r.Parameter).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>The data type name the exporter's property set file uses for an IDS data type.</summary>
        public static string ExporterType(string idsDataType)
        {
            switch ((idsDataType ?? "").Trim().ToUpperInvariant())
            {
                case "IFCLABEL": return "Label";
                case "IFCTEXT": return "Text";
                case "IFCIDENTIFIER": return "Identifier";
                case "IFCBOOLEAN": return "Boolean";
                case "IFCLOGICAL": return "Logical";
                case "IFCINTEGER": case "IFCCOUNTMEASURE": return "Integer";
                case "IFCREAL": case "IFCNUMERICMEASURE": return "Real";
                case "IFCLENGTHMEASURE": return "Length";
                case "IFCPOSITIVELENGTHMEASURE": return "PositiveLength";
                case "IFCAREAMEASURE": return "Area";
                case "IFCVOLUMEMEASURE": return "Volume";
                case "IFCPLANEANGLEMEASURE": return "PlaneAngle";
                case "IFCTHERMALTRANSMITTANCEMEASURE": return "ThermalTransmittance";
                case "IFCPOSITIVERATIOMEASURE": return "PositiveRatio";
                case "IFCRATIOMEASURE": return "Ratio";
                default: return "Text";
            }
        }
    }

    /// <summary>A Revit parameter to create for an IDS property nothing fills yet.</summary>
    public sealed class IdsParamRow
    {
        public bool Create { get; set; } = true;
        public string Id { get; set; } = "";
        public string IfcProperty { get; set; } = "";
        public string IfcEntity { get; set; } = "";
        public string Name { get; set; } = "";
        public List<string> Categories { get; set; } = new List<string>();
        public bool Instance { get; set; } = true;
        public string RevitType { get; set; } = "Text";
        public string Group { get; set; } = "Other";
    }

    public static class IdsParamPlan
    {
        /// <summary>One row per unmapped property. <paramref name="categoriesForEntity"/> gets the IFC class upper case ("IFCDOOR", or "" when none).</summary>
        public static List<IdsParamRow> For(IdsMapping m, Func<string, IEnumerable<string>> categoriesForEntity)
        {
            var list = new List<IdsParamRow>();
            var seen = new HashSet<string>();
            foreach (var r in m.Rows)
            {
                if (r.State != MapState.NotMapped || !seen.Add(r.Key)) continue;
                list.Add(new IdsParamRow
                {
                    Id = r.Id, IfcProperty = r.Property, IfcEntity = r.Entity, Name = r.Property,
                    Categories = (categoriesForEntity(r.Entity.ToUpperInvariant()) ?? Enumerable.Empty<string>()).ToList(),
                    RevitType = RevitType(r.DataType),
                });
            }
            return list;
        }

        public static string RevitType(string idsDataType)
        {
            var t = (idsDataType ?? "").Trim().ToUpperInvariant();
            if (t == "IFCBOOLEAN" || t == "IFCLOGICAL") return "YesNo";
            if (t == "IFCINTEGER" || t == "IFCCOUNTMEASURE") return "Integer";
            if (t == "IFCREAL" || t == "IFCNUMERICMEASURE" || t == "IFCRATIOMEASURE" || t == "IFCPOSITIVERATIOMEASURE") return "Number";
            if (t == "IFCLENGTHMEASURE" || t == "IFCPOSITIVELENGTHMEASURE") return "Length";
            if (t == "IFCAREAMEASURE") return "Area";
            if (t == "IFCVOLUMEMEASURE") return "Volume";
            if (t.Contains("ANGLE")) return "Angle";
            return "Text";
        }
    }
}
