using System;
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
    }
}
