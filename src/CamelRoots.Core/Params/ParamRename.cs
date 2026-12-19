using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Naming;

namespace CamelRoots.Core.Params
{
    /// <summary>A family parameter to rename.</summary>
    public sealed class ParamRenameLine
    {
        public ParamRenameLine(string current, string next) { Current = current; Next = next; }
        public string Current { get; }
        public string Next { get; }
        /// <summary>Why it can't be renamed, or null.</summary>
        public string? Problem { get; internal set; }
        public bool Changes => Problem == null && Next.Length > 0 && !string.Equals(Next, Current, StringComparison.Ordinal);
    }

    /// <summary>Checks family parameter renames before any family is opened.</summary>
    public static class ParamRename
    {
        /// <summary>Find and replace across names; case-insensitive find, an empty find leaves names as they are.</summary>
        public static string Replace(string name, string find, string with)
        {
            if (find.Length == 0) return name;
            int at = name.IndexOf(find, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return name;
            var sb = new System.Text.StringBuilder();
            int from = 0;
            while (at >= 0)
            {
                sb.Append(name, from, at - from).Append(with);
                from = at + find.Length;
                at = name.IndexOf(find, from, StringComparison.OrdinalIgnoreCase);
            }
            return sb.Append(name, from, name.Length - from).ToString();
        }

        /// <summary>
        /// Flags invalid names and clashes: with a name that stays (in <paramref name="allNames"/>),
        /// or with another line's new name. Returns how many lines rename.
        /// </summary>
        public static int Check(IList<ParamRenameLine> lines, ICollection<string> allNames)
        {
            var leaving = new HashSet<string>(lines.Where(l => l.Next.Length > 0 && !string.Equals(l.Next, l.Current, StringComparison.Ordinal)).Select(l => l.Current), StringComparer.OrdinalIgnoreCase);
            var staying = new HashSet<string>(allNames.Where(n => !leaving.Contains(n)), StringComparer.OrdinalIgnoreCase);
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int n = 0;
            foreach (var l in lines)
            {
                l.Problem = null;
                if (l.Next.Length == 0 || string.Equals(l.Next, l.Current, StringComparison.Ordinal)) continue;
                if (!RevitNames.IsValid(l.Next, out var why)) l.Problem = why;
                else if (staying.Contains(l.Next) && !string.Equals(l.Next, l.Current, StringComparison.OrdinalIgnoreCase)) l.Problem = "A parameter is already named " + l.Next + ".";
                else if (!taken.Add(l.Next)) l.Problem = "Two parameters would be named " + l.Next + ".";
                if (l.Changes) n++;
            }
            return n;
        }
    }
}
