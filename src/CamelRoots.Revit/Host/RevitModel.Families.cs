using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Data;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Family Editor, on Revit. Family documents stay open while the tool is, and close in <see cref="Release"/>.</summary>
    internal sealed partial class RevitModel
    {
        private const string FamilyKeyPrefix = "f:name:";
        private readonly Dictionary<long, Document> _familyDocs = new Dictionary<long, Document>();
        private readonly Dictionary<long, (long Family, string Type)> _familyRows = new Dictionary<long, (long, string)>();

        public List<FamilyItem> Families() =>
            new FilteredElementCollector(_doc).OfClass(typeof(Family)).Cast<Family>()
                .Where(f => f.IsEditable && !f.IsInPlace && f.FamilyCategory != null)
                .Select(f => new FamilyItem { Id = f.Id.Value(), Name = f.Name, Category = f.FamilyCategory.Name, Types = f.GetFamilySymbolIds().Count })
                .ToList();

        private Document? FamilyDoc(long id)
        {
            if (_familyDocs.TryGetValue(id, out var d) && d.IsValidObject) return d;
            if (!(_doc.GetElement(Compat.Id(id)) is Family f)) return null;
            d = _doc.EditFamily(f);
            _familyDocs[id] = d;
            return d;
        }

        /// <summary>Close every family document the tool opened, without saving (changes were loaded into the project).</summary>
        public void Release()
        {
            foreach (var d in _familyDocs.Values)
                try { if (d.IsValidObject) d.Close(false); } catch (Exception) { }
            _familyDocs.Clear();
        }

        private static ValueKind KindOf(FamilyParameter p)
        {
            switch (p.StorageType)
            {
                case StorageType.Double: return ValueKind.Number;
                case StorageType.Integer: return Compat.IsYesNo(p.Definition) ? ValueKind.YesNo : ValueKind.Integer;
                case StorageType.ElementId: return ValueKind.ElementId;
                default: return ValueKind.Text;
            }
        }

        private static bool Locked(FamilyParameter p) =>
            p.IsDeterminedByFormula || p.IsReporting || p.StorageType == StorageType.ElementId || !string.IsNullOrEmpty(p.Formula);

        public List<ParamInfo> FamilyParameters(IReadOnlyList<long> families, Action<double>? progress = null)
        {
            var found = new Dictionary<string, ParamInfo>(StringComparer.Ordinal);
            for (int i = 0; i < families.Count; i++)
            {
                progress?.Invoke((double)i / families.Count);
                Document? d;
                try { d = FamilyDoc(families[i]); } catch (Exception) { continue; }
                if (d == null) continue;
                foreach (FamilyParameter p in d.FamilyManager.Parameters)
                {
                    var name = p.Definition?.Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    var key = FamilyKeyPrefix + name;
                    var kind = Locked(p) ? ColumnKind.ReadOnly : p.IsInstance ? ColumnKind.Instance : ColumnKind.Type;
                    if (found.TryGetValue(key, out var have))
                    {
                        if (have.Kind == ColumnKind.ReadOnly && kind != ColumnKind.ReadOnly) have.Kind = kind;
                    }
                    else found[key] = new ParamInfo(key, name!, kind, KindOf(p), Compat.GroupLabel(p.Definition), !p.IsInstance);
                }
            }
            return found.Values.ToList();
        }

        private static string? Value(FamilyType t, FamilyParameter p)
        {
            if (!t.HasValue(p)) return string.Empty;
            switch (p.StorageType)
            {
                case StorageType.String: return t.AsString(p) ?? string.Empty;
                case StorageType.Integer:
                    if (Compat.IsYesNo(p.Definition)) return t.AsInteger(p) == 1 ? "Yes" : "No";
                    return t.AsValueString(p) ?? t.AsInteger(p)?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                default: return t.AsValueString(p) ?? string.Empty;
            }
        }

        public ParamTable ReadFamilies(IReadOnlyList<long> families, IReadOnlyList<ParamColumn> columns, Action<double>? progress = null)
        {
            var table = new ParamTable("Family types");
            table.Columns.Add(TableWorkbook.IdColumn());
            table.Columns.Add(new ParamColumn(ModelData.CategoryKey, "Category", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn(ModelData.FamilyKey, "Family", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn(ModelData.TypeKey, "Type", ColumnKind.Identity));
            foreach (var c in columns) table.Columns.Add(c);
            _familyRows.Clear();
            long row = 0;
            for (int i = 0; i < families.Count; i++)
            {
                progress?.Invoke((double)i / families.Count);
                var fam = _doc.GetElement(Compat.Id(families[i])) as Family;
                Document? d;
                try { d = FamilyDoc(families[i]); } catch (Exception) { continue; }
                if (d == null || fam == null) continue;
                var fm = d.FamilyManager;
                var byName = new Dictionary<string, FamilyParameter>(StringComparer.Ordinal);
                foreach (FamilyParameter p in fm.Parameters) if (p.Definition != null && !byName.ContainsKey(p.Definition.Name)) byName[p.Definition.Name] = p;
                foreach (FamilyType t in fm.Types)
                {
                    if (string.IsNullOrEmpty(t.Name)) continue;
                    row++;
                    _familyRows[row] = (families[i], t.Name);
                    var values = new string?[table.Columns.Count];
                    values[0] = row.ToString(CultureInfo.InvariantCulture);
                    values[1] = fam.FamilyCategory?.Name ?? "";
                    values[2] = fam.Name;
                    values[3] = t.Name;
                    for (int c = 4; c < values.Length; c++)
                    {
                        var name = table.Columns[c].Key.Substring(FamilyKeyPrefix.Length);
                        values[c] = byName.TryGetValue(name, out var p) ? Value(t, p) : null;
                    }
                    table.Rows.Add(new ParamRow(row, -1, values));
                }
            }
            return table;
        }

        private sealed class Overwrite : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues) { overwriteParameterValues = true; return true; }
            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family;
                overwriteParameterValues = true;
                return true;
            }
        }

        public WriteResult RenameFamilyParameters(IReadOnlyList<long> families, IReadOnlyList<KeyValuePair<string, string>> renames, Action<double>? progress = null)
        {
            var r = new WriteResult();
            for (int i = 0; i < families.Count; i++)
            {
                progress?.Invoke((double)i / Math.Max(1, families.Count));
                Document? d;
                try { d = FamilyDoc(families[i]); } catch (Exception ex) { r.Failures.Add("Family " + families[i] + ": " + ex.Message); continue; }
                if (d == null) continue;
                var fm = d.FamilyManager;
                int renamed = 0;
                using (var t = new Transaction(d, "CamelRoots rename family parameters"))
                {
                    t.Start();
                    foreach (var kv in renames)
                    {
                        var p = fm.get_Parameter(kv.Key);
                        if (p == null) continue; // this family doesn't have it
                        var where = d.Title + " / " + kv.Key + ": ";
                        if (p.IsShared) { r.Failures.Add(where + "a shared parameter keeps the name in its shared parameter file."); continue; }
                        try { fm.RenameParameter(p, kv.Value); renamed++; }
                        catch (Exception ex) { r.Failures.Add(where + ex.Message); }
                    }
                    if (renamed > 0) t.Commit(); else t.RollBack();
                }
                if (renamed == 0) continue;
                try
                {
                    d.LoadFamily(_doc, new Overwrite());
                    r.Written += renamed;
                }
                catch (Exception ex) { r.Failures.Add(d.Title + ": could not load back into the project (" + ex.Message + ")"); }
            }
            progress?.Invoke(-1);
            return r;
        }

        public WriteResult ApplyFamilies(IReadOnlyList<CellChange> changes, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var groups = changes.Where(c => _familyRows.ContainsKey(c.TargetId)).GroupBy(c => _familyRows[c.TargetId].Family).ToList();
            int done = 0;
            foreach (var g in groups)
            {
                progress?.Invoke((double)done++ / Math.Max(1, groups.Count));
                Document? d;
                try { d = FamilyDoc(g.Key); } catch (Exception ex) { r.Failures.Add("Family " + g.Key + ": " + ex.Message); continue; }
                if (d == null) continue;
                var fm = d.FamilyManager;
                int written = 0;
                using (var t = new Transaction(d, "CamelRoots Family Editor"))
                {
                    t.Start();
                    foreach (var byType in g.GroupBy(c => _familyRows[c.TargetId].Type))
                    {
                        var type = fm.Types.Cast<FamilyType>().FirstOrDefault(x => x.Name == byType.Key);
                        if (type == null) { r.Failures.Add(d.Title + " / " + byType.Key + ": the type no longer exists."); continue; }
                        fm.CurrentType = type;
                        foreach (var c in byType)
                        {
                            var name = c.Column.Key.Substring(FamilyKeyPrefix.Length);
                            var p = fm.get_Parameter(name);
                            var where = d.Title + " / " + byType.Key + " / " + name + ": ";
                            if (p == null) { r.Failures.Add(where + "not found."); continue; }
                            try
                            {
                                var v = c.NewValue ?? "";
                                switch (p.StorageType)
                                {
                                    case StorageType.String: fm.Set(p, v); break;
                                    case StorageType.Integer:
                                        if (Compat.IsYesNo(p.Definition)) fm.Set(p, v.Trim().Equals("yes", StringComparison.OrdinalIgnoreCase) || v.Trim() == "1" ? 1 : 0);
                                        else if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) fm.Set(p, n);
                                        else { fm.SetValueString(p, v); }
                                        break;
                                    case StorageType.Double: fm.SetValueString(p, v); break;
                                    default: r.Failures.Add(where + "this kind of parameter is not edited here."); continue;
                                }
                                written++;
                            }
                            catch (Exception ex) { r.Failures.Add(where + ex.Message); }
                        }
                    }
                    if (written > 0) t.Commit(); else t.RollBack();
                }
                if (written == 0) continue;
                try
                {
                    d.LoadFamily(_doc, new Overwrite());
                    r.Written += written;
                }
                catch (Exception ex) { r.Failures.Add(d.Title + ": could not load back into the project (" + ex.Message + ")"); }
            }
            return r;
        }
    }
}
