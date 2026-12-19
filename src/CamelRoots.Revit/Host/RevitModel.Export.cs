using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Batch Export, on Revit.</summary>
    internal sealed partial class RevitModel
    {
        public ExportFormat Available
        {
            get
            {
                var f = ExportFormat.Dwg | ExportFormat.Dwf | ExportFormat.Dgn | ExportFormat.Image | ExportFormat.Ifc;
                if (Compat.HasPdfExport) f |= ExportFormat.Pdf;
                try { if (OptionalFunctionalityUtils.IsNavisworksExporterAvailable()) f |= ExportFormat.Nwc; } catch (Exception) { }
                return f;
            }
        }

        public List<string> DwgSetups()
        {
            var list = new List<string>();
            try { list.AddRange(BaseExportOptions.GetPredefinedSetupNames(_doc)); } catch (Exception) { }
            if (list.Count == 0) list.Add("Default settings");
            return list;
        }

        public Dictionary<string, string> ParameterValues(long id)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var e = _doc.GetElement(Compat.Id(id));
            if (e == null) return map;
            foreach (Parameter p in e.Parameters)
            {
                var name = p.Definition?.Name;
                if (string.IsNullOrEmpty(name) || map.ContainsKey(name!)) continue;
                try { map[name!] = ModelData.Text(p); } catch (Exception) { }
            }
            return map;
        }

        public WriteResult Export(ExportJob job, Action<double, string>? progress = null)
        {
            var r = new WriteResult();
            var views = job.Items.Select(kv => (View: _doc.GetElement(Compat.Id(kv.Key)) as View, Name: kv.Value)).Where(x => x.View != null).Select(x => (View: x.View!, x.Name)).ToList();
            int steps = 0, total = Math.Max(1, views.Count * Count(job.Formats));
            void Step(string what) => progress?.Invoke((double)steps++ / total, what);

            if ((job.Formats & ExportFormat.Pdf) != 0) Pdf(job, views, r, Step);

            if ((job.Formats & ExportFormat.Dwg) != 0)
            {
                DWGExportOptions? opts = null;
                try { opts = DWGExportOptions.GetPredefinedOptions(_doc, job.DwgSetup); } catch (Exception) { }
                opts ??= new DWGExportOptions();
                opts.MergedViews = true;
                foreach (var (v, name) in views)
                {
                    Step(name + ".dwg");
                    if (v is ViewSchedule) continue;
                    Try(r, name + ".dwg", () => _doc.Export(job.Folder, name + ".dwg", new List<ElementId> { v.Id }, opts));
                }
            }

            if ((job.Formats & ExportFormat.Dwf) != 0)
            {
                var o = new DWFExportOptions { MergedViews = true };
                foreach (var (v, name) in views)
                {
                    Step(name + ".dwf");
                    if (v is ViewSchedule) continue;
                    Try(r, name + ".dwf", () =>
                    {
                        var set = new ViewSet();
                        set.Insert(v);
                        if (!_doc.Export(job.Folder, name, set, o)) throw new InvalidOperationException("Revit reported a failure.");
                    });
                }
            }

            if ((job.Formats & ExportFormat.Dgn) != 0)
            {
                var o = new DGNExportOptions { MergedViews = true };
                foreach (var (v, name) in views)
                {
                    Step(name + ".dgn");
                    if (v is ViewSchedule) continue;
                    Try(r, name + ".dgn", () =>
                    {
                        if (!_doc.Export(job.Folder, name + ".dgn", new List<ElementId> { v.Id }, o)) throw new InvalidOperationException("Revit reported a failure.");
                    });
                }
            }

            if ((job.Formats & ExportFormat.Image) != 0)
                foreach (var (v, name) in views)
                {
                    Step(name + ".png");
                    Try(r, name + ".png", () => Image(job, v, name));
                }

            if ((job.Formats & ExportFormat.Ifc) != 0)
                foreach (var (v, name) in views.Where(x => x.View is View3D))
                {
                    Step(name + ".ifc");
                    Try(r, name + ".ifc", () =>
                    {
                        // The IFC exporter needs an open transaction; nothing it does is kept.
                        using var t = new Transaction(_doc, "CamelRoots IFC export");
                        t.Start();
                        var o = new IFCExportOptions { FilterViewId = v.Id };
                        bool ok = _doc.Export(job.Folder, name + ".ifc", o);
                        t.RollBack();
                        if (!ok) throw new InvalidOperationException("the IFC exporter reported a failure.");
                    });
                }

            if ((job.Formats & ExportFormat.Nwc) != 0)
                foreach (var (v, name) in views.Where(x => x.View is View3D))
                {
                    Step(name + ".nwc");
                    Try(r, name + ".nwc", () => _doc.Export(job.Folder, name, new NavisworksExportOptions { ExportScope = NavisworksExportScope.View, ViewId = v.Id }));
                }

            progress?.Invoke(1, "");
            return r;
        }

        private static int Count(ExportFormat f)
        {
            int n = 0;
            for (int bit = 1; bit <= (int)ExportFormat.Dgn; bit <<= 1) if (((int)f & bit) != 0) n++;
            return n;
        }

        private static void Try(WriteResult r, string what, Action a)
        {
            try { a(); r.Written++; }
            catch (Exception ex) { r.Failures.Add(what + ": " + ex.Message); }
        }

        private void Pdf(ExportJob job, List<(View View, string Name)> views, WriteResult r, Action<string> step)
        {
#if REVIT2022_OR_GREATER
            if (job.CombinePdf)
            {
                var name = Core.Text.NamePattern.FileName(job.CombinedName.Length == 0 ? Title : job.CombinedName);
                step(name + ".pdf");
                Try(r, name + ".pdf", () =>
                {
                    var o = new PDFExportOptions { Combine = true, FileName = name, PaperFormat = ExportPaperFormat.Default };
                    if (!_doc.Export(job.Folder, views.Select(v => v.View.Id).ToList(), o)) throw new InvalidOperationException("Revit reported a failure.");
                });
                return;
            }
            foreach (var (v, name) in views)
            {
                step(name + ".pdf");
                Try(r, name + ".pdf", () =>
                {
                    var o = new PDFExportOptions { Combine = true, FileName = name, PaperFormat = ExportPaperFormat.Default };
                    if (!_doc.Export(job.Folder, new List<ElementId> { v.Id }, o)) throw new InvalidOperationException("Revit reported a failure.");
                });
            }
#else
            r.Failures.Add("PDF export needs Revit 2022 or later.");
#endif
        }

        private void Image(ExportJob job, View v, string name)
        {
            // Revit names exported images itself, so export into an empty folder and move the result.
            var temp = Path.Combine(Path.GetTempPath(), "CamelRoots-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                var o = new ImageExportOptions
                {
                    ExportRange = ExportRange.SetOfViews,
                    FilePath = Path.Combine(temp, "x"),
                    ZoomType = ZoomFitType.FitToPage,
                    FitDirection = FitDirectionType.Horizontal,
                    PixelSize = job.ImagePixels,
                    HLRandWFViewsFileType = ImageFileType.PNG,
                    ShadowViewsFileType = ImageFileType.PNG,
                    ImageResolution = ImageResolution.DPI_300,
                };
                o.SetViewsAndSheets(new List<ElementId> { v.Id });
                _doc.ExportImage(o);
                var made = Directory.GetFiles(temp).FirstOrDefault() ?? throw new InvalidOperationException("Revit wrote no image.");
                var target = Path.Combine(job.Folder, name + Path.GetExtension(made));
                if (File.Exists(target)) File.Delete(target);
                File.Move(made, target);
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch (Exception) { }
            }
        }
    }
}
