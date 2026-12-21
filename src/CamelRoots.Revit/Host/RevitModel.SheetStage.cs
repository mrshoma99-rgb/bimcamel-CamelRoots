using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Sheets;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── Sheet Maker: the staging grid ──

        private static readonly HashSet<string> SheetBuiltIns = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Sheet Number", "Sheet Name" };

        public List<string> SheetParameters()
        {
            var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            var sheet = new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().FirstOrDefault(s => !s.IsTemplate);
            if (sheet == null) return names.ToList();
            foreach (Parameter p in sheet.Parameters)
            {
                if (p.Definition == null || p.StorageType == StorageType.ElementId || p.StorageType == StorageType.None) continue;
                var n = p.Definition.Name;
                if (!SheetBuiltIns.Contains(n)) names.Add(n);
            }
            return names.ToList();
        }

        public List<SheetRecord> Sheets(IReadOnlyCollection<string> parameters)
        {
            var result = new List<SheetRecord>();
            var schedulesBySheet = new Dictionary<long, List<long>>();
            foreach (ScheduleSheetInstance si in new FilteredElementCollector(_doc).OfClass(typeof(ScheduleSheetInstance)))
            {
                if (si.IsTitleblockRevisionSchedule) continue;
                var key = si.OwnerViewId.Value();
                if (!schedulesBySheet.TryGetValue(key, out var l)) schedulesBySheet[key] = l = new List<long>();
                l.Add(si.ScheduleId.Value());
            }
            foreach (ViewSheet s in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)))
            {
                if (s.IsTemplate) continue;
                var rec = new SheetRecord { Id = s.Id.Value(), Number = s.SheetNumber, Name = s.Name, IsPlaceholder = s.IsPlaceholder };
                foreach (var name in parameters)
                {
                    var p = s.LookupParameter(name);
                    rec.Values[name] = p == null ? "" : ModelData.Text(p);
                }
                if (!s.IsPlaceholder)
                {
                    rec.Views.AddRange(s.GetAllPlacedViews().Select(i => i.Value()));
                    if (schedulesBySheet.TryGetValue(rec.Id, out var sch)) rec.Views.AddRange(sch.Distinct());
                    rec.Additional = s.GetAdditionalRevisionIds().Select(i => i.Value()).ToList();
                    var set = new HashSet<long>(rec.Additional);
                    rec.FromClouds.AddRange(s.GetAllRevisionIds().Select(i => i.Value()).Where(r => !set.Contains(r)));
                }
                result.Add(rec);
            }
            return result;
        }

        public WriteResult ApplySheets(IReadOnlyList<SheetChange> changes, long titleBlock, Action<double>? progress = null)
        {
            var r = new WriteResult();
            if (_isLink) { r.Failures.Add("A linked model is read only."); return r; }
            var t = Quiet("CamelRoots sheets");
            var made = new Dictionary<StagedSheet, ViewSheet>();
            int done = 0;
            void Step() { if (progress != null && (++done & 7) == 0) progress((double)done / changes.Count); }

            // Deletes first, so their numbers are free for the rest.
            var deletes = changes.Where(c => c.Kind == SheetChangeKind.Delete).Select(c => Compat.Id(c.Sheet.Id)).ToList();
            if (deletes.Count > 0)
            {
                try { _doc.Delete(deletes); r.Written += deletes.Count; }
                catch (Exception ex) { r.Failures.Add("Delete: " + ex.Message); }
            }
            // Edits go through a temporary number when two sheets swap numbers.
            var updates = changes.Where(c => c.Kind == SheetChangeKind.Update).ToList();
            var renumbered = updates.Where(c => c.Columns.Contains(StagedSheet.NumberKey)).ToList();
            foreach (var c in renumbered)
                if (_doc.GetElement(Compat.Id(c.Sheet.Id)) is ViewSheet s)
                    try { s.SheetNumber = "~cr~" + s.Id.Value().ToString(CultureInfo.InvariantCulture); } catch (Exception) { /* left as is; the real set reports */ }
            foreach (var c in updates)
            {
                Step();
                if (!(_doc.GetElement(Compat.Id(c.Sheet.Id)) is ViewSheet s)) { r.Failures.Add(c.Sheet.Number + ": the sheet no longer exists."); continue; }
                if (SetSheet(s, c.Sheet, c.Columns, r)) r.Written++;
            }
            foreach (var c in changes.Where(c => c.Kind == SheetChangeKind.Create))
            {
                Step();
                try
                {
                    var s = CreateFrom(c.Sheet, titleBlock, r);
                    if (s == null) continue;
                    made[c.Sheet] = s;
                    SetSheet(s, c.Sheet, c.Columns.Concat(new[] { StagedSheet.NumberKey, StagedSheet.NameKey }).ToList(), r);
                    if (c.Sheet.FromPlaceholder > 0) { try { _doc.Delete(Compat.Id(c.Sheet.FromPlaceholder)); } catch (Exception) { r.Failures.Add(c.Sheet.Number + ": made, but its placeholder could not be deleted."); } }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(c.Sheet.Number + ": " + ex.Message); }
            }
            if (changes.Any(c => c.Kind == SheetChangeKind.Place)) _doc.Regenerate();
            foreach (var c in changes.Where(c => c.Kind == SheetChangeKind.Place))
            {
                Step();
                var sheet = c.Sheet.Id > 0 ? _doc.GetElement(Compat.Id(c.Sheet.Id)) as ViewSheet : made.TryGetValue(c.Sheet, out var m) ? m : null;
                if (sheet == null) continue;
                foreach (var v in c.RemoveViews) TakeOff(sheet, Compat.Id(v), r);
                foreach (var v in c.AddViews)
                {
                    try { if (!Place(sheet, Compat.Id(v))) r.Failures.Add(sheet.SheetNumber + ": " + ViewName(v) + " can't go on this sheet (it may be on another one)."); }
                    catch (Exception ex) { r.Failures.Add(sheet.SheetNumber + ": " + ex.Message); }
                }
                r.Written++;
            }
            foreach (var c in changes.Where(c => c.Kind == SheetChangeKind.Revise))
            {
                var sheet = c.Sheet.Id > 0 ? _doc.GetElement(Compat.Id(c.Sheet.Id)) as ViewSheet : made.TryGetValue(c.Sheet, out var m) ? m : null;
                if (sheet == null) continue;
                try { sheet.SetAdditionalRevisionIds(c.Sheet.Revisions.Select(Compat.Id).ToList()); r.Written++; }
                catch (Exception ex) { r.Failures.Add(sheet.SheetNumber + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        private string ViewName(long id) => _doc.GetElement(Compat.Id(id))?.Name ?? id.ToString(CultureInfo.InvariantCulture);

        private bool SetSheet(ViewSheet s, StagedSheet row, IReadOnlyCollection<string> columns, WriteResult r)
        {
            bool ok = true;
            foreach (var col in columns)
            {
                try
                {
                    if (col == StagedSheet.NumberKey) { s.SheetNumber = row.Number.Trim(); continue; }
                    if (col == StagedSheet.NameKey) { if (row.Name.Length > 0) s.Name = row.Name; continue; }
                    var p = s.LookupParameter(col);
                    if (p == null || p.IsReadOnly) { r.Failures.Add(row.Number + ": " + col + " is read-only or missing."); ok = false; continue; }
                    if (!ModelData.Set(p, row.Values[col], out var why)) { r.Failures.Add(row.Number + ": " + col + ": " + why); ok = false; }
                }
                catch (Exception ex) { r.Failures.Add(row.Number + ": " + col + ": " + ex.Message); ok = false; }
            }
            return ok;
        }

        /// <summary>A new sheet: a placeholder, an empty sheet, or a copy of its template sheet.</summary>
        private ViewSheet? CreateFrom(StagedSheet row, long titleBlock, WriteResult r)
        {
            if (row.IsPlaceholder) return ViewSheet.CreatePlaceholder(_doc);
            var template = row.Template > 0 ? _doc.GetElement(Compat.Id(row.Template)) as ViewSheet : null;
            var templateBlock = template == null ? null : new FilteredElementCollector(_doc, template.Id).OfCategory(BuiltInCategory.OST_TitleBlocks).FirstElement() as FamilyInstance;
            var blockType = templateBlock?.GetTypeId() ?? (titleBlock > 0 ? Compat.Id(titleBlock) : ElementId.InvalidElementId);
            var sheet = ViewSheet.Create(_doc, blockType);
            if (template == null) return sheet;
            _doc.Regenerate();

            var copy = row.Copy;
            if (copy.TitleBlockValues && templateBlock != null)
            {
                var newBlock = new FilteredElementCollector(_doc, sheet.Id).OfCategory(BuiltInCategory.OST_TitleBlocks).FirstElement() as FamilyInstance;
                if (newBlock != null)
                    foreach (Parameter p in templateBlock.Parameters)
                    {
                        if (p.IsReadOnly || p.StorageType == StorageType.ElementId || p.StorageType == StorageType.None || p.Definition == null) continue;
                        var q = newBlock.LookupParameter(p.Definition.Name);
                        if (q == null || q.IsReadOnly || q.StorageType != p.StorageType) continue;
                        try
                        {
                            switch (p.StorageType)
                            {
                                case StorageType.String: q.Set(p.AsString() ?? ""); break;
                                case StorageType.Integer: q.Set(p.AsInteger()); break;
                                case StorageType.Double: q.Set(p.AsDouble()); break;
                            }
                        }
                        catch (Exception) { /* parameters that refuse a copy are skipped */ }
                    }
            }
            foreach (var vpId in template.GetAllViewports())
            {
                if (!(_doc.GetElement(vpId) is Viewport vp) || !(_doc.GetElement(vp.ViewId) is View v)) continue;
                var centre = vp.GetBoxCenter();
                ElementId place;
                if (v.ViewType == ViewType.Legend) { if (!copy.Legends) continue; place = v.Id; }
                else
                {
                    if (copy.Views == ViewCopy.None) continue;
                    var option = copy.Views == ViewCopy.AsDependent ? ViewDuplicateOption.AsDependent : copy.Views == ViewCopy.WithDetailing ? ViewDuplicateOption.WithDetailing : ViewDuplicateOption.Duplicate;
                    if (!v.CanViewBeDuplicated(option)) { r.Failures.Add(row.Number + ": " + v.Name + " can't be duplicated that way."); continue; }
                    place = v.Duplicate(option);
                }
                try
                {
                    var nvp = Viewport.Create(_doc, sheet.Id, place, centre);
                    if (nvp != null) nvp.ChangeTypeId(vp.GetTypeId());
                }
                catch (Exception ex) { r.Failures.Add(row.Number + ": " + v.Name + ": " + ex.Message); }
            }
            if (copy.Schedules)
                foreach (ScheduleSheetInstance si in new FilteredElementCollector(_doc, template.Id).OfClass(typeof(ScheduleSheetInstance)))
                {
                    if (si.IsTitleblockRevisionSchedule) continue;
                    try { ScheduleSheetInstance.Create(_doc, sheet.Id, si.ScheduleId, si.Point); }
                    catch (Exception ex) { r.Failures.Add(row.Number + ": " + ex.Message); }
                }
            if (copy.Revisions)
                try { sheet.SetAdditionalRevisionIds(template.GetAdditionalRevisionIds()); } catch (Exception) { /* revisions are optional */ }
            return sheet;
        }

        private void TakeOff(ViewSheet sheet, ElementId view, WriteResult r)
        {
            try
            {
                foreach (var vpId in sheet.GetAllViewports())
                    if (_doc.GetElement(vpId) is Viewport vp && vp.ViewId == view) { _doc.Delete(vpId); return; }
                foreach (ScheduleSheetInstance si in new FilteredElementCollector(_doc, sheet.Id).OfClass(typeof(ScheduleSheetInstance)))
                    if (si.ScheduleId == view) { _doc.Delete(si.Id); return; }
            }
            catch (Exception ex) { r.Failures.Add(sheet.SheetNumber + ": " + ex.Message); }
        }
    }
}
