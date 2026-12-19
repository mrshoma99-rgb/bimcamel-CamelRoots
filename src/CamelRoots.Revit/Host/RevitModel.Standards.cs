using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Project Standards on Revit: copy families, types, templates and more between open projects.</summary>
    internal sealed partial class RevitModel
    {
        private Dictionary<string, Document> Projects()
        {
            var map = new Dictionary<string, Document>(StringComparer.Ordinal);
            foreach (Document d in _doc.Application.Documents)
            {
                if (d.IsFamilyDocument || d.IsLinked) continue;
                string key = d.Title;
                int n = 2;
                while (map.ContainsKey(key)) key = d.Title + " (" + n++ + ")";
                map[key] = d;
            }
            return map;
        }

        public List<OpenProject> OpenProjects() =>
            Projects().Select(kv => new OpenProject { Key = kv.Key, Title = kv.Value.Title, IsActive = kv.Value.Equals(_doc) }).ToList();

        private const string FamiliesGroup = "Families";

        /// <summary>The group an element is listed under, or null when it can't be transferred.</summary>
        private static string? GroupOf(Element e)
        {
            switch (e)
            {
                case Family f: return f.IsInPlace || f.FamilyCategory == null ? null : FamiliesGroup + ": " + f.FamilyCategory.Name;
                case View v when v.IsTemplate: return "View Templates";
                case ViewSheet s: return s.IsPlaceholder ? null : "Sheets";
                case ViewSchedule sc: return sc.IsTitleblockRevisionSchedule || sc.IsInternalKeynoteSchedule ? null : "Schedules";
                case ViewDrafting _: return "Drafting Views";
                case View lv when lv.ViewType == ViewType.Legend: return "Legends";
                case ParameterFilterElement _: return "Filters";
                case Material _: return "Materials";
                case FillPatternElement _: return "Fill Patterns";
                case LinePatternElement _: return "Line Patterns";
                case TextNoteType _: return "Text Types";
                case DimensionType d: return string.IsNullOrEmpty(d.Name) ? null : "Dimension Types";
                case ElementType t when !(t is FamilySymbol) && t.Category != null && t.Category.CategoryType == CategoryType.Model && !string.IsNullOrEmpty(t.FamilyName):
                    return "System Types: " + t.Category.Name;
            }
            if (e.Category != null && e.Category.Id.Value() == (long)BuiltInCategory.OST_VolumeOfInterest) return "Scope Boxes";
            return null;
        }

        private static IEnumerable<Element> Transferable(Document d)
        {
            var seen = new HashSet<long>();
            IEnumerable<Element> Of(Type t) => new FilteredElementCollector(d).OfClass(t).ToElements();
            var sources = new[] { typeof(Family), typeof(View), typeof(ParameterFilterElement), typeof(Material), typeof(FillPatternElement), typeof(LinePatternElement), typeof(TextNoteType), typeof(DimensionType) }
                .SelectMany(Of)
                .Concat(new FilteredElementCollector(d).WhereElementIsElementType().ToElements())
                .Concat(new FilteredElementCollector(d).OfCategory(BuiltInCategory.OST_VolumeOfInterest).WhereElementIsNotElementType().ToElements());
            foreach (var e in sources)
                if (seen.Add(e.Id.Value()) && GroupOf(e) != null) yield return e;
        }

        private static string NameOf(Element e) => e is ViewSheet s ? s.SheetNumber + " - " + s.Name : e.Name;

        public List<StandardItem> StandardItems(string project)
        {
            if (!Projects().TryGetValue(project, out var d)) return new List<StandardItem>();
            return Transferable(d).Select(e => new StandardItem { Id = e.Id.Value(), Group = GroupOf(e)!, Name = NameOf(e), CanRename = !(e is ViewSheet) || true })
                .OrderBy(i => i.Group, StringComparer.CurrentCultureIgnoreCase).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public WriteResult RenameStandards(string project, IReadOnlyList<KeyValuePair<long, string>> renames)
        {
            var r = new WriteResult();
            if (!Projects().TryGetValue(project, out var d)) { r.Failures.Add("The project is no longer open."); return r; }
            using (var t = new Transaction(d, "CamelRoots rename standards"))
            {
                t.Start();
                foreach (var kv in renames)
                {
                    var e = d.GetElement(Compat.Id(kv.Key));
                    if (e == null) continue;
                    try
                    {
                        if (e is ViewSheet s)
                        {
                            // Sheets are listed as "number - name"; only the name part is edited.
                            int dash = kv.Value.IndexOf(" - ", StringComparison.Ordinal);
                            s.Name = dash >= 0 ? kv.Value.Substring(dash + 3) : kv.Value;
                        }
                        else e.Name = kv.Value;
                        r.Written++;
                    }
                    catch (Exception ex) { r.Failures.Add(NameOf(e) + ": " + ex.Message); }
                }
                if (r.Written > 0) t.Commit(); else t.RollBack();
            }
            return r;
        }

        private static Dictionary<string, Element> Index(Document d) =>
            Transferable(d).GroupBy(e => GroupOf(e) + "\u0001" + NameOf(e)).ToDictionary(g => g.Key, g => g.First());

        public Dictionary<string, List<long>> Clashes(string source, IReadOnlyList<long> items, IReadOnlyList<string> targets)
        {
            var map = new Dictionary<string, List<long>>();
            var projects = Projects();
            if (!projects.TryGetValue(source, out var src)) return map;
            foreach (var target in targets)
            {
                if (!projects.TryGetValue(target, out var dst)) continue;
                var there = Index(dst);
                var list = new List<long>();
                foreach (var id in items)
                {
                    var e = src.GetElement(Compat.Id(id));
                    if (e != null && there.ContainsKey(GroupOf(e) + "\u0001" + NameOf(e))) list.Add(id);
                }
                if (list.Count > 0) map[target] = list;
            }
            return map;
        }

        private sealed class KeepDestination : IDuplicateTypeNamesHandler
        {
            public DuplicateTypeAction OnDuplicateTypeNamesFound(DuplicateTypeNamesHandlerArgs args) => DuplicateTypeAction.UseDestinationTypes;
        }

        public WriteResult Transfer(string source, IReadOnlyList<long> items, IReadOnlyList<string> targets, Func<string, long, ClashChoice> onClash, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var projects = Projects();
            if (!projects.TryGetValue(source, out var src)) { r.Failures.Add("The source project is no longer open."); return r; }
            int step = 0, steps = Math.Max(1, targets.Count);
            foreach (var target in targets)
            {
                progress?.Invoke((double)step++ / steps);
                if (!projects.TryGetValue(target, out var dst) || dst.Equals(src)) continue;
                var there = Index(dst);
                var families = new List<Family>();
                var copy = new List<ElementId>();
                var replace = new List<ElementId>();
                foreach (var id in items)
                {
                    var e = src.GetElement(Compat.Id(id));
                    if (e == null) continue;
                    bool clash = there.TryGetValue(GroupOf(e) + "\u0001" + NameOf(e), out var existing);
                    if (clash && onClash(target, id) == ClashChoice.Skip) { r.Notes.Add(target + ": kept its own " + NameOf(e) + "."); continue; }
                    if (e is Family f) { families.Add(f); continue; }
                    if (clash) replace.Add(existing!.Id);
                    copy.Add(e.Id);
                }

                // Families load through their family document, which runs its own transaction in the target.
                foreach (var f in families)
                {
                    Document? fd = null;
                    try
                    {
                        fd = src.EditFamily(f);
                        fd.LoadFamily(dst, new Overwrite());
                        r.Written++;
                    }
                    catch (Exception ex) { r.Failures.Add(target + ": " + f.Name + ": " + ex.Message); }
                    finally { try { fd?.Close(false); } catch (Exception) { } }
                }

                if (copy.Count == 0) continue;
                using (var t = new Transaction(dst, "CamelRoots project standards"))
                {
                    var o = t.GetFailureHandlingOptions();
                    o.SetFailuresPreprocessor(new QuietWarnings());
                    t.SetFailureHandlingOptions(o);
                    t.Start();
                    try
                    {
                        // Overwrite: the target's own element goes first, so the copy keeps the name.
                        foreach (var id in replace)
                            try { dst.Delete(id); } catch (Exception ex) { r.Failures.Add(target + ": could not replace " + dst.GetElement(id)?.Name + ": " + ex.Message); }
                        var options = new CopyPasteOptions();
                        options.SetDuplicateTypeNamesHandler(new KeepDestination());
                        var views = copy.Where(id => src.GetElement(id) is View v && !v.IsTemplate).ToList();
                        var rest = copy.Except(views).ToList();
                        if (rest.Count > 0) r.Written += ElementTransformUtils.CopyElements(src, rest, dst, Transform.Identity, options).Count;
                        // Views, sheets and schedules copy one at a time with what they show.
                        foreach (var v in views)
                            try { r.Written += ElementTransformUtils.CopyElements(src, new List<ElementId> { v }, dst, Transform.Identity, options).Count > 0 ? 1 : 0; }
                            catch (Exception ex) { r.Failures.Add(target + ": " + src.GetElement(v)?.Name + ": " + ex.Message); }
                        t.Commit();
                    }
                    catch (Exception ex) { if (t.HasStarted() && !t.HasEnded()) t.RollBack(); r.Failures.Add(target + ": " + ex.Message); }
                }
            }
            progress?.Invoke(1);
            return r;
        }
    }
}
