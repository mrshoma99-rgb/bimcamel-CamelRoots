using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace CamelRoots.Host
{
    /// <summary>
    /// The handful of Revit API calls that changed between 2020 and 2027, behind one name each.
    /// Every #if in the add-in should live in this file.
    /// </summary>
    internal static class Compat
    {
        /// <summary>An element id as a 64-bit number (Revit 2024 widened ids from int to long).</summary>
        public static long Value(this ElementId id)
        {
#if REVIT2024_OR_GREATER
            return id.Value;
#else
            return id.IntegerValue;
#endif
        }

        /// <summary>Ids Revit itself would purge (Revit 2024+); null where the API has no such list.</summary>
        public static HashSet<long>? UnusedElements(Document doc)
        {
#if REVIT2024_OR_GREATER
            try { return new HashSet<long>(doc.GetUnusedElements(new HashSet<ElementId>()).Select(i => i.Value)); }
            catch (Exception) { return null; }
#else
            return null;
#endif
        }

        public static bool IsInternalSchedule(ViewSchedule vs) => vs.IsInternalKeynoteSchedule;

        public static ElementId Id(long value)
        {
#if REVIT2024_OR_GREATER
            return new ElementId(value);
#else
            return new ElementId(checked((int)value));
#endif
        }

        public static BuiltInCategory BuiltIn(this Category category)
        {
#if REVIT2023_OR_GREATER
            return category.BuiltInCategory;
#else
            return (BuiltInCategory)category.Id.IntegerValue;
#endif
        }

        /// <summary>Whether a parameter definition is a Yes/No.</summary>
        public static bool IsYesNo(Definition definition)
        {
#if REVIT2022_OR_GREATER
            try { return definition.GetDataType() == SpecTypeId.Boolean.YesNo; }
            catch (Exception) { return false; }
#else
            return definition.ParameterType == ParameterType.YesNo;
#endif
        }

        /// <summary>The parameter's group label ("Identity Data", "Dimensions"), for sorting and display.</summary>
        public static string GroupLabel(Definition definition)
        {
            try
            {
#if REVIT2022_OR_GREATER
                var group = definition.GetGroupTypeId();
                return group == null || string.IsNullOrEmpty(group.TypeId) ? "Other" : LabelUtils.GetLabelForGroup(group);
#else
                return LabelUtils.GetLabelFor(definition.ParameterGroup);
#endif
            }
            catch (Exception)
            {
                return "Other";
            }
        }

        /// <summary>
        /// A length, area, volume or angle in SI units (m, m², m³, rad), as IDS compares them;
        /// null for any other kind, which is then compared as Revit shows it.
        /// </summary>
        public static double? SiValue(Parameter p)
        {
            try
            {
                double v = p.AsDouble();
#if REVIT2022_OR_GREATER
                var spec = p.Definition.GetDataType();
                if (spec == SpecTypeId.Length) return v * 0.3048;
                if (spec == SpecTypeId.Area) return v * 0.09290304;
                if (spec == SpecTypeId.Volume) return v * 0.028316846592;
                if (spec == SpecTypeId.Angle) return v;
#else
                switch (p.Definition.ParameterType)
                {
                    case ParameterType.Length: return v * 0.3048;
                    case ParameterType.Area: return v * 0.09290304;
                    case ParameterType.Volume: return v * 0.028316846592;
                    case ParameterType.Angle: return v;
                }
#endif
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The parameter's data type as Revit labels it ("Text", "Length", "Yes/No").</summary>
        public static string DataTypeLabel(Definition definition)
        {
            try
            {
#if REVIT2022_OR_GREATER
                var spec = definition.GetDataType();
                if (spec == null || string.IsNullOrEmpty(spec.TypeId)) return "";
                if (Category.IsBuiltInCategory(spec)) return "Family type";
                return LabelUtils.GetLabelForSpec(spec);
#else
                return LabelUtils.GetLabelFor(definition.ParameterType);
#endif
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// <summary>Every "group parameter under" choice: its label and the API value (a ForgeTypeId from 2022, a BuiltInParameterGroup before).</summary>
        public static System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, object>> ParameterGroups()
        {
            var list = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, object>>();
            var seen = new System.Collections.Generic.HashSet<string>();
#if REVIT2022_OR_GREATER
            foreach (var g in ParameterUtils.GetAllBuiltInGroups())
            {
                string label;
                try { label = LabelUtils.GetLabelForGroup(g); } catch (Exception) { continue; }
                if (label.Length > 0 && seen.Add(label)) list.Add(new System.Collections.Generic.KeyValuePair<string, object>(label, g));
            }
#else
            foreach (BuiltInParameterGroup g in Enum.GetValues(typeof(BuiltInParameterGroup)))
            {
                if (g == BuiltInParameterGroup.INVALID) continue;
                string label;
                try { label = LabelUtils.GetLabelFor(g); } catch (Exception) { continue; }
                if (label.Length > 0 && seen.Add(label)) list.Add(new System.Collections.Generic.KeyValuePair<string, object>(label, g));
            }
#endif
            list.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        /// <summary>Bind a definition under a group from <see cref="ParameterGroups"/>; re-binds when it is already bound.</summary>
        public static bool Bind(Document doc, Definition definition, Binding binding, object group)
        {
            var map = doc.ParameterBindings;
#if REVIT2022_OR_GREATER
            var g = (ForgeTypeId)group;
#else
            var g = (BuiltInParameterGroup)group;
#endif
            return map.Insert(definition, binding, g) || map.ReInsert(definition, binding, g);
        }

        /// <summary>Whether the PDF exporter is in the API (Revit 2022 and later).</summary>
        public const bool HasPdfExport =
#if REVIT2022_OR_GREATER
            true;
#else
            false;
#endif

        /// <summary>
        /// Whether Revit's own UI is dark: Revit 2024 added a dark theme. Null on earlier
        /// releases, which are always light.
        /// </summary>
        public static bool? RevitIsDark()
        {
#if REVIT2024_OR_GREATER
            try { return Autodesk.Revit.UI.UIThemeManager.CurrentTheme == Autodesk.Revit.UI.UITheme.Dark; }
            catch (System.Exception) { return null; }
#else
            return null;
#endif
        }

        /// <summary>The Revit release this DLL was built for, e.g. "2024".</summary>
        public static string BuiltFor =>
#if REVIT2027_OR_GREATER
            "2027";
#elif REVIT2026_OR_GREATER
            "2026";
#elif REVIT2025_OR_GREATER
            "2025";
#elif REVIT2024_OR_GREATER
            "2024";
#elif REVIT2023_OR_GREATER
            "2023";
#elif REVIT2022_OR_GREATER
            "2022";
#elif REVIT2021_OR_GREATER
            "2021";
#else
            "2020";
#endif

        /// <summary>Image import options; 2021 added the source and relative-path arguments.</summary>
        public static ImageTypeOptions ImageOptions(string path)
        {
#if REVIT2021_OR_GREATER
            return new ImageTypeOptions(path, false, ImageTypeSource.Import);
#else
            return new ImageTypeOptions(path);
#endif
        }
    }
}
