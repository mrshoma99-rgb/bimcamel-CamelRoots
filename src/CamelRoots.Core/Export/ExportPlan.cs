using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CamelRoots.Core.Text;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Core.Export
{
    /// <summary>The export formats, in the order their tiles appear.</summary>
    public enum ExportKind { Pdf, Dwg, Dgn, Dwf, Nwc, Ifc, Img }

    /// <summary>What a sheet or view is, as far as the formats care.</summary>
    public enum SourceKind { Sheet, View2D, View3D, Schedule }

    /// <summary>One ticked sheet or view, with the file name the user gave it.</summary>
    public sealed class ExportSource
    {
        public long Id { get; set; }
        public string Number { get; set; } = "";
        public string Name { get; set; } = "";
        public SourceKind Kind { get; set; }
        /// <summary>Paper from the title block ("A1"), empty when unknown.</summary>
        public string Size { get; set; } = "";
        /// <summary>"Landscape" or "Portrait", empty when unknown.</summary>
        public string Orientation { get; set; } = "";
        /// <summary>File name without folder or extension.</summary>
        public string FileName { get; set; } = "";
    }

    /// <summary>One file to write (or a part of a combined one), as the Create tab lists it.</summary>
    public sealed class QueueItem
    {
        public QueueItem(ExportSource source, ExportKind format) { Source = source; Format = format; }
        public ExportSource Source { get; }
        public ExportKind Format { get; }
        public string Size { get; set; } = "";
        public string Orientation { get; set; } = "";
        /// <summary>Path under the export folder, with extension.</summary>
        public string RelativePath { get; set; } = "";
        /// <summary>True when this sheet goes into one file with others.</summary>
        public bool Combined { get; set; }
        /// <summary>Why the format can't take this sheet or view; empty when it can.</summary>
        public string Excluded { get; set; } = "";
        public bool IsExcluded => Excluded.Length > 0;
    }

    public sealed class PlanOptions
    {
        /// <summary>Put each format in a subfolder of its own (PDF\, DWG\…).</summary>
        public bool SplitByFormat { get; set; }
        public bool CombinePdf { get; set; }
        public string CombinedPdfName { get; set; } = "";
        public bool CombineDwf { get; set; }
        public string CombinedDwfName { get; set; } = "";
        public bool Dwfx { get; set; }
        /// <summary>The image extension, with its dot.</summary>
        public string ImageExtension { get; set; } = ".png";
    }

    /// <summary>
    /// Turns ticked sheets and views and ticked formats into the queue of files to write: which
    /// format takes which item, where each file goes, and names that never collide.
    /// </summary>
    public static class ExportPlan
    {
        public static readonly ExportKind[] Order = { ExportKind.Pdf, ExportKind.Dwg, ExportKind.Dgn, ExportKind.Dwf, ExportKind.Nwc, ExportKind.Ifc, ExportKind.Img };

        public const string DefaultSize = "Default";
        public const string Landscape = "Landscape";
        public const string Portrait = "Portrait";

        public static string Label(ExportKind k) => k.ToString().ToUpperInvariant();

        public static string Extension(ExportKind k, PlanOptions o) => k switch
        {
            ExportKind.Pdf => ".pdf",
            ExportKind.Dwg => ".dwg",
            ExportKind.Dgn => ".dgn",
            ExportKind.Dwf => o.Dwfx ? ".dwfx" : ".dwf",
            ExportKind.Nwc => ".nwc",
            ExportKind.Ifc => ".ifc",
            _ => o.ImageExtension.StartsWith(".", StringComparison.Ordinal) ? o.ImageExtension : "." + o.ImageExtension,
        };

        /// <summary>Why <paramref name="format"/> can't take <paramref name="kind"/>; null when it can.</summary>
        public static string? Refuses(ExportKind format, SourceKind kind)
        {
            switch (format)
            {
                case ExportKind.Dwg:
                case ExportKind.Dgn:
                case ExportKind.Dwf:
                    return kind == SourceKind.Schedule ? "Schedules export only to PDF and images" : null;
                case ExportKind.Nwc:
                case ExportKind.Ifc:
                    return kind == SourceKind.View3D ? null : "Needs a 3D view";
                default:
                    return null;
            }
        }

        /// <summary>Paper sizes apply to the formats that print onto paper.</summary>
        public static bool HasPaper(ExportKind k) => k == ExportKind.Pdf || k == ExportKind.Dwf;

        public static string OrientationOf(double width, double height) => width >= height ? Landscape : Portrait;

        public static List<QueueItem> Build(IReadOnlyList<ExportSource> sources, IEnumerable<ExportKind> formats, PlanOptions options)
        {
            var on = new HashSet<ExportKind>(formats);
            var queue = new List<QueueItem>();
            // Each folder-and-extension pair keeps its own set of taken names.
            var taken = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> Names(string folder, string ext)
            {
                var key = folder + "|" + ext;
                if (!taken.TryGetValue(key, out var set)) taken[key] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                return set;
            }
            foreach (var f in Order)
            {
                if (!on.Contains(f)) continue;
                var folder = options.SplitByFormat ? Label(f) : "";
                var ext = Extension(f, options);
                bool combine = (f == ExportKind.Pdf && options.CombinePdf) || (f == ExportKind.Dwf && options.CombineDwf);
                string combined = "";
                if (combine)
                {
                    var name = NamePattern.FileName(f == ExportKind.Pdf ? options.CombinedPdfName : options.CombinedDwfName);
                    if (name.Length == 0) name = "Combined";
                    combined = Path.Combine(folder, NamePattern.Unique(name, Names(folder, ext)) + ext);
                }
                var names = Names(folder, ext);
                foreach (var s in sources)
                {
                    var item = new QueueItem(s, f)
                    {
                        Size = HasPaper(f) ? (s.Size.Length > 0 ? s.Size : DefaultSize) : Label(f),
                        Orientation = HasPaper(f) ? (s.Orientation.Length > 0 ? s.Orientation : Landscape) : "-",
                        Excluded = Refuses(f, s.Kind) ?? "",
                        Combined = combine,
                    };
                    if (!item.IsExcluded)
                    {
                        if (combine) item.RelativePath = combined;
                        else
                        {
                            var stem = NamePattern.FileName(s.FileName.Length > 0 ? s.FileName : s.Number.Length > 0 ? s.Number + " - " + s.Name : s.Name);
                            if (stem.Length == 0) stem = s.Id.ToString(CultureInfo.InvariantCulture);
                            item.RelativePath = Path.Combine(folder, NamePattern.Unique(stem, names) + ext);
                        }
                    }
                    queue.Add(item);
                }
            }
            return queue;
        }

        /// <summary>How many files the queue writes (a combined file counts once).</summary>
        public static int FileCount(IEnumerable<QueueItem> queue) =>
            queue.Where(q => !q.IsExcluded).Select(q => q.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        /// <summary>"2 sheets and 0 views selected · Total 2", as the Selection tab footer reads.</summary>
        public static (int Sheets, int Views) Split(IEnumerable<ExportSource> sources)
        {
            int s = 0, v = 0;
            foreach (var x in sources) if (x.Kind == SourceKind.Sheet) s++; else v++;
            return (s, v);
        }

        /// <summary>Write the export report: one row per queued item, with its outcome.</summary>
        public static void WriteReport(string path, IReadOnlyList<QueueItem> queue, IReadOnlyDictionary<QueueItem, string> outcome, string folder)
        {
            XlsxWriter.WriteFile(path, w =>
            {
                w.BeginSheet("Export", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 8, ColumnWidths = new double[] { 10, 14, 40, 8, 10, 12, 60, 40 } });
                w.WriteRow(new XlsxCell[] { "Type", "Number", "Name", "Format", "Size", "Orientation", "File", "Result" });
                foreach (var q in queue)
                {
                    var result = q.IsExcluded ? "Excluded: " + q.Excluded : outcome.TryGetValue(q, out var r) ? r : "Not run";
                    w.WriteRow(new XlsxCell[]
                    {
                        q.Source.Kind == SourceKind.Sheet ? "Sheet" : "View",
                        q.Source.Number, q.Source.Name, Label(q.Format), q.Size, q.Orientation,
                        q.IsExcluded ? "" : Path.Combine(folder, q.RelativePath), result,
                    });
                }
            });
        }
    }
}
