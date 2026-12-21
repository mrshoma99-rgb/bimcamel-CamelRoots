using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CamelRoots.Core.Text
{
    /// <summary>Which colour theme the windows use.</summary>
    public enum ThemeChoice { MatchRevit, Light, Dark }

    /// <summary>
    /// Per-user settings shared by every tool, as key = value lines in
    /// %AppData%\BIMCamel\CamelRoots\settings.ini. Unknown keys are kept on save, so an older
    /// version never drops a setting a newer one wrote.
    /// </summary>
    public sealed class UserSettings
    {
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static string DefaultPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIMCamel", "CamelRoots", "settings.ini");

        public string Get(string key, string fallback = "") => _values.TryGetValue(key, out var v) ? v : fallback;
        public void Set(string key, string value) => _values[key] = (value ?? "").Replace("\r", " ").Replace("\n", " ");

        public ThemeChoice Theme
        {
            get
            {
                switch (Get("theme").Trim().ToLowerInvariant())
                {
                    case "light": return ThemeChoice.Light;
                    case "dark": return ThemeChoice.Dark;
                    default: return ThemeChoice.MatchRevit;
                }
            }
            set => Set("theme", value == ThemeChoice.Light ? "light" : value == ThemeChoice.Dark ? "dark" : "auto");
        }

        /// <summary>The UI language, such as "en" or "it"; empty follows Windows.</summary>
        public string Language
        {
            get => Get("language").Trim();
            set => Set("language", value);
        }

        /// <summary>
        /// Whether to draw dark. Match Revit follows Revit's own theme where Revit has one
        /// (2024 and later); earlier releases are light, so the windows are light there too.
        /// </summary>
        public static bool IsDark(ThemeChoice choice, bool? hostIsDark) =>
            choice == ThemeChoice.Dark || (choice == ThemeChoice.MatchRevit && hostIsDark == true);

        public static UserSettings Parse(string? text)
        {
            var s = new UserSettings();
            if (string.IsNullOrEmpty(text)) return s;
            foreach (var raw in text!.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                s._values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return s;
        }

        public string Write()
        {
            var sb = new StringBuilder("; CamelRoots settings\r\n");
            foreach (var kv in _values) sb.Append(kv.Key).Append(" = ").Append(kv.Value).Append("\r\n");
            return sb.ToString();
        }

        public static UserSettings Load(string? path = null)
        {
            try
            {
                var p = path ?? DefaultPath;
                return File.Exists(p) ? Parse(File.ReadAllText(p)) : new UserSettings();
            }
            catch (Exception) { return new UserSettings(); }
        }

        public bool Save(string? path = null)
        {
            try
            {
                var p = path ?? DefaultPath;
                Directory.CreateDirectory(Path.GetDirectoryName(p)!);
                File.WriteAllText(p, Write());
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
