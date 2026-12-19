using System;
using System.Collections.Generic;
using CamelRoots.Core.Numbering;

namespace CamelRoots.Core.Sheets
{
    /// <summary>A sheet to create: number, name and the row it came from.</summary>
    public sealed class SheetEntry
    {
        public SheetEntry(string number, string name, int line)
        {
            Number = number;
            Name = name;
            Line = line;
        }

        public string Number { get; }
        public string Name { get; }
        public int Line { get; }

        /// <summary>Why this sheet cannot be created, or null.</summary>
        public string? Problem { get; internal set; }
    }

    /// <summary>
    /// Builds the list of sheets to create, from a pasted list or from a numbered series, and
    /// checks it against the sheet numbers the project already has.
    /// </summary>
    public static class SheetList
    {
        /// <summary>
        /// One sheet per line: "number, name" separated by a tab (what Excel copies), a semicolon
        /// or a comma. A line with only a number gets an empty name.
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
                string name = sep < 0 ? string.Empty : line.Substring(sep + 1).Trim().Trim('\t');
                result.Add(new SheetEntry(number, name, i + 1));
            }
            return result;
        }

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

        /// <summary>Flags empty, invalid and duplicate numbers. Returns how many entries can be created.</summary>
        public static int Validate(IList<SheetEntry> entries, ICollection<string> existingNumbers)
        {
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
                if (e.Problem == null) ok++;
            }
            return ok;
        }
    }
}
