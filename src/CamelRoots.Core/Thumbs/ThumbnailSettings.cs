#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace CamelRoots.Core.Thumbs
{
    public sealed class ThumbAppearance
    {
        public string ViewType { get; set; } = "";
        public string DisplayStyle { get; set; } = "";
        public string DetailLevel { get; set; } = "";

        public static ThumbAppearance Default3D() => new ThumbAppearance { ViewType = ThumbOptions.ViewTypes[0], DisplayStyle = "Realistic", DetailLevel = "Fine" };
        public static ThumbAppearance Default2D() => new ThumbAppearance { ViewType = "", DisplayStyle = "Hidden Line", DetailLevel = "Fine" };
    }

    public static class ThumbOptions
    {
        public static readonly string[] ViewTypes =
        {
            "3D View: Top, Front, Right", "3D View: Front, Left", "Front", "Back", "Left", "Right", "Top", "Plan",
        };
        public static readonly string[] DisplayStyles = { "Wireframe", "Hidden Line", "Shaded", "Consistent Colors", "Realistic", "Rendering" };
        public static readonly string[] DetailLevels = { "Coarse", "Medium", "Fine" };
    }

    public sealed class ThumbOverride
    {
        public List<string> Categories { get; set; } = new List<string>();
        public ThumbAppearance Look { get; set; } = ThumbAppearance.Default3D();
    }

    public sealed class ThumbnailSettings
    {
        public ThumbAppearance Default3D { get; set; } = ThumbAppearance.Default3D();
        public ThumbAppearance Default2D { get; set; } = ThumbAppearance.Default2D();
        public List<ThumbOverride> Overrides { get; set; } = new List<ThumbOverride>();
        public string ViewName { get; set; } = "Preview";
        public bool SaveImages { get; set; }
        public bool KeepAspect { get; set; }
        public string ImageFolder { get; set; } = "";
        public bool SaveInPlace { get; set; } = true;
        public string OutputFolder { get; set; } = "";

        /// <summary>The first override listing the category (case-insensitive), else the matching default.</summary>
        public ThumbAppearance For(string? category, bool is3D)
        {
            if (!string.IsNullOrEmpty(category))
                foreach (var o in Overrides)
                    if (o.Categories.Any(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase))) return o.Look;
            return is3D ? Default3D : Default2D;
        }

        public static string OutputPath(string sourceRfa, ThumbnailSettings s)
        {
            if (s.SaveInPlace || string.IsNullOrWhiteSpace(s.OutputFolder)) return sourceRfa;
            return Path.Combine(s.OutputFolder, Path.GetFileName(sourceRfa));
        }

        public static string BackupPath(string rfa)
            => Path.Combine(Path.GetDirectoryName(rfa) ?? "", Path.GetFileNameWithoutExtension(rfa) + ".backup.rfa");

        // ---- text format: key=value lines; "override" lines: override=cat1|cat2;view;display;detail ----

        private static string Esc(string? s)
        {
            var sb = new StringBuilder();
            foreach (var c in s ?? "")
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case ';': sb.Append("\\s"); break;
                    case '|': sb.Append("\\p"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string Unesc(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    i++;
                    switch (s[i])
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 's': sb.Append(';'); break;
                        case 'p': sb.Append('|'); break;
                        default: sb.Append(s[i]); break;
                    }
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        private static string Look(ThumbAppearance a) => Esc(a.ViewType) + ";" + Esc(a.DisplayStyle) + ";" + Esc(a.DetailLevel);

        private static ThumbAppearance ParseLook(string[] parts, int from)
        {
            string P(int i) => from + i < parts.Length ? Unesc(parts[from + i]) : "";
            return new ThumbAppearance { ViewType = P(0), DisplayStyle = P(1), DetailLevel = P(2) };
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append("default3d=").Append(Look(Default3D)).Append('\n');
            sb.Append("default2d=").Append(Look(Default2D)).Append('\n');
            foreach (var o in Overrides)
                sb.Append("override=").Append(string.Join("|", o.Categories.Select(Esc))).Append(';').Append(Look(o.Look)).Append('\n');
            sb.Append("viewname=").Append(Esc(ViewName)).Append('\n');
            sb.Append("saveimages=").Append(SaveImages ? "1" : "0").Append('\n');
            sb.Append("keepaspect=").Append(KeepAspect ? "1" : "0").Append('\n');
            sb.Append("imagefolder=").Append(Esc(ImageFolder)).Append('\n');
            sb.Append("saveinplace=").Append(SaveInPlace ? "1" : "0").Append('\n');
            sb.Append("outputfolder=").Append(Esc(OutputFolder)).Append('\n');
            return sb.ToString();
        }

        public static ThumbnailSettings Parse(string? text)
        {
            var s = new ThumbnailSettings();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                int eq = line.IndexOf('=');
                if (eq <= 0 || line.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                var val = line.Substring(eq + 1);
                var parts = val.Split(';');
                bool B() => val.Trim() == "1" || val.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
                switch (key)
                {
                    case "default3d": s.Default3D = ParseLook(parts, 0); break;
                    case "default2d": s.Default2D = ParseLook(parts, 0); break;
                    case "override":
                        s.Overrides.Add(new ThumbOverride
                        {
                            Categories = parts[0].Length == 0 ? new List<string>() : parts[0].Split('|').Select(Unesc).ToList(),
                            Look = ParseLook(parts, 1),
                        });
                        break;
                    case "viewname": s.ViewName = Unesc(val); break;
                    case "saveimages": s.SaveImages = B(); break;
                    case "keepaspect": s.KeepAspect = B(); break;
                    case "imagefolder": s.ImageFolder = Unesc(val); break;
                    case "saveinplace": s.SaveInPlace = B(); break;
                    case "outputfolder": s.OutputFolder = Unesc(val); break;
                }
            }
            return s;
        }
    }
}
