using System;
using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Families
{
    public enum RuleOp { EqualsTo, NotEqualsTo, Contains }

    /// <summary>"Doors whose Family Name contains Fire go on the A-Doors-Fire workset."</summary>
    public sealed class WorksetRule
    {
        public string Category { get; set; } = "";
        public string Field { get; set; } = "";
        public RuleOp Op { get; set; } = RuleOp.EqualsTo;
        public string Value { get; set; } = "";
        public string Workset { get; set; } = "";

        public bool Matches(string category, IReadOnlyDictionary<string, string> fields)
        {
            if (Category.Length > 0 && !string.Equals(Category, category, StringComparison.OrdinalIgnoreCase)) return false;
            if (Field.Length == 0) return true;
            fields.TryGetValue(Field, out var v);
            v ??= "";
            switch (Op)
            {
                case RuleOp.NotEqualsTo: return !string.Equals(v, Value, StringComparison.OrdinalIgnoreCase);
                case RuleOp.Contains: return v.IndexOf(Value, StringComparison.OrdinalIgnoreCase) >= 0;
                default: return string.Equals(v, Value, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    public static class WorksetRules
    {
        /// <summary>The workset of the first rule that matches; null when none does.</summary>
        public static string? Pick(IEnumerable<WorksetRule> rules, string category, IReadOnlyDictionary<string, string> fields) =>
            rules.FirstOrDefault(r => r.Workset.Length > 0 && r.Matches(category, fields))?.Workset;

        /// <summary>One rule per line, tab separated: category, field, operator, value, workset.</summary>
        public static string Write(IEnumerable<WorksetRule> rules) =>
            "# CamelRoots workset rules\n" + string.Join("\n", rules.Select(r => string.Join("\t", Clean(r.Category), Clean(r.Field), r.Op.ToString(), Clean(r.Value), Clean(r.Workset))));

        public static List<WorksetRule> Read(string? text)
        {
            var list = new List<WorksetRule>();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                var p = line.Split('\t');
                if (p.Length < 5) continue;
                list.Add(new WorksetRule
                {
                    Category = p[0], Field = p[1],
                    Op = Enum.TryParse<RuleOp>(p[2], out var op) ? op : RuleOp.EqualsTo,
                    Value = p[3], Workset = p[4],
                });
            }
            return list;
        }

        private static string Clean(string s) => (s ?? "").Replace("\t", " ").Replace("\n", " ").Replace("\r", "");
    }
}
