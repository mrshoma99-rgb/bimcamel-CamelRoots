using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Families
{
    public enum HealthStatus { NotChecked, Valid, Warning, Invalid }

    /// <summary>What the health check found for one family type.</summary>
    public sealed class HealthResult
    {
        public List<string> Errors { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        /// <summary>The family file size in MB, null when it could not be read.</summary>
        public double? SizeMb { get; set; }

        /// <summary>Invalid on any error, Warning on any warning, Valid otherwise. Messages are shown once each.</summary>
        public HealthStatus Status => Errors.Count > 0 ? HealthStatus.Invalid : Warnings.Count > 0 ? HealthStatus.Warning : HealthStatus.Valid;

        public IEnumerable<string> Messages => Errors.Concat(Warnings).Distinct();
    }

    public static class FamilyHealth
    {
        /// <summary>The checks that need no Revit: category, family, parameters, type name.</summary>
        public static void Basics(HealthResult r, bool hasCategory, bool hasFamily, int parameterCount, string typeName)
        {
            if (!hasCategory) r.Errors.Add("No valid category: edit the family and set Family Category and Parameters.");
            if (!hasFamily) r.Errors.Add("No valid family: reload the family from its original file.");
            if (parameterCount == 0) r.Warnings.Add("No parameters: reload the family from its original file.");
            if (string.IsNullOrWhiteSpace(typeName)) r.Warnings.Add("No valid type name: give the type a name in Type Properties.");
        }
    }
}
