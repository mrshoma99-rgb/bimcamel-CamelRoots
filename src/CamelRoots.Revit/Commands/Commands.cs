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
    public sealed class HideAcrossViewsCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new HideAcrossViewsWindow(m, owner));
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
    public sealed class ProjectStandardsCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ProjectStandardsWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class FamilyEditorCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new FamilyEditorWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ModelAuditCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ModelAuditWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ModelPurgeCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ModelPurgeWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class StyleMergeCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new StyleMergeWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ParameterJoinCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ParameterJoinWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class ParameterFillCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new ParameterFillWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class GltfExportCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new GltfExportWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class FamilyPreviewsCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new FamilyPreviewsWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class CadLayersCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new CadLayersWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class RevisionCleanupCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new RevisionCleanupWindow(m, owner));
    }

    [Transaction(TransactionMode.Manual)]
    public sealed class IdsCheckerCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new IdsCheckerWindow(m, owner));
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
            // The window closes to let the user pick elements or a line, then opens again.
            var selection = uidoc.Selection.GetElementIds();
            var state = RenumberState.Current;
            while (true)
            {
                var w = new RenumberWindow(new RevitModel(uidoc), owner);
                w.ShowDialog();
                if (w.Wants == RenumberPick.None) return Result.Succeeded;

                try
                {
                    if (w.Wants == RenumberPick.Line)
                    {
                        var picked = uidoc.Selection.PickObject(ObjectType.Element, new CurveFilter(), "Pick a model or detail line, drawn in the numbering direction");
                        var curve = (uidoc.Document.GetElement(picked) as CurveElement)?.GeometryCurve;
                        if (curve != null) state.Path = curve.Tessellate().Select(p => new Point2(p.X, p.Y)).ToList();
                    }
                    else
                    {
                        // Pick one element at a time, in order, until Esc.
                        var order = new List<long>();
                        var filter = new IdFilter(state.Pickable);
                        while (true)
                        {
                            Reference r;
                            try { r = uidoc.Selection.PickObject(ObjectType.Element, filter, "Pick the elements in numbering order. Press Esc when done (" + order.Count + " picked)"); }
                            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { break; }
                            var id = r.ElementId.Value();
                            if (!order.Contains(id)) order.Add(id);
                        }
                        if (order.Count > 0) state.Picked = order;
                    }
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException) { }
                uidoc.Selection.SetElementIds(selection);
            }
        }

        private sealed class IdFilter : ISelectionFilter
        {
            private readonly HashSet<long> _ids;
            public IdFilter(HashSet<long> ids) { _ids = ids; }
            public bool AllowElement(Element elem) => _ids.Contains(elem.Id.Value());
            public bool AllowReference(Reference reference, XYZ position) => true;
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

    [Transaction(TransactionMode.Manual)]
    public sealed class SectionBoxCommand : ToolCommand
    {
        protected override Result Run(UIDocument uidoc, IntPtr owner) => Show(uidoc, m => new SectionBoxWindow(m, owner));
    }

    [Transaction(TransactionMode.ReadOnly)]
    public sealed class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var w = new CamelRoots.Tools.SettingsWindow(Compat.BuiltFor, commandData.Application.MainWindowHandle);
            w.ShowDialog();
            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.ReadOnly)]
    public sealed class AboutCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            CamelRoots.Tools.AboutDialog.Show(commandData.Application.MainWindowHandle);
            return Result.Succeeded;
        }
    }
}
