using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CamelRoots.Core.Text;

namespace CamelRoots.Core.Data
{
    public enum JoinPartKind { Parameter, Text, Separator }

    public sealed class JoinPart
    {
        public JoinPartKind Kind { get; set; }
        public string Value { get; set; } = "";
    }

    /// <summary>A Parameter Join link: composes a target parameter from source parameters, custom text and separators.</summary>
    public sealed class JoinLink
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public bool OnType { get; set; }
        public List<string> Categories { get; set; } = new List<string>();
        public string Target { get; set; } = "";
        public List<JoinPart> Parts { get; set; } = new List<JoinPart>();
        /// <summary>Put between two directly adjacent Parameter parts; empty = none.</summary>
        public string Separator { get; set; } = "";
        public bool Enabled { get; set; } = true;

        private static string Literal(string? s) => (s ?? "").Replace("{", "").Replace("}", "");

        public string Formula()
        {
            var sb = new StringBuilder();
            JoinPartKind? prev = null;
            foreach (var p in Parts)
            {
                if (p.Kind == JoinPartKind.Parameter)
                {
                    if (prev == JoinPartKind.Parameter) sb.Append(Literal(Separator));
                    sb.Append('{').Append(p.Value).Append('}');
                }
                else sb.Append(Literal(p.Value));
                prev = p.Kind;
            }
            return sb.ToString();
        }

        public string Preview(IReadOnlyDictionary<string, string> sample)
        {
            var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in sample) tokens[kv.Key] = kv.Value;
            foreach (var s in Sources())
                if (!tokens.ContainsKey(s)) tokens[s] = "<" + s + ">";
            return NamePattern.Format(Formula(), tokens);
        }

        public List<string> Sources()
        {
            var list = new List<string>();
            foreach (var p in Parts)
                if (p.Kind == JoinPartKind.Parameter && !list.Exists(x => string.Equals(x, p.Value, StringComparison.OrdinalIgnoreCase)))
                    list.Add(p.Value);
            return list;
        }

        public JoinLink Copy(int newId, string newName) => new JoinLink
        {
            Id = newId,
            Name = newName,
            OnType = OnType,
            Categories = new List<string>(Categories),
            Target = Target,
            Parts = Parts.Select(p => new JoinPart { Kind = p.Kind, Value = p.Value }).ToList(),
            Separator = Separator,
            Enabled = Enabled,
        };
    }

    public static class ParamJoin
    {
        public static string NextName(IEnumerable<string> existing)
        {
            var set = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            for (int i = 1; ; i++)
            {
                var name = "Case " + i.ToString("00", CultureInfo.InvariantCulture);
                if (!set.Contains(name)) return name;
            }
        }

        public static int NextId(IEnumerable<JoinLink> links)
        {
            int max = 0;
            foreach (var l in links) if (l.Id > max) max = l.Id;
            return max + 1;
        }

        // ---- text format -------------------------------------------------------------------
        // [link] / key=value lines / part=Kind|value lines / [end]. Values escape \ = | ; tab CR LF.

        private static string Esc(string? s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s!.Length + 8);
            foreach (var c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '=': sb.Append("\\="); break;
                    case '|': sb.Append("\\|"); break;
                    case ';': sb.Append("\\;"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string Unesc(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 't' ? '\t' : n == 'r' ? '\r' : n == 'n' ? '\n' : n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Index of the first unescaped <paramref name="ch"/>, or -1.</summary>
        private static int IndexOfRaw(string s, char ch, int start = 0)
        {
            for (int i = start; i < s.Length; i++)
            {
                if (s[i] == '\\') { i++; continue; }
                if (s[i] == ch) return i;
            }
            return -1;
        }

        private static List<string> SplitRaw(string s, char ch)
        {
            var list = new List<string>();
            int start = 0;
            for (int i = IndexOfRaw(s, ch); i >= 0; i = IndexOfRaw(s, ch, start))
            {
                list.Add(s.Substring(start, i - start));
                start = i + 1;
            }
            list.Add(s.Substring(start));
            return list;
        }

        public static string ToText(IEnumerable<JoinLink> links)
        {
            var sb = new StringBuilder();
            foreach (var l in links)
            {
                sb.Append("[link]\n");
                sb.Append("id=").Append(l.Id.ToString(CultureInfo.InvariantCulture)).Append('\n');
                sb.Append("name=").Append(Esc(l.Name)).Append('\n');
                sb.Append("type=").Append(l.OnType ? "1" : "0").Append('\n');
                sb.Append("enabled=").Append(l.Enabled ? "1" : "0").Append('\n');
                sb.Append("categories=").Append(string.Join(";", l.Categories.Select(Esc))).Append('\n');
                sb.Append("target=").Append(Esc(l.Target)).Append('\n');
                sb.Append("separator=").Append(Esc(l.Separator)).Append('\n');
                foreach (var p in l.Parts)
                    sb.Append("part=").Append(p.Kind.ToString()).Append('|').Append(Esc(p.Value)).Append('\n');
                sb.Append("[end]\n");
            }
            return sb.ToString();
        }

        public static List<JoinLink> Parse(string text)
        {
            var result = new List<JoinLink>();
            if (string.IsNullOrEmpty(text)) return result;
            JoinLink? cur = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                try
                {
                    if (line == "[link]") { if (cur != null) result.Add(cur); cur = new JoinLink(); continue; }
                    if (line == "[end]") { if (cur != null) result.Add(cur); cur = null; continue; }
                    if (cur == null) continue;
                    int eq = IndexOfRaw(line, '=');
                    if (eq <= 0) continue;
                    var key = line.Substring(0, eq);
                    var val = line.Substring(eq + 1);
                    switch (key)
                    {
                        case "id": if (int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) cur.Id = id; break;
                        case "name": cur.Name = Unesc(val); break;
                        case "type": cur.OnType = val == "1"; break;
                        case "enabled": cur.Enabled = val != "0"; break;
                        case "categories":
                            cur.Categories = val.Length == 0 ? new List<string>() : SplitRaw(val, ';').Select(Unesc).ToList();
                            break;
                        case "target": cur.Target = Unesc(val); break;
                        case "separator": cur.Separator = Unesc(val); break;
                        case "part":
                            int bar = IndexOfRaw(val, '|');
                            if (bar > 0 && Enum.TryParse<JoinPartKind>(val.Substring(0, bar), out var kind) && Enum.IsDefined(typeof(JoinPartKind), kind))
                                cur.Parts.Add(new JoinPart { Kind = kind, Value = Unesc(val.Substring(bar + 1)) });
                            break;
                    }
                }
                catch (Exception) { /* skip the line */ }
            }
            if (cur != null) result.Add(cur);
            return result;
        }

        public static List<string> Problems(JoinLink link, IReadOnlyCollection<string> knownParameters)
        {
            var list = new List<string>();
            if (string.IsNullOrWhiteSpace(link.Target)) list.Add("No target parameter is chosen.");
            if (link.Parts.Count == 0) list.Add("There is nothing to join: add at least one part.");
            if (link.Categories.Count == 0) list.Add("No categories are chosen.");
            var sources = link.Sources();
            if (!string.IsNullOrWhiteSpace(link.Target) && sources.Exists(s => string.Equals(s, link.Target, StringComparison.OrdinalIgnoreCase)))
                list.Add("The target '" + link.Target + "' is also used as a source, so it would feed itself.");
            var known = new HashSet<string>(knownParameters, StringComparer.OrdinalIgnoreCase);
            foreach (var s in sources)
                if (!known.Contains(s)) list.Add("The source parameter '" + s + "' was not found.");
            return list;
        }
    }
}
