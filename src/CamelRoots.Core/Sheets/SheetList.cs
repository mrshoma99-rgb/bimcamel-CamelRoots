using System;
using System.Linq;
using System.Collections.Generic;
using CamelRoots.Core.Numbering;

namespace CamelRoots.Core.Sheets
{
    /// <summary>A sheet to create: number, name and the row it came from.</summary>
    public sealed class SheetEntry
    {
        public SheetEntry(string number, string name, int line, string view = "")
        {
            Number = number;
            Name = name;
            Line = line;
            View = view;
        }

        /// <summary>The name of a view to place on the new sheet, empty for none.</summary>
        public string View { get; }

        /// <summary>The view found for <see cref="View"/>, or -1.</summary>
        public long ViewId { get; internal set; } = -1;

        public string Number { get; }
        public string Name { get; }
        public int Line { get; }

        /// <summary>Why this sheet cannot be created, or null.</summary>
        public string? Problem { get; internal set; }
    }

    /// <summary>A view that a new sheet can take.</summary>
    public sealed class SheetView
    {
        public SheetView(long id, string name, string kind, string onSheet = "", bool repeatable = false)
        {
            Id = id; Name = name; Kind = kind; OnSheet = onSheet; Repeatable = repeatable;
        }
        public long Id { get; }
        public string Name { get; }
        /// <summary>FloorPlan, Section, Schedule…; lets "FloorPlan: Level 1" pick one of two views named alike.</summary>
        public string Kind { get; }
        /// <summary>The sheet the view is already on, empty when free.</summary>
        public string OnSheet { get; }
        /// <summary>Schedules and legends can sit on many sheets.</summary>
        public bool Repeatable { get; }
    }

    /// <summary>
    /// Builds the list of sheets to create, from a pasted list or from a numbered series, and
    /// checks it against the sheet numbers the project already has.
    /// </summary>
    public static class SheetList
    {
        /// <summary>
        /// One sheet per line: "number, name" separated by a tab (what Excel copies), a semicolon
        /// or a comma. A line with only a number gets an empty name. A third column (tab or
        /// semicolon lists) names a view to place on the sheet.
        /// </summary>
        public static List<SheetEntry> Parse(string? text)
        {
            var result = new List<SheetEntry>();
            if (string.IsNullOrEmpty(text)) return result;

            var lines = text!.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Trim().Length == 0) continue;

                int sep = line.IndexOf('\t');
                if (sep < 0) sep = line.IndexOf(';');
                if (sep < 0) sep = line.IndexOf(',');

                string number = sep < 0 ? line.Trim() : line.Substring(0, sep).Trim();
                string rest = sep < 0 ? string.Empty : line.Substring(sep + 1);
                string view = string.Empty;
                // A comma list keeps commas in names, so only tabs and semicolons give a third column.
                int sep2 = sep < 0 || line[sep] == ',' ? -1 : rest.IndexOf(line[sep]);
                if (sep2 >= 0)
                {
                    view = rest.Substring(sep2 + 1).Trim();
                    rest = rest.Substring(0, sep2);
                }
                result.Add(new SheetEntry(number, rest.Trim(), i + 1, view));
            }
            return result;
        }

        /// <summary>A view by name, or by "Kind: Name" when names repeat across kinds.</summary>
        public static SheetView? FindView(string text, IReadOnlyCollection<SheetView>? views, out string problem)
        {
            problem = "";
            var all = views ?? (IReadOnlyCollection<SheetView>)Array.Empty<SheetView>();
            var hits = all.Where(v => string.Equals(v.Name, text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0)
            {
                int colon = text.IndexOf(':');
                if (colon > 0)
                {
                    var kind = Squash(text.Substring(0, colon));
                    var name = text.Substring(colon + 1).Trim();
                    hits = all.Where(v => Squash(v.Kind) == kind && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
                }
            }
            if (hits.Count == 1) return hits[0];
            problem = hits.Count == 0 ? "No view is named " + text + "."
                : "Several views are named " + text + ". Write it as kind: name, like " + hits[0].Kind + ": " + hits[0].Name + ".";
            return null;
        }

        private static string Squash(string s) => s.Replace(" ", "").Trim().ToUpperInvariant();

        /// <summary>count sheets numbered on from first, named from a pattern where {n} is the position.</summary>
        public static List<SheetEntry> Series(string first, int count, string namePattern, ICollection<string>? existing)
        {
            var numbers = Sequence.Series(first, count, existing);
            var result = new List<SheetEntry>(numbers.Count);
            for (int i = 0; i < numbers.Count; i++)
            {
                var name = (namePattern ?? string.Empty)
                    .Replace("{n}", (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Replace("{number}", numbers[i]);
                result.Add(new SheetEntry(numbers[i], name, i + 1));
            }
            return result;
        }

        /// <summary>
        /// Flags empty, invalid and duplicate numbers, and views that can't be placed. Returns how
        /// many entries can be created.
        /// </summary>
        public static int Validate(IList<SheetEntry> entries, ICollection<string> existingNumbers, IReadOnlyCollection<SheetView>? views = null)
        {
            var used = new HashSet<long>();
            var existing = new HashSet<string>(existingNumbers, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int ok = 0;
            foreach (var e in entries)
            {
                e.Problem = null;
                if (e.Number.Length == 0) e.Problem = "The sheet number is empty.";
                else if (!Naming.RevitNames.IsValid(e.Number, out var why)) e.Problem = why;
                else if (e.Name.Length > 0 && !Naming.RevitNames.IsValid(e.Name, out var whyName)) e.Problem = whyName;
                else if (existing.Contains(e.Number)) e.Problem = "Sheet " + e.Number + " already exists.";
                else if (!seen.Add(e.Number)) e.Problem = "Sheet " + e.Number + " is listed twice.";
                e.ViewId = -1;
                if (e.Problem == null && e.View.Length > 0)
                {
                    var v = FindView(e.View, views, out var problem);
                    if (v == null) e.Problem = problem;
                    else if (!v.Repeatable && v.OnSheet.Length > 0) e.Problem = v.Name + " is already on sheet " + v.OnSheet + ".";
                    else if (!v.Repeatable && !used.Add(v.Id)) e.Problem = v.Name + " is placed on two sheets in this list.";
                    else e.ViewId = v.Id;
                }
                if (e.Problem == null) ok++;
            }
            return ok;
        }
    }
}
