using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Mechanical;
using CamelRoots.Core.Filtering;
using CamelRoots.Core.Numbering;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {

        public List<ElementKey> Describe(IReadOnlyCollection<long> ids)
        {
            var list = new List<ElementKey>(ids.Count);
            var types = new Dictionary<long, (string Family, string Type, bool InPlace)>();
            foreach (var id in ids)
            {
                var e = Get(id);
                if (e == null) continue;
                var cat = e.Category?.Name ?? "";
                var tid = e.GetTypeId();
                (string Family, string Type, bool InPlace) t;
                if (tid == null || tid == ElementId.InvalidElementId) t = ("", e.Name, false);
                else if (!types.TryGetValue(tid.Value(), out t))
                {
                    var et = _doc.GetElement(tid) as ElementType;
                    bool inPlace = et is FamilySymbol fs && fs.Family != null && fs.Family.IsInPlace;
                    t = (et?.FamilyName ?? "", et?.Name ?? e.Name, inPlace);
                    types[tid.Value()] = t;
                }
                list.Add(new ElementKey(id, cat, t.Family, t.Type, t.InPlace));
            }
            return list;
        }

        private static BuiltInCategory ContainerCategory(ContainerKind kind) => kind switch
        {
            ContainerKind.Rooms => BuiltInCategory.OST_Rooms,
            ContainerKind.Spaces => BuiltInCategory.OST_MEPSpaces,
            ContainerKind.Mass => BuiltInCategory.OST_Mass,
            ContainerKind.Zones => BuiltInCategory.OST_HVAC_Zones,
            ContainerKind.Areas => BuiltInCategory.OST_Areas,
            _ => BuiltInCategory.OST_VolumeOfInterest,
        };

        public List<ContainerItem> Containers(ContainerKind kind, Scope scope)
        {
            var col = scope == Scope.ActiveView && !_isLink
                ? new FilteredElementCollector(_doc, _doc.ActiveView.Id)
                : new FilteredElementCollector(_doc);
            var levels = new Dictionary<long, string>();
            var list = new List<ContainerItem>();
            foreach (var e in col.OfCategory(ContainerCategory(kind)).WhereElementIsNotElementType())
            {
                if (e is SpatialElement sp && sp.Area <= 0) continue; // unplaced or not enclosed
                string number = "", name = e.Name;
                if (e is SpatialElement s2)
                {
                    number = s2.Number ?? "";
                    name = s2.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? s2.Name;
                }
                list.Add(new ContainerItem { Id = e.Id.Value(), Number = number, Name = name, Level = LevelOf(e, levels) });
            }
            return list.OrderBy(c => c.Level, Core.Text.NaturalComparer.Instance)
                .ThenBy(c => c.Number, Core.Text.NaturalComparer.Instance).ThenBy(c => c.Name, Core.Text.NaturalComparer.Instance).ToList();
        }

        public Dictionary<long, List<long>> Contained(ContainerKind kind, IReadOnlyCollection<long> containers, IReadOnlyCollection<long> elements)
        {
            var result = new Dictionary<long, List<long>>();
            var els = elements.Select(Get).Where(e => e != null).Cast<Element>().ToList();
            // A point per element: its location, or its extent's centre lifted 1 ft off its bottom.
            var points = new Dictionary<long, XYZ>();
            var boxes = new Dictionary<long, BoundingBoxXYZ>();
            foreach (var e in els)
            {
                var bb = e.get_BoundingBox(null);
                if (bb != null) boxes[e.Id.Value()] = bb;
                XYZ? p = (e.Location as LocationPoint)?.Point;
                if (p == null && e.Location is LocationCurve lc) p = lc.Curve.Evaluate(0.5, true);
                if (p == null && bb != null) p = (bb.Min + bb.Max) / 2;
                if (p == null) continue;
                double z = bb != null ? Math.Min(bb.Max.Z, Math.Max(p.Z, bb.Min.Z) + 1.0) : p.Z + 1.0;
                points[e.Id.Value()] = new XYZ(p.X, p.Y, z);
            }

            foreach (var cid in containers)
            {
                var c = Get(cid);
                if (c == null) continue;
                var inside = new List<long>();
                switch (c)
                {
                    case Room room:
                        foreach (var kv in points) if (room.IsPointInRoom(kv.Value)) inside.Add(kv.Key);
                        break;
                    case Space space:
                        foreach (var kv in points) if (space.IsPointInSpace(kv.Value)) inside.Add(kv.Key);
                        break;
                    case Zone zone:
                        var spaces = zone.Spaces.Cast<Space>().ToList();
                        foreach (var kv in points) if (spaces.Any(s => s.IsPointInSpace(kv.Value))) inside.Add(kv.Key);
                        break;
                    case Area area:
                        var loops = area.GetBoundarySegments(new SpatialElementBoundaryOptions())
                            .Select(l => (IReadOnlyList<Point2>)l.Select(s => s.GetCurve().GetEndPoint(0)).Select(q => new Point2(q.X, q.Y)).ToList()).ToList();
                        foreach (var kv in points) if (Polygon2.Contains(loops, new Point2(kv.Value.X, kv.Value.Y))) inside.Add(kv.Key);
                        break;
                    default:
                        if (kind == ContainerKind.Mass)
                        {
                            var filter = new ElementIntersectsElementFilter(c);
                            var ids = els.Select(e => e.Id).ToList();
                            if (ids.Count > 0)
                                foreach (var e in new FilteredElementCollector(_doc, ids).WherePasses(filter)) inside.Add(e.Id.Value());
                        }
                        else
                        {
                            var bb = c.get_BoundingBox(null);
                            if (bb == null) break;
                            foreach (var kv in boxes)
                            {
                                var m = (kv.Value.Min + kv.Value.Max) / 2;
                                if (m.X >= bb.Min.X && m.X <= bb.Max.X && m.Y >= bb.Min.Y && m.Y <= bb.Max.Y && m.Z >= bb.Min.Z && m.Z <= bb.Max.Z) inside.Add(kv.Key);
                            }
                        }
                        break;
                }
                result[cid] = inside;
            }
            return result;
        }

        public List<LevelRef> LevelRefs()
        {
            var list = new List<LevelRef>();
            foreach (var l in new FilteredElementCollector(_doc).OfClass(typeof(Level)).Cast<Level>())
                list.Add(new LevelRef { Kind = LevelRefKind.Level, Id = l.Id.Value(), Name = l.Name, ElevationMm = l.ProjectElevation * MmPerFoot });
            foreach (var rp in new FilteredElementCollector(_doc).OfClass(typeof(ReferencePlane)).Cast<ReferencePlane>())
            {
                var n = rp.Normal;
                if (Math.Abs(Math.Abs(n.Z) - 1) > 1e-6) continue; // only horizontal planes have one height
                list.Add(new LevelRef { Kind = LevelRefKind.ReferencePlane, Id = rp.Id.Value(), Name = rp.Name ?? "", ElevationMm = rp.BubbleEnd.Z * MmPerFoot });
            }
            return list.OrderBy(r => r.ElevationMm).ToList();
        }

        public Dictionary<long, KeyValuePair<double, double>> Heights(IReadOnlyCollection<long> ids)
        {
            var map = new Dictionary<long, KeyValuePair<double, double>>(ids.Count);
            foreach (var id in ids)
            {
                var bb = Get(id)?.get_BoundingBox(null);
                if (bb != null) map[id] = new KeyValuePair<double, double>(bb.Min.Z * MmPerFoot, bb.Max.Z * MmPerFoot);
            }
            return map;
        }

        public List<RuleFilterItem> RuleFilters()
        {
            var list = new List<RuleFilterItem>();
            foreach (var f in new FilteredElementCollector(_doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>()
                .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var item = new RuleFilterItem { Id = f.Id.Value(), Name = f.Name };
                foreach (var c in f.GetCategories()) item.Categories.Add(c.Value());
                list.Add(item);
            }
            return list;
        }

        public HashSet<long> Passing(long filterId, IReadOnlyCollection<long> elements)
        {
            var set = new HashSet<long>();
            if (!(Get(filterId) is ParameterFilterElement f) || elements.Count == 0) return set;
            var cats = new HashSet<long>(f.GetCategories().Select(c => c.Value()));
            var ids = elements.Select(Compat.Id).ToList();
            var col = new FilteredElementCollector(_doc, ids);
            var ef = f.GetElementFilter();
            IEnumerable<Element> passing = ef == null ? col.ToElements() : col.WherePasses(ef).ToElements();
            foreach (var e in passing)
                if (e.Category != null && cats.Contains(e.Category.Id.Value())) set.Add(e.Id.Value());
            return set;
        }

        public List<SavedSelectionItem> Selections()
        {
            var list = new List<SavedSelectionItem>();
            foreach (var s in new FilteredElementCollector(_doc).OfClass(typeof(SelectionFilterElement)).Cast<SelectionFilterElement>()
                .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                var item = new SavedSelectionItem { Id = s.Id.Value(), Name = s.Name };
                foreach (var id in s.GetElementIds()) item.Ids.Add(id.Value());
                list.Add(item);
            }
            return list;
        }

        public WriteResult SaveSelection(string name, IReadOnlyCollection<long> ids)
        {
            var r = new WriteResult();
            var t = new Transaction(_doc, "CamelRoots save selection");
            t.Start();
            try
            {
                var existing = new FilteredElementCollector(_doc).OfClass(typeof(SelectionFilterElement)).Cast<SelectionFilterElement>()
                    .FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.CurrentCultureIgnoreCase));
                var sel = existing ?? SelectionFilterElement.Create(_doc, name);
                sel.SetElementIds(ids.Select(Compat.Id).ToList());
                r.Written = ids.Count;
                if (existing != null) r.Notes.Add("Replaced the saved selection " + name + ".");
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            return r;
        }

        public WriteResult SetText(string parameter, IReadOnlyDictionary<long, string> values)
        {
            var r = new WriteResult();
            var t = new Transaction(_doc, "CamelRoots set parameter value");
            t.Start();
            foreach (var kv in values)
            {
                var e = Get(kv.Key);
                var p = e?.LookupParameter(parameter);
                if (p == null) { r.Failures.Add(kv.Key + ": no " + parameter + " parameter"); continue; }
                if (p.IsReadOnly || p.StorageType != StorageType.String) { r.Failures.Add(kv.Key + ": " + parameter + " is not editable text"); continue; }
                try { p.Set(kv.Value); r.Written++; }
                catch (Exception ex) { r.Failures.Add(kv.Key + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public List<KeyValuePair<string, long>> ColourableViews() =>
            new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate && v.ViewType != ViewType.Schedule && v.ViewType != ViewType.DrawingSheet && v.ViewType != ViewType.ProjectBrowser
                    && v.ViewType != ViewType.SystemBrowser && v.ViewType != ViewType.Internal && v.ViewType != ViewType.Undefined)
                .OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(v => new KeyValuePair<string, long>(v.Name, v.Id.Value())).ToList();

        public void Show(IReadOnlyCollection<long> ids)
        {
            if (ids.Count > 0) _uidoc.ShowElements(ids.Select(Compat.Id).ToList());
        }

        public long ActiveViewId => _doc.ActiveView?.Id.Value() ?? 0;

        public WriteResult ColourIn(IReadOnlyCollection<long> views, IReadOnlyList<KeyValuePair<Rgb, List<long>>> groups, bool edges)
        {
            var r = new WriteResult();
            var solid = new FilteredElementCollector(_doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
                .FirstOrDefault(f => f.GetFillPattern().IsSolidFill && f.GetFillPattern().Target == FillPatternTarget.Drafting);
            var t = new Transaction(_doc, "CamelRoots colour elements");
            t.Start();
            foreach (var vid in views)
            {
                if (!(Get(vid) is View view)) continue;
                foreach (var g in groups)
                {
                    var c = new Color(g.Key.R, g.Key.G, g.Key.B);
                    var ogs = new OverrideGraphicSettings();
                    if (edges) ogs.SetProjectionLineColor(c);
                    if (solid != null)
                    {
                        ogs.SetSurfaceForegroundPatternId(solid.Id);
                        ogs.SetSurfaceForegroundPatternColor(c);
                        ogs.SetCutForegroundPatternId(solid.Id);
                        ogs.SetCutForegroundPatternColor(c);
                    }
                    foreach (var id in g.Value)
                    {
                        try { view.SetElementOverrides(Compat.Id(id), ogs); r.Written++; }
                        catch (Exception ex) { r.Failures.Add(view.Name + ": " + ex.Message); }
                    }
                }
            }
            Finish(t, r);
            _uidoc.RefreshActiveView();
            return r;
        }

        public WriteResult ResetColoursIn(IReadOnlyCollection<long> views, IReadOnlyCollection<long> ids)
        {
            var r = new WriteResult();
            var t = new Transaction(_doc, "CamelRoots reset overrides");
            t.Start();
            var clean = new OverrideGraphicSettings();
            foreach (var vid in views)
                if (Get(vid) is View view)
                    foreach (var id in ids)
                    {
                        try { view.SetElementOverrides(Compat.Id(id), clean); r.Written++; }
                        catch (Exception) { }
                    }
            Finish(t, r);
            _uidoc.RefreshActiveView();
            return r;
        }
    }
}

namespace CamelRoots.Host
{
    using CamelRoots.Core.Numbering;

    internal sealed partial class RevitModel
    {
        public Dictionary<long, Rect2> PlanBoxes(IReadOnlyCollection<long> ids)
        {
            var map = new Dictionary<long, Rect2>(ids.Count);
            var view = _isLink ? null : _doc.ActiveView;
            foreach (var id in ids)
            {
                var e = Get(id);
                var bb = e?.get_BoundingBox(view) ?? e?.get_BoundingBox(null);
                if (bb != null) map[id] = new Rect2(bb.Min.X, bb.Min.Y, bb.Max.X, bb.Max.Y);
            }
            return map;
        }
    }
}
