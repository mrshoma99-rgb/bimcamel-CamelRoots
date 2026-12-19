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

        public List<string> DgnSetups() => DwgSetups();

        public List<string> PaperSizes()
        {
            var list = new List<string> { Core.Export.ExportPlan.DefaultSize };
#if REVIT2022_OR_GREATER
            foreach (var n in Enum.GetNames(typeof(ExportPaperFormat)))
                if (n != nameof(ExportPaperFormat.Default)) list.Add(n.Replace('_', ' '));
#endif
            return list;
        }

        public WriteResult SavePrintSet(string name, List<long> ids)
        {
            var r = new WriteResult();
            var set = new ViewSet();
            foreach (var id in ids) if (_doc.GetElement(Compat.Id(id)) is View v && v.CanBePrinted) set.Insert(v);
            using var t = new Transaction(_doc, "CamelRoots: save print set");
            t.Start();
            try
            {
                var pm = _doc.PrintManager;
                pm.PrintRange = PrintRange.Select;
                var vss = pm.ViewSheetSetting;
                var existing = new FilteredElementCollector(_doc).OfClass(typeof(ViewSheetSet)).Cast<ViewSheetSet>().FirstOrDefault(x => x.Name == name);
                if (existing != null)
                {
                    vss.CurrentViewSheetSet = existing;
                    vss.CurrentViewSheetSet.Views = set;
                    vss.Save();
                }
                else
                {
                    vss.CurrentViewSheetSet.Views = set;
                    vss.SaveAs(name);
                }
                t.Commit();
                r.Written = set.Size;
            }
            catch (Exception ex)
            {
                if (t.HasStarted() && !t.HasEnded()) t.RollBack();
                r.Failures.Add(ex.Message);
            }
            return r;
        }

        public WriteResult Export(ExportJob job, Action<int, double>? progress = null)
        {
            var r = new WriteResult();
            for (int i = 0; i < job.Files.Count; i++)
            {
                var f = job.Files[i];
                progress?.Invoke(i, (double)i / Math.Max(1, job.Files.Count));
                try
                {
                    var dir = Path.GetDirectoryName(f.Path) ?? "";
                    Directory.CreateDirectory(dir);
                    var stem = Path.GetFileNameWithoutExtension(f.Path);
                    var views = f.Ids.Select(id => _doc.GetElement(Compat.Id(id)) as View).Where(v => v != null).Select(v => v!).ToList();
                    if (views.Count == 0) throw new InvalidOperationException("the sheet or view is no longer in the model.");
                    switch (f.Format)
                    {
                        case Core.Export.ExportKind.Pdf: Pdf(job.Pdf, f, dir, stem, views); break;
                        case Core.Export.ExportKind.Dwg: Cad(job.Dwg, dir, f.Path, views, dgn: false); break;
                        case Core.Export.ExportKind.Dgn: Cad(job.Dgn, dir, f.Path, views, dgn: true); break;
                        case Core.Export.ExportKind.Dwf: Dwf(job, dir, stem, views); break;
                        case Core.Export.ExportKind.Nwc: Nwc(job.Nwc, dir, stem, views[0]); break;
                        case Core.Export.ExportKind.Ifc: Ifc(job.Ifc, dir, Path.GetFileName(f.Path), views[0]); break;
                        default: Image(job.Image, views[0], f.Path); break;
                    }
                    r.Written++;
                }
                catch (Exception ex)
                {
                    f.Error = ex.Message;
                    r.Failures.Add(Path.GetFileName(f.Path) + ": " + ex.Message);
                }
            }
            progress?.Invoke(job.Files.Count, 1);
            return r;
        }

        private void Pdf(PdfSettings s, ExportFile f, string dir, string stem, List<View> views)
        {
#if REVIT2022_OR_GREATER
            var o = new PDFExportOptions
            {
                Combine = true,
                FileName = stem,
                PaperPlacement = s.Center ? PaperPlacementType.Center : PaperPlacementType.LowerLeft,
                ZoomType = s.FitToPage ? ZoomType.FitToPage : ZoomType.Zoom,
                AlwaysUseRaster = !s.Vector,
                RasterQuality = s.RasterQuality switch { 0 => RasterQualityType.Low, 1 => RasterQualityType.Medium, 3 => RasterQualityType.Presentation, _ => RasterQualityType.High },
                ColorDepth = s.Colors switch { 1 => ColorDepthType.BlackLine, 2 => ColorDepthType.GrayScale, _ => ColorDepthType.Color },
                ViewLinksInBlue = s.LinksInBlue,
                HideReferencePlane = s.HideRefPlanes,
                HideUnreferencedViewTags = s.HideUnreferencedTags,
                HideScopeBoxes = s.HideScopeBoxes,
                HideCropBoundaries = s.HideCropBoundaries,
                ReplaceHalftoneWithThinLines = s.ReplaceHalftone,
                MaskCoincidentLines = s.MaskCoincident,
                PaperFormat = ExportPaperFormat.Default,
            };
            if (!s.Center)
            {
                o.OriginOffsetX = s.OffsetX / 304.8;
                o.OriginOffsetY = s.OffsetY / 304.8;
            }
            if (!s.FitToPage) o.ZoomPercentage = Math.Max(1, Math.Min(1000, s.ZoomPercent));
            if (!s.KeepPaper || f.Size != Core.Export.ExportPlan.DefaultSize)
            {
                if (Enum.TryParse<ExportPaperFormat>(f.Size.Replace(' ', '_'), out var paper)) o.PaperFormat = paper;
                o.PaperOrientation = f.Orientation == Core.Export.ExportPlan.Portrait ? PageOrientationType.Portrait
                    : f.Orientation == Core.Export.ExportPlan.Landscape ? PageOrientationType.Landscape : PageOrientationType.Auto;
            }
            if (!_doc.Export(dir, views.Select(v => v.Id).ToList(), o)) throw new InvalidOperationException("Revit reported a failure.");
#else
            throw new InvalidOperationException("PDF export needs Revit 2022 or later.");
#endif
        }

        private void Cad(CadSettings s, string dir, string path, List<View> views, bool dgn)
        {
            var ids = views.Select(v => v.Id).ToList();
            if (dgn)
            {
                DGNExportOptions? o = null;
                try { if (s.Setup.Length > 0) o = DGNExportOptions.GetPredefinedOptions(_doc, s.Setup); } catch (Exception) { }
                o ??= new DGNExportOptions();
                o.MergedViews = !s.AsXrefs;
                if (!_doc.Export(dir, Path.GetFileName(path), ids, o)) throw new InvalidOperationException("Revit reported a failure.");
            }
            else
            {
                DWGExportOptions? o = null;
                try { if (s.Setup.Length > 0) o = DWGExportOptions.GetPredefinedOptions(_doc, s.Setup); } catch (Exception) { }
                o ??= new DWGExportOptions();
                o.MergedViews = !s.AsXrefs;
                if (!_doc.Export(dir, Path.GetFileName(path), ids, o)) throw new InvalidOperationException("Revit reported a failure.");
            }
        }

        private void Dwf(ExportJob job, string dir, string stem, List<View> views)
        {
            var set = new ViewSet();
            foreach (var v in views) set.Insert(v);
            var s = job.Dwf;
            bool ok;
            if (job.Dwfx)
            {
                var o = new DWFXExportOptions { MergedViews = views.Count > 1, CropBoxVisible = s.CropBoxVisible, ExportObjectData = s.ElementProperties, ExportingAreas = s.RoomsAndAreas, ExportTexture = s.Textures };
                o.ImageFormat = s.ImageFormat == 1 ? DWFImageFormat.Lossy : DWFImageFormat.Lossless;
                o.ImageQuality = Quality(s.ImageQuality);
                ok = _doc.Export(dir, stem, set, o);
            }
            else
            {
                var o = new DWFExportOptions { MergedViews = views.Count > 1, CropBoxVisible = s.CropBoxVisible, ExportObjectData = s.ElementProperties, ExportingAreas = s.RoomsAndAreas, ExportTexture = s.Textures };
                o.ImageFormat = s.ImageFormat == 1 ? DWFImageFormat.Lossy : DWFImageFormat.Lossless;
                o.ImageQuality = Quality(s.ImageQuality);
                ok = _doc.Export(dir, stem, set, o);
            }
            if (!ok) throw new InvalidOperationException("Revit reported a failure.");
        }

        private static DWFImageQuality Quality(int q) => q switch { 1 => DWFImageQuality.Low, 2 => DWFImageQuality.Medium, 3 => DWFImageQuality.High, _ => DWFImageQuality.Default };

        private void Nwc(NwcSettings s, string dir, string stem, View v)
        {
            if (!(v is View3D)) throw new InvalidOperationException("NWC needs a 3D view.");
            var o = new NavisworksExportOptions
            {
                ExportScope = NavisworksExportScope.View,
                ViewId = v.Id,
                ExportParts = s.Parts,
                ExportElementIds = s.ElementIds,
                Parameters = s.Parameters switch { 0 => NavisworksParameters.None, 1 => NavisworksParameters.Elements, _ => NavisworksParameters.All },
                ConvertElementProperties = s.ElementProperties,
                ExportLinks = s.Links,
                ExportRoomAsAttribute = s.RoomAsAttribute,
                ExportUrls = s.Urls,
                Coordinates = s.Shared ? NavisworksCoordinates.Shared : NavisworksCoordinates.Internal,
                DivideFileIntoLevels = s.DivideIntoLevels,
                ExportRoomGeometry = s.RoomGeometry,
                FindMissingMaterials = s.FindMaterials,
                ConvertLinkedCADFormats = s.LinkedCad,
                ConvertLights = s.Lights,
                FacetingFactor = s.Faceting > 0 ? s.Faceting : 1,
            };
            _doc.Export(dir, stem, o);
        }

        private void Ifc(IfcSettings s, string dir, string file, View v)
        {
            if (!(v is View3D)) throw new InvalidOperationException("IFC needs a 3D view.");
            // The IFC exporter needs an open transaction; nothing it does is kept.
            using var t = new Transaction(_doc, "CamelRoots IFC export");
            t.Start();
            try
            {
                var o = new IFCExportOptions
                {
                    FileVersion = s.Version switch { 1 => IFCVersion.IFC4RV, 2 => IFCVersion.IFC4DTV, 3 => IFCVersion.IFC2x3BFM, 4 => IFCVersion.IFCCOBIE, _ => IFCVersion.IFC2x3CV2 },
                    SpaceBoundaryLevel = s.SpaceBoundaries,
                    ExportBaseQuantities = s.BaseQuantities,
                    WallAndColumnSplitting = s.SplitByLevel,
                };
                if (s.VisibleOnly) o.FilterViewId = v.Id;
                void Opt(string key, bool value) => o.AddOption(key, value ? "true" : "false");
                Opt("VisibleElementsOfCurrentView", s.VisibleOnly);
                Opt("Export2DElements", s.Plan2D);
                Opt("ExportLinkedFiles", s.LinkedAsSeparate);
                Opt("ExportInternalRevitPropertySets", s.RevitPsets);
                Opt("ExportIFCCommonPropertySets", s.CommonPsets);
                Opt("ExportPartsAsBuildingElements", s.PartsAsElements);
                Opt("ExportBoundingBox", s.BoundingBox);
                Opt("UseFamilyAndTypeNameForReference", s.FamilyAndTypeName);
                Opt("Use2DRoomBoundaryForVolume", s.Room2D);
                Opt("IncludeSiteElevation", s.SiteElevation);
                Opt("StoreIFCGUID", s.StoreGuid);
                if (!_doc.Export(dir, file, o)) throw new InvalidOperationException("the IFC exporter reported a failure.");
            }
            finally { t.RollBack(); }
        }

        private void Image(ImageSettings s, View v, string target)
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
                    ZoomType = s.FitTo ? ZoomFitType.FitToPage : ZoomFitType.Zoom,
                    HLRandWFViewsFileType = FileType(s.NonShaded),
                    ShadowViewsFileType = FileType(s.Shaded),
                    ImageResolution = s.Dpi switch { 0 => ImageResolution.DPI_72, 1 => ImageResolution.DPI_150, 3 => ImageResolution.DPI_600, _ => ImageResolution.DPI_300 },
                };
                if (s.FitTo)
                {
                    o.FitDirection = s.Horizontal ? FitDirectionType.Horizontal : FitDirectionType.Vertical;
                    o.PixelSize = Math.Max(32, s.Pixels);
                }
                else o.Zoom = Math.Max(1, Math.Min(100, s.ZoomPercent));
                o.SetViewsAndSheets(new List<ElementId> { v.Id });
                _doc.ExportImage(o);
                var made = Directory.GetFiles(temp).FirstOrDefault() ?? throw new InvalidOperationException("Revit wrote no image.");
                target = Path.ChangeExtension(target, Path.GetExtension(made));
                if (File.Exists(target)) File.Delete(target);
                File.Move(made, target);
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch (Exception) { }
            }
        }

        private static ImageFileType FileType(int i) => i switch { 1 => ImageFileType.JPEGMedium, 2 => ImageFileType.BMP, 3 => ImageFileType.TIFF, 4 => ImageFileType.TARGA, _ => ImageFileType.PNG };
    }
}
