using System;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using CamelRoots.Core.Measure;
using CamelRoots.Host;
using CamelRoots.Model;
using CamelRoots.Tools;

namespace CamelRoots.Commands
{
    /// <summary>
    /// Measure 3D. The window closes while the user picks in the view and opens again with the
    /// result, so picking never fights a modal window.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class MeasureCommand : ToolCommand
    {
        private const double Mm = 304.8;

        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            while (true)
            {
                var model = new RevitModel(uidoc);
                MeasureMode? asked;
                try
                {
                    var w = new MeasureWindow(model, owner);
                    w.ShowDialog();
                    asked = w.Requested;
                }
                finally { model.Release(); }
                if (asked == null) return Result.Succeeded;
                try
                {
                    var r = Pick(uidoc, asked.Value);
                    if (r != null) MeasureSession.Results.Add(r);
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException) { }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException ex) { TaskDialog.Show("CamelRoots", ex.Message); }
            }
        }

        private static Point3 P(XYZ p) => new Point3(p.X * Mm, p.Y * Mm, p.Z * Mm);

        private static MeasureResult? Pick(UIDocument uidoc, MeasureMode mode)
        {
            var sel = uidoc.Selection;
            if (mode == MeasureMode.Edge)
            {
                var re = sel.PickObject(ObjectType.Edge, "Pick an edge to measure");
                var e = uidoc.Document.GetElement(re);
                if (!(e?.GetGeometryObjectFromReference(re) is Edge edge)) return null;
                var c = edge.AsCurve();
                // Edges of family instances come in the family's own coordinates.
                if (e is Instance inst && !(e is RevitLinkInstance))
                {
                    var t = inst.GetTotalTransform();
                    if (!t.IsIdentity) c = c.CreateTransformed(t);
                }
                return new MeasureResult { Pt1 = P(c.GetEndPoint(0)), Pt2 = P(c.GetEndPoint(1)), EdgeLength = c.Length * Mm };
            }
            var a = PickPoint(uidoc, mode == MeasureMode.Point ? "Pick the point" : "Pick the first point");
            if (mode == MeasureMode.Point) return new MeasureResult { Pt1 = P(a) };
            var b = PickPoint(uidoc, "Pick the second point");
            return new MeasureResult { Pt1 = P(a), Pt2 = P(b) };
        }

        /// <summary>On a face in 3D views; on the view's work plane (made if missing) in 2D views.</summary>
        private static XYZ PickPoint(UIDocument uidoc, string prompt)
        {
            var view = uidoc.ActiveView;
            if (view is View3D)
                return uidoc.Selection.PickObject(ObjectType.PointOnElement, prompt).GlobalPoint;
            if (view.SketchPlane == null)
            {
                using (var t = new Transaction(uidoc.Document, "CamelRoots: work plane for measuring"))
                {
                    t.Start();
                    view.SketchPlane = SketchPlane.Create(uidoc.Document, Plane.CreateByNormalAndOrigin(view.ViewDirection, view.Origin));
                    t.Commit();
                }
            }
            var snaps = ObjectSnapTypes.Endpoints | ObjectSnapTypes.Midpoints | ObjectSnapTypes.Intersections | ObjectSnapTypes.Nearest | ObjectSnapTypes.Centers;
            return uidoc.Selection.PickPoint(snaps, prompt);
        }
    }
}
