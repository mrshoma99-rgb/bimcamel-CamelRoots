using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CamelRoots.Core.Ids;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel
    {
        // ── IDS Checker ──

        public List<IdsElement> IdsElements(Scope scope, Action<double>? progress = null)
        {
            var list = new List<IdsElement>();
            foreach (var e in _elements.Values.OrderBy(x => x.Id))
            {
                if (e.Category.IsAnnotation) continue;
                if (scope == Scope.ActiveView && !e.InView) continue;
                if (scope == Scope.Selection && !SelectionIds.Contains(e.Id)) continue;
                var (entity, predefined) = IfcMapping.For(e.Category.Name, null);
                var tag = e.Id.ToString(CultureInfo.InvariantCulture);
                var item = new IdsElement { Id = e.Id, Label = e.Family + ":" + e.Type, Entity = entity, PredefinedType = predefined };
                item.Attributes["Name"] = e.Family + ":" + e.Type + ":" + tag;
                item.Attributes["ObjectType"] = e.Type;
                item.Attributes["Tag"] = tag;
                item.PartOf.Add("IFCBUILDINGSTOREY");
                var values = new List<RevitValue>();
                switch (e.Category.Name)
                {
                    case "Doors":
                        // Most doors carry a rating from the list; a few have none, a few the wrong one.
                        var rating = e.Id % 9 == 0 ? "" : e.Id % 13 == 0 ? "EI90" : e.Id % 2 == 0 ? "EI30" : "EI60";
                        values.Add(new RevitValue("FireRating", rating, "Identity Data", true));
                        values.Add(new RevitValue("Comments", e.Id % 5 == 0 ? "" : "RAL 9010", "Identity Data"));
                        values.Add(new RevitValue("Dry Wall Frame", e.Id % 7 == 0 ? "" : "Yes", "Construction", true));
                        item.Materials.Add("Door - Frame");
                        break;
                    case "Walls":
                        bool exterior = e.Type.StartsWith("Exterior", StringComparison.Ordinal);
                        values.Add(new RevitValue("Width", exterior ? (e.Id % 11 == 0 ? "0.2" : "0.29") : e.Type.Contains("138") ? "0.138" : "0.1", "Dimensions", true));
                        item.Property("Pset_WallCommon", "IsExternal", exterior ? "TRUE" : "FALSE");
                        if (exterior && e.Id % 4 != 0) item.Classifications.Add(("Uniclass", "EF_25_10"));
                        item.Materials.Add(exterior ? "Brick, Common" : "Gypsum Wall Board");
                        break;
                    case "Rooms":
                        var number = (100 + (int)(e.Id % 48)).ToString(CultureInfo.InvariantCulture);
                        item.Label = number + " " + (e.Id % 17 == 0 ? "" : "Office");
                        item.Attributes["Name"] = e.Id % 17 == 0 ? "" : number;
                        item.Attributes["LongName"] = e.Id % 17 == 0 ? "" : "Office";
                        break;
                    case "Windows":
                        values.Add(new RevitValue("Frame Material", e.Id % 4 == 0 ? "PVC" : "Wood", "Materials and Finishes", true));
                        if (e.Id % 3 != 0) item.Classifications.Add(("Uniclass", "Pr_30_59_98"));
                        break;
                }
                item.Category = e.Category.Name;
                IfcProperties.Fill(item, values);
                list.Add(item);
            }
            return list;
        }

        public Dictionary<string, List<string>> IfcCategories()
        {
            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in _categories.Where(c => !c.IsAnnotation))
            {
                var (entity, _) = IfcMapping.For(c.Name, null);
                if (entity.Length == 0) continue;
                if (!map.TryGetValue(entity, out var list)) map[entity] = list = new List<string>();
                list.Add(c.Name);
            }
            return map;
        }

        public List<string> MappableParameters(IReadOnlyCollection<string> categories) => new List<string>
        {
            "Assembly Code", "Comments", "Cost", "Description", "Dry Wall Frame", "Finish", "Fire Rating", "Frame Material", "Head Height",
            "Manufacturer", "Mark", "Model", "Sill Height", "Type Comments", "Type Mark", "URL",
        };

        public WriteResult CreateIdsParameters(IReadOnlyList<IdsParamRow> rows) => new WriteResult { Written = rows.Count };

        public WriteResult ExportIdsIfc(IfcSettings settings, bool activeView, string psetFile, string path) => new WriteResult { Written = 1 };

        public WriteResult BoxAround(IReadOnlyCollection<long> ids) => new WriteResult { Written = 1 };

        /// <summary>A handover IDS for the sample building, as a client might send it.</summary>
        internal const string SampleIds = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<ids xmlns=""http://standards.buildingsmart.org/IDS"" xmlns:xs=""http://www.w3.org/2001/XMLSchema"">
  <info><title>Riverside Office handover</title><author>client@example.com</author><version>1.2</version></info>
  <specifications>
    <specification name=""Doors have a fire rating"" ifcVersion=""IFC4"">
      <applicability minOccurs=""1"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCDOOR</simpleValue></name></entity></applicability>
      <requirements><property><propertySet><simpleValue>Pset_DoorCommon</simpleValue></propertySet><baseName><simpleValue>FireRating</simpleValue></baseName>
        <value><xs:restriction base=""xs:string""><xs:enumeration value=""EI30""/><xs:enumeration value=""EI60""/></xs:restriction></value></property></requirements>
    </specification>
    <specification name=""External walls are at least 250 mm thick"" ifcVersion=""IFC4"">
      <applicability minOccurs=""0"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCWALL</simpleValue></name></entity>
        <property><propertySet><simpleValue>Pset_WallCommon</simpleValue></propertySet><baseName><simpleValue>IsExternal</simpleValue></baseName><value><simpleValue>TRUE</simpleValue></value></property></applicability>
      <requirements><property><propertySet><simpleValue>Dimensions</simpleValue></propertySet><baseName><simpleValue>Width</simpleValue></baseName>
        <value><xs:restriction base=""xs:double""><xs:minInclusive value=""0.25""/></xs:restriction></value></property></requirements>
    </specification>
    <specification name=""External walls carry a Uniclass code"" ifcVersion=""IFC4"">
      <applicability minOccurs=""0"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCWALL</simpleValue></name></entity>
        <property><propertySet><simpleValue>Pset_WallCommon</simpleValue></propertySet><baseName><simpleValue>IsExternal</simpleValue></baseName><value><simpleValue>TRUE</simpleValue></value></property></applicability>
      <requirements><classification><system><simpleValue>Uniclass</simpleValue></system><value><xs:restriction base=""xs:string""><xs:pattern value=""EF_25_\d{2}""/></xs:restriction></value></classification></requirements>
    </specification>
    <specification name=""Door finishes for the handover"" ifcVersion=""IFC4"" instructions=""The client's facility team reads these from the IFC."">
      <applicability minOccurs=""1"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCDOOR</simpleValue></name></entity></applicability>
      <requirements>
        <property dataType=""IFCLABEL""><propertySet><simpleValue>CustomPset_Door</simpleValue></propertySet><baseName><simpleValue>Internal Face Color</simpleValue></baseName>
          <value><xs:restriction base=""xs:string""><xs:pattern value=""RAL \d{4}""/></xs:restriction></value></property>
        <property dataType=""IFCLABEL""><propertySet><simpleValue>CustomPset_Door</simpleValue></propertySet><baseName><simpleValue>Exterior Face Color</simpleValue></baseName></property>
        <property dataType=""IFCBOOLEAN""><propertySet><simpleValue>Pset_DoorCommon</simpleValue></propertySet><baseName><simpleValue>SelfClosing</simpleValue></baseName></property>
      </requirements>
    </specification>
    <specification name=""Windows state their frame"" ifcVersion=""IFC4"">
      <applicability minOccurs=""1"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCWINDOW</simpleValue></name></entity></applicability>
      <requirements>
        <property dataType=""IFCLABEL""><propertySet><simpleValue>CustomPset_WindowGroup</simpleValue></propertySet><baseName><simpleValue>Framing Material</simpleValue></baseName>
          <value><xs:restriction base=""xs:string""><xs:enumeration value=""Wood""/><xs:enumeration value=""Metal""/><xs:enumeration value=""Concrete""/></xs:restriction></value></property>
        <property dataType=""IFCLABEL""><propertySet><simpleValue>CustomPset_WindowGroup</simpleValue></propertySet><baseName><simpleValue>Window Brand</simpleValue></baseName></property>
        <classification><system><simpleValue>Uniclass</simpleValue></system></classification>
      </requirements>
    </specification>
    <specification name=""Every space is named"" ifcVersion=""IFC4"">
      <applicability minOccurs=""1"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCSPACE</simpleValue></name></entity></applicability>
      <requirements><attribute><name><simpleValue>Name</simpleValue></name></attribute><attribute><name><simpleValue>LongName</simpleValue></name></attribute></requirements>
    </specification>
    <specification name=""Furniture is on a storey"" ifcVersion=""IFC4"">
      <applicability minOccurs=""0"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCFURNITURE</simpleValue></name></entity></applicability>
      <requirements><partOf relation=""IFCRELCONTAINEDINSPATIALSTRUCTURE""><entity><name><simpleValue>IFCBUILDINGSTOREY</simpleValue></name></entity></partOf></requirements>
    </specification>
    <specification name=""No proxies"" ifcVersion=""IFC4"">
      <applicability minOccurs=""0"" maxOccurs=""0""><entity><name><simpleValue>IFCBUILDINGELEMENTPROXY</simpleValue></name></entity></applicability>
      <requirements/>
    </specification>
    <specification name=""Curtain panels are glazed"" ifcVersion=""IFC4"">
      <applicability minOccurs=""0"" maxOccurs=""unbounded""><entity><name><simpleValue>IFCPLATE</simpleValue></name></entity></applicability>
      <requirements><material><value><simpleValue>Glass</simpleValue></value></material></requirements>
    </specification>
  </specifications>
</ids>";
    }
}
