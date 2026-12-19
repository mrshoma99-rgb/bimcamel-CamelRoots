using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using CamelRoots.Core.Points;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Points and point clouds, on Revit.</summary>
    internal sealed partial class RevitModel
    {
        /// <summary>Where the internal origin sits in shared coordinates: east, north, elevation (feet) and the angle to true north.</summary>
        private (double E, double N, double Z, double Angle) Origin()
        {
            var p = _doc.ActiveProjectLocation.GetProjectPosition(XYZ.Zero);
            return (p.EastWest, p.NorthSouth, p.Elevation, p.Angle);
        }

        private static XYZ? Where3(Element e)
        {
            switch (e.Location)
            {
                case LocationPoint lp: return lp.Point;
                case LocationCurve lc: return lc.Curve.Evaluate(0.5, true);
            }
            var bb = e.get_BoundingBox(null);
            return bb == null ? null : (bb.Min + bb.Max) / 2;
        }

        public List<PlacedPoint> Points(CategoryInfo category)
        {
            var o = Origin();
            var list = new List<PlacedPoint>(category.Count);
            foreach (var e in Get(category.Elements))
            {
                var at = Where3(e);
                if (at == null) continue;
                var s = Coordinates.InternalToShared(at.X, at.Y, at.Z, o.E, o.N, o.Z, o.Angle);
                var mark = e.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString();
                if (string.IsNullOrEmpty(mark)) mark = e.get_Parameter(BuiltInParameter.ROOM_NUMBER)?.AsString();
                list.Add(new PlacedPoint
                {
                    Id = e.Id.Value(),
                    Name = string.IsNullOrEmpty(mark) ? e.Id.Value().ToString(CultureInfo.InvariantCulture) : mark!,
                    Category = e.Category?.Name ?? "",
                    X = s.X, Y = s.Y, Z = s.Z,
                });
            }
            return list;
        }

        public List<KeyValuePair<string, long>> MarkerTypes() =>
            new FilteredElementCollector(_doc).OfClass(typeof(FamilySymbol)).Cast<FamilySymbol>()
                .Where(s => s.Family.FamilyPlacementType == FamilyPlacementType.OneLevelBased || s.Family.FamilyPlacementType == FamilyPlacementType.WorkPlaneBased)
                .Where(s => s.Category != null && s.Category.CategoryType == CategoryType.Model)
                .OrderBy(s => s.Category.Name == "Generic Models" ? 0 : 1).ThenBy(s => s.FamilyName, StringComparer.CurrentCultureIgnoreCase)
                .Select(s => new KeyValuePair<string, long>(s.Category.Name + ": " + s.FamilyName + " - " + s.Name, s.Id.Value())).ToList();

        public WriteResult PlacePoints(IReadOnlyList<SurveyPoint> points, LengthUnit unit, long markerType, string nameParameter)
        {
            var r = new WriteResult();
            if (!(_doc.GetElement(Compat.Id(markerType)) is FamilySymbol symbol)) { r.Failures.Add("The marker family type no longer exists."); return r; }
            var o = Origin();
            var levels = new FilteredElementCollector(_doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList();
            var t = Quiet("CamelRoots place points");
            if (!symbol.IsActive) symbol.Activate();
            foreach (var p in points)
            {
                try
                {
                    var i = Coordinates.SharedToInternal(Coordinates.ToFeet(p.X, unit), Coordinates.ToFeet(p.Y, unit), Coordinates.ToFeet(p.Z, unit), o.E, o.N, o.Z, o.Angle);
                    var at = new XYZ(i.X, i.Y, i.Z);
                    // The nearest level at or below the point hosts it, offset to its height.
                    var level = levels.LastOrDefault(l => l.Elevation <= i.Z + 1e-6) ?? levels.FirstOrDefault();
                    var fi = level != null
                        ? _doc.Create.NewFamilyInstance(at, symbol, level, StructuralType.NonStructural)
                        : _doc.Create.NewFamilyInstance(at, symbol, StructuralType.NonStructural);
                    if (level != null)
                    {
                        var offset = fi.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM) ?? fi.get_Parameter(BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM);
                        if (offset != null && !offset.IsReadOnly) offset.Set(i.Z - level.Elevation);
                    }
                    var name = nameParameter == "Comments" ? fi.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS) : fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                    name?.Set(p.Name);
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(p.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public List<CloudItem> PointClouds()
        {
            var view = _doc.ActiveView;
            var list = new List<CloudItem>();
            foreach (var pc in new FilteredElementCollector(_doc).OfClass(typeof(PointCloudInstance)).Cast<PointCloudInstance>())
            {
                var type = _doc.GetElement(pc.GetTypeId()) as PointCloudType;
                string status;
                try
                {
                    var path = type == null ? null : ModelPathUtils.ConvertModelPathToUserVisiblePath(type.GetPath());
                    status = string.IsNullOrEmpty(path) ? "" : System.IO.File.Exists(path) ? "Loaded" : "Not found";
                }
                catch (Exception) { status = ""; }
                bool visible;
                try { visible = !pc.IsHidden(view); } catch (Exception) { visible = false; }
                string shownPath = "";
                try { if (type != null) shownPath = ModelPathUtils.ConvertModelPathToUserVisiblePath(type.GetPath()); } catch (Exception) { }
                list.Add(new CloudItem { Id = pc.Id.Value(), Name = type?.Name ?? pc.Name, Visible = visible, Status = status, Path = shownPath });
            }
            return list;
        }

        public WriteResult SetCloudVisibility(IReadOnlyList<long> clouds, bool visible, IReadOnlyList<long>? views = null)
        {
            var r = new WriteResult();
            var targets = views == null ? new List<View> { _doc.ActiveView } : views.Select(v => _doc.GetElement(Compat.Id(v)) as View).Where(v => v != null).Cast<View>().ToList();
            var elements = clouds.Select(Compat.Id).Select(i => _doc.GetElement(i)).Where(e => e != null).ToList();
            // One transaction for every view: one undo step.
            var t = Quiet(visible ? "CamelRoots show point clouds" : "CamelRoots hide point clouds");
            foreach (var view in targets)
            {
                try
                {
                    var ids = elements.Where(e => visible ? e.IsHidden(view) : e.CanBeHidden(view) && !e.IsHidden(view)).Select(e => e.Id).ToList();
                    if (ids.Count > 0) { if (visible) view.UnhideElements(ids); else view.HideElements(ids); }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(view.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            _uidoc.RefreshActiveView();
            return r;
        }
    
        // ReCap files go through the "rcs" engine for both project (.rcp) and scan (.rcs) files.
        private const string ReCapEngine = "rcs";

        public WriteResult LinkClouds(IReadOnlyList<string> paths, Core.Points.CloudPlacement placement)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots link point clouds");
            try
            {
                // Shared placement: the file's coordinates are survey coordinates, so map them
                // back to internal ones with the inverse of the project's shared transform.
                var place = placement == Core.Points.CloudPlacement.SharedCoordinates
                    ? _doc.ActiveProjectLocation.GetTotalTransform().Inverse
                    : Transform.Identity;
                foreach (var path in paths)
                {
                    try
                    {
                        var type = PointCloudType.Create(_doc, ReCapEngine, path);
                        PointCloudInstance.Create(_doc, type.Id, place);
                        r.Written++;
                    }
                    catch (Exception ex) { r.Failures.Add(Core.Points.CloudFiles.FileName(path) + ": " + ex.Message); }
                }
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            _uidoc.RefreshActiveView();
            return r;
        }

        public WriteResult RelinkCloud(long cloud, string path)
        {
            var r = new WriteResult();
            if (!(_doc.GetElement(Compat.Id(cloud)) is PointCloudInstance pc) || !(_doc.GetElement(pc.GetTypeId()) is PointCloudType type))
            {
                r.Failures.Add("The point cloud is no longer in the project.");
                return r;
            }
            var t = Quiet("CamelRoots relink point cloud");
            try
            {
                // A new type for the new file, then the instance moves onto it; the old type
                // goes when nothing uses it. Placement and visibility stay with the instance.
                var fresh = PointCloudType.Create(_doc, ReCapEngine, path);
                pc.ChangeTypeId(fresh.Id);
                if (new FilteredElementCollector(_doc).OfClass(typeof(PointCloudInstance)).All(e => e.GetTypeId() != type.Id))
                    _doc.Delete(type.Id);
                r.Written = 1;
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            return r;
        }

        public WriteResult RemoveClouds(IReadOnlyList<long> clouds)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots remove point clouds");
            try
            {
                var types = new HashSet<long>();
                foreach (var id in clouds)
                {
                    if (!(_doc.GetElement(Compat.Id(id)) is PointCloudInstance pc)) continue;
                    types.Add(pc.GetTypeId().Value());
                    _doc.Delete(pc.Id);
                    r.Written++;
                }
                var used = new HashSet<long>(new FilteredElementCollector(_doc).OfClass(typeof(PointCloudInstance)).Select(e => e.GetTypeId().Value()));
                foreach (var ty in types) if (!used.Contains(ty)) _doc.Delete(Compat.Id(ty));
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            return r;
        }
}
}
