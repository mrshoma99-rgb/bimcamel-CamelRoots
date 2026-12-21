using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using CamelRoots.Core.Cleanup;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── Model Purge ──

        public List<PurgeItem> PurgeItems(IReadOnlyCollection<PurgeKind> kinds)
        {
            var want = new HashSet<PurgeKind>(kinds);
            var list = new List<PurgeItem>();
            void Add(Element e, PurgeKind k, string group, string name, bool used, string note = "", bool locked = false) =>
                list.Add(new PurgeItem { Id = e.Id.Value(), Kind = k, Group = group, Name = name, Used = used, Note = note, Locked = locked });

            bool viewKinds = want.Contains(PurgeKind.Views) || want.Contains(PurgeKind.Legends) || want.Contains(PurgeKind.Schedules) || want.Contains(PurgeKind.Sheets) || want.Contains(PurgeKind.ViewTemplates) || want.Contains(PurgeKind.Filters);
            if (viewKinds) PurgeViews(want, Add);

            if (want.Contains(PurgeKind.Links) || want.Contains(PurgeKind.Imports))
            {
                var instancesOf = new Dictionary<long, int>();
                foreach (var e in new FilteredElementCollector(_doc).WhereElementIsNotElementType().OfClass(typeof(RevitLinkInstance)))
                    Bump(instancesOf, e.GetTypeId().Value());
                foreach (ImportInstance ii in new FilteredElementCollector(_doc).OfClass(typeof(ImportInstance)))
                {
                    Bump(instancesOf, ii.GetTypeId().Value());
                    if (want.Contains(PurgeKind.Imports) && !ii.IsLinked)
                    {
                        var owner = _doc.GetElement(ii.OwnerViewId) as View;
                        Add(ii, PurgeKind.Imports, "", ImportName(ii), false, owner != null ? Tr("in {0}", owner.Name) : "");
                    }
                }
                if (want.Contains(PurgeKind.Links))
                {
                    foreach (RevitLinkType t in new FilteredElementCollector(_doc).OfClass(typeof(RevitLinkType)))
                    {
                        if (t.IsNestedLink) continue;
                        int n = instancesOf.TryGetValue(t.Id.Value(), out var c) ? c : 0;
                        Add(t, PurgeKind.Links, "Revit", t.Name, n > 0, n > 0 ? Tr("{0} placed", n) : "");
                    }
                    foreach (CADLinkType t in new FilteredElementCollector(_doc).OfClass(typeof(CADLinkType)))
                    {
                        if (!t.IsExternalFileReference()) continue;
                        int n = instancesOf.TryGetValue(t.Id.Value(), out var c) ? c : 0;
                        Add(t, PurgeKind.Links, "CAD", t.Name, n > 0, n > 0 ? Tr("{0} placed", n) : "");
                    }
                }
            }

            if (want.Contains(PurgeKind.Images))
            {
                var placed = new Dictionary<long, int>();
                foreach (var e in new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_RasterImages).WhereElementIsNotElementType())
                    Bump(placed, e.GetTypeId().Value());
                foreach (var t in new FilteredElementCollector(_doc).OfClass(typeof(ImageType)))
                {
                    int n = placed.TryGetValue(t.Id.Value(), out var c) ? c : 0;
                    Add(t, PurgeKind.Images, "", t.Name, n > 0, n > 0 ? Tr("{0} placed", n) : "");
                }
            }

            if (want.Contains(PurgeKind.Families))
            {
                var uses = FamilyTypeUse().Where(u => !u.InPlace).GroupBy(u => u.FamilyId);
                foreach (var g in uses)
                {
                    var f = _doc.GetElement(Compat.Id(g.Key));
                    if (f == null) continue;
                    int n = g.Sum(u => u.Instances);
                    Add(f, PurgeKind.Families, g.First().Category, g.First().Family, n > 0, n > 0 ? Tr("{0} placed", n) : "");
                }
            }

            if (want.Contains(PurgeKind.OtherStyles)) PurgeStyles(Add);

            if (want.Contains(PurgeKind.Rooms) || want.Contains(PurgeKind.Spaces))
            {
                foreach (SpatialElement s in new FilteredElementCollector(_doc).OfClass(typeof(SpatialElement)))
                {
                    var cat = s.Category?.Id.Value();
                    var kind = cat == (long)BuiltInCategory.OST_Rooms ? PurgeKind.Rooms : cat == (long)BuiltInCategory.OST_MEPSpaces ? PurgeKind.Spaces : (PurgeKind?)null;
                    if (kind == null || !want.Contains(kind.Value)) continue;
                    // A placed room that is not enclosed still counts as used: it has a location.
                    bool placed = s.Location != null;
                    var number = s.get_Parameter(BuiltInParameter.ROOM_NUMBER)?.AsString() ?? "";
                    var name = s.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? s.Name;
                    Add(s, kind.Value, "", (number + " - " + name).Trim(' ', '-'), placed, placed ? (s.Level?.Name ?? "") : Tr("not placed"));
                }
            }
            return list;
        }

        private void PurgeViews(HashSet<PurgeKind> want, Action<Element, PurgeKind, string, string, bool, string, bool> add)
        {
            var onSheet = new Dictionary<long, string>();
            foreach (Viewport vp in new FilteredElementCollector(_doc).OfClass(typeof(Viewport)))
                if (_doc.GetElement(vp.SheetId) is ViewSheet s) onSheet[vp.ViewId.Value()] = s.SheetNumber;
            foreach (ScheduleSheetInstance si in new FilteredElementCollector(_doc).OfClass(typeof(ScheduleSheetInstance)))
                if (!si.IsTitleblockRevisionSchedule && _doc.GetElement(si.OwnerViewId) is ViewSheet s) onSheet[si.ScheduleId.Value()] = s.SheetNumber;

            var templateUse = new Dictionary<long, int>();
            var filterUse = new Dictionary<long, int>();
            bool filters = want.Contains(PurgeKind.Filters);
            var active = _doc.ActiveView?.Id.Value() ?? -1;
            var views = new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>().ToList();
            foreach (var v in views)
            {
                if (v.ViewTemplateId != ElementId.InvalidElementId) Bump(templateUse, v.ViewTemplateId.Value());
                if (filters && v.AreGraphicsOverridesAllowed())
                {
                    try { foreach (var f in v.GetFilters()) Bump(filterUse, f.Value()); }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                }
            }

            foreach (var v in views)
            {
                if (v.ViewType == ViewType.ProjectBrowser || v.ViewType == ViewType.SystemBrowser || v.ViewType == ViewType.Internal || v.ViewType == ViewType.Undefined) continue;
                long id = v.Id.Value();
                if (v.IsTemplate)
                {
                    if (!want.Contains(PurgeKind.ViewTemplates)) continue;
                    int n = templateUse.TryGetValue(id, out var c) ? c : 0;
                    add(v, PurgeKind.ViewTemplates, "", v.Name, n > 0, n > 0 ? Tr("{0} views", n) : "", false);
                    continue;
                }
                if (v is ViewSheet sheet)
                {
                    if (!want.Contains(PurgeKind.Sheets)) continue;
                    int n = sheet.GetAllPlacedViews().Count;
                    add(v, PurgeKind.Sheets, "", sheet.SheetNumber + " - " + sheet.Name, n > 0, n > 0 ? Tr("{0} views", n) : Tr("empty"), id == active);
                    continue;
                }
                if (v is ViewSchedule vs)
                {
                    if (!want.Contains(PurgeKind.Schedules) || vs.IsTitleblockRevisionSchedule || Compat.IsInternalSchedule(vs)) continue;
                    bool used = onSheet.TryGetValue(id, out var sn);
                    add(v, PurgeKind.Schedules, "", v.Name, used, used ? Tr("on {0}", sn) : "", id == active);
                    continue;
                }
                var kind = v.ViewType == ViewType.Legend ? PurgeKind.Legends : PurgeKind.Views;
                if (!want.Contains(kind)) continue;
                bool placed = onSheet.TryGetValue(id, out var number);
                add(v, kind, kind == PurgeKind.Views ? Spaced(v.ViewType.ToString()) : "", v.Name, placed, placed ? Tr("on {0}", number) : id == active ? Tr("active view") : "", id == active);
            }

            if (filters)
                foreach (var f in new FilteredElementCollector(_doc).OfClass(typeof(FilterElement)))
                {
                    int n = filterUse.TryGetValue(f.Id.Value(), out var c) ? c : 0;
                    add(f, PurgeKind.Filters, f is SelectionFilterElement ? "Selection" : "Rule", f.Name, n > 0, n > 0 ? Tr("{0} views", n) : "", false);
                }
        }

        private void PurgeStyles(Action<Element, PurgeKind, string, string, bool, string, bool> add)
        {
            var unused = Compat.UnusedElements(_doc);
            var placed = new Dictionary<long, int>();
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(TextNote))) Bump(placed, e.GetTypeId().Value());
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(Dimension))) Bump(placed, e.GetTypeId().Value());
            bool Used(Element e, bool countable)
            {
                if (unused != null) return !unused.Contains(e.Id.Value());
                // Before Revit 2024 there is no unused list: types count their instances, patterns and materials
                // are taken as used so they only show with "Show unused only" off.
                return !countable || placed.ContainsKey(e.Id.Value());
            }
            string Note(Element e) => placed.TryGetValue(e.Id.Value(), out var n) ? Tr("{0} placed", n) : "";
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(TextNoteType))) add(e, PurgeKind.OtherStyles, "Text Types", e.Name, Used(e, true), Note(e), false);
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(DimensionType)))
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                add(e, PurgeKind.OtherStyles, "Dimension Types", e.Name, Used(e, true), Note(e), false);
            }
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(LinePatternElement))) add(e, PurgeKind.OtherStyles, "Line Patterns", e.Name, Used(e, false), "", false);
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(FillPatternElement))) add(e, PurgeKind.OtherStyles, "Fill Patterns", e.Name, Used(e, false), "", false);
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(Material))) add(e, PurgeKind.OtherStyles, "Materials", e.Name, Used(e, false), "", false);
        }

        public WriteResult PurgeElements(IReadOnlyList<long> ids, bool deepClean, bool quiet, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var elements = ids.Select(i => _doc.GetElement(Compat.Id(i))).Where(e => e != null).ToList();
            var families = deepClean ? elements.OfType<Family>().ToList() : new List<Family>();
            // Sheets first (their viewports go with them), then views, then the rest, families last.
            int Rank(Element e) => e is ViewSheet ? 0 : e is View v && !v.IsTemplate ? 1 : e is View || e is FilterElement ? 2 : e is Family ? 4 : 3;
            var order = elements.Where(e => !(deepClean && e is Family)).OrderBy(Rank).ToList();
            if (order.Count > 0)
            {
                var t = new Transaction(_doc, "CamelRoots model purge");
                if (quiet)
                {
                    var o = t.GetFailureHandlingOptions();
                    o.SetFailuresPreprocessor(new QuietWarnings());
                    t.SetFailureHandlingOptions(o);
                }
                t.Start();
                for (int i = 0; i < order.Count; i++)
                {
                    var e = order[i];
                    progress?.Invoke(0.9 * i / order.Count);
                    if (!e.IsValidObject) { r.Written++; continue; } // went with an element deleted before it
                    try { _doc.Delete(e.Id); r.Written++; }
                    catch (Exception ex) { r.Failures.Add(e.Name + ": " + ex.Message); }
                }
                Finish(t, r);
            }
            for (int i = 0; i < families.Count; i++)
            {
                progress?.Invoke(0.9 + 0.1 * i / Math.Max(1, families.Count));
                try { if (DeepClean(families[i])) r.Written++; }
                catch (Exception ex) { r.Failures.Add(families[i].Name + ": " + ex.Message); }
            }
            return r;
        }

        /// <summary>Open a family, delete what nothing in it uses, load it back over itself.</summary>
        private bool DeepClean(Family family)
        {
            if (!family.IsEditable) return false;
            var fam = _doc.EditFamily(family);
            try
            {
                int removed = 0;
                using (var t = new Transaction(fam, "CamelRoots deep clean"))
                {
                    t.Start();
                    var unused = Compat.UnusedElements(fam);
                    var placed = new HashSet<long>(new FilteredElementCollector(fam).OfClass(typeof(FamilyInstance)).Select(e => e.GetTypeId().Value()));
                    // Nested families with no placed type are unused in every Revit version.
                    foreach (Family nested in new FilteredElementCollector(fam).OfClass(typeof(Family)).Cast<Family>().ToList())
                    {
                        if (nested.GetFamilySymbolIds().Any(s => placed.Contains(s.Value()))) continue;
                        try { fam.Delete(nested.Id); removed++; } catch (Exception) { }
                    }
                    if (unused != null)
                        foreach (var id in unused)
                        {
                            var e = fam.GetElement(Compat.Id(id));
                            if (e == null || !e.IsValidObject) continue;
                            try { fam.Delete(e.Id); removed++; } catch (Exception) { }
                        }
                    if (removed > 0) t.Commit(); else t.RollBack();
                }
                if (removed == 0) return false;
                fam.LoadFamily(_doc, new OverwriteFamilies());
                return true;
            }
            finally { fam.Close(false); }
        }

        private sealed class OverwriteFamilies : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues) { overwriteParameterValues = false; return true; }
            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family; overwriteParameterValues = false; return true;
            }
        }

        // ── Revision Cleanup ──

        public List<RevisionCloudItem> RevisionClouds()
        {
            var sheetOf = new Dictionary<long, ViewSheet>();
            foreach (Viewport vp in new FilteredElementCollector(_doc).OfClass(typeof(Viewport)))
                if (_doc.GetElement(vp.SheetId) is ViewSheet s) sheetOf[vp.ViewId.Value()] = s;
            var revText = new Dictionary<long, string>();
            var list = new List<RevisionCloudItem>();
            foreach (RevisionCloud c in new FilteredElementCollector(_doc).OfClass(typeof(RevisionCloud)))
            {
                var rid = c.RevisionId.Value();
                if (!revText.TryGetValue(rid, out var text))
                {
                    text = _doc.GetElement(c.RevisionId) is Revision rev ? "Seq. " + rev.SequenceNumber + " - " + rev.Description : "";
                    revText[rid] = text;
                }
                var owner = _doc.GetElement(c.OwnerViewId) as View;
                var sheet = owner as ViewSheet ?? (owner != null && sheetOf.TryGetValue(owner.Id.Value(), out var s) ? s : null);
                list.Add(new RevisionCloudItem
                {
                    Id = c.Id.Value(),
                    Revision = rid,
                    RevisionText = text,
                    Owner = owner is ViewSheet os ? os.SheetNumber + " - " + os.Name : owner?.Name ?? "",
                    Sheet = sheet != null ? sheet.SheetNumber + " - " + sheet.Name : "",
                    Comments = c.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? "",
                    Mark = c.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "",
                });
            }
            return list.OrderBy(c => c.RevisionText, Core.Text.NaturalComparer.Instance).ThenBy(c => c.Sheet, Core.Text.NaturalComparer.Instance).ToList();
        }

        public WriteResult RemoveClouds(IReadOnlyList<long> ids, bool keepOnSheets)
        {
            var r = new WriteResult();
            var sheetOf = new Dictionary<long, ViewSheet>();
            foreach (Viewport vp in new FilteredElementCollector(_doc).OfClass(typeof(Viewport)))
                if (_doc.GetElement(vp.SheetId) is ViewSheet s) sheetOf[vp.ViewId.Value()] = s;
            // Which sheet shows which revision through the clouds about to go.
            var keep = new List<(ViewSheet Sheet, ElementId Revision)>();
            var clouds = ids.Select(i => _doc.GetElement(Compat.Id(i)) as RevisionCloud).Where(c => c != null).Select(c => c!).ToList();
            if (keepOnSheets)
                foreach (var c in clouds)
                {
                    var owner = _doc.GetElement(c.OwnerViewId) as View;
                    var sheet = owner as ViewSheet ?? (owner != null && sheetOf.TryGetValue(owner.Id.Value(), out var s) ? s : null);
                    if (sheet != null) keep.Add((sheet, c.RevisionId));
                }
            var t = Quiet("CamelRoots remove revision clouds");
            foreach (var c in clouds)
            {
                try { _doc.Delete(c.Id); r.Written++; }
                catch (Exception ex) { r.Failures.Add(ex.Message); }
            }
            if (keep.Count > 0 && r.Written > 0)
            {
                _doc.Regenerate();
                foreach (var g in keep.GroupBy(k => k.Sheet.Id.Value()))
                {
                    var sheet = g.First().Sheet;
                    var shown = new HashSet<long>(sheet.GetAllRevisionIds().Select(i => i.Value()));
                    var extra = sheet.GetAdditionalRevisionIds().ToList();
                    bool changed = false;
                    foreach (var rev in g.Select(k => k.Revision).Distinct())
                        if (!shown.Contains(rev.Value())) { extra.Add(rev); changed = true; }
                    if (changed)
                    {
                        try { sheet.SetAdditionalRevisionIds(extra); }
                        catch (Exception ex) { r.Failures.Add(sheet.SheetNumber + ": " + ex.Message); }
                    }
                }
            }
            Finish(t, r);
            return r;
        }

        // ── helpers ──

        private static void Bump(Dictionary<long, int> d, long key) => d[key] = d.TryGetValue(key, out var n) ? n + 1 : 1;

        private static string Tr(string format, params object[] args) => CamelRoots.UI.Tr.F(format, args);
        private static string Tr(string text) => CamelRoots.UI.Tr.T(text);

        private static string Spaced(string s) => Regex.Replace(s.Replace("ThreeD", "3D"), "(?<=[a-z0-9])(?=[A-Z])", " ");

        private string ImportName(ImportInstance ii)
        {
            var t = _doc.GetElement(ii.GetTypeId());
            return t?.Name ?? ii.Name;
        }
    }
}
