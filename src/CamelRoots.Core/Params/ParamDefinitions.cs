using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace CamelRoots.Core.Params
{
    /// <summary>The parameter data types the Parameter Manager can create, Revit-free.</summary>
    public enum SpecKind
    {
        Text,
        Integer,
        Number,
        Length,
        Area,
        Volume,
        Angle,
        YesNo,
        Url,
        Currency,
        Material,
    }

    /// <summary>A parameter to create, as typed or pasted by the user.</summary>
    public sealed class NewParameter
    {
        public NewParameter(string name, SpecKind kind, string group, int line)
        {
            Name = name; Kind = kind; Group = group; Line = line;
        }

        public string Name { get; }
        public SpecKind Kind { get; }
        public string Group { get; }
        public int Line { get; }
        public string? Problem { get; set; }
    }

    public static class ParamDefinitions
    {
        private static readonly Dictionary<string, SpecKind> Aliases = new Dictionary<string, SpecKind>(StringComparer.OrdinalIgnoreCase)
        {
            ["text"] = SpecKind.Text, ["string"] = SpecKind.Text, ["txt"] = SpecKind.Text,
            ["integer"] = SpecKind.Integer, ["int"] = SpecKind.Integer, ["whole number"] = SpecKind.Integer,
            ["number"] = SpecKind.Number, ["real"] = SpecKind.Number, ["double"] = SpecKind.Number, ["decimal"] = SpecKind.Number,
            ["length"] = SpecKind.Length, ["distance"] = SpecKind.Length,
            ["area"] = SpecKind.Area,
            ["volume"] = SpecKind.Volume,
            ["angle"] = SpecKind.Angle,
            ["yes/no"] = SpecKind.YesNo, ["yesno"] = SpecKind.YesNo, ["bool"] = SpecKind.YesNo, ["boolean"] = SpecKind.YesNo, ["checkbox"] = SpecKind.YesNo,
            ["url"] = SpecKind.Url, ["link"] = SpecKind.Url,
            ["currency"] = SpecKind.Currency, ["cost"] = SpecKind.Currency,
            ["material"] = SpecKind.Material,
        };

        /// <summary>The label shown for a kind in lists and the shared parameter file's DATATYPE token.</summary>
        public static string Label(SpecKind k) => k switch
        {
            SpecKind.YesNo => "Yes/No",
            SpecKind.Url => "URL",
            _ => k.ToString(),
        };

        public static string FileToken(SpecKind k) => k switch
        {
            SpecKind.Text => "TEXT",
            SpecKind.Integer => "INTEGER",
            SpecKind.Number => "NUMBER",
            SpecKind.Length => "LENGTH",
            SpecKind.Area => "AREA",
            SpecKind.Volume => "VOLUME",
            SpecKind.Angle => "ANGLE",
            SpecKind.YesNo => "YESNO",
            SpecKind.Url => "URL",
            SpecKind.Currency => "CURRENCY",
            _ => "MATERIAL",
        };

        public static bool TryParseKind(string? text, out SpecKind kind)
        {
            kind = SpecKind.Text;
            if (string.IsNullOrWhiteSpace(text)) return true;
            var t = text!.Trim();
            if (Aliases.TryGetValue(t, out kind)) return true;
            foreach (SpecKind k in Enum.GetValues(typeof(SpecKind)))
                if (string.Equals(FileToken(k), t, StringComparison.OrdinalIgnoreCase)) { kind = k; return true; }
            return false;
        }

        /// <summary>Characters Revit refuses in a parameter name.</summary>
        public const string Forbidden = "\\:{}[]|;<>?`~";

        /// <summary>
        /// Parse one parameter per line: name, then optionally type and group, separated by tabs
        /// (pasted from Excel), semicolons or commas. Missing type means Text; missing group means
        /// <paramref name="defaultGroup"/>. Problems are set per line, not thrown.
        /// </summary>
        public static List<NewParameter> Parse(string? text, string defaultGroup, ICollection<string>? existingNames = null)
        {
            var result = new List<NewParameter>();
            if (string.IsNullOrEmpty(text)) return result;
            var lines = text!.Replace("\r\n", "\n").Split('\n');
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.Trim().Length == 0) continue;
                char sep = line.IndexOf('\t') >= 0 ? '\t' : line.IndexOf(';') >= 0 ? ';' : ',';
                var f = line.Split(sep).Select(x => x.Trim()).ToArray();
                var name = f[0];
                string? problem = null;
                if (!TryParseKind(f.Length > 1 ? f[1] : null, out var kind)) problem = "Unknown type '" + f[1] + "'. Use Text, Integer, Number, Length, Area, Volume, Angle, Yes/No, URL, Currency or Material.";
                var group = f.Length > 2 && f[2].Length > 0 ? f[2] : defaultGroup;
                var p = new NewParameter(name, kind, group, i + 1);
                if (name.Length == 0) problem = "The name is empty.";
                else if (name.IndexOfAny(Forbidden.ToCharArray()) >= 0) problem = "Revit does not allow any of " + Forbidden + " in a name.";
                else if (!seen.Add(name)) problem = "'" + name + "' is listed twice.";
                else if (existingNames != null && existingNames.Contains(name)) problem = "'" + name + "' already exists.";
                p.Problem = problem;
                result.Add(p);
            }
            return result;
        }

        /// <summary>Add the definitions to a shared parameter file, creating groups as needed. Returns the new entries.</summary>
        public static List<SharedParameter> AddTo(SharedParameterFile file, IEnumerable<NewParameter> items, Func<Guid>? newGuid = null)
        {
            newGuid ??= Guid.NewGuid;
            var added = new List<SharedParameter>();
            foreach (var p in items)
            {
                if (p.Problem != null) continue;
                var g = file.GroupNamed(p.Group);
                var sp = new SharedParameter { Guid = newGuid(), Name = p.Name, DataType = FileToken(p.Kind), GroupId = g.Id };
                file.Parameters.Add(sp);
                added.Add(sp);
            }
            return added;
        }

        public static string Describe(int count) => count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " parameter" : " parameters");
    }
}
