using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CamelRoots.Core.Tables
{
    public enum TableSource { Excel = 0, Csv = 1, Pdf = 2, Image = 3 }

    public enum TableViewKind { Legend = 0, Drafting = 1, Schedule = 2 }

    public enum UpdateBehavior { DataOnly = 0, DataAndFormatting = 1, RecreateView = 2 }

    public enum LinkState { New = 0, UpToDate = 1, FileChanged = 2, Missing = 3, Edited = 4 }

    /// <summary>Where a placed table came from and how it was placed; stored as one line of text.</summary>
    public sealed class TableLink
    {
        public string Path = "";
        public bool Relative;
        public TableSource Source;
        public string Sheet = "";
        public RegionKind Region;
        /// <summary>A named range name, a custom A1 range or a PDF page list.</summary>
        public string RegionName = "";
        public TableViewKind View = TableViewKind.Legend;
        public int Scale = 1;
        public int Dpi = 300;
        public bool AutoSync;
        public bool BlackWhite;
        /// <summary>Last-write UTC ticks of the file at import.</summary>
        public long FileTicks;
        public long ViewId = -1;
        public string ViewName = "";

        public bool IsImage => Source == TableSource.Pdf || Source == TableSource.Image;

        public static TableSource SourceOf(string path)
        {
            var ext = (System.IO.Path.GetExtension(path ?? "") ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".xlsx":
                case ".xlsm": return TableSource.Excel;
                case ".csv":
                case ".txt": return TableSource.Csv;
                case ".pdf": return TableSource.Pdf;
                case ".png":
                case ".jpg":
                case ".jpeg":
                case ".bmp":
                case ".tif":
                case ".tiff": return TableSource.Image;
                default: throw new ArgumentException("Unsupported table source: " + path, nameof(path));
            }
        }

        private static string Esc(string s)
        {
            var sb = new StringBuilder(s.Length + 4);
            foreach (var ch in s)
            {
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case ';': sb.Append("\\;"); break;
                    case '=': sb.Append("\\="); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }

        private static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

        public string ToText()
        {
            var sb = new StringBuilder("tablelink=1");
            void Add(string k, string v) => sb.Append(';').Append(k).Append('=').Append(Esc(v));
            Add("path", Path);
            Add("relative", Relative ? "1" : "0");
            Add("source", Source.ToString());
            Add("sheet", Sheet);
            Add("region", Region.ToString());
            Add("regionname", RegionName);
            Add("view", View.ToString());
            Add("scale", I(Scale));
            Add("dpi", I(Dpi));
            Add("autosync", AutoSync ? "1" : "0");
            Add("bw", BlackWhite ? "1" : "0");
            Add("ticks", I(FileTicks));
            Add("viewid", I(ViewId));
            Add("viewname", ViewName);
            return sb.ToString();
        }

        public static TableLink? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var pairs = new List<KeyValuePair<string, string>>();
            var key = new StringBuilder();
            var val = new StringBuilder();
            bool inValue = false;
            string s = text!.Trim('\r', '\n');
            for (int i = 0; i <= s.Length; i++)
            {
                if (i == s.Length || s[i] == ';')
                {
                    if (inValue || key.Length > 0)
                        pairs.Add(new KeyValuePair<string, string>(key.ToString(), val.ToString()));
                    key.Clear();
                    val.Clear();
                    inValue = false;
                    continue;
                }
                char ch = s[i];
                if (ch == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    ch = n == 'n' ? '\n' : n == 'r' ? '\r' : n;
                }
                else if (ch == '=' && !inValue)
                {
                    inValue = true;
                    continue;
                }
                (inValue ? val : key).Append(ch);
            }

            if (pairs.Count == 0 || pairs[0].Key != "tablelink") return null;
            var link = new TableLink();
            foreach (var kv in pairs)
            {
                var v = kv.Value;
                switch (kv.Key)
                {
                    case "path": link.Path = v; break;
                    case "relative": link.Relative = v == "1"; break;
                    case "source": link.Source = ParseEnum(v, TableSource.Excel); break;
                    case "sheet": link.Sheet = v; break;
                    case "region": link.Region = ParseEnum(v, RegionKind.UsedRange); break;
                    case "regionname": link.RegionName = v; break;
                    case "view": link.View = ParseEnum(v, TableViewKind.Legend); break;
                    case "scale": link.Scale = ParseInt(v, 1); break;
                    case "dpi": link.Dpi = ParseInt(v, 300); break;
                    case "autosync": link.AutoSync = v == "1"; break;
                    case "bw": link.BlackWhite = v == "1"; break;
                    case "ticks": link.FileTicks = ParseLong(v, 0); break;
                    case "viewid": link.ViewId = ParseLong(v, -1); break;
                    case "viewname": link.ViewName = v; break;
                }
            }
            return link;
        }

        private static T ParseEnum<T>(string v, T fallback) where T : struct
        {
            if (Enum.TryParse<T>(v, true, out var e) && Enum.IsDefined(typeof(T), e)) return e;
            return fallback;
        }

        private static int ParseInt(string v, int fallback) =>
            int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;

        private static long ParseLong(string v, long fallback) =>
            long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;

        public LinkState StateFor(bool fileExists, long currentTicks)
        {
            if (ViewId < 0) return LinkState.New;
            if (!fileExists) return LinkState.Missing;
            if (currentTicks != FileTicks) return LinkState.FileChanged;
            return LinkState.UpToDate;
        }

        // ---------------------------------------------------------------- paths (Windows style)

        private static List<string> Segments(string path)
        {
            var list = new List<string>();
            foreach (var p in path.Replace('/', '\\').Split('\\'))
                if (p.Length > 0) list.Add(p);
            return list;
        }

        private static bool IsUnc(string path)
        {
            var p = path.Replace('/', '\\');
            return p.StartsWith("\\\\", StringComparison.Ordinal);
        }

        private static bool IsAbsolute(string path)
        {
            if (path.Length >= 2 && path[1] == ':') return true;
            return path.StartsWith("\\", StringComparison.Ordinal) || path.StartsWith("/", StringComparison.Ordinal);
        }

        public static string MakeRelative(string fullPath, string baseFolder)
        {
            if (string.IsNullOrEmpty(fullPath) || string.IsNullOrEmpty(baseFolder)) return fullPath;
            if (!IsAbsolute(fullPath) || !IsAbsolute(baseFolder)) return fullPath;
            bool unc = IsUnc(fullPath);
            if (unc != IsUnc(baseFolder)) return fullPath;
            var f = Segments(fullPath);
            var b = Segments(baseFolder);
            int rootLen = unc ? 2 : 1; // server+share, or the drive
            if (f.Count < rootLen || b.Count < rootLen) return fullPath;
            for (int i = 0; i < rootLen; i++)
                if (!string.Equals(f[i], b[i], StringComparison.OrdinalIgnoreCase)) return fullPath;

            int common = 0;
            while (common < b.Count && common < f.Count - 1 && string.Equals(f[common], b[common], StringComparison.OrdinalIgnoreCase)) common++;

            var sb = new StringBuilder();
            int ups = b.Count - common;
            if (ups == 0) sb.Append(".\\");
            for (int i = 0; i < ups; i++) sb.Append("..\\");
            for (int i = common; i < f.Count; i++)
            {
                if (i > common) sb.Append('\\');
                sb.Append(f[i]);
            }
            return sb.ToString();
        }

        public static string Resolve(string path, string baseFolder)
        {
            if (string.IsNullOrEmpty(path) || IsAbsolute(path) || string.IsNullOrEmpty(baseFolder)) return path;
            bool unc = IsUnc(baseFolder);
            int rootLen = unc ? 2 : 1;
            var parts = Segments(baseFolder);
            foreach (var seg in Segments(path))
            {
                if (seg == ".") continue;
                if (seg == "..")
                {
                    if (parts.Count > rootLen) parts.RemoveAt(parts.Count - 1);
                    continue;
                }
                parts.Add(seg);
            }
            var joined = string.Join("\\", parts.ToArray());
            if (unc) return "\\\\" + joined;
            return parts.Count == 1 ? joined + "\\" : joined;
        }
    }

    public static class CsvTable
    {
        public static List<string?[]> Parse(string text, char? delimiter = null)
        {
            var rows = new List<string?[]>();
            if (string.IsNullOrEmpty(text)) return rows;
            if (text[0] == '\uFEFF') text = text.Substring(1);
            char d = delimiter ?? Detect(text);

            var fields = new List<string?>();
            var sb = new StringBuilder();
            bool quoted = false, wasQuoted = false, any = false;

            void EndField()
            {
                fields.Add(sb.Length == 0 ? null : sb.ToString());
                sb.Clear();
                wasQuoted = false;
            }
            void EndRow()
            {
                EndField();
                rows.Add(fields.ToArray());
                fields.Clear();
                any = false;
            }

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { sb.Append('"'); i++; }
                        else quoted = false;
                    }
                    else sb.Append(c);
                    continue;
                }
                if (c == '"' && sb.Length == 0 && !wasQuoted) { quoted = true; wasQuoted = true; any = true; }
                else if (c == d) { EndField(); any = true; }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    EndRow();
                }
                else { sb.Append(c); any = true; }
            }
            if (any || sb.Length > 0 || fields.Count > 0) EndRow();
            return rows;
        }

        private static char Detect(string text)
        {
            int comma = 0, semi = 0, tab = 0;
            bool quoted = false;
            foreach (var c in text)
            {
                if (c == '"') quoted = !quoted;
                else if (!quoted)
                {
                    if (c == '\n' || c == '\r') break;
                    if (c == ',') comma++;
                    else if (c == ';') semi++;
                    else if (c == '\t') tab++;
                }
            }
            if (comma == 0 && semi == 0 && tab == 0) return ',';
            if (comma >= semi && comma >= tab) return ',';
            return semi >= tab ? ';' : '\t';
        }
    }
}
