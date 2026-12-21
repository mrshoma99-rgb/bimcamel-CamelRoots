using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CamelRoots.Core.Text;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Audit
{
    /// <summary>How many placed instances one family type has.</summary>
    public sealed class TypeUse
    {
        public TypeUse(long familyId, string family, long typeId, string type, string category, int instances, bool inPlace = false)
        {
            FamilyId = familyId; Family = family; TypeId = typeId; Type = type; Category = category; Instances = instances; InPlace = inPlace;
        }

        public long FamilyId { get; }
        public string Family { get; }
        public long TypeId { get; }
        public string Type { get; }
        public string Category { get; }
        public int Instances { get; }
        /// <summary>In-place families are model content, not library content, and are never purged.</summary>
        public bool InPlace { get; }
    }

    /// <summary>One thing to delete: a whole family, or one unused type of a family that is still used.</summary>
    public sealed class PurgeTarget
    {
        public PurgeTarget(long id, string family, string type, string category, bool wholeFamily, int types)
        {
            Id = id; Family = family; Type = type; Category = category; WholeFamily = wholeFamily; Types = types;
        }

        /// <summary>The family's id when <see cref="WholeFamily"/>, otherwise the type's.</summary>
        public long Id { get; }
        public string Family { get; }
        /// <summary>Empty for a whole family.</summary>
        public string Type { get; }
        public string Category { get; }
        public bool WholeFamily { get; }
        /// <summary>How many types go with it: all of the family's, or 1.</summary>
        public int Types { get; }
    }

    public static class PurgePlan
    {
        /// <summary>
        /// Loadable families with no placed instance are deleted whole (Revit won't delete a
        /// family's last type on its own); in used families each unused type is deleted.
        /// </summary>
        public static List<PurgeTarget> Plan(IEnumerable<TypeUse> uses)
        {
            var result = new List<PurgeTarget>();
            foreach (var family in uses.Where(u => !u.InPlace).GroupBy(u => u.FamilyId))
            {
                var types = family.ToList();
                var first = types[0];
                if (types.All(t => t.Instances == 0))
                {
                    result.Add(new PurgeTarget(first.FamilyId, first.Family, "", first.Category, true, types.Count));
                    continue;
                }
                foreach (var t in types.Where(t => t.Instances == 0))
                    result.Add(new PurgeTarget(t.TypeId, t.Family, t.Type, t.Category, false, 1));
            }
            return result
                .OrderBy(t => t.Category, NaturalComparer.Instance)
                .ThenBy(t => t.Family, NaturalComparer.Instance)
                .ThenBy(t => t.Type, NaturalComparer.Instance)
                .ToList();
        }
    }

    /// <summary>One Revit warning, as the model reports it.</summary>
    public sealed class WarningRecord
    {
        public WarningRecord(string description, IReadOnlyList<long> elements)
        {
            Description = description ?? "";
            Elements = elements;
        }

        public string Description { get; }
        public IReadOnlyList<long> Elements { get; }
    }

    /// <summary>All warnings with the same text, and every element they involve.</summary>
    public sealed class WarningGroup
    {
        public WarningGroup(string description, int count, List<long> elements)
        {
            Description = description; Count = count; Elements = elements;
        }

        public string Description { get; }
        public int Count { get; }
        public List<long> Elements { get; }
    }

    public static class Warnings
    {
        /// <summary>Group by text, most frequent first; element ids are distinct, in first-seen order.</summary>
        public static List<WarningGroup> Group(IEnumerable<WarningRecord> warnings)
        {
            var order = new List<string>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var ids = new Dictionary<string, List<long>>(StringComparer.Ordinal);
            var seen = new Dictionary<string, HashSet<long>>(StringComparer.Ordinal);
            foreach (var w in warnings)
            {
                var key = w.Description.Trim();
                if (!counts.ContainsKey(key))
                {
                    order.Add(key);
                    counts[key] = 0;
                    ids[key] = new List<long>();
                    seen[key] = new HashSet<long>();
                }
                counts[key]++;
                foreach (var e in w.Elements) if (seen[key].Add(e)) ids[key].Add(e);
            }
            return order
                .Select((k, i) => (Group: new WarningGroup(k, counts[k], ids[k]), At: i))
                .OrderByDescending(x => x.Group.Count).ThenBy(x => x.At)
                .Select(x => x.Group)
                .ToList();
        }
    }

    /// <summary>A view that is on no sheet, for the audit list.</summary>
    public sealed class LooseView
    {
        public LooseView(long id, string name, string kind) { Id = id; Name = name; Kind = kind; }
        public long Id { get; }
        public string Name { get; }
        public string Kind { get; }
    }

    /// <summary>Everything the audit found, written as one workbook.</summary>
    public sealed class AuditResult
    {
        public string Model { get; set; } = "";
        public DateTime When { get; set; } = DateTime.Now;
        public List<PurgeTarget> Unused { get; } = new List<PurgeTarget>();
        public List<LooseView> LooseViews { get; } = new List<LooseView>();
        public List<WarningGroup> Warnings { get; } = new List<WarningGroup>();
        public int UnusedTypes => Unused.Sum(u => u.Types);
        public int WarningCount => Warnings.Sum(w => w.Count);

        public void Write(Stream output)
        {
            using var w = new XlsxWriter(output);
            var c = CultureInfo.InvariantCulture;

            w.BeginSheet("Summary", new SheetOptions { ColumnWidths = new double[] { 34, 60 } });
            w.WriteRow(new[] { new XlsxCell("CamelRoots Model Audit", CellStyle.Bold), new XlsxCell("A BIMCamel tool. https://bimcamel.com") });
            w.WriteRow(new XlsxCell[] { "Model", Model });
            w.WriteRow(new XlsxCell[] { "Audited", When.ToString("yyyy-MM-dd HH:mm", c) });
            w.WriteRow(new XlsxCell[0]);
            w.WriteRow(new[] { new XlsxCell("Unused families", CellStyle.Bold), new XlsxCell(Unused.Count(u => u.WholeFamily)) });
            w.WriteRow(new[] { new XlsxCell("Unused types (all together)", CellStyle.Bold), new XlsxCell(UnusedTypes) });
            w.WriteRow(new[] { new XlsxCell("Views on no sheet", CellStyle.Bold), new XlsxCell(LooseViews.Count) });
            w.WriteRow(new[] { new XlsxCell("Warnings", CellStyle.Bold), new XlsxCell(WarningCount) });
            w.WriteRow(new[] { new XlsxCell("Kinds of warning", CellStyle.Bold), new XlsxCell(Warnings.Count) });

            w.BeginSheet("Unused families", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 5, ColumnWidths = new double[] { 24, 40, 32, 16, 12 } });
            w.WriteRow(Header("Category", "Family", "Type", "What goes", "Element Id"));
            foreach (var u in Unused)
                w.WriteRow(new[] { new XlsxCell(u.Category), new XlsxCell(u.Family), new XlsxCell(u.Type), new XlsxCell(u.WholeFamily ? "Whole family, " + u.Types.ToString(c) + " types" : "Type"), new XlsxCell(u.Id, CellStyle.Identity) });

            w.BeginSheet("Views on no sheet", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 3, ColumnWidths = new double[] { 48, 22, 12 } });
            w.WriteRow(Header("View", "Kind", "Element Id"));
            foreach (var v in LooseViews)
                w.WriteRow(new[] { new XlsxCell(v.Name), new XlsxCell(v.Kind), new XlsxCell(v.Id, CellStyle.Identity) });

            w.BeginSheet("Warnings", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 3, ColumnWidths = new double[] { 90, 10, 60 } });
            w.WriteRow(Header("Warning", "Count", "Element Ids"));
            foreach (var g in Warnings)
                w.WriteRow(new[] { new XlsxCell(g.Description, CellStyle.Wrap), new XlsxCell(g.Count), new XlsxCell(string.Join(", ", g.Elements.Take(200).Select(e => e.ToString(c))) + (g.Elements.Count > 200 ? ", …" : "")) });
        }

        private static XlsxCell[] Header(params string[] names) => names.Select(n => new XlsxCell(n, CellStyle.Header)).ToArray();
    }
}
