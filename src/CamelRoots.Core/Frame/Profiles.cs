using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CamelRoots.Core.Frame
{
    /// <summary>
    /// Saved window choices for one tool, under names the user picks. Each profile is a set of
    /// key = value pairs; the window decides what the keys mean. Stored as one INI-style file
    /// per tool in %AppData%\BIMCamel\CamelRoots\profiles\, so a team can copy a file between
    /// machines, and a profile can be exported to or imported from its own file.
    /// </summary>
    public sealed class ProfileStore
    {
        private readonly List<Profile> _profiles = new List<Profile>();

        public ProfileStore(string tool, string? folder = null)
        {
            Tool = Clean(tool);
            Folder = folder ?? DefaultFolder;
            Load();
        }

        public static string DefaultFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIMCamel", "CamelRoots", "profiles");

        public string Tool { get; }
        public string Folder { get; }
        public string FilePath => Path.Combine(Folder, FileSafe(Tool) + ".ini");

        /// <summary>Profile names in the order shown: alphabetical, case ignored.</summary>
        public IReadOnlyList<string> Names => _profiles.Select(p => p.Name).ToList();

        public bool Has(string name) => Find(name) != null;

        public IReadOnlyDictionary<string, string>? Get(string name) => Find(name)?.Values;

        /// <summary>The profile the window opens with, or empty for the built-in defaults.</summary>
        public string Last { get; private set; } = string.Empty;

        /// <summary>Add or replace a profile and save the file. Returns false when the file can't be written.</summary>
        public bool Save(string name, IReadOnlyDictionary<string, string> values)
        {
            name = Clean(name);
            if (name.Length == 0) throw new ArgumentException("A profile needs a name.", nameof(name));
            var p = Find(name);
            if (p == null) { p = new Profile(name); _profiles.Add(p); Sort(); }
            p.Values.Clear();
            foreach (var kv in values) p.Values[kv.Key] = OneLine(kv.Value);
            Last = p.Name;
            return Write();
        }

        public bool Delete(string name)
        {
            var p = Find(name);
            if (p == null) return true;
            _profiles.Remove(p);
            if (string.Equals(Last, p.Name, StringComparison.OrdinalIgnoreCase)) Last = string.Empty;
            return Write();
        }

        /// <summary>Remember which profile is in use, so the window opens with it next time.</summary>
        public void Use(string name)
        {
            Last = Find(name)?.Name ?? string.Empty;
            Write();
        }

        /// <summary>Write one profile on its own, to share it.</summary>
        public void Export(string name, string path)
        {
            var p = Find(name) ?? throw new ArgumentException("No profile named " + name, nameof(name));
            File.WriteAllText(path, Format(new[] { p }, string.Empty, Tool), new UTF8Encoding(false));
        }

        /// <summary>
        /// Read the profiles in a file into this store. A profile file of another tool is refused.
        /// Same-named profiles are replaced. Returns the names imported.
        /// </summary>
        public List<string> Import(string path)
        {
            var (list, _, tool) = Parse(File.ReadAllText(path));
            if (tool.Length > 0 && !string.Equals(tool, Tool, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("This profile file is for " + tool + ", not " + Tool + ".");
            var names = new List<string>();
            foreach (var p in list)
            {
                var mine = Find(p.Name);
                if (mine != null) _profiles.Remove(mine);
                _profiles.Add(p);
                names.Add(p.Name);
            }
            Sort();
            Write();
            return names;
        }

        // ── File format ──

        internal static string Format(IEnumerable<Profile> profiles, string last, string tool)
        {
            var sb = new StringBuilder();
            sb.Append("; CamelRoots profiles\r\n");
            if (tool.Length > 0) sb.Append("tool = ").Append(tool).Append("\r\n");
            if (last.Length > 0) sb.Append("last = ").Append(last).Append("\r\n");
            foreach (var p in profiles)
            {
                sb.Append("\r\n[").Append(p.Name.Replace("]", ")")).Append("]\r\n");
                foreach (var kv in p.Values.OrderBy(k => k.Key, StringComparer.Ordinal))
                    sb.Append(Escape(kv.Key)).Append(" = ").Append(kv.Value).Append("\r\n");
            }
            return sb.ToString();
        }

        internal static (List<Profile> Profiles, string Last, string Tool) Parse(string? text)
        {
            var list = new List<Profile>();
            string last = string.Empty, tool = string.Empty;
            Profile? cur = null;
            foreach (var raw in (text ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                if (line[0] == '[' && line.EndsWith("]", StringComparison.Ordinal))
                {
                    var name = Clean(line.Substring(1, line.Length - 2));
                    if (name.Length == 0) { cur = null; continue; }
                    list.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                    cur = new Profile(name);
                    list.Add(cur);
                    continue;
                }
                int eq = line.IndexOf(" = ", StringComparison.Ordinal);
                int len = 3;
                if (eq < 0) { eq = line.IndexOf('='); len = 1; }
                if (eq <= 0) continue;
                var key = Unescape(line.Substring(0, eq).Trim());
                var value = line.Substring(eq + len).Trim();
                if (cur == null)
                {
                    if (key == "last") last = value;
                    else if (key == "tool") tool = value;
                }
                else cur.Values[key] = value;
            }
            return (list, last, tool);
        }

        private static string Escape(string key) => key.Replace("=", "%3D").Replace("[", "%5B");
        private static string Unescape(string key) => key.Replace("%3D", "=").Replace("%5B", "[");

        private void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var (list, last, _) = Parse(File.ReadAllText(FilePath));
                _profiles.AddRange(list);
                Sort();
                Last = Find(last)?.Name ?? string.Empty;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private bool Write()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(FilePath, Format(_profiles, Last, Tool), new UTF8Encoding(false));
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private void Sort() => _profiles.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));

        private Profile? Find(string name) => _profiles.FirstOrDefault(p => string.Equals(p.Name, Clean(name), StringComparison.OrdinalIgnoreCase));

        private static string Clean(string? s) => (s ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
        private static string OneLine(string? s) => (s ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim();

        private static string FileSafe(string s)
        {
            var bad = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder();
            foreach (var c in s) sb.Append(Array.IndexOf(bad, c) >= 0 || c == ' ' ? '-' : char.ToLowerInvariant(c));
            return sb.Length == 0 ? "tool" : sb.ToString();
        }

        internal sealed class Profile
        {
            public Profile(string name) { Name = name; }
            public string Name { get; }
            public Dictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}
