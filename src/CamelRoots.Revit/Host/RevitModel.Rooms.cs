using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using CamelRoots.Core.Views;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>View Maker: views per room.</summary>
    internal sealed partial class RevitModel
    {
        public List<RoomRef> Rooms() =>
            new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().Cast<Room>()
                .Where(r => r.Area > 0 && r.Location != null)
                .Select(r => new RoomRef(r.Id.Value(), r.Number ?? "", r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? "", r.Level?.Name ?? ""))
                .ToList();

        public WriteResult ViewsPerRoom(IReadOnlyList<RoomViewName> views, double offsetMm, long templateId)
        {
            var r = new WriteResult();
            double off = offsetMm / 304.8;
            var types = new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().ToList();
            var elevationType = types.FirstOrDefault(t => t.ViewFamily == ViewFamily.Elevation);
            var threeDType = types.FirstOrDefault(t => t.ViewFamily == ViewFamily.ThreeDimensional);
            var plans = new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>()
                .Where(p => !p.IsTemplate && p.ViewType == ViewType.FloorPlan && p.GenLevel != null && p.GetPrimaryViewId() == ElementId.InvalidElementId).ToList();
            var template = templateId > 0 ? Compat.Id(templateId) : ElementId.InvalidElementId;

            var t = Quiet("CamelRoots views per room");
            foreach (var room in views.GroupBy(v => v.Room))
            {
                if (!(_doc.GetElement(Compat.Id(room.Key)) is Room rm)) continue;
                var bb = rm.get_BoundingBox(null);
                if (bb == null) { r.Failures.Add(Label(rm) + ": the room is not placed."); continue; }
                var min = new XYZ(bb.Min.X - off, bb.Min.Y - off, bb.Min.Z);
                var max = new XYZ(bb.Max.X + off, bb.Max.Y + off, bb.Max.Z + off);
                var plan = plans.FirstOrDefault(p => p.GenLevel.Id == rm.LevelId);

                // The four elevations share one marker at the room's centre.
                ElevationMarker? marker = null;
                foreach (var v in room.OrderBy(x => x.Side))
                {
                    try
                    {
                        View? made = null;
                        switch (v.Kind)
                        {
                            case RoomViewKinds.Elevations:
                                if (plan == null || elevationType == null) { r.Failures.Add(v.Name + ": needs a floor plan of " + (rm.Level?.Name ?? "the room's level") + " and an elevation type."); continue; }
                                var centre = (bb.Min + bb.Max) / 2;
                                marker ??= ElevationMarker.CreateElevationMarker(_doc, elevationType.Id, new XYZ(centre.X, centre.Y, plan.GenLevel.Elevation), 50);
                                var elev = marker.CreateElevation(_doc, plan.Id, v.Side);
                                FitElevation(elev, bb, off);
                                made = elev;
                                break;
                            case RoomViewKinds.Callout:
                                if (plan == null) { r.Failures.Add(v.Name + ": needs a floor plan of " + (rm.Level?.Name ?? "the room's level") + "."); continue; }
                                made = ViewSection.CreateCallout(_doc, plan.Id, plan.GetTypeId(), new XYZ(min.X, min.Y, 0), new XYZ(max.X, max.Y, 0));
                                break;
                            case RoomViewKinds.ThreeD:
                                if (threeDType == null) { r.Failures.Add(v.Name + ": the project has no 3D view type."); continue; }
                                var v3 = View3D.CreateIsometric(_doc, threeDType.Id);
                                v3.SetSectionBox(new BoundingBoxXYZ { Min = min, Max = max });
                                made = v3;
                                break;
                        }
                        if (made == null) continue;
                        try { made.Name = v.Name; } catch (Exception ex) { r.Failures.Add(v.Name + ": made as '" + made.Name + "' (" + ex.Message + ")"); }
                        if (template != ElementId.InvalidElementId && v.Kind != RoomViewKinds.ThreeD)
                            try { made.ViewTemplateId = template; } catch (Exception) { /* the template is for another kind of view */ }
                        r.Written++;
                    }
                    catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
                }
            }
            Finish(t, r);
            return r;
        }

        private static string Label(Room rm) => (rm.Number + " " + rm.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString()).Trim();

        /// <summary>Crop an interior elevation to the room's walls, and clip its depth at the far side of the room.</summary>
        private void FitElevation(ViewSection v, BoundingBoxXYZ room, double off)
        {
            _doc.Regenerate();
            var cb = v.CropBox;
            var inv = cb.Transform.Inverse;
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue, depth = 0;
            foreach (var x in new[] { room.Min.X, room.Max.X })
                foreach (var y in new[] { room.Min.Y, room.Max.Y })
                    foreach (var z in new[] { room.Min.Z, room.Max.Z })
                    {
                        var p = inv.OfPoint(new XYZ(x, y, z));
                        x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X);
                        y0 = Math.Min(y0, p.Y); y1 = Math.Max(y1, p.Y);
                        depth = Math.Max(depth, -p.Z); // in front of the marker is -Z in view coordinates
                    }
            v.CropBoxActive = true;
            cb.Min = new XYZ(x0 - off, y0 - off, cb.Min.Z);
            cb.Max = new XYZ(x1 + off, y1 + off, cb.Max.Z);
            v.CropBox = cb;
            v.get_Parameter(BuiltInParameter.VIEWER_BOUND_OFFSET_FAR)?.Set(depth + off);
        }
    }
}
