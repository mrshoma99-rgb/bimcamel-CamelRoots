using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Views;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── View Manager: views and templates ──

        private static readonly HashSet<string> ViewBuiltIns = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "View Name", "View Template", "Family", "Type", "Family and Type" };

        private IEnumerable<View> ManagedViews() =>
            new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>().Where(v => Listable(v) && !(v is ViewSheet));

        public long ActiveView => _uidoc.ActiveView?.Id.Value() ?? -1;

        public List<string> ViewParameters()
        {
            var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var v in ManagedViews().Where(v => !v.IsTemplate).GroupBy(v => v.ViewType).Select(g => g.First()))
                foreach (Parameter p in v.Parameters)
                {
                    if (p.Definition == null || p.StorageType == StorageType.None) continue;
                    if (!ViewBuiltIns.Contains(p.Definition.Name)) names.Add(p.Definition.Name);
                }
            return names.ToList();
        }

        public List<ViewRecord> ViewRecords(IReadOnlyCollection<string> parameters)
        {
            var all = ManagedViews().ToList();
            var onSheet = new Dictionary<long, string>();
            foreach (ViewSheet s in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)))
                foreach (var id in s.GetAllPlacedViews()) onSheet[id.Value()] = s.SheetNumber;
            var uses = new Dictionary<long, int>();
            foreach (var v in all)
            {
                var t = v.ViewTemplateId;
                if (t != null && t != ElementId.InvalidElementId) uses[t.Value()] = (uses.TryGetValue(t.Value(), out var n) ? n : 0) + 1;
            }
            var result = new List<ViewRecord>();
            foreach (var v in all)
            {
                var rec = new ViewRecord
                {
                    Id = v.Id.Value(),
                    Name = v.Name,
                    Kind = KindOf(v),
                    IsTemplate = v.IsTemplate,
                    Discipline = Discipline(v),
                    Sheet = onSheet.TryGetValue(v.Id.Value(), out var sh) ? sh : "",
                    Associated = uses.TryGetValue(v.Id.Value(), out var u) ? u : 0,
                };
                var tid = v.ViewTemplateId;
                if (!v.IsTemplate && tid != null && tid != ElementId.InvalidElementId) rec.Template = _doc.GetElement(tid)?.Name ?? "";
                foreach (var name in parameters)
                {
                    var p = v.LookupParameter(name);
                    rec.Values[name] = p == null ? "" : p.StorageType == StorageType.ElementId ? (p.AsValueString() ?? "") : ModelData.Text(p);
                }
                result.Add(rec);
            }
            return result;
        }

        private static string Discipline(View v)
        {
            try { return v.HasViewDiscipline() ? v.Discipline.ToString() : ""; }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { return ""; }
        }

        public WriteResult ApplyViews(IReadOnlyList<ViewChange> changes, Action<double>? progress = null)
        {
            var r = new WriteResult();
            if (_isLink) { r.Failures.Add("A linked model is read only."); return r; }
            var t = Quiet("CamelRoots views");
            int done = 0;
            var deletes = changes.Where(c => c.Kind == ViewChangeKind.Delete).Select(c => Compat.Id(c.View.Id)).ToList();
            if (deletes.Count > 0)
            {
                foreach (var id in deletes)
                    try { _doc.Delete(id); r.Written++; }
                    catch (Exception ex) { r.Failures.Add((_doc.GetElement(id)?.Name ?? "?") + ": " + ex.Message); }
            }
            foreach (var c in changes.Where(c => c.Kind == ViewChangeKind.Update))
            {
                if (progress != null && (++done & 15) == 0) progress((double)done / changes.Count);
                if (!(_doc.GetElement(Compat.Id(c.View.Id)) is View v)) { r.Failures.Add(c.View.Name + ": the view no longer exists."); continue; }
                bool ok = true;
                foreach (var col in c.Columns)
                {
                    try
                    {
                        if (col == StagedView.NameKey) { v.Name = c.View.Name.Trim(); continue; }
                        var p = v.LookupParameter(col);
                        if (p == null || p.IsReadOnly) { r.Failures.Add(v.Name + ": " + col + " is read-only or missing."); ok = false; continue; }
                        if (!ModelData.Set(p, c.View.Values[col], out var why)) { r.Failures.Add(v.Name + ": " + col + ": " + why); ok = false; }
                    }
                    catch (Exception ex) { r.Failures.Add(v.Name + ": " + col + ": " + ex.Message); ok = false; }
                }
                if (ok) r.Written++;
            }
            foreach (var c in changes.Where(c => c.Kind == ViewChangeKind.Duplicate))
            {
                if (!(_doc.GetElement(Compat.Id(c.View.Source)) is View v)) { r.Failures.Add(c.View.Name + ": its source view no longer exists."); continue; }
                var option = c.View.Mode == ViewDuplicate.AsDependent ? ViewDuplicateOption.AsDependent : c.View.Mode == ViewDuplicate.WithDetailing ? ViewDuplicateOption.WithDetailing : ViewDuplicateOption.Duplicate;
                try
                {
                    if (!v.CanViewBeDuplicated(option)) { r.Failures.Add(v.Name + ": can't be duplicated that way."); continue; }
                    var copy = (View)_doc.GetElement(v.Duplicate(option));
                    try { copy.Name = c.View.Name.Trim(); } catch (Exception ex) { r.Failures.Add(c.View.Name + ": made as '" + copy.Name + "' (" + ex.Message + ")"); }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        // ── View Manager: template transfer ──

        private static readonly Dictionary<BuiltInParameter, string> OverrideParams = new Dictionary<BuiltInParameter, string>
        {
            [BuiltInParameter.VIS_GRAPHICS_MODEL] = "Model categories",
            [BuiltInParameter.VIS_GRAPHICS_ANNOTATION] = "Annotation categories",
            [BuiltInParameter.VIS_GRAPHICS_ANALYTICAL_MODEL] = "Analytical model categories",
            [BuiltInParameter.VIS_GRAPHICS_IMPORT] = "Imported categories",
            [BuiltInParameter.VIS_GRAPHICS_FILTERS] = "Filters",
            [BuiltInParameter.VIS_GRAPHICS_RVT_LINKS] = "Revit links",
        };

        private static BuiltInParameter? BuiltIn(ElementId id)
        {
            var n = id.Value();
            return n < 0 && Enum.IsDefined(typeof(BuiltInParameter), (int)n) ? (BuiltInParameter)(int)n : (BuiltInParameter?)null;
        }

        public List<TemplateProperty> TemplateProperties(long template)
        {
            var list = new List<TemplateProperty>();
            if (!(_doc.GetElement(Compat.Id(template)) is View t) || !t.IsTemplate) return list;
            var notControlled = new HashSet<long>(t.GetNonControlledTemplateParameterIds().Select(i => i.Value()));
            foreach (var id in t.GetTemplateParameterIds())
            {
                var p = t.Parameters.Cast<Parameter>().FirstOrDefault(x => x.Id == id);
                var bip = BuiltIn(id);
                var name = p?.Definition?.Name ?? (bip.HasValue && OverrideParams.TryGetValue(bip.Value, out var on) ? on : LabelUtils.GetLabelFor(bip ?? BuiltInParameter.INVALID));
                var item = new TemplateProperty { Id = id.Value(), Name = name, Included = !notControlled.Contains(id.Value()) };
                if (bip.HasValue && OverrideParams.TryGetValue(bip.Value, out var what))
                {
                    item.Overrides = what;
                    item.Value = bip.Value == BuiltInParameter.VIS_GRAPHICS_FILTERS ? Tr(t.GetFilters().Count, "filters") : "";
                }
                else if (p != null) item.Value = p.StorageType == StorageType.ElementId ? (p.AsValueString() ?? "") : ModelData.Text(p);
                list.Add(item);
            }
            return list.OrderBy(x => x.Overrides.Length > 0 ? 1 : 0).ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static string Tr(int n, string what) => n.ToString(CultureInfo.CurrentCulture) + " " + what;

        public WriteResult TransferTemplate(long origin, IReadOnlyList<long> properties, IReadOnlyList<long> destinations, FilterMerge merge)
        {
            var r = new WriteResult();
            if (!(_doc.GetElement(Compat.Id(origin)) is View src) || !src.IsTemplate) { r.Failures.Add("The origin template no longer exists."); return r; }
            var t = Quiet("CamelRoots template transfer");
            var ids = properties.Select(Compat.Id).ToList();
            foreach (var did in destinations)
            {
                if (did == origin || !(_doc.GetElement(Compat.Id(did)) is View dst) || !dst.IsTemplate) continue;
                try
                {
                    // The destination controls what is copied onto it.
                    var nc = dst.GetNonControlledTemplateParameterIds().Where(i => !ids.Contains(i)).ToList();
                    dst.SetNonControlledTemplateParameterIds(nc);
                    foreach (var id in ids)
                    {
                        var bip = BuiltIn(id);
                        try
                        {
                            if (bip == BuiltInParameter.VIS_GRAPHICS_FILTERS) CopyFilters(src, dst, merge);
                            else if (bip == BuiltInParameter.VIS_GRAPHICS_MODEL || bip == BuiltInParameter.VIS_GRAPHICS_ANNOTATION || bip == BuiltInParameter.VIS_GRAPHICS_ANALYTICAL_MODEL || bip == BuiltInParameter.VIS_GRAPHICS_IMPORT)
                                CopyCategories(src, dst, bip.Value);
                            else if (bip == BuiltInParameter.VIS_GRAPHICS_RVT_LINKS) { /* link overrides have no public setter; the property is included only */ }
                            else CopyParameter(src, dst, id);
                        }
                        catch (Exception ex) { r.Failures.Add(dst.Name + ": " + ex.Message); }
                    }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(dst.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        private static void CopyParameter(View src, View dst, ElementId id)
        {
            var a = src.Parameters.Cast<Parameter>().FirstOrDefault(p => p.Id == id);
            var b = dst.Parameters.Cast<Parameter>().FirstOrDefault(p => p.Id == id);
            if (a == null || b == null || b.IsReadOnly) return;
            switch (a.StorageType)
            {
                case StorageType.Double: b.Set(a.AsDouble()); break;
                case StorageType.Integer: b.Set(a.AsInteger()); break;
                case StorageType.String: b.Set(a.AsString() ?? ""); break;
                case StorageType.ElementId: b.Set(a.AsElementId()); break;
            }
        }

        private void CopyCategories(View src, View dst, BuiltInParameter which)
        {
            CategoryType type = which == BuiltInParameter.VIS_GRAPHICS_ANNOTATION ? CategoryType.Annotation
                : which == BuiltInParameter.VIS_GRAPHICS_ANALYTICAL_MODEL ? CategoryType.AnalyticalModel : CategoryType.Model;
            bool imports = which == BuiltInParameter.VIS_GRAPHICS_IMPORT;
            foreach (Category c in _doc.Settings.Categories)
            {
                bool isImport = c.Id.Value() > 0 || c.Name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase);
                if (imports ? !isImport : (c.CategoryType != type || isImport)) continue;
                Copy(c);
                foreach (Category sub in c.SubCategories) Copy(sub);
            }
            void Copy(Category c)
            {
                if (!dst.CanCategoryBeHidden(c.Id)) return;
                try
                {
                    dst.SetCategoryHidden(c.Id, src.GetCategoryHidden(c.Id));
                    dst.SetCategoryOverrides(c.Id, src.GetCategoryOverrides(c.Id));
                }
                catch (Autodesk.Revit.Exceptions.ArgumentException) { /* categories a view type can't show */ }
            }
        }

        private static void CopyFilters(View src, View dst, FilterMerge merge)
        {
            var mine = new HashSet<ElementId>(src.GetFilters());
            if (merge == FilterMerge.ReplaceAll)
                foreach (var f in dst.GetFilters().Where(f => !mine.Contains(f)).ToList()) dst.RemoveFilter(f);
            foreach (var f in src.GetFilters())
            {
                bool has = dst.IsFilterApplied(f);
                if (has && merge == FilterMerge.AddOnlyNew) continue;
                if (!has) dst.AddFilter(f);
                dst.SetFilterOverrides(f, src.GetFilterOverrides(f));
                dst.SetFilterVisibility(f, src.GetFilterVisibility(f));
            }
        }

        // ── View Manager: view range ──

        public Dictionary<long, double> LevelElevations() =>
            new FilteredElementCollector(_doc).OfClass(typeof(Level)).Cast<Level>().ToDictionary(l => l.Id.Value(), l => l.Elevation * MmPerFoot);

        public List<ViewRangeRecord> ViewRanges()
        {
            var list = new List<ViewRangeRecord>();
            foreach (ViewPlan v in new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)))
            {
                if (v.IsTemplate) continue;
                PlanViewRange range;
                try { range = v.GetViewRange(); } catch (Exception) { continue; }
                var tid = v.ViewTemplateId;
                bool fromTemplate = false;
                if (tid != null && tid != ElementId.InvalidElementId && _doc.GetElement(tid) is View tpl)
                    fromTemplate = !tpl.GetNonControlledTemplateParameterIds().Any(i => i.Value() == (long)BuiltInParameter.PLAN_VIEW_RANGE);
                RangePlane Plane(PlanViewPlane p)
                {
                    var lid = range.GetLevelId(p);
                    long level = lid == null || lid == ElementId.InvalidElementId ? Core.Views.ViewRangeRules.Unlimited : lid.Value();
                    if (lid == PlanViewRange.LevelAbove) level = -2;
                    if (lid == PlanViewRange.LevelBelow) level = -3;
                    return new RangePlane(level, range.GetOffset(p) * MmPerFoot);
                }
                list.Add(new ViewRangeRecord
                {
                    Id = v.Id.Value(),
                    Name = v.Name,
                    Kind = KindOf(v),
                    Level = v.GenLevel?.Id.Value() ?? -1,
                    FromTemplate = fromTemplate,
                    Top = Plane(PlanViewPlane.TopClipPlane),
                    Cut = Plane(PlanViewPlane.CutPlane),
                    Bottom = Plane(PlanViewPlane.BottomClipPlane),
                    Depth = Plane(PlanViewPlane.ViewDepthPlane),
                });
            }
            return list.OrderBy(x => x.Kind).ThenBy(x => x.Name, Core.Text.NaturalComparer.Instance).ToList();
        }

        public WriteResult SetViewRanges(IReadOnlyList<ViewRangeRecord> ranges)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots view range");
            foreach (var x in ranges)
            {
                if (!(_doc.GetElement(Compat.Id(x.Id)) is ViewPlan v)) continue;
                try
                {
                    var range = v.GetViewRange();
                    void Set(PlanViewPlane p, RangePlane rp)
                    {
                        ElementId level = rp.Level == -2 ? PlanViewRange.LevelAbove : rp.Level == -3 ? PlanViewRange.LevelBelow
                            : rp.Level == Core.Views.ViewRangeRules.Unlimited ? PlanViewRange.Unlimited : Compat.Id(rp.Level);
                        range.SetLevelId(p, level);
                        range.SetOffset(p, rp.OffsetMm / MmPerFoot);
                    }
                    Set(PlanViewPlane.TopClipPlane, x.Top);
                    Set(PlanViewPlane.CutPlane, x.Cut);
                    Set(PlanViewPlane.BottomClipPlane, x.Bottom);
                    Set(PlanViewPlane.ViewDepthPlane, x.Depth);
                    v.SetViewRange(range);
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        // ── Hide in Views: categories ──

        public List<KeyValuePair<string, long>> CategoriesOf(IReadOnlyList<long> elements)
        {
            var seen = new Dictionary<long, string>();
            foreach (var id in elements)
                if (_doc.GetElement(Compat.Id(id))?.Category is Category c) seen[c.Id.Value()] = c.Name;
            return seen.OrderBy(kv => kv.Value, StringComparer.CurrentCultureIgnoreCase).Select(kv => new KeyValuePair<string, long>(kv.Value, kv.Key)).ToList();
        }

        public WriteResult HideCategoriesInViews(IReadOnlyList<long> categories, IReadOnlyList<long> views, bool hide)
        {
            var r = new WriteResult();
            var t = Quiet(hide ? "CamelRoots hide categories in views" : "CamelRoots show categories in views");
            foreach (var vid in views)
            {
                if (!(_doc.GetElement(Compat.Id(vid)) is View v)) continue;
                var tid = v.ViewTemplateId;
                if (tid != null && tid != ElementId.InvalidElementId) { r.Failures.Add(v.Name + ": a view template controls its categories."); continue; }
                bool any = false;
                foreach (var c in categories.Select(Compat.Id))
                {
                    if (!v.CanCategoryBeHidden(c)) continue;
                    try { v.SetCategoryHidden(c, hide); any = true; }
                    catch (Exception ex) { r.Failures.Add(v.Name + ": " + ex.Message); }
                }
                if (any) r.Written++;
            }
            Finish(t, r);
            return r;
        }
    }
}
