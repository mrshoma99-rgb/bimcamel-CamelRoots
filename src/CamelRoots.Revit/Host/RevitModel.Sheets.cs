using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── Sheet Maker: revisions ──

        public List<RevisionItem> Revisions()
        {
            var result = new List<RevisionItem>();
            foreach (var id in Revision.GetAllRevisionIds(_doc))
            {
                if (!(_doc.GetElement(id) is Revision r)) continue;
                result.Add(new RevisionItem
                {
                    Id = id.Value(),
                    Sequence = r.SequenceNumber,
                    Number = r.RevisionNumber ?? "",
                    Date = r.RevisionDate ?? "",
                    Description = r.Description ?? "",
                    Issued = r.Issued,
                });
            }
            return result; // GetAllRevisionIds is already in sequence order
        }

        public List<SheetRevisions> SheetRevisions()
        {
            var result = new List<SheetRevisions>();
            foreach (ViewSheet s in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)))
            {
                if (s.IsTemplate) continue;
                var extra = s.GetAdditionalRevisionIds().Select(i => i.Value()).ToList();
                var all = s.GetAllRevisionIds().Select(i => i.Value());
                var item = new SheetRevisions
                {
                    Id = s.Id.Value(),
                    Number = s.SheetNumber,
                    Name = s.Name,
                    IsPlaceholder = s.IsPlaceholder,
                    Additional = extra,
                };
                var set = new HashSet<long>(extra);
                item.FromClouds.AddRange(all.Where(r => !set.Contains(r)));
                result.Add(item);
            }
            return result;
        }

        public WriteResult SetSheetRevisions(IReadOnlyDictionary<long, List<long>> additional)
        {
            var r = new WriteResult();
            if (_isLink) { r.Failures.Add("A linked model is read only."); return r; }
            var t = Quiet("CamelRoots revisions on sheets");
            {
                foreach (var kv in additional)
                {
                    if (!(_doc.GetElement(Compat.Id(kv.Key)) is ViewSheet sheet)) { r.Failures.Add("Sheet " + kv.Key.ToString(CultureInfo.InvariantCulture) + " no longer exists."); continue; }
                    try
                    {
                        sheet.SetAdditionalRevisionIds(kv.Value.Select(Compat.Id).ToList());
                        r.Written++;
                    }
                    catch (Exception ex) when (ex is Autodesk.Revit.Exceptions.ArgumentException || ex is Autodesk.Revit.Exceptions.InvalidOperationException)
                    {
                        r.Failures.Add(sheet.SheetNumber + ": " + ex.Message);
                    }
                }
                Finish(t, r);
            }
            return r;
        }

        // ── Batch Export: print sets ──

        public List<KeyValuePair<string, List<long>>> PrintSets()
        {
            var result = new List<KeyValuePair<string, List<long>>>();
            foreach (ViewSheetSet set in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheetSet)))
            {
                var ids = new List<long>();
                foreach (View v in set.Views) ids.Add(v.Id.Value());
                result.Add(new KeyValuePair<string, List<long>>(set.Name, ids));
            }
            result.Sort((a, b) => Core.Text.NaturalComparer.Instance.Compare(a.Key, b.Key));
            return result;
        }
    }
}
