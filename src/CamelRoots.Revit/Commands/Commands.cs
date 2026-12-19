using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using CamelRoots.Core.Numbering;
using CamelRoots.Host;
using CamelRoots.Model;
using CamelRoots.Tools;

namespace CamelRoots.Commands
{
    /// <summary>Shared plumbing: a document must be open, and an exception becomes a dialog, not a crash.</summary>
    public abstract class ToolCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null)
            {
                TaskDialog.Show("CamelRoots", "Open a project first.");
                return Result.Cancelled;
            }
            try
            {
                return Run(uidoc, commandData.Application.MainWindowHandle);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException)
            {
                return Result.Cancelled;
            }
            catch (Exception ex)
            {
                TaskDialog.Show("CamelRoots", "Something went wrong.\n\n" + ex.GetType().Name + ": " + ex.Message +
                    "\n\nPlease report it at https://github.com/mrshoma99-rgb/bimcamel-CamelRoots/issues");
                return Result.Failed;
            }
        }

        protected abstract Result Run(UIDocument uidoc, IntPtr owner);

        /// <summary>Show a tool window over the document, then open any view it asked for.</summary>
        private protected static Result Show(UIDocument uidoc, Func<RevitModel, System.Windows.Window> make)
        {
            var model = new RevitModel(uidoc);
            try { make(model).ShowDialog(); }
            finally { model.Release(); }
            if (model.PendingOpen >= 0 && uidoc.Document.GetElement(Compat.Id(model.PendingOpen)) is View v && !v.IsTemplate)
            {
                try { uidoc.ActiveView = v; } catch (Autodesk.Revit.Exceptions.ArgumentException) { }
            }
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ParameterManagerCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ParameterManagerWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class BulkEditCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new BulkEditWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ViewMakerCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ViewMakerWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ViewManagerCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ViewManagerWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class AlignViewsCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new AlignViewsWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class BatchExportCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new BatchExportWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class TableImportCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new TableImportWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class FamilyEditorCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new FamilyEditorWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class PointsCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new PointsWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class DataLinkCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            new DataLinkWindow(new RevitModel(uidoc), owner).ShowDialog();
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class SmartFilterCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            new SmartFilterWindow(new RevitModel(uidoc), owner).ShowDialog();
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class RenumberCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            // The window closes to let the user pick a line, then opens again with the path.
            var selection = uidoc.Selection.GetElementIds();
            while (true)
            {
                var w = new RenumberWindow(new RevitModel(uidoc), owner);
                w.ShowDialog();
                if (!w.WantsPath) return Result.Succeeded;

                try
                {
                    var picked = uidoc.Selection.PickObject(ObjectType.Element, new CurveFilter(), "Pick a model or detail line to number along");
                    var curve = (uidoc.Document.GetElement(picked) as CurveElement)?.GeometryCurve;
                    if (curve != null)
                    {
                        RenumberState.Current.Path = curve.Tessellate().Select(p => new Point2(p.X, p.Y)).ToList();
                        RenumberState.Current.Order = 3;
                    }
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException) { }
                uidoc.Selection.SetElementIds(selection);
            }
        }

        private sealed class CurveFilter : ISelectionFilter
        {
            public bool AllowElement(Element elem) => elem is CurveElement;
            public bool AllowReference(Reference reference, XYZ position) => true;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class RenameCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            new RenameWindow(new RevitModel(uidoc), owner).ShowDialog();
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class SheetMakerCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            new SheetMakerWindow(new RevitModel(uidoc), owner).ShowDialog();
            return Result.Succeeded;
        }
    }

    /// <summary>
    /// Section Box: a 3D view boxed around the selection, with a margin. Uses the active 3D view,
    /// or a "CamelRoots Section Box" view created once per project.
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public sealed class SectionBoxCommand : ToolCommand
    {
        private const string ViewName = "CamelRoots Section Box";
        private const double Margin = 1.0; // feet, about 300 mm

        protected override Result Run(UIDocument uidoc, IntPtr owner)
        {
            var doc = uidoc.Document;
            var ids = uidoc.Selection.GetElementIds();
            if (ids.Count == 0)
            {
                TaskDialog.Show("CamelRoots Section Box", "Select the elements to box first.");
                return Result.Cancelled;
            }

            XYZ? min = null, max = null;
            foreach (var id in ids)
            {
                var bb = doc.GetElement(id)?.get_BoundingBox(null);
                if (bb == null) continue;
                var lo = bb.Transform.OfPoint(bb.Min);
                var hi = bb.Transform.OfPoint(bb.Max);
                min = min == null ? Lo(lo, hi) : Lo(min, Lo(lo, hi));
                max = max == null ? Hi(lo, hi) : Hi(max, Hi(lo, hi));
            }
            if (min == null || max == null)
            {
                TaskDialog.Show("CamelRoots Section Box", "The selection has no 3D extent.");
                return Result.Cancelled;
            }

            var box = new BoundingBoxXYZ
            {
                Min = new XYZ(min.X - Margin, min.Y - Margin, min.Z - Margin),
                Max = new XYZ(max.X + Margin, max.Y + Margin, max.Z + Margin),
            };

            View3D? view = doc.ActiveView as View3D;
            if (view == null || view.IsTemplate || view.IsPerspective)
                view = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().FirstOrDefault(v => !v.IsTemplate && v.Name == ViewName);

            using (var t = new Transaction(doc, "CamelRoots section box"))
            {
                t.Start();
                if (view == null)
                {
                    var type = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(v => v.ViewFamily == ViewFamily.ThreeDimensional);
                    view = View3D.CreateIsometric(doc, type.Id);
                    try { view.Name = ViewName; } catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                }
                view.IsSectionBoxActive = true;
                view.SetSectionBox(box);
                t.Commit();
            }
            if (uidoc.ActiveView.Id != view.Id) uidoc.ActiveView = view;
            uidoc.ShowElements(ids);
            return Result.Succeeded;
        }

        private static XYZ Lo(XYZ a, XYZ b) => new XYZ(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
        private static XYZ Hi(XYZ a, XYZ b) => new XYZ(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
    }

    [Transaction(TransactionMode.ReadOnly)]
    public sealed class AboutCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var d = new TaskDialog("CamelRoots")
            {
                MainInstruction = "CamelRoots " + App.ShortVersion,
                MainContent = "Free, open-source productivity tools for Revit, from BIMCamel.\n\n" +
                              "Built for Revit " + Compat.BuiltFor + ". MIT licence.",
                FooterText = "<a href=\"https://bimcamel.com\">bimcamel.com</a>",
            };
            d.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Source code, issues and releases", "github.com/mrshoma99-rgb/bimcamel-CamelRoots");
            if (d.Show() == TaskDialogResult.CommandLink1)
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/mrshoma99-rgb/bimcamel-CamelRoots") { UseShellExecute = true }); }
                catch (Exception) { }
            }
            return Result.Succeeded;
        }
    }
}
