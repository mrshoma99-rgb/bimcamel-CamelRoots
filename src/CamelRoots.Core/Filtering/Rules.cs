using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;

namespace CamelRoots.Core.Filtering
{
    /// <summary>How a condition compares a parameter with its value.</summary>
    public enum Op
    {
        Equals = 0,
        NotEquals = 1,
        Contains = 2,
        NotContains = 3,
        BeginsWith = 4,
        EndsWith = 5,
        Greater = 6,
        GreaterOrEqual = 7,
        Less = 8,
        LessOrEqual = 9,
        HasValue = 10,
        HasNoValue = 11,
        Matches = 12,
        /// <summary>The element does not carry the parameter at all.</summary>
        Missing = 13,
        NotBeginsWith = 14,
        NotEndsWith = 15,
    }

    /// <summary>Supplies an element's parameter values to the rule engine, as display text.</summary>
    public interface IValueSource
    {
        /// <summary>
        /// The parameter's display value. Return false when the element has no such parameter;
        /// return true with null or empty when it has one with no value.
        /// </summary>
        bool TryGet(string parameter, out string? value);
    }

    /// <summary>A value source over a dictionary, for tests and for cached rows.</summary>
    public sealed class DictionarySource : IValueSource
    {
        private readonly IDictionary<string, string?> _values;

        public DictionarySource(IDictionary<string, string?> values) { _values = values; }

        public bool TryGet(string parameter, out string? value) => _values.TryGetValue(parameter, out value);
    }

    /// <summary>One test: parameter, operator, value.</summary>
    [DataContract(Name = "condition", Namespace = "")]
    public sealed class Condition
    {
        private Regex? _regex;
        private string? _regexFor;

        public Condition() { }

        public Condition(string parameter, Op op, string? value = null)
        {
            Parameter = parameter;
            Op = op;
            Value = value ?? string.Empty;
        }

        [DataMember(Name = "parameter", Order = 0)] public string Parameter { get; set; } = string.Empty;
        [DataMember(Name = "op", Order = 1)] public Op Op { get; set; }
        [DataMember(Name = "value", Order = 2)] public string Value { get; set; } = string.Empty;
        [DataMember(Name = "caseSensitive", Order = 3, EmitDefaultValue = false)] public bool CaseSensitive { get; set; }

        public bool NeedsValue => Op != Op.HasValue && Op != Op.HasNoValue && Op != Op.Missing;

        public bool Evaluate(IValueSource source)
        {
            bool has = source.TryGet(Parameter, out var raw);
            if (Op == Op.Missing) return !has;
            if (!has) return Op == Op.NotEquals || Op == Op.NotContains || Op == Op.NotBeginsWith || Op == Op.NotEndsWith;

            var text = raw ?? string.Empty;
            var cmp = CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

            switch (Op)
            {
                case Op.HasValue: return text.Trim().Length > 0;
                case Op.HasNoValue: return text.Trim().Length == 0;
                case Op.Equals: return EqualsValue(text, cmp);
                case Op.NotEquals: return !EqualsValue(text, cmp);
                case Op.Contains: return text.IndexOf(Value, cmp) >= 0;
                case Op.NotContains: return text.IndexOf(Value, cmp) < 0;
                case Op.BeginsWith: return text.StartsWith(Value, cmp);
                case Op.EndsWith: return text.EndsWith(Value, cmp);
                case Op.NotBeginsWith: return !text.StartsWith(Value, cmp);
                case Op.NotEndsWith: return !text.EndsWith(Value, cmp);
                case Op.Matches: return RegexFor().IsMatch(text);
                case Op.Greater:
                case Op.GreaterOrEqual:
                case Op.Less:
                case Op.LessOrEqual:
                    return CompareNumbers(text);
                default: return false;
            }
        }

        private bool EqualsValue(string text, StringComparison cmp)
        {
            if (string.Equals(text.Trim(), Value.Trim(), cmp)) return true;
            // "3000 mm" equals "3000": numbers compare as numbers when both sides are numbers.
            return Numbers.TryParse(text, out var a) && Numbers.TryParse(Value, out var b) && Numbers.Close(a, b);
        }

        private bool CompareNumbers(string text)
        {
            if (Numbers.TryParse(text, out var a) && Numbers.TryParse(Value, out var b))
            {
                switch (Op)
                {
                    case Op.Greater: return a > b && !Numbers.Close(a, b);
                    case Op.GreaterOrEqual: return a > b || Numbers.Close(a, b);
                    case Op.Less: return a < b && !Numbers.Close(a, b);
                    default: return a < b || Numbers.Close(a, b);
                }
            }

            // Text that is not a number compares naturally, so "Level 10" > "Level 9".
            int c = Text.NaturalComparer.Instance.Compare(text.Trim(), Value.Trim());
            switch (Op)
            {
                case Op.Greater: return c > 0;
                case Op.GreaterOrEqual: return c >= 0;
                case Op.Less: return c < 0;
                default: return c <= 0;
            }
        }

        private Regex RegexFor()
        {
            if (_regex != null && _regexFor == Value) return _regex;
            try
            {
                _regex = new Regex(Value, RegexOptions.CultureInvariant | (CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase), TimeSpan.FromMilliseconds(100));
            }
            catch (ArgumentException)
            {
                _regex = new Regex(Regex.Escape(Value), RegexOptions.IgnoreCase);
            }
            _regexFor = Value;
            return _regex;
        }

        public override string ToString() => Parameter + " " + Describe(Op) + (NeedsValue ? " " + Value : string.Empty);

        public static string Describe(Op op) => op switch
        {
            Op.Equals => "equals",
            Op.NotEquals => "does not equal",
            Op.Contains => "contains",
            Op.NotContains => "does not contain",
            Op.BeginsWith => "begins with",
            Op.EndsWith => "ends with",
            Op.NotBeginsWith => "does not begin with",
            Op.NotEndsWith => "does not end with",
            Op.Greater => "is greater than",
            Op.GreaterOrEqual => "is at least",
            Op.Less => "is less than",
            Op.LessOrEqual => "is at most",
            Op.HasValue => "has a value",
            Op.HasNoValue => "has no value",
            Op.Matches => "matches pattern",
            Op.Missing => "is not present",
            _ => op.ToString(),
        };
    }

    /// <summary>Conditions joined by AND (all) or OR (any), with nested groups.</summary>
    [DataContract(Name = "group", Namespace = "")]
    public sealed class RuleGroup
    {
        [DataMember(Name = "all", Order = 0)] public bool MatchAll { get; set; } = true;
        [DataMember(Name = "conditions", Order = 1)] public List<Condition> Conditions { get; set; } = new List<Condition>();
        [DataMember(Name = "groups", Order = 2, EmitDefaultValue = false)] public List<RuleGroup>? Groups { get; set; }

        public bool IsEmpty => Conditions.Count == 0 && (Groups == null || Groups.Count == 0);

        /// <summary>An empty group matches everything.</summary>
        public bool Evaluate(IValueSource source)
        {
            if (IsEmpty) return true;

            foreach (var c in Conditions)
            {
                if (string.IsNullOrEmpty(c.Parameter)) continue;
                bool hit = c.Evaluate(source);
                if (MatchAll && !hit) return false;
                if (!MatchAll && hit) return true;
            }

            if (Groups != null)
            {
                foreach (var g in Groups)
                {
                    bool hit = g.Evaluate(source);
                    if (MatchAll && !hit) return false;
                    if (!MatchAll && hit) return true;
                }
            }

            return MatchAll;
        }

        /// <summary>
        /// The ids whose values pass the rules, in their given order. Rules with no filled-in
        /// condition pass every id, so a blank row just added never hides everything.
        /// </summary>
        public List<long> Matching(IEnumerable<long> ids, Func<long, IValueSource> values)
        {
            var result = new List<long>();
            bool all = !HasRules;
            foreach (var id in ids)
                if (all || Evaluate(values(id))) result.Add(id);
            return result;
        }

        /// <summary>True when at least one condition names a parameter, here or in a sub-group.</summary>
        public bool HasRules
        {
            get
            {
                foreach (var c in Conditions) if (!string.IsNullOrEmpty(c.Parameter)) return true;
                if (Groups != null) foreach (var g in Groups) if (g.HasRules) return true;
                return false;
            }
        }

        /// <summary>Every parameter name the rules read, so the adapter fetches only those.</summary>
        public HashSet<string> Parameters()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Collect(this, set);
            return set;
        }

        private static void Collect(RuleGroup g, HashSet<string> set)
        {
            foreach (var c in g.Conditions) if (!string.IsNullOrEmpty(c.Parameter)) set.Add(c.Parameter);
            if (g.Groups != null) foreach (var child in g.Groups) Collect(child, set);
        }

        public string ToJson()
        {
            var ser = new DataContractJsonSerializer(typeof(RuleGroup));
            using var ms = new MemoryStream();
            ser.WriteObject(ms, this);
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        public static RuleGroup FromJson(string json)
        {
            var ser = new DataContractJsonSerializer(typeof(RuleGroup));
            using var ms = new MemoryStream(Encoding.UTF8.GetBytes(json));
            var g = (RuleGroup?)ser.ReadObject(ms) ?? new RuleGroup();
            g.Conditions ??= new List<Condition>();
            return g;
        }
    }

    /// <summary>Numbers out of display text: "3000 mm", "-1.5", "12,5" and feet-inches like 10' - 6".</summary>
    public static class Numbers
    {
        private static readonly Regex FeetInches = new Regex(
            @"^\s*(?<neg>-)?\s*(?<ft>\d+(?:\.\d+)?)\s*'\s*(?:-?\s*(?<in>\d+(?:\.\d+)?)(?:\s+(?<num>\d+)\s*/\s*(?<den>\d+))?\s*""?)?\s*$",
            RegexOptions.CultureInvariant);

        private static readonly Regex Leading = new Regex(@"^\s*(?<n>[-+]?(?:\d+(?:[.,]\d+)?|[.,]\d+)(?:[eE][-+]?\d+)?)", RegexOptions.CultureInvariant);

        public static bool TryParse(string? text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var s = text!;

            var fi = FeetInches.Match(s);
            if (fi.Success)
            {
                double ft = double.Parse(fi.Groups["ft"].Value, CultureInfo.InvariantCulture);
                double inch = fi.Groups["in"].Success ? double.Parse(fi.Groups["in"].Value, CultureInfo.InvariantCulture) : 0;
                if (fi.Groups["num"].Success && double.TryParse(fi.Groups["den"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var den) && den != 0)
                    inch += double.Parse(fi.Groups["num"].Value, CultureInfo.InvariantCulture) / den;
                value = ft + inch / 12.0;
                if (fi.Groups["neg"].Success) value = -value;
                return true;
            }

            var m = Leading.Match(s);
            if (!m.Success) return false;

            // Only a number when what follows is a unit or nothing: "3000 mm" yes, "3A" no.
            var rest = s.Substring(m.Length).Trim();
            if (rest.Length > 0 && (char.IsDigit(rest[0]) || rest.Length > 12)) return false;
            if (rest.Length > 0 && !IsUnitText(rest)) return false;

            var n = m.Groups["n"].Value.Replace(',', '.');
            return double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool IsUnitText(string rest)
        {
            foreach (var ch in rest)
                if (!(char.IsLetter(ch) || ch == '²' || ch == '³' || ch == '°' || ch == '/' || ch == '%' || ch == '"' || ch == '\'' || ch == ' ' || ch == '.' || ch == '^' || ch == '2' || ch == '3'))
                    return false;
            return true;
        }

        public static bool Close(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
    }
}
