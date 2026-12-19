using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CamelRoots.Core.Params
{
    /// <summary>One group of a shared parameter file.</summary>
    public sealed class SharedGroup
    {
        public SharedGroup(int id, string name) { Id = id; Name = name; }
        public int Id { get; }
        public string Name { get; set; }
    }

    /// <summary>One parameter definition of a shared parameter file.</summary>
    public sealed class SharedParameter
    {
        public Guid Guid { get; set; }
        public string Name { get; set; } = string.Empty;
        /// <summary>The data type token as written in the file: TEXT, LENGTH, or a spec id on newer releases.</summary>
        public string DataType { get; set; } = "TEXT";
        public string DataCategory { get; set; } = string.Empty;
        public int GroupId { get; set; }
        public bool Visible { get; set; } = true;
        public string Description { get; set; } = string.Empty;
        public bool UserModifiable { get; set; } = true;
        public bool HideWhenNoValue { get; set; }
    }

    /// <summary>
    /// Reads and writes Revit shared parameter files (the tab-separated *META / *GROUP / *PARAM format).
    ///
    /// Columns are located by the header lines rather than by position, because the format gained
    /// columns over the years (DESCRIPTION, USERMODIFIABLE, HIDEWHENNOVALUE). A file written by an
    /// older release reads with defaults for what it lacks; this writer emits every column, which
    /// every release from 2020 on reads.
    /// </summary>
    public sealed class SharedParameterFile
    {
        public int Version { get; set; } = 2;
        public int MinVersion { get; set; } = 1;
        public List<SharedGroup> Groups { get; } = new List<SharedGroup>();
        public List<SharedParameter> Parameters { get; } = new List<SharedParameter>();

        public SharedGroup? Group(int id) => Groups.Find(g => g.Id == id);

        /// <summary>The group with this name, created if missing.</summary>
        public SharedGroup GroupNamed(string name)
        {
            var g = Groups.Find(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            if (g != null) return g;
            int id = 1;
            foreach (var x in Groups) id = Math.Max(id, x.Id + 1);
            g = new SharedGroup(id, name);
            Groups.Add(g);
            return g;
        }

        public static SharedParameterFile Parse(string text, List<string>? notes = null)
        {
            var file = new SharedParameterFile();
            string[]? groupHeader = null, paramHeader = null, metaHeader = null;
            var lines = text.Replace("\r\n", "\n").Split('\n');

            for (int n = 0; n < lines.Length; n++)
            {
                var line = lines[n].TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');

                switch (f[0])
                {
                    case "*META": metaHeader = f; break;
                    case "*GROUP": groupHeader = f; break;
                    case "*PARAM": paramHeader = f; break;
                    case "META":
                        file.Version = Int(Field(f, metaHeader, "VERSION", 1), 2);
                        file.MinVersion = Int(Field(f, metaHeader, "MINVERSION", 2), 1);
                        break;
                    case "GROUP":
                        file.Groups.Add(new SharedGroup(Int(Field(f, groupHeader, "ID", 1), 0), Field(f, groupHeader, "NAME", 2) ?? string.Empty));
                        break;
                    case "PARAM":
                        var guidText = Field(f, paramHeader, "GUID", 1);
                        if (!Guid.TryParse(guidText, out var guid))
                        {
                            notes?.Add("Line " + (n + 1) + ": '" + guidText + "' is not a GUID. The parameter was skipped.");
                            continue;
                        }
                        file.Parameters.Add(new SharedParameter
                        {
                            Guid = guid,
                            Name = Field(f, paramHeader, "NAME", 2) ?? string.Empty,
                            DataType = Field(f, paramHeader, "DATATYPE", 3) ?? "TEXT",
                            DataCategory = Field(f, paramHeader, "DATACATEGORY", 4) ?? string.Empty,
                            GroupId = Int(Field(f, paramHeader, "GROUP", 5), 0),
                            Visible = Field(f, paramHeader, "VISIBLE", 6) != "0",
                            Description = Field(f, paramHeader, "DESCRIPTION", 7) ?? string.Empty,
                            UserModifiable = Field(f, paramHeader, "USERMODIFIABLE", 8) != "0",
                            HideWhenNoValue = Field(f, paramHeader, "HIDEWHENNOVALUE", 9) == "1",
                        });
                        break;
                }
            }

            foreach (var p in file.Parameters)
                if (file.Group(p.GroupId) == null)
                    notes?.Add("Parameter '" + p.Name + "' names group " + p.GroupId + ", which the file does not define.");

            return file;
        }

        public static SharedParameterFile Load(string path, List<string>? notes = null)
        {
            // Revit writes these files as UTF-16 LE with a BOM; older ones are ANSI. Detect both.
            var bytes = File.ReadAllBytes(path);
            string text;
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) text = Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            else text = Encoding.UTF8.GetString(bytes);
            return Parse(text, notes);
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append("# This is a Revit shared parameter file.\r\n");
            sb.Append("# Do not edit manually.\r\n");
            sb.Append("*META\tVERSION\tMINVERSION\r\n");
            sb.Append("META\t").Append(Version.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(MinVersion.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("*GROUP\tID\tNAME\r\n");
            foreach (var g in Groups)
                sb.Append("GROUP\t").Append(g.Id.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(Clean(g.Name)).Append("\r\n");
            sb.Append("*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\tHIDEWHENNOVALUE\r\n");
            foreach (var p in Parameters)
            {
                sb.Append("PARAM\t").Append(p.Guid.ToString("D"))
                  .Append('\t').Append(Clean(p.Name))
                  .Append('\t').Append(Clean(p.DataType))
                  .Append('\t').Append(Clean(p.DataCategory))
                  .Append('\t').Append(p.GroupId.ToString(CultureInfo.InvariantCulture))
                  .Append('\t').Append(p.Visible ? '1' : '0')
                  .Append('\t').Append(Clean(p.Description))
                  .Append('\t').Append(p.UserModifiable ? '1' : '0')
                  .Append('\t').Append(p.HideWhenNoValue ? '1' : '0')
                  .Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>Write as UTF-16 LE with a BOM, which is what Revit itself writes.</summary>
        public void Save(string path) => File.WriteAllText(path, ToString(), Encoding.Unicode);

        private static string Clean(string s) => (s ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        private static string? Field(string[] f, string[]? header, string column, int fallback)
        {
            int at = fallback;
            if (header != null)
            {
                at = Array.IndexOf(header, column);
                if (at < 0) return null;
            }
            return at < f.Length ? f[at] : null;
        }

        private static int Int(string? s, int fallback) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }
}
