using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Cad;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── CAD Layers ──
        // A CAD import's layers are the sub-categories of its own category: visibility is per view,
        // colour is the sub-category's line colour for the whole project.

        public List<CadLinkInfo> CadLinks(bool shapes)
        {
            var list = new List<CadLinkInfo>();
            var view = _doc.ActiveView;
            foreach (ImportInstance ii in new FilteredElementCollector(_doc).OfClass(typeof(ImportInstance)))
            {
                var cat = ii.Category;
                if (cat == null) continue;
                var info = new CadLinkInfo { Id = ii.Id.Value(), Name = _doc.GetElement(ii.GetTypeId())?.Name ?? cat.Name, IsLinked = ii.IsLinked };
                var counts = shapes ? ShapeCounts(ii) : new Dictionary<string, Dictionary<CadShape, int>>();
                foreach (Category sub in cat.SubCategories)
                {
                    bool visible = true;
                    try { if (view != null) visible = !view.GetCategoryHidden(sub.Id); } catch (Exception) { }
                    var layer = new CadLayerInfo { Id = sub.Id.Value(), Name = sub.Name, Color = Hex(sub.LineColor), Visible = visible };
                    if (counts.TryGetValue(sub.Name, out var c)) layer.Shapes = c;
                    info.Layers.Add(layer);
                }
                info.Layers.Sort((a, b) => Core.Text.NaturalComparer.Instance.Compare(a.Name, b.Name));
                list.Add(info);
            }
            // The same file placed twice shows once per placement; the name tells them apart by number.
            foreach (var g in list.GroupBy(l => l.Name).Where(g => g.Count() > 1))
            {
                int i = 1;
                foreach (var l in g) l.Name += " (" + i++ + ")";
            }
            return list.OrderBy(l => l.Name, Core.Text.NaturalComparer.Instance).ToList();
        }

        /// <summary>Every curve of the import, in model coordinates, with its layer name.</summary>
        private IEnumerable<(string Layer, GeometryObject Shape)> CadGeometry(ImportInstance ii)
        {
            var geo = ii.get_Geometry(new Options());
            if (geo == null) yield break;
            foreach (var o in geo)
            {
                if (!(o is GeometryInstance gi)) continue;
                foreach (var inner in gi.GetInstanceGeometry())
                {
                    var style = _doc.GetElement(inner.GraphicsStyleId) as GraphicsStyle;
                    var layer = style?.GraphicsStyleCategory?.Name ?? "0";
                    yield return (layer, inner);
                }
            }
        }

        private static CadShape? ShapeOf(GeometryObject o) => o switch
        {
            Line _ => CadShape.Line,
            Arc _ => CadShape.Arc,
            PolyLine _ => CadShape.PolyLine,
            Ellipse _ => CadShape.Ellipse,
            Solid _ => CadShape.Hatch,
            _ => null,
        };

        private Dictionary<string, Dictionary<CadShape, int>> ShapeCounts(ImportInstance ii)
        {
            var d = new Dictionary<string, Dictionary<CadShape, int>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (layer, o) in CadGeometry(ii))
            {
                var s = ShapeOf(o);
                if (s == null) continue;
                if (!d.TryGetValue(layer, out var c)) d[layer] = c = new Dictionary<CadShape, int>();
                c[s.Value] = c.TryGetValue(s.Value, out var n) ? n + 1 : 1;
            }
            return d;
        }

        public WriteResult SetLayersVisible(IReadOnlyList<long> layers, bool visible)
        {
            var r = new WriteResult();
            var view = _doc.ActiveView;
            var t = Quiet(visible ? "CamelRoots show CAD layers" : "CamelRoots hide CAD layers");
            foreach (var id in layers)
            {
                try { view.SetCategoryHidden(Compat.Id(id), !visible); r.Written++; }
                catch (Exception ex) { r.Failures.Add(ex.Message.Contains("template") ? "The active view's template controls its visibility; change it there." : ex.Message); break; }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult SetLayerColor(long layer, string color)
        {
            var r = new WriteResult();
            var cat = Category.GetCategory(_doc, Compat.Id(layer));
            if (cat == null || color.Length != 7) { r.Failures.Add("No such layer."); return r; }
            var t = Quiet("CamelRoots CAD layer colour");
            try
            {
                byte P(int i) => Convert.ToByte(color.Substring(i, 2), 16);
                cat.LineColor = new Color(P(1), P(3), P(5));
                r.Written = 1;
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            return r;
        }

        public List<(long Id, string Name)> TraceTargets(bool legend) =>
            new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>()
                .Where(v => !v.IsTemplate && (legend ? v.ViewType == ViewType.Legend : v.ViewType == ViewType.DraftingView))
                .OrderBy(v => v.Name, Core.Text.NaturalComparer.Instance)
                .Select(v => (v.Id.Value(), v.Name)).ToList();

        public WriteResult TraceCad(long cad, IReadOnlyCollection<string> layers, TracingMap map, bool byShape, bool legend, long target, string newName)
        {
            var r = new WriteResult();
            if (!(_doc.GetElement(Compat.Id(cad)) is ImportInstance ii)) { r.Failures.Add("The CAD file is gone."); return r; }
            var styles = new Dictionary<string, GraphicsStyle>(StringComparer.OrdinalIgnoreCase);
            foreach (Category sub in _doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines).SubCategories)
                if (sub.GetGraphicsStyle(GraphicsStyleType.Projection) is GraphicsStyle gs) styles[sub.Name] = gs;
            var wanted = new HashSet<string>(layers, StringComparer.OrdinalIgnoreCase);
            var t = Quiet("CamelRoots CAD tracing");
            View view;
            try
            {
                view = target >= 0 ? (View)_doc.GetElement(Compat.Id(target)) : NewDetailView(legend);
                if (target < 0) TryName(view, newName.Length > 0 ? newName : "CAD trace");
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); t.RollBack(); t.Dispose(); return r; }
            // Drafting and legend views are flat: everything is drawn on the XY plane, keeping its plan position.
            XYZ Flat(XYZ p) => new XYZ(p.X, p.Y, 0);
            void Draw(Curve c, GraphicsStyle gs)
            {
                try
                {
                    var dc = _doc.Create.NewDetailCurve(view, c);
                    dc.LineStyle = gs;
                    r.Written++;
                }
                catch (Exception ex) { if (r.Failures.Count < 20) r.Failures.Add(ex.Message); }
            }
            void Points(IList<XYZ> pts, GraphicsStyle gs)
            {
                foreach (var s in CadTracing.Segments(pts.Select(p => (p.X, p.Y)).ToList()))
                    Draw(Line.CreateBound(new XYZ(s.X1, s.Y1, 0), new XYZ(s.X2, s.Y2, 0)), gs);
            }
            foreach (var (layer, o) in CadGeometry(ii))
            {
                var shape = ShapeOf(o);
                if (shape == null || shape == CadShape.Hatch || !wanted.Contains(layer)) continue;
                var styleName = CadTracing.StyleFor(map, layer, shape.Value, byShape);
                if (styleName == TracingMap.Skip || !styles.TryGetValue(styleName, out var gs)) continue;
                switch (o)
                {
                    case Line l when l.IsBound:
                        var a = Flat(l.GetEndPoint(0)); var b = Flat(l.GetEndPoint(1));
                        if (a.DistanceTo(b) >= CadTracing.ShortCurve) Draw(Line.CreateBound(a, b), gs);
                        break;
                    case Arc arc when arc.IsBound && Math.Abs(arc.Normal.Z) > 0.999:
                        var p0 = Flat(arc.GetEndPoint(0)); var p1 = Flat(arc.GetEndPoint(1)); var mid = Flat(arc.Evaluate(0.5, true));
                        if (p0.DistanceTo(p1) < CadTracing.ShortCurve) Draw(Arc.Create(Flat(arc.Center), arc.Radius, 0, 2 * Math.PI, XYZ.BasisX, XYZ.BasisY), gs);
                        else Draw(Arc.Create(p0, p1, mid), gs);
                        break;
                    case PolyLine pl:
                        Points(pl.GetCoordinates(), gs);
                        break;
                    case Curve c:
                        Points(c.Tessellate(), gs);
                        break;
                }
            }
            if (r.Written == 0 && r.Failures.Count == 0) r.Failures.Add("Nothing to draw: the ticked layers have no lines, or their styles are missing.");
            Finish(t, r);
            return r;
        }
    }
}
