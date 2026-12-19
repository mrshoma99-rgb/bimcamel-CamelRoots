using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;

namespace CamelRoots.Core.Naming
{
    public enum RenameAction
    {
        /// <summary>Find text (or a pattern) and replace it.</summary>
        Replace = 0,
        AddPrefix = 1,
        AddSuffix = 2,
        Upper = 3,
        Lower = 4,
        /// <summary>First letter of each word upper case.</summary>
        Title = 5,
        /// <summary>Trim, and collapse runs of spaces to one.</summary>
        Tidy = 6,
        /// <summary>Remove <see cref="RenameStep.Count"/> characters from the start.</summary>
        RemoveFirst = 7,
        /// <summary>Remove <see cref="RenameStep.Count"/> characters from the end.</summary>
        RemoveLast = 8,
    }

    /// <summary>One step of a rename rule. Steps apply in order.</summary>
    [DataContract(Name = "step", Namespace = "")]
    public sealed class RenameStep
    {
        [DataMember(Order = 0)] public RenameAction Action { get; set; }
        [DataMember(Order = 1)] public string Find { get; set; } = string.Empty;
        [DataMember(Order = 2)] public string With { get; set; } = string.Empty;
        [DataMember(Order = 3)] public bool UseRegex { get; set; }
        [DataMember(Order = 4)] public bool CaseSensitive { get; set; }
        [DataMember(Order = 5)] public int Count { get; set; }

        public static RenameStep Replace(string find, string with, bool regex = false, bool caseSensitive = false) =>
            new RenameStep { Action = RenameAction.Replace, Find = find, With = with, UseRegex = regex, CaseSensitive = caseSensitive };

        public static RenameStep Prefix(string text) => new RenameStep { Action = RenameAction.AddPrefix, With = text };
        public static RenameStep Suffix(string text) => new RenameStep { Action = RenameAction.AddSuffix, With = text };

        public string Apply(string name, int index)
        {
            switch (Action)
            {
                case RenameAction.Replace:
                    if (string.IsNullOrEmpty(Find)) return name;
                    if (UseRegex)
                    {
                        try
                        {
                            var options = RegexOptions.CultureInvariant | (CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
                            return Regex.Replace(name, Find, Tokens(With, index), options, TimeSpan.FromMilliseconds(200));
                        }
                        catch (ArgumentException) { return name; }
                        catch (RegexMatchTimeoutException) { return name; }
                    }
                    return ReplacePlain(name, Find, Tokens(With, index), CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
                case RenameAction.AddPrefix:
                    return Tokens(With, index) + name;
                case RenameAction.AddSuffix:
                    return name + Tokens(With, index);
                case RenameAction.Upper:
                    return name.ToUpperInvariant();
                case RenameAction.Lower:
                    return name.ToLowerInvariant();
                case RenameAction.Title:
                    return TitleCase(name);
                case RenameAction.Tidy:
                    return Regex.Replace(name.Trim(), @"\s{2,}", " ");
                case RenameAction.RemoveFirst:
                    return Count <= 0 ? name : Count >= name.Length ? string.Empty : name.Substring(Count);
                case RenameAction.RemoveLast:
                    return Count <= 0 ? name : Count >= name.Length ? string.Empty : name.Substring(0, name.Length - Count);
                default:
                    return name;
            }
        }

        /// <summary>{n} is the item's 1-based position, {nn} and {nnn} zero-padded.</summary>
        private static string Tokens(string text, int index)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text ?? string.Empty;
            int n = index + 1;
            return text
                .Replace("{nnn}", n.ToString("000", CultureInfo.InvariantCulture))
                .Replace("{nn}", n.ToString("00", CultureInfo.InvariantCulture))
                .Replace("{n}", n.ToString(CultureInfo.InvariantCulture));
        }

        private static string ReplacePlain(string s, string find, string with, StringComparison cmp)
        {
            var sb = new StringBuilder();
            int i = 0;
            while (true)
            {
                int at = s.IndexOf(find, i, cmp);
                if (at < 0) break;
                sb.Append(s, i, at - i).Append(with);
                i = at + find.Length;
            }
            if (i == 0) return s;
            sb.Append(s, i, s.Length - i);
            return sb.ToString();
        }

        private static string TitleCase(string s)
        {
            var chars = s.ToCharArray();
            bool start = true;
            for (int i = 0; i < chars.Length; i++)
            {
                if (char.IsLetter(chars[i]))
                {
                    chars[i] = start ? char.ToUpperInvariant(chars[i]) : char.ToLowerInvariant(chars[i]);
                    start = false;
                }
                else
                {
                    start = !char.IsDigit(chars[i]);
                }
            }
            return new string(chars);
        }
    }

    /// <summary>An ordered list of steps.</summary>
    [DataContract(Name = "renameRule", Namespace = "")]
    public sealed class RenameRule
    {
        [DataMember(Order = 0)] public List<RenameStep> Steps { get; set; } = new List<RenameStep>();

        public string Apply(string name, int index = 0)
        {
            var s = name ?? string.Empty;
            foreach (var step in Steps) s = step.Apply(s, index);
            return s;
        }
    }

    /// <summary>Revit's rules for names.</summary>
    public static class RevitNames
    {
        /// <summary>Characters Revit refuses in family, type, view and sheet names.</summary>
        public static readonly char[] Forbidden = { '\\', ':', '{', '}', '[', ']', '|', ';', '<', '>', '?', '`', '~' };

        public static bool IsValid(string? name, out string why)
        {
            why = string.Empty;
            if (string.IsNullOrWhiteSpace(name)) { why = "A name cannot be empty."; return false; }
            int bad = name!.IndexOfAny(Forbidden);
            if (bad >= 0) { why = "Revit does not allow '" + name[bad] + "' in names."; return false; }
            return true;
        }

        /// <summary>Replace forbidden characters with <paramref name="replacement"/>.</summary>
        public static string Clean(string? name, char replacement = '-')
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            var chars = name!.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                if (Array.IndexOf(Forbidden, chars[i]) >= 0) chars[i] = replacement;
            return new string(chars).Trim();
        }
    }

    public enum RenameStatus
    {
        Unchanged = 0,
        Renamed = 1,
        /// <summary>Another item in the same scope would end up with this name.</summary>
        Duplicate = 2,
        Invalid = 3,
    }

    /// <summary>An item that can be renamed, in a scope inside which names must be unique.</summary>
    public readonly struct Nameable
    {
        public Nameable(long id, string name, string scope)
        {
            Id = id;
            Name = name ?? string.Empty;
            Scope = scope ?? string.Empty;
        }

        public long Id { get; }
        public string Name { get; }
        /// <summary>Uniqueness scope: "" for project-wide, a family name for its types, a view type for views.</summary>
        public string Scope { get; }
    }

    public sealed class RenameResult
    {
        public RenameResult(Nameable item, string newName, RenameStatus status, string? why)
        {
            Item = item;
            NewName = newName;
            Status = status;
            Why = why;
        }

        public Nameable Item { get; }
        public string NewName { get; }
        public RenameStatus Status { get; }
        public string? Why { get; }
    }

    public static class RenamePreview
    {
        /// <param name="items">The items being renamed, in display order ({n} counts in this order).</param>
        /// <param name="others">Items in the same scopes that are not being renamed. Their names stay taken.</param>
        public static List<RenameResult> Build(IReadOnlyList<Nameable> items, RenameRule rule, IEnumerable<Nameable>? others = null)
        {
            var proposed = new string[items.Count];
            for (int i = 0; i < items.Count; i++) proposed[i] = rule.Apply(items[i].Name, i);

            // What each scope holds afterwards: the names nobody is touching plus every new name.
            var counts = new Dictionary<(string, string), int>();
            void Count(string scope, string name)
            {
                var key = (scope, name.ToUpperInvariant());
                counts.TryGetValue(key, out var c);
                counts[key] = c + 1;
            }

            if (others != null) foreach (var o in others) Count(o.Scope, o.Name);
            for (int i = 0; i < items.Count; i++) Count(items[i].Scope, proposed[i]);

            var result = new List<RenameResult>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                var name = proposed[i];

                if (string.Equals(name, item.Name, StringComparison.Ordinal))
                {
                    result.Add(new RenameResult(item, name, RenameStatus.Unchanged, null));
                    continue;
                }
                if (!RevitNames.IsValid(name, out var why))
                {
                    result.Add(new RenameResult(item, name, RenameStatus.Invalid, why));
                    continue;
                }
                if (counts[(item.Scope, name.ToUpperInvariant())] > 1)
                {
                    result.Add(new RenameResult(item, name, RenameStatus.Duplicate, "'" + name + "' would be used twice" + (item.Scope.Length > 0 ? " in " + item.Scope : "") + "."));
                    continue;
                }
                result.Add(new RenameResult(item, name, RenameStatus.Renamed, null));
            }
            return result;
        }

        /// <summary>
        /// The order to write renames in so that a swap (A→B, B→A) does not fail half way:
        /// anything whose new name is another item's current name goes through a temporary name.
        /// Returns (id, name) pairs to apply in order.
        /// </summary>
        public static List<KeyValuePair<long, string>> WriteOrder(IReadOnlyList<RenameResult> results)
        {
            var renames = new List<RenameResult>();
            foreach (var r in results) if (r.Status == RenameStatus.Renamed) renames.Add(r);

            var currentNames = new HashSet<(string, string)>();
            foreach (var r in renames) currentNames.Add((r.Item.Scope, r.Item.Name.ToUpperInvariant()));

            var first = new List<KeyValuePair<long, string>>();
            var second = new List<KeyValuePair<long, string>>();
            foreach (var r in renames)
            {
                if (currentNames.Contains((r.Item.Scope, r.NewName.ToUpperInvariant())))
                {
                    first.Add(new KeyValuePair<long, string>(r.Item.Id, r.Item.Name + " ~" + r.Item.Id.ToString(CultureInfo.InvariantCulture)));
                    second.Add(new KeyValuePair<long, string>(r.Item.Id, r.NewName));
                }
                else
                {
                    first.Add(new KeyValuePair<long, string>(r.Item.Id, r.NewName));
                }
            }
            first.AddRange(second);
            return first;
        }
    }
}
