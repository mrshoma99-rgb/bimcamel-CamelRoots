using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Sheets;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>View Maker, View Manager, Hide in Views and Align Views, on Revit.</summary>
    internal sealed partial class RevitModel
    {
        private const double MmPerFoot = 304.8;

        /// <summary>A view to open once the tool window has closed (the active view cannot change while a modal window is up).</summary>
        public long PendingOpen { get; private set; } = -1;

        public void OpenLater(long view) => PendingOpen = view;

        public static string KindOf(View v) => v.ViewType switch
        {
            ViewType.FloorPlan => "Floor Plan",
            ViewType.CeilingPlan => "Ceiling Plan",
            ViewType.EngineeringPlan => "Structural Plan",
            ViewType.AreaPlan => "Area Plan",
            ViewType.Section => "Section",
            ViewType.Elevation => "Elevation",
            ViewType.Detail => "Detail",
            ViewType.ThreeD => "3D View",
            ViewType.Schedule => "Schedule",
            ViewType.PanelSchedule => "Schedule",
            ViewType.ColumnSchedule => "Schedule",
            ViewType.Legend => "Legend",
            ViewType.DraftingView => "Drafting",
            ViewType.Walkthrough => "3D View",
            ViewType.Rendering => "Rendering",
            ViewType.DrawingSheet => "Sheet",
            _ => v.ViewType.ToString(),
        };

        private static bool Listable(View v) =>
            v.ViewType != ViewType.ProjectBrowser && v.ViewType != ViewType.SystemBrowser && v.ViewType != ViewType.Internal &&
            v.ViewType != ViewType.Undefined && v.ViewType != ViewType.Report && v.ViewType != ViewType.CostReport &&
            v.ViewType != ViewType.LoadsReport && !v.ViewType.ToString().EndsWith("LossReport", StringComparison.Ordinal) &&
            !(v is ViewSchedule vs && (vs.IsTitleblockRevisionSchedule || vs.IsInternalKeynoteSchedule));

        public List<ViewItem> Views()
        {
            var all = new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>().Where(Listable).ToList();
            // Which sheet each view sits on: viewports for drawings, schedule instances for schedules.
            var onSheet = new Dictionary<long, string>();
            foreach (var s in all.OfType<ViewSheet>())
                foreach (var id in s.GetAllPlacedViews()) onSheet[id.Value()] = s.SheetNumber;
            foreach (var si in new FilteredElementCollector(_doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>())
                if (_doc.GetElement(si.OwnerViewId) is ViewSheet sh) onSheet[si.ScheduleId.Value()] = sh.SheetNumber;

            // Paper per sheet from its title block's own width and height, in one pass.
            var paper = new Dictionary<long, string>();
            var orientation = new Dictionary<long, string>();
            foreach (var tb in new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsNotElementType())
            {
                var w = tb.get_Parameter(BuiltInParameter.SHEET_WIDTH);
                var h = tb.get_Parameter(BuiltInParameter.SHEET_HEIGHT);
                if (w == null || h == null) continue;
                long owner = tb.OwnerViewId.Value();
                if (!paper.ContainsKey(owner))
                {
                    paper[owner] = Core.Text.PaperSizes.Name(w.AsDouble() * 304.8, h.AsDouble() * 304.8);
                    orientation[owner] = Core.Export.ExportPlan.OrientationOf(w.AsDouble(), h.AsDouble());
                }
            }

            var names = new Dictionary<long, string>();
            foreach (var v in all) if (v.IsTemplate) names[v.Id.Value()] = v.Name;

            var list = new List<ViewItem>(all.Count);
            foreach (var v in all)
            {
                var item = new ViewItem
                {
                    Id = v.Id.Value(),
                    Name = v.Name,
                    Kind = KindOf(v),
                    IsTemplate = v.IsTemplate,
                    IsSheet = v is ViewSheet,
                    CanPrint = v.CanBePrinted,
                };
                if (v is ViewSheet sheet)
                {
                    item.Sheet = sheet.SheetNumber;
                    item.Paper = paper.TryGetValue(item.Id, out var pp) ? pp : "";
                    item.Orientation = orientation.TryGetValue(item.Id, out var po) ? po : "";
                    item.Revision = sheet.get_Parameter(BuiltInParameter.SHEET_CURRENT_REVISION)?.AsString() ?? "";
                }
                else
                {
                    item.Sheet = onSheet.TryGetValue(item.Id, out var n) ? n : "";
                    item.Level = v.GenLevel?.Name ?? "";
                    var t = v.ViewTemplateId;
                    item.Template = t != ElementId.InvalidElementId && names.TryGetValue(t.Value(), out var tn) ? tn : "";
                    if (!v.IsTemplate)
                    {
                        item.CanHaveDependents = v.CanViewBeDuplicated(ViewDuplicateOption.AsDependent);
                        item.CanHide = !(v is ViewSchedule) && v.ViewType != ViewType.Legend;
                    }
                }
                list.Add(item);
            }
            return list;
        }

        public List<KeyValuePair<string, long>> Levels() =>
            new FilteredElementCollector(_doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation)
                .Select(l => new KeyValuePair<string, long>(l.Name, l.Id.Value())).ToList();

        public List<KeyValuePair<string, long>> PlanTypes()
        {
            var list = new List<KeyValuePair<string, long>>();
            foreach (var t in new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>())
            {
                string family;
                switch (t.ViewFamily)
                {
                    case ViewFamily.FloorPlan: family = "Floor Plan"; break;
                    case ViewFamily.CeilingPlan: family = "Ceiling Plan"; break;
                    case ViewFamily.StructuralPlan: family = "Structural Plan"; break;
                    default: continue;
                }
                list.Add(new KeyValuePair<string, long>(string.Equals(t.Name, family, StringComparison.OrdinalIgnoreCase) ? family : family + ": " + t.Name, t.Id.Value()));
            }
            return list;
        }

        public List<KeyValuePair<string, long>> Templates() =>
            new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>().Where(v => v.IsTemplate)
                .Select(v => new KeyValuePair<string, long>(v.Name, v.Id.Value())).ToList();

        private Transaction Quiet(string name)
        {
            var t = new Transaction(_doc, name);
            var o = t.GetFailureHandlingOptions();
            o.SetFailuresPreprocessor(new QuietWarnings());
            t.SetFailureHandlingOptions(o);
            t.Start();
            return t;
        }

        private static void Finish(Transaction t, WriteResult r)
        {
            if (r.Written > 0) t.Commit(); else t.RollBack();
            t.Dispose();
        }

        public WriteResult CreatePlans(IReadOnlyList<PlanRequest> plans, long templateId)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots create views");
            foreach (var p in plans)
            {
                try
                {
                    var v = ViewPlan.Create(_doc, Compat.Id(p.ViewType), Compat.Id(p.Level));
                    try { v.Name = p.Name; } catch (Exception ex) { r.Failures.Add(p.Name + ": made, but not renamed (" + ex.Message + ")"); }
                    if (templateId >= 0)
                    {
                        var tid = Compat.Id(templateId);
                        if (v.IsValidViewTemplate(tid)) v.ViewTemplateId = tid;
                        else r.Failures.Add(p.Name + ": the template does not fit this kind of view.");
                    }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(p.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult Duplicate(IReadOnlyList<KeyValuePair<long, string>> views, DuplicateMode mode)
        {
            var r = new WriteResult();
            var option = mode == DuplicateMode.AsDependent ? ViewDuplicateOption.AsDependent : mode == DuplicateMode.WithDetailing ? ViewDuplicateOption.WithDetailing : ViewDuplicateOption.Duplicate;
            var t = Quiet("CamelRoots duplicate views");
            foreach (var kv in views)
            {
                if (!(_doc.GetElement(Compat.Id(kv.Key)) is View v)) continue;
                try
                {
                    if (!v.CanViewBeDuplicated(option)) { r.Failures.Add(v.Name + ": cannot be duplicated this way."); continue; }
                    var copy = (View)_doc.GetElement(v.Duplicate(option));
                    try { copy.Name = kv.Value; } catch (Exception ex) { r.Failures.Add(kv.Value + ": made as '" + copy.Name + "' (" + ex.Message + ")"); }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult ApplyTemplate(IReadOnlyList<long> views, long templateId)
        {
            var r = new WriteResult();
            var tid = templateId < 0 ? ElementId.InvalidElementId : Compat.Id(templateId);
            var t = Quiet("CamelRoots apply template");
            foreach (var id in views)
            {
                if (!(_doc.GetElement(Compat.Id(id)) is View v)) continue;
                try
                {
                    if (tid != ElementId.InvalidElementId && !v.IsValidViewTemplate(tid)) { r.Failures.Add(v.Name + ": the template does not fit this kind of view."); continue; }
                    v.ViewTemplateId = tid;
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult DeleteViews(IReadOnlyList<long> views)
        {
            var r = new WriteResult();
            var active = _uidoc.ActiveView?.Id.Value() ?? -1;
            var t = Quiet("CamelRoots delete views");
            foreach (var id in views)
            {
                var e = _doc.GetElement(Compat.Id(id));
                if (e == null) continue;
                if (id == active) { r.Failures.Add(e.Name + ": it is the active view."); continue; }
                try { _doc.Delete(e.Id); r.Written++; }
                catch (Exception ex) { r.Failures.Add(e.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult HideElementsInViews(IReadOnlyList<long> elements, IReadOnlyList<long> views, bool hide)
        {
            var r = new WriteResult();
            var ids = elements.Select(Compat.Id).ToList();
            var t = Quiet(hide ? "CamelRoots hide in views" : "CamelRoots show in views");
            foreach (var vid in views)
            {
                if (!(_doc.GetElement(Compat.Id(vid)) is View v)) continue;
                try
                {
                    var here = ids.Where(i => _doc.GetElement(i) is Element e && (hide ? e.CanBeHidden(v) && !e.IsHidden(v) : e.IsHidden(v))).ToList();
                    if (here.Count == 0) continue;
                    if (hide) v.HideElements(here); else v.UnhideElements(here);
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public List<KeyValuePair<string, long>> ScopeBoxes() =>
            new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_VolumeOfInterest).WhereElementIsNotElementType()
                .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(e => new KeyValuePair<string, long>(e.Name, e.Id.Value())).ToList();

        public WriteResult DependentsByScopeBox(IReadOnlyList<(long View, long ScopeBox, string Name)> items)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots dependents by scope box");
            foreach (var it in items)
            {
                if (!(_doc.GetElement(Compat.Id(it.View)) is View v)) continue;
                try
                {
                    if (!v.CanViewBeDuplicated(ViewDuplicateOption.AsDependent)) { r.Failures.Add(v.Name + ": cannot have dependent views."); continue; }
                    var dep = (View)_doc.GetElement(v.Duplicate(ViewDuplicateOption.AsDependent));
                    var box = dep.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);
                    if (box == null || box.IsReadOnly) r.Failures.Add(it.Name + ": made, but the scope box could not be set.");
                    else box.Set(Compat.Id(it.ScopeBox));
                    dep.CropBoxActive = true;
                    try { dep.Name = it.Name; } catch (Exception ex) { r.Failures.Add(it.Name + ": made as '" + dep.Name + "' (" + ex.Message + ")"); }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        // ── Align Views ──

        public List<SheetItem> Sheets()
        {
            var list = new List<SheetItem>();
            foreach (var s in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
            {
                if (s.IsPlaceholder) continue;
                var item = new SheetItem { Id = s.Id.Value(), Number = s.SheetNumber, Name = s.Name };
                foreach (var id in s.GetAllViewports())
                {
                    if (!(_doc.GetElement(id) is Viewport vp) || !(_doc.GetElement(vp.ViewId) is View v)) continue;
                    var o = vp.GetBoxOutline();
                    var item2 = new ViewportItem
                    {
                        Id = vp.Id.Value(),
                        View = v.Name,
                        Kind = KindOf(v),
                        Box = new Box2(o.MinimumPoint.X * MmPerFoot, o.MinimumPoint.Y * MmPerFoot, o.MaximumPoint.X * MmPerFoot, o.MaximumPoint.Y * MmPerFoot),
                    };
                    ModelOrigin(vp, v, item2);
                    try
                    {
                        var box = v.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP)?.AsElementId();
                        if (box != null && box != ElementId.InvalidElementId) item2.ScopeBox = _doc.GetElement(box)?.Name ?? "";
                    }
                    catch (Exception) { }
                    item.Viewports.Add(item2);
                }
                list.Add(item);
            }
            return list;
        }

        /// <summary>
        /// Where the model origin lands on the sheet: the viewport centre is the crop box centre,
        /// so the origin sits at centre + (origin - crop centre) projected on the view's right and
        /// up directions, divided by the scale. Works on every release; needs an active crop.
        /// </summary>
        private static void ModelOrigin(Viewport vp, View v, ViewportItem item)
        {
            try
            {
                item.Scale = v.Scale;
                if (!v.CropBoxActive || v.Scale <= 0 || v is ViewSheet || v is ViewSchedule || v is View3D) return;
                var crop = v.CropBox;
                var c = crop.Transform.OfPoint((crop.Min + crop.Max) / 2);
                var d = XYZ.Zero - c;
                var centre = vp.GetBoxCenter();
                item.OriginX = (centre.X + d.DotProduct(v.RightDirection) / v.Scale) * MmPerFoot;
                item.OriginY = (centre.Y + d.DotProduct(v.UpDirection) / v.Scale) * MmPerFoot;
            }
            catch (Exception) { }
        }

#if REVIT2022_OR_GREATER
        public bool CanAlignTitles => true;
#else
        public bool CanAlignTitles => false;
#endif

        public WriteResult MatchReference(long reference, IReadOnlyList<long> viewports, bool scopeBox, bool titles)
        {
            var r = new WriteResult();
            if (!(_doc.GetElement(Compat.Id(reference)) is Viewport refVp) || !(_doc.GetElement(refVp.ViewId) is View refView)) { r.Failures.Add("The reference viewport is gone."); return r; }
            var box = refView.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP)?.AsElementId() ?? ElementId.InvalidElementId;
            var t = Quiet("CamelRoots match reference");
            foreach (var id in viewports)
            {
                if (!(_doc.GetElement(Compat.Id(id)) is Viewport vp) || !(_doc.GetElement(vp.ViewId) is View v)) continue;
                try
                {
                    if (scopeBox && box != ElementId.InvalidElementId)
                    {
                        var p = v.get_Parameter(BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);
                        if (p == null || p.IsReadOnly) r.Failures.Add(v.Name + ": the scope box can't be set (a template may control it).");
                        else p.Set(box);
                    }
#if REVIT2022_OR_GREATER
                    if (titles)
                    {
                        if (vp.GetTypeId() != refVp.GetTypeId()) vp.ChangeTypeId(refVp.GetTypeId());
                        vp.LabelOffset = refVp.LabelOffset;
                        vp.LabelLineLength = refVp.LabelLineLength;
                    }
#endif
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult MoveViewports(IReadOnlyList<(long Viewport, double DX, double DY)> moves)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots align views");
            foreach (var m in moves)
            {
                try
                {
                    ElementTransformUtils.MoveElement(_doc, Compat.Id(m.Viewport), new XYZ(m.DX / MmPerFoot, m.DY / MmPerFoot, 0));
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add("Viewport " + m.Viewport + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }
    }
}
