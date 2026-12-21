using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace CamelRoots.Core.Families
{
    /// <summary>The library settings shared by the Export and Import tabs.</summary>
    public sealed class LibraryPrefs
    {
        public List<string> Repositories { get; } = new List<string>();
        public bool DeleteBackups { get; set; }
        public int MaxBackups { get; set; } = 10;
        public bool GroupByCategory { get; set; } = true;
        public int SubfolderDepth { get; set; } = 1;

        public string Write()
        {
            var lines = new List<string>
            {
                "deleteBackups=" + (DeleteBackups ? "1" : "0"),
                "maxBackups=" + MaxBackups.ToString(CultureInfo.InvariantCulture),
                "groupByCategory=" + (GroupByCategory ? "1" : "0"),
                "subfolderDepth=" + SubfolderDepth.ToString(CultureInfo.InvariantCulture),
            };
            lines.AddRange(Repositories.Select(r => "repository=" + r));
            return string.Join("\n", lines);
        }

        public static LibraryPrefs Parse(string? text)
        {
            var p = new LibraryPrefs();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq), v = line.Substring(eq + 1);
                switch (k)
                {
                    case "deleteBackups": p.DeleteBackups = v == "1"; break;
                    case "maxBackups": if (int.TryParse(v, out var m)) p.MaxBackups = Math.Max(1, Math.Min(999, m)); break;
                    case "groupByCategory": p.GroupByCategory = v == "1"; break;
                    case "subfolderDepth": if (int.TryParse(v, out var d)) p.SubfolderDepth = Math.Max(0, Math.Min(5, d)); break;
                    case "repository": if (v.Length > 0 && !p.Repositories.Contains(v, StringComparer.OrdinalIgnoreCase)) p.Repositories.Add(v); break;
                }
            }
            return p;
        }
    }

    /// <summary>One family to write out, and where.</summary>
    public sealed class ExportTarget
    {
        public long Family { get; set; }
        public string Name { get; set; } = "";
        public string Category { get; set; } = "";
        /// <summary>The linked model the family comes from; empty for the open model.</summary>
        public string Link { get; set; } = "";
        public string Folder { get; set; } = "";
        public string Path { get; set; } = "";
        public bool TooLong { get; set; }
        /// <summary>Another family of this export would land on the same file.</summary>
        public bool Clash { get; set; }
    }

    /// <summary>A family file found in a repository.</summary>
    public sealed class LibraryEntry
    {
        public string Repository { get; set; } = "";
        public string Path { get; set; } = "";
        public string FileName => System.IO.Path.GetFileNameWithoutExtension(Path);
        /// <summary>The folder under the repository, which the export names after the category.</summary>
        public string Folder { get; set; } = "";
    }

    public static class FamilyLibrary
    {
        /// <summary>Windows' classic path limit for a file: longer paths can't be saved.</summary>
        public const int MaxPath = 259;

        private static readonly Regex Backup = new Regex(@"\.\d{4}\.rfa$", RegexOptions.IgnoreCase);

        public static bool IsBackup(string file) => Backup.IsMatch(file);

        public static string SafeName(string name)
        {
            var bad = new HashSet<char>(System.IO.Path.GetInvalidFileNameChars()) { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };
            var chars = (name ?? "").Trim().Select(c => bad.Contains(c) || c < 32 ? '_' : c).ToArray();
            var s = new string(chars).TrimEnd('.', ' ');
            return s.Length == 0 ? "_" : s;
        }

        /// <summary>
        /// Where each family goes: the row's folder, a category folder when grouping, a folder
        /// per linked model, and the family name. Clashes and over-long paths are flagged.
        /// </summary>
        public static void Plan(IReadOnlyList<ExportTarget> rows, bool groupByCategory)
        {
            foreach (var r in rows)
            {
                var folder = r.Folder;
                if (r.Link.Length > 0) folder = System.IO.Path.Combine(folder, SafeName(r.Link));
                if (groupByCategory && r.Category.Length > 0) folder = System.IO.Path.Combine(folder, SafeName(r.Category));
                r.Path = System.IO.Path.Combine(folder, SafeName(r.Name) + ".rfa");
                r.TooLong = r.Path.Length > MaxPath;
                r.Clash = false;
            }
            foreach (var g in rows.GroupBy(r => r.Path, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                foreach (var r in g) r.Clash = true;
        }

        /// <summary>Clashing rows get " (2)", " (3)"… so each is written to a file of its own.</summary>
        public static void SplitClashes(IReadOnlyList<ExportTarget> rows)
        {
            foreach (var g in rows.GroupBy(r => r.Path, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                int n = 1;
                foreach (var r in g.Skip(1))
                {
                    n++;
                    var dir = System.IO.Path.GetDirectoryName(r.Path) ?? "";
                    r.Path = System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(r.Path) + " (" + n.ToString(CultureInfo.InvariantCulture) + ").rfa");
                    r.TooLong = r.Path.Length > MaxPath;
                }
                foreach (var r in g) r.Clash = false;
            }
        }

        /// <summary>The name used when the file there was saved by a newer Revit: "Door (Revit 2026).rfa".</summary>
        public static string Versioned(string path, int year)
        {
            var dir = System.IO.Path.GetDirectoryName(path) ?? "";
            return System.IO.Path.Combine(dir, System.IO.Path.GetFileNameWithoutExtension(path) + " (Revit " + year.ToString(CultureInfo.InvariantCulture) + ").rfa");
        }

        /// <summary>
        /// What happens to the numbered backups Revit leaves next to a family ("Door.0001.rfa"):
        /// deleted, or moved to zBackup keeping the newest <paramref name="max"/> there.
        /// </summary>
        public static (List<string> Delete, List<string> Move) Backups(string familyPath, IEnumerable<string> beside, IEnumerable<string> inBackup, bool delete, int max)
        {
            string stem = System.IO.Path.GetFileNameWithoutExtension(familyPath);
            bool Mine(string f) => IsBackup(f) && System.IO.Path.GetFileName(f).StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)
                && System.IO.Path.GetFileName(f).Length == stem.Length + 9;
            var near = beside.Where(Mine).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            var kept = inBackup.Where(Mine).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            if (delete) return (near.Concat(kept).ToList(), new List<string>());
            int total = near.Count + kept.Count;
            var drop = kept.Take(Math.Max(0, total - Math.Max(1, max))).ToList();
            int stillOver = total - drop.Count - Math.Max(1, max);
            var dropNear = stillOver > 0 ? near.Take(stillOver).ToList() : new List<string>();
            return (drop.Concat(dropNear).ToList(), near.Except(dropNear).ToList());
        }

        /// <summary>Every family file in the repositories, down to <paramref name="depth"/> folders deep; backups and zBackup are left out.</summary>
        public static List<LibraryEntry> Scan(IEnumerable<string> repositories, int depth)
        {
            var list = new List<LibraryEntry>();
            foreach (var repo in repositories)
            {
                if (!Directory.Exists(repo)) continue;
                void Walk(string dir, int level)
                {
                    IEnumerable<string> files;
                    try { files = Directory.EnumerateFiles(dir, "*.rfa").ToList(); } catch (Exception) { return; }
                    foreach (var f in files)
                        if (!IsBackup(f))
                            list.Add(new LibraryEntry { Repository = repo, Path = f, Folder = Relative(repo, dir) });
                    if (level >= depth) return;
                    IEnumerable<string> dirs;
                    try { dirs = Directory.EnumerateDirectories(dir).ToList(); } catch (Exception) { return; }
                    foreach (var d in dirs)
                        if (!string.Equals(System.IO.Path.GetFileName(d), "zBackup", StringComparison.OrdinalIgnoreCase)) Walk(d, level + 1);
                }
                Walk(repo, 0);
            }
            return list.OrderBy(e => e.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.FileName, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string Relative(string root, string dir)
        {
            var r = System.IO.Path.GetFullPath(root).TrimEnd(System.IO.Path.DirectorySeparatorChar);
            var d = System.IO.Path.GetFullPath(dir).TrimEnd(System.IO.Path.DirectorySeparatorChar);
            return d.Length <= r.Length ? "" : d.Substring(r.Length + 1);
        }
    }
}
