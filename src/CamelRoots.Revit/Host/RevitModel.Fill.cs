using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Data;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── Parameter Fill ───────────────────────────────────────────────────

        public Dictionary<long, Dictionary<string, (double? Number, string? Text)>> ElementProperties(
            IReadOnlyList<long> ids, IReadOnlyCollection<string> keys, Action<double>? progress = null)
        {
            const double Mm = 304.8;
            var result = new Dictionary<long, Dictionary<string, (double? Number, string? Text)>>();
            var wanted = keys.ToList();
            bool needBase = wanted.Any(k => k.Contains("_" + RefPoint.ProjectBasePoint + "_"));
            bool needSurvey = wanted.Any(k => k.Contains("_" + RefPoint.SurveyPoint + "_"));

            XYZ basePoint = XYZ.Zero;
            if (needBase)
            {
                foreach (BasePoint bp in new FilteredElementCollector(_doc).OfClass(typeof(BasePoint)))
                    if (!bp.IsShared) { basePoint = bp.Position; break; }
            }
            // Shared coordinates are what the survey point reports, rotation to true north included.
            Transform? toShared = needSurvey ? _doc.ActiveProjectLocation.GetTotalTransform().Inverse : null;

            XYZ To(RefPoint r, XYZ p) =>
                r == RefPoint.ProjectBasePoint ? p - basePoint :
                r == RefPoint.SurveyPoint && toShared != null ? toShared.OfPoint(p) : p;

            int n = 0;
            foreach (var id in ids)
            {
                if (n++ % 200 == 0) progress?.Invoke(ids.Count == 0 ? 1 : (double)n / ids.Count);
                var e = _doc.GetElement(Compat.Id(id));
                if (e == null) continue;
                var props = new Dictionary<string, (double?, string?)>(StringComparer.Ordinal);

                XYZ? point = (e.Location as LocationPoint)?.Point;
                Curve? curve = (e.Location as LocationCurve)?.Curve;
                BoundingBoxXYZ? box = null;
                bool boxRead = false;
                BoundingBoxXYZ? Box()
                {
                    if (!boxRead) { boxRead = true; try { box = e.get_BoundingBox(null); } catch { box = null; } }
                    return box;
                }

                foreach (var key in wanted)
                {
                    var parsed = ElementProps.Parse(key);
                    if (parsed != null)
                    {
                        var (refPoint, axis) = parsed.Value;
                        string prefix = key.Substring(0, key.IndexOf('_'));
                        XYZ? p = null;
                        switch (prefix)
                        {
                            case "LocationPoint": p = point; break;
                            case "LineStart": p = curve != null && curve.IsBound ? curve.GetEndPoint(0) : null; break;
                            case "LineEnd": p = curve != null && curve.IsBound ? curve.GetEndPoint(1) : null; break;
                            case "BBoxMin": p = Box()?.Min; break;
                            case "BBoxMax": p = Box()?.Max; break;
                            case "BBoxCenter": var b = Box(); p = b == null ? null : (b.Min + b.Max) / 2; break;
                        }
                        if (p == null) continue;
                        var q = To(refPoint, p);
                        double v = axis == "X" ? q.X : axis == "Y" ? q.Y : q.Z;
                        props[key] = (v * Mm, null);
                        continue;
                    }
                    var fi = e as FamilyInstance;
                    switch (key)
                    {
                        case "ElementId": props[key] = (null, id.ToString(System.Globalization.CultureInfo.InvariantCulture)); break;
                        case "UniqueId": props[key] = (null, e.UniqueId); break;
                        case "FacingFlipped": if (fi != null) props[key] = (fi.FacingFlipped ? 1 : 0, null); break;
                        case "HandFlipped": if (fi != null) props[key] = (fi.HandFlipped ? 1 : 0, null); break;
                        case "Mirrored": if (fi != null) props[key] = (fi.Mirrored ? 1 : 0, null); break;
                        case "WallFlipped": if (e is Wall w) props[key] = (w.Flipped ? 1 : 0, null); break;
                        case "Rotation":
                            if (e.Location is LocationPoint lp)
                            {
                                double deg = 0;
                                try { deg = lp.Rotation * 180 / Math.PI; } catch { continue; }
                                props[key] = (Math.Round(((deg % 360) + 360) % 360, 6), null);
                            }
                            else if (curve is Line line)
                            {
                                var d = line.Direction;
                                double deg = Math.Atan2(d.Y, d.X) * 180 / Math.PI;
                                props[key] = (Math.Round(((deg % 360) + 360) % 360, 6), null);
                            }
                            break;
                    }
                }
                result[id] = props;
            }
            progress?.Invoke(1);
            return result;
        }
    }
}
