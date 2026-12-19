using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Tables;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Table Import into key schedules.</summary>
    internal sealed partial class RevitModel
    {
        public List<KeyScheduleInfo> KeySchedules()
        {
            var list = new List<KeyScheduleInfo>();
            foreach (var s in new FilteredElementCollector(_doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>())
            {
                if (s.IsTemplate || !s.Definition.IsKeySchedule) continue;
                var info = new KeyScheduleInfo { Id = s.Id.Value(), Name = s.Name, Category = Category.GetCategory(_doc, s.Definition.CategoryId)?.Name ?? "" };
                var def = s.Definition;
                foreach (var fid in def.GetFieldOrder())
                {
                    var f = def.GetField(fid);
                    var name = f.GetName();
                    if (f.ParameterId.Value() == (long)BuiltInParameter.REF_TABLE_ELEM_NAME) info.KeyField = name;
                    info.Fields.Add(name);
                }
                foreach (var e in KeyElements(s)) info.Keys.Add(KeyOf(e));
                list.Add(info);
            }
            return list.OrderBy(k => k.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private List<Element> KeyElements(ViewSchedule s) => new FilteredElementCollector(_doc, s.Id).WhereElementIsNotElementType().ToList();

        private static string KeyOf(Element e) => e.get_Parameter(BuiltInParameter.REF_TABLE_ELEM_NAME)?.AsString() ?? e.Name;

        public WriteResult FillKeySchedule(long schedule, IReadOnlyList<KeyRow> rows, Action<double>? progress = null)
        {
            var r = new WriteResult();
            if (!(_doc.GetElement(Compat.Id(schedule)) is ViewSchedule s)) { r.Failures.Add("The key schedule is gone."); return r; }
            var def = s.Definition;
            // Field name to the parameter it shows.
            var fields = new Dictionary<string, ElementId>(StringComparer.OrdinalIgnoreCase);
            foreach (var fid in def.GetFieldOrder())
            {
                var f = def.GetField(fid);
                if (!fields.ContainsKey(f.GetName())) fields[f.GetName()] = f.ParameterId;
            }
            var byKey = new Dictionary<string, Element>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in KeyElements(s)) byKey[KeyOf(e)] = e;
            var all = KeyElements(s);

            var t = Quiet("CamelRoots fill key schedule");
            int done = 0;
            foreach (var row in rows)
            {
                if (row.Problem != null) continue;
                try
                {
                    if (!byKey.TryGetValue(row.Key, out var e))
                    {
                        e = AddKeyRow(s, all);
                        if (e == null) { r.Failures.Add(RowLabel(row) + "Revit refused a new row."); continue; }
                        e.get_Parameter(BuiltInParameter.REF_TABLE_ELEM_NAME)?.Set(row.Key);
                        byKey[row.Key] = e;
                        all.Add(e);
                    }
                    foreach (var kv in row.Values)
                    {
                        if (!fields.TryGetValue(kv.Key, out var pid)) continue;
                        var p = ParameterFor(e, pid);
                        if (p == null || p.IsReadOnly) { r.Failures.Add(RowLabel(row) + kv.Key + " can't be written."); continue; }
                        if (!SetText(p, kv.Value)) r.Failures.Add(RowLabel(row) + kv.Key + ": " + kv.Value + " is not a valid value.");
                        else r.Written++;
                    }
                }
                catch (Exception ex) { r.Failures.Add(RowLabel(row) + ex.Message); }
                if (progress != null && (++done & 7) == 0) progress((double)done / rows.Count);
            }
            Finish(t, r);
            return r;
        }

        private static string RowLabel(KeyRow row) => "Row " + row.Line.ToString(CultureInfo.InvariantCulture) + " (" + row.Key + "): ";

        /// <summary>Insert a body row; the new key element is the one that was not there before.</summary>
        private Element? AddKeyRow(ViewSchedule s, IEnumerable<Element> known)
        {
            var before = new HashSet<long>(known.Select(k => k.Id.Value()));
            var body = s.GetTableData().GetSectionData(SectionType.Body);
            int at = body.LastRowNumber + 1;
            if (!body.CanInsertRow(at)) at = body.FirstRowNumber;
            if (!body.CanInsertRow(at)) return null;
            body.InsertRow(at);
            return KeyElements(s).FirstOrDefault(e => !before.Contains(e.Id.Value()));
        }

        private Parameter? ParameterFor(Element e, ElementId pid)
        {
            long v = pid.Value();
            if (v < 0) return e.get_Parameter((BuiltInParameter)(int)v);
            return _doc.GetElement(pid) is ParameterElement pe ? e.get_Parameter(pe.GetDefinition()) : null;
        }

        private static bool SetText(Parameter p, string text)
        {
            switch (p.StorageType)
            {
                case StorageType.String:
                    return p.Set(text);
                case StorageType.Integer when Compat.IsYesNo(p.Definition):
                    var t = text.Trim().ToLowerInvariant();
                    if (t == "yes" || t == "1" || t == "true" || t == "sì" || t == "si") return p.Set(1);
                    if (t == "no" || t == "0" || t == "false" || t.Length == 0) return p.Set(0);
                    return false;
                case StorageType.Integer:
                case StorageType.Double:
                    return text.Trim().Length == 0 || p.SetValueString(text);
                default:
                    return false;
            }
        }
    }
}
