using System;
using System.Collections.Generic;
using System.Text;

namespace CamelRoots.Core.Text
{
    /// <summary>
    /// A translation catalogue. The English text is the key, so a screen that has no
    /// translation yet simply shows English and nothing can go missing.
    ///
    /// File format, one entry per line, UTF-8:
    ///   # comment
    ///   Export = Esporta
    ///   Tick the sheets and views to export. = Spunta le tavole e le viste da esportare.
    /// " = " separates the two sides; "\=" is a literal equals sign and "\n" a line break.
    /// </summary>
    public sealed class Catalog
    {
        private readonly Dictionary<string, string> _map = new Dictionary<string, string>(StringComparer.Ordinal);

        public static readonly Catalog Empty = new Catalog();

        public int Count => _map.Count;

        public string this[string english] => Translate(english);

        public string Translate(string english)
        {
            if (string.IsNullOrEmpty(english) || _map.Count == 0) return english;
            return _map.TryGetValue(english, out var t) ? t : english;
        }

        public bool Has(string english) => _map.ContainsKey(english);

        /// <summary>Entries from <paramref name="other"/> win: a user's file over the shipped one.</summary>
        public Catalog Merge(Catalog other)
        {
            var c = new Catalog();
            foreach (var kv in _map) c._map[kv.Key] = kv.Value;
            foreach (var kv in other._map) c._map[kv.Key] = kv.Value;
            return c;
        }

        public static Catalog Parse(string? text)
        {
            var c = new Catalog();
            if (string.IsNullOrEmpty(text)) return c;
            foreach (var raw in text!.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.TrimStart().StartsWith("#", StringComparison.Ordinal) || line.Trim().Length == 0) continue;
                int cut = Separator(line);
                if (cut < 0) continue;
                var en = Unescape(line.Substring(0, cut).Trim());
                var tr = Unescape(line.Substring(cut + 3).Trim());
                if (en.Length > 0 && tr.Length > 0) c._map[en] = tr;
            }
            return c;
        }

        /// <summary>Writes entries back in file format, e.g. to start a new language from the English keys.</summary>
        public static string Write(IEnumerable<KeyValuePair<string, string>> entries)
        {
            var sb = new StringBuilder();
            foreach (var kv in entries) sb.Append(Escape(kv.Key)).Append(" = ").Append(Escape(kv.Value)).Append('\n');
            return sb.ToString();
        }

        private static int Separator(string line)
        {
            for (int i = 0; i + 2 < line.Length; i++)
            {
                if (line[i] == '\\') { i++; continue; }
                if (line[i] == ' ' && line[i + 1] == '=' && line[i + 2] == ' ') return i;
            }
            return -1;
        }

        private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("=", "\\=").Replace("\n", "\\n");

        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 'n' ? '\n' : n);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }
}
