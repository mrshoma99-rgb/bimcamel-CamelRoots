using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Autodesk.Revit.DB.PointClouds;
using Autodesk.Revit.UI.Selection;
using CamelRoots.Core.Points;
using CamelRoots.Model;

using Plane3 = CamelRoots.Core.Points.Plane3;
using CorePoint = CamelRoots.Core.Points.CloudPoint;

namespace CamelRoots.Host
{
    /// <summary>
    /// The point cloud tools on Revit: selection filters from planes, the view's point cloud
    /// display, reading points for export, ASCII clouds through CamelRoots' own engine, and the
    /// Point Cloud Manager's boundaries and presets kept on the project information.
    /// </summary>
    internal sealed partial class RevitModel
    {
        private static readonly Guid CloudStoreSchemaId = new Guid("8d3b7a52-1c4e-4f0a-b6d1-2e9f57c3a0b8");
        private const string CloudStoreField = "Store";

        private static double Ft(double mm) => mm / MmPerFoot;
        private static double Mm(double ft) => ft * MmPerFoot;

        public string ActiveViewName() => _doc.ActiveView?.Name ?? "";

        public bool ViewTakesBox()
        {
            var v = _doc.ActiveView;
            return v is ViewPlan || v is ViewSection || (v is View3D d && !d.IsPerspective);
        }

        public List<LevelInfo> StoryLevels() =>
            new FilteredElementCollector(_doc).OfClass(typeof(Level)).Cast<Level>()
                .Where(l => l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY)?.AsInteger() == 1)
                .Select(l => new LevelInfo(l.Name, Mm(l.ProjectElevation)))
                .OrderBy(l => l.Elevation).ToList();

        public List<ScopeBoxInfo> ScopeBoxBounds()
        {
            var list = new List<ScopeBoxInfo>();
            foreach (var e in new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_VolumeOfInterest).WhereElementIsNotElementType())
            {
                var b = e.get_BoundingBox(null);
                if (b == null) continue;
                list.Add(new ScopeBoxInfo { Name = e.Name, MinX = Mm(b.Min.X), MinY = Mm(b.Min.Y), MinZ = Mm(b.Min.Z), MaxX = Mm(b.Max.X), MaxY = Mm(b.Max.Y), MaxZ = Mm(b.Max.Z) });
            }
            return list.OrderBy(s => s.Name, Core.Text.NaturalComparer.Instance).ToList();
        }

        // ── Boundaries and presets ──

        public CloudStore LoadCloudStore()
        {
            var schema = Schema.Lookup(CloudStoreSchemaId);
            var info = _doc.ProjectInformation;
            if (schema == null || info == null) return new CloudStore();
            var e = info.GetEntity(schema);
            return e.IsValid() ? CloudStore.Parse(e.Get<string>(CloudStoreField)) : new CloudStore();
        }

        public WriteResult SaveCloudStore(CloudStore store)
        {
            var r = new WriteResult();
            var schema = Schema.Lookup(CloudStoreSchemaId);
            if (schema == null)
            {
                var b = new SchemaBuilder(CloudStoreSchemaId);
                b.SetSchemaName("CamelRootsPointClouds");
                b.SetReadAccessLevel(AccessLevel.Public);
                b.SetWriteAccessLevel(AccessLevel.Public);
                b.SetVendorId("BIMC");
                b.AddSimpleField(CloudStoreField, typeof(string));
                schema = b.Finish();
            }
            using var t = Quiet("CamelRoots point cloud boundaries");
            try
            {
                var e = new Entity(schema);
                e.Set(CloudStoreField, store.ToText());
                _doc.ProjectInformation.SetEntity(e);
                r.Written = 1;
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException ex) { r.Failures.Add("Another user is editing the project information: " + ex.Message); }
            Finish(t, r);
            return r;
        }

        // ── Filters ──

        private List<PointCloudInstance> Clouds(IReadOnlyList<long>? ids = null) =>
            ids == null
                ? new FilteredElementCollector(_doc).OfClass(typeof(PointCloudInstance)).Cast<PointCloudInstance>().ToList()
                : ids.Select(i => _doc.GetElement(Compat.Id(i)) as PointCloudInstance).Where(p => p != null).Cast<PointCloudInstance>().ToList();

        private static PointCloudFilter? Filter(IReadOnlyList<Plane3> planes, Transform? toLocal = null)
        {
            if (planes.Count == 0) return null;
            var list = new List<Autodesk.Revit.DB.Plane>();
            foreach (var p in planes)
            {
                var n = new XYZ(p.Nx, p.Ny, p.Nz);
                var o = new XYZ(Ft(p.Ox), Ft(p.Oy), Ft(p.Oz));
                if (toLocal != null) { n = toLocal.OfVector(n); o = toLocal.OfPoint(o); }
                list.Add(Autodesk.Revit.DB.Plane.CreateByNormalAndOrigin(n.Normalize(), o));
            }
            return PointCloudFilterFactory.CreateMultiPlaneFilter(list);
        }

        public WriteResult FilterClouds(IReadOnlyList<Plane3> planes)
        {
            var r = new WriteResult();
            using var t = Quiet("CamelRoots point cloud filter");
            foreach (var pc in Clouds())
            {
                try
                {
                    // The selection filter is given in the cloud's own coordinates.
                    var filter = Filter(planes, pc.GetTotalTransform().Inverse);
                    if (filter == null) { pc.SetSelectionFilter(null); pc.FilterAction = SelectionFilterAction.None; }
                    else { pc.SetSelectionFilter(filter); pc.FilterAction = SelectionFilterAction.Isolate; }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(pc.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            _uidoc.RefreshActiveView();
            return r;
        }

        public bool AnyPointInside(IReadOnlyList<Plane3> planes)
        {
            foreach (var pc in Clouds())
            {
                try
                {
                    var filter = Filter(planes, pc.GetTotalTransform().Inverse);
                    if (filter == null) return true;
                    var pts = pc.GetPoints(filter, Ft(500), 1);
                    if (pts.Count > 0) return true;
                }
                catch (Exception) { return true; }
            }
            return false;
        }

        public List<CorePoint> ReadCloudPoints(IReadOnlyList<long>? clouds, CloudDensity density)
        {
            var view = _doc.ActiveView;
            var list = new List<CorePoint>();
            var picked = Clouds(clouds).Where(pc => clouds != null || !pc.IsHidden(view)).ToList();
            if (picked.Count == 0) return list;
            int each = Math.Max(1000, CloudMesh.MaxPoints(density) / picked.Count);
            double spacing = density == CloudDensity.High ? Ft(5) : density == CloudDensity.Medium ? Ft(15) : Ft(40);
            foreach (var pc in picked)
            {
                var toModel = pc.GetTotalTransform();
                // The active selection filter, or the whole cloud; a filter that keeps everything is a far box.
                var filter = pc.GetSelectionFilter() ?? Filter(CloudFilter.Box(-1e9, -1e9, 1e9, 1e9, null, null), toModel.Inverse);
                var pts = pc.GetPoints(filter, spacing, each);
                foreach (var p in pts)
                {
                    var m = toModel.OfPoint(new XYZ(p.X, p.Y, p.Z));
                    list.Add(new CorePoint(Mm(m.X), Mm(m.Y), Mm(m.Z), p.Color & 0xFFFFFF));
                }
            }
            return list;
        }

        // ── Display ──

        public CloudDisplay ReadCloudDisplay()
        {
            var view = _doc.ActiveView;
            var d = new CloudDisplay();
            var first = Clouds().FirstOrDefault();
            if (view == null || first == null) return d;
            if (view.ViewTemplateId != ElementId.InvalidElementId) d.Locked = "A view template controls the point cloud colors; change them in the template.";
            try
            {
                var s = view.GetPointCloudOverrides().GetPointCloudScanOverrideSettings(first.Id);
                d.Color = s.ColorMode switch
                {
                    PointCloudColorMode.Elevation => CloudColorMode.ByLevels,
                    PointCloudColorMode.Intensity => CloudColorMode.Intensity,
                    PointCloudColorMode.Normals => CloudColorMode.Normals,
                    PointCloudColorMode.FixedColor => CloudColorMode.ByScan,
                    _ => CloudColorMode.NoOverride,
                };
            }
            catch (Exception) { }
            d.Halftone = view.GetElementOverrides(first.Id).Halftone;
            return d;
        }

        public WriteResult SetCloudDisplay(CloudDisplay display, IReadOnlyList<LevelInfo> levels)
        {
            var r = new WriteResult();
            var view = _doc.ActiveView;
            if (view == null) return r;
            using var t = Quiet("CamelRoots point cloud display");
            var overrides = view.GetPointCloudOverrides();
            int n = 0;
            var clouds = Clouds();
            foreach (var pc in clouds)
            {
                try
                {
                    var s = new PointCloudOverrideSettings();
                    switch (display.Color)
                    {
                        case CloudColorMode.ByLevels:
                            s.ColorMode = PointCloudColorMode.Elevation;
                            // Revit's elevation mode runs from one colour at the bottom to another at the top of the cloud.
                            s.SetModeOverride(PointCloudColorMode.Elevation, new PointCloudColorSettings(Color(LevelColors.For(0, 2)), Color(LevelColors.For(1, 2))));
                            break;
                        case CloudColorMode.ByScan:
                            s.ColorMode = PointCloudColorMode.FixedColor;
                            var c = Color(LevelColors.For(n, Math.Max(2, clouds.Count)));
                            s.SetModeOverride(PointCloudColorMode.FixedColor, new PointCloudColorSettings(c, c));
                            break;
                        case CloudColorMode.Intensity: s.ColorMode = PointCloudColorMode.Intensity; break;
                        case CloudColorMode.Normals: s.ColorMode = PointCloudColorMode.Normals; break;
                        default: s.ColorMode = PointCloudColorMode.NoOverride; break;
                    }
                    overrides.SetPointCloudScanOverrideSettings(pc.Id, s);
                    var g = view.GetElementOverrides(pc.Id);
                    g.SetHalftone(display.Halftone);
                    view.SetElementOverrides(pc.Id, g);
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(pc.Name + ": " + ex.Message); }
                n++;
            }
            Finish(t, r);
            return r;
        }

        private static Color Color(int rgb) => new Color((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));

        public void SelectElements(IReadOnlyList<long> ids) => _uidoc.Selection.SetElementIds(ids.Select(Compat.Id).ToList());

        public WriteResult IsolateInView(long cloud)
        {
            var r = new WriteResult();
            using var t = Quiet("CamelRoots isolate point cloud");
            try { _doc.ActiveView.IsolateElementTemporary(Compat.Id(cloud)); r.Written = 1; }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            return r;
        }

        public void ZoomTo(long cloud) => _uidoc.ShowElements(Compat.Id(cloud));

        /// <summary>A rectangle dragged in the active view, in model mm. A side the view looks along is left open.</summary>
        public (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)? PickCloudBox()
        {
            PickedBox box;
            try { box = _uidoc.Selection.PickBox(PickBoxStyle.Crossing, "Drag a rectangle around the points to keep"); }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return null; }
            var dir = _doc.ActiveView.ViewDirection;
            double Lo(double a, double b, double d) => Math.Abs(d) > 0.9 ? -1e9 : Mm(Math.Min(a, b));
            double Hi(double a, double b, double d) => Math.Abs(d) > 0.9 ? 1e9 : Mm(Math.Max(a, b));
            var a0 = box.Min; var b0 = box.Max;
            return (Lo(a0.X, b0.X, dir.X), Lo(a0.Y, b0.Y, dir.Y), Lo(a0.Z, b0.Z, dir.Z), Hi(a0.X, b0.X, dir.X), Hi(a0.Y, b0.Y, dir.Y), Hi(a0.Z, b0.Z, dir.Z));
        }

        // ── Import ──

        public WriteResult ImportAsciiCloud(string path)
        {
            var r = new WriteResult();
            AsciiCloudEngine.Register();
            using var t = Quiet("CamelRoots import point cloud");
            try
            {
                var type = PointCloudType.Create(_doc, AsciiCloudEngine.Name, path);
                PointCloudInstance.Create(_doc, type.Id, Transform.Identity);
                r.Written = 1;
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            return r;
        }

        public WriteResult DxfToFamily(string template, string dxf, bool originToOrigin)
        {
            var r = new WriteResult();
            var app = _doc.Application;
            Document fam;
            try { fam = app.NewFamilyDocument(template); }
            catch (Exception ex) { r.Failures.Add("Could not start a family from the template: " + ex.Message); return r; }
            try
            {
                using (var t = new Transaction(fam, "CamelRoots import DXF"))
                {
                    t.Start();
                    var view = new FilteredElementCollector(fam).OfClass(typeof(View)).Cast<View>().FirstOrDefault(v => !v.IsTemplate && v is ViewPlan)
                        ?? new FilteredElementCollector(fam).OfClass(typeof(View)).Cast<View>().First(v => !v.IsTemplate && v.CanBePrinted);
                    var options = new DWGImportOptions { Placement = originToOrigin ? ImportPlacement.Origin : ImportPlacement.Centered, Unit = ImportUnit.Meter, ThisViewOnly = false };
                    fam.Import(dxf, options, view, out _);
                    t.Commit();
                }
                var target = Path.Combine(Path.GetTempPath(), "CamelRoots", Path.GetFileNameWithoutExtension(dxf) + ".rfa");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                fam.SaveAs(target, new SaveAsOptions { OverwriteExistingFile = true });
                fam.Close(false);
                _uidoc.Application.OpenAndActivateDocument(target);
                r.Written = 1;
            }
            catch (Exception ex)
            {
                r.Failures.Add("Could not import the DXF: " + ex.Message);
                try { fam.Close(false); } catch (Exception) { }
            }
            return r;
        }

        public string FamilyTemplateFolder()
        {
            try { return _doc.Application.FamilyTemplatePath ?? ""; } catch (Exception) { return ""; }
        }
    }
}
