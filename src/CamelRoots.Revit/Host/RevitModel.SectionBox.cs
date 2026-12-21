using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        public List<KeyValuePair<string, long>> ThreeDViews() =>
            new FilteredElementCollector(_doc).OfClass(typeof(View3D)).Cast<View3D>()
                .Where(v => !v.IsTemplate)
                .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .Select(v => new KeyValuePair<string, long>(v.Name, v.Id.Value())).ToList();

        public string LengthUnit
        {
            get
            {
                try
                {
#if REVIT2021_OR_GREATER
                    var u = _doc.GetUnits().GetFormatOptions(SpecTypeId.Length).GetUnitTypeId();
                    if (u == UnitTypeId.Millimeters) return "mm";
                    if (u == UnitTypeId.Centimeters) return "cm";
                    if (u == UnitTypeId.Meters || u == UnitTypeId.MetersCentimeters) return "m";
                    if (u == UnitTypeId.Inches || u == UnitTypeId.FractionalInches) return "in";
                    if (u == UnitTypeId.Feet || u == UnitTypeId.FeetFractionalInches) return "ft";
#else
                    var u = _doc.GetUnits().GetFormatOptions(UnitType.UT_Length).DisplayUnits;
                    if (u == DisplayUnitType.DUT_MILLIMETERS) return "mm";
                    if (u == DisplayUnitType.DUT_CENTIMETERS) return "cm";
                    if (u == DisplayUnitType.DUT_METERS || u == DisplayUnitType.DUT_METERS_CENTIMETERS) return "m";
                    if (u == DisplayUnitType.DUT_DECIMAL_INCHES || u == DisplayUnitType.DUT_FRACTIONAL_INCHES) return "in";
                    if (u == DisplayUnitType.DUT_DECIMAL_FEET || u == DisplayUnitType.DUT_FEET_FRACTIONAL_INCHES) return "ft";
#endif
                }
                catch (Exception) { }
                return "mm";
            }
        }

        public bool SelectionIsOnlyLinks
        {
            get
            {
                var ids = _uidoc.Selection.GetElementIds();
                return ids.Count > 0 && ids.All(id => _doc.GetElement(id) is RevitLinkInstance);
            }
        }

        public WriteResult SectionBox(long view, double offsetMm, string duplicateName, bool isolate)
        {
            var r = new WriteResult();
            var ids = _uidoc.Selection.GetElementIds();
            if (ids.Count == 0) { r.Failures.Add("Nothing is selected."); return r; }
            XYZ? min = null, max = null;
            foreach (var id in ids)
            {
                var bb = _doc.GetElement(id)?.get_BoundingBox(null);
                if (bb == null) continue;
                foreach (var c in Corners(bb))
                {
                    min = min == null ? c : new XYZ(Math.Min(min.X, c.X), Math.Min(min.Y, c.Y), Math.Min(min.Z, c.Z));
                    max = max == null ? c : new XYZ(Math.Max(max.X, c.X), Math.Max(max.Y, c.Y), Math.Max(max.Z, c.Z));
                }
            }
            if (min == null || max == null) { r.Failures.Add("The selection has no 3D extent."); return r; }
            double o = offsetMm / MmPerFoot;
            var box = new BoundingBoxXYZ { Min = new XYZ(min.X - o, min.Y - o, min.Z - o), Max = new XYZ(max.X + o, max.Y + o, max.Z + o) };
            if (!(_doc.GetElement(Compat.Id(view)) is View3D target)) { r.Failures.Add("The 3D view is gone."); return r; }

            using (var t = new Transaction(_doc, "CamelRoots section box"))
            {
                t.Start();
                try
                {
                    if (duplicateName.Length > 0)
                    {
                        target = (View3D)_doc.GetElement(target.Duplicate(ViewDuplicateOption.Duplicate));
                        try { target.Name = duplicateName; } catch (Autodesk.Revit.Exceptions.ArgumentException) { r.Failures.Add("The name \u201c" + duplicateName + "\u201d is taken; Revit's own name was kept."); }
                    }
                    target.IsSectionBoxActive = true;
                    target.SetSectionBox(box);
                    if (isolate)
                    {
                        var own = ids.Where(id => !(_doc.GetElement(id) is RevitLinkInstance) || ids.Count == 1).ToList();
                        if (own.Count > 0) target.IsolateElementsTemporary(own);
                    }
                    t.Commit();
                    r.Written = 1;
                    OpenLater(target.Id.Value());
                }
                catch (Exception ex) { t.RollBack(); r.Failures.Add(ex.Message); }
            }
            return r;
        }

        private static IEnumerable<XYZ> Corners(BoundingBoxXYZ bb)
        {
            foreach (var x in new[] { bb.Min.X, bb.Max.X })
                foreach (var y in new[] { bb.Min.Y, bb.Max.Y })
                    foreach (var z in new[] { bb.Min.Z, bb.Max.Z })
                        yield return bb.Transform.OfPoint(new XYZ(x, y, z));
        }
    }
}
