using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Audit;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── Model Audit ──

        private static readonly HashSet<long> UsedByReference = new HashSet<long>
        {
            (long)BuiltInCategory.OST_ProfileFamilies,
            (long)BuiltInCategory.OST_TitleBlocks,
            (long)BuiltInCategory.OST_StairsRailingBaluster,
            (long)BuiltInCategory.OST_RailingSupport,
            (long)BuiltInCategory.OST_RailingTermination,
            (long)BuiltInCategory.OST_CurtainWallPanels,
            (long)BuiltInCategory.OST_DetailComponents,
        };

        public List<TypeUse> FamilyTypeUse()
        {
            // One pass over the placed instances, then one over the types: no per-type collectors.
            var placed = new Dictionary<long, int>();
            foreach (FamilyInstance fi in new FilteredElementCollector(_doc).OfClass(typeof(FamilyInstance)))
            {
                var t = fi.GetTypeId().Value();
                placed[t] = placed.TryGetValue(t, out var n) ? n + 1 : 1;
            }
            var result = new List<TypeUse>();
            foreach (FamilySymbol s in new FilteredElementCollector(_doc).OfClass(typeof(FamilySymbol)))
            {
                var family = s.Family;
                if (family == null) continue;
                var category = s.Category?.Name ?? family.FamilyCategory?.Name ?? "";
                // Tags, title blocks, profiles and railing parts are used by other elements or types,
                // not as placed instances, so "no instances" says nothing about them; leave them out.
                if (s.Category != null && (s.Category.CategoryType != CategoryType.Model || UsedByReference.Contains(s.Category.Id.Value()))) continue;
                if (!family.IsEditable && !family.IsInPlace) continue;
                var id = s.Id.Value();
                result.Add(new TypeUse(family.Id.Value(), family.Name, id, s.Name, category,
                    placed.TryGetValue(id, out var count) ? count : 0, family.IsInPlace));
            }
            return result;
        }

        public List<WarningRecord> Warnings()
        {
            var result = new List<WarningRecord>();
            foreach (var w in _doc.GetWarnings())
            {
                var ids = w.GetFailingElements().Concat(w.GetAdditionalElements()).Select(i => i.Value()).ToList();
                result.Add(new WarningRecord(w.GetDescriptionText(), ids));
            }
            return result;
        }

        public WriteResult DeleteElements(IReadOnlyList<long> ids, string undoName)
        {
            var r = new WriteResult();
            if (_isLink) { r.Failures.Add("A linked model is read only."); return r; }
            var t = Quiet(undoName);
            foreach (var id in ids)
            {
                var e = _doc.GetElement(Compat.Id(id));
                if (e == null) continue;
                var label = e.Name;
                try
                {
                    // One at a time, so a family that can't go doesn't stop the others.
                    if (_doc.Delete(e.Id).Count > 0) r.Written++;
                }
                catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ArgumentException || ex is Autodesk.Revit.Exceptions.InvalidOperationException)
                {
                    r.Failures.Add(label + ": " + ex.Message);
                }
            }
            Finish(t, r);
            return r;
        }
    }
}
