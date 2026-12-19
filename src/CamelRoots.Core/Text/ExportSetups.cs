using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CamelRoots.Core.Text
{
    /// <summary>A saved Batch Export setup: formats, folder, naming and the format options.</summary>
    public sealed class ExportSetup
    {
        public string Name { get; set; } = string.Empty;
        public int Formats { get; set; }
        public string Folder { get; set; } = string.Empty;
        public string Pattern { get; set; } = "{number} - {name}";
        public bool CombinePdf { get; set; }
        public string CombinedName { get; set; } = string.Empty;
        public string DwgSetup { get; set; } = string.Empty;
        public int ImagePixels { get; set; } = 3000;
    }

    /// <summary>
    /// Saved setups in a small INI-style text file, one [section] per setup, so a team can copy
    /// the file between machines and read it by eye.
    /// </summary>
    public static class ExportSetups
    {
        public static string DefaultPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIMCamel", "CamelRoots", "export-setups.ini");

        public static string Write(IEnumerable<ExportSetup> setups)
        {
            var sb = new StringBuilder();
            sb.Append("; CamelRoots Batch Export setups\r\n");
            foreach (var s in setups)
            {
                sb.Append("\r\n[").Append(Clean(s.Name)).Append("]\r\n");
                Line(sb, "formats", s.Formats.ToString(CultureInfo.InvariantCulture));
                Line(sb, "folder", s.Folder);
                Line(sb, "pattern", s.Pattern);
                Line(sb, "combinePdf", s.CombinePdf ? "yes" : "no");
                Line(sb, "combinedName", s.CombinedName);
                Line(sb, "dwgSetup", s.DwgSetup);
                Line(sb, "imagePixels", s.ImagePixels.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        private static void Line(StringBuilder sb, string key, string value) => sb.Append(key).Append(" = ").Append((value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim()).Append("\r\n");

        private static string Clean(string s) => (s ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Replace("]", ")").Trim();

        public static List<ExportSetup> Parse(string? text)
        {
            var list = new List<ExportSetup>();
            if (string.IsNullOrEmpty(text)) return list;
            ExportSetup? cur = null;
            foreach (var raw in text!.Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[' && line.EndsWith("]", StringComparison.Ordinal))
                {
                    cur = new ExportSetup { Name = line.Substring(1, line.Length - 2).Trim() };
                    list.RemoveAll(x => string.Equals(x.Name, cur.Name, StringComparison.OrdinalIgnoreCase));
                    list.Add(cur);
                    continue;
                }
                int eq = line.IndexOf('=');
                if (cur == null || eq < 0) continue;
                var key = line.Substring(0, eq).Trim();
                var value = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "formats": if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var f)) cur.Formats = f; break;
                    case "folder": cur.Folder = value; break;
                    case "pattern": cur.Pattern = value; break;
                    case "combinePdf": cur.CombinePdf = value == "yes"; break;
                    case "combinedName": cur.CombinedName = value; break;
                    case "dwgSetup": cur.DwgSetup = value; break;
                    case "imagePixels": if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var px)) cur.ImagePixels = px; break;
                }
            }
            return list;
        }

        public static List<ExportSetup> Load(string path)
        {
            try { return File.Exists(path) ? Parse(File.ReadAllText(path)) : new List<ExportSetup>(); }
            catch (IOException) { return new List<ExportSetup>(); }
            catch (UnauthorizedAccessException) { return new List<ExportSetup>(); }
        }

        /// <summary>Add or replace a setup by name and save the file.</summary>
        public static List<ExportSetup> Save(string path, ExportSetup setup)
        {
            var list = Load(path);
            list.RemoveAll(x => string.Equals(x.Name, setup.Name, StringComparison.OrdinalIgnoreCase));
            list.Add(setup);
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Write(list), new UTF8Encoding(false));
            return list;
        }
    }
}
