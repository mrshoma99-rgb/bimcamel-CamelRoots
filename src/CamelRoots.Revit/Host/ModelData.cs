using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;

namespace CamelRoots.Host
{
    /// <summary>Which elements a tool works on.</summary>
    internal enum Scope
    {
        WholeModel = 0,
        ActiveView = 1,
        Selection = 2,
    }

    internal sealed class CategoryInfo
    {
        public CategoryInfo(long id, string name, bool isAnnotation)
        {
            Id = id;
            Name = name;
            IsAnnotation = isAnnotation;
        }

        public long Id { get; }
        public string Name { get; }
        public bool IsAnnotation { get; }
        public List<Element> Elements { get; } = new List<Element>();
        public int Count => Elements.Count;
    }

    /// <summary>A parameter a category's elements carry, as a column candidate.</summary>
    internal sealed class ParamInfo
    {
        public ParamInfo(string key, string name, ColumnKind kind, ValueKind valueKind, string group, bool onType)
        {
            Key = key;
            Name = name;
            Kind = kind;
            ValueKind = valueKind;
            Group = group;
            OnType = onType;
        }

        public string Key { get; }
        public string Name { get; }
        public ColumnKind Kind { get; set; }
        public ValueKind ValueKind { get; set; }
        public string Group { get; }
        public bool OnType { get; }

        public string KindLabel => Kind switch
        {
            ColumnKind.Instance => "Instance",
            ColumnKind.Type => "Type",
            ColumnKind.ReadOnly => OnType ? "Type, read-only" : "Read-only",
            _ => "Identity",
        };

        public ParamColumn ToColumn() => new ParamColumn(Key, Name, Kind, ValueKind);
    }

    /// <summary>
    /// Reads parameter tables out of a document and writes change sets back.
    ///
    /// Column keys are "i:" or "t:" (instance or type) followed by "bip:&lt;built-in id&gt;",
    /// "guid:&lt;shared parameter guid&gt;" or "name:&lt;name&gt;", so a column survives a
    /// rename of the parameter and two parameters that share a name stay apart.
    /// </summary>
    internal static class ModelData
    {
        public const string CategoryKey = "@category";
        public const string FamilyKey = "@family";
        public const string TypeKey = "@type";

        public static ICollection<Element> Elements(UIDocument uidoc, Scope scope, bool includeAnnotation = false)
        {
            var doc = uidoc.Document;
            IEnumerable<Element> source;
            switch (scope)
            {
                case Scope.Selection:
                    source = uidoc.Selection.GetElementIds().Select(id => doc.GetElement(id)).Where(e => e != null && !(e is ElementType));
                    break;
                case Scope.ActiveView:
                    source = new FilteredElementCollector(doc, doc.ActiveView.Id).WhereElementIsNotElementType();
                    break;
                default:
                    source = new FilteredElementCollector(doc).WhereElementIsNotElementType();
                    break;
            }

            var result = new List<Element>();
            foreach (var e in source)
            {
                var c = e.Category;
                if (c == null) continue;
                if (c.CategoryType == CategoryType.Model || (includeAnnotation && c.CategoryType == CategoryType.Annotation))
                {
                    // Sub-elements of a view (its own extents, crop region) and anything with no
                    // category name are noise in every tool.
                    if (e is View || string.IsNullOrEmpty(c.Name)) continue;
                    result.Add(e);
                }
            }
            return result;
        }

        public static List<CategoryInfo> Categories(IEnumerable<Element> elements)
        {
            var map = new Dictionary<long, CategoryInfo>();
            foreach (var e in elements)
            {
                var c = e.Category;
                if (c == null) continue;
                long id = c.Id.Value();
                if (!map.TryGetValue(id, out var info))
                {
                    info = new CategoryInfo(id, c.Name, c.CategoryType == CategoryType.Annotation);
                    map[id] = info;
                }
                info.Elements.Add(e);
            }
            var list = map.Values.ToList();
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        /// <summary>
        /// The parameters the elements carry, found from a sample so that a category of fifty
        /// thousand pipes is not walked in full just to list columns.
        /// </summary>
        public static List<ParamInfo> Parameters(Document doc, IReadOnlyList<Element> elements, int sample = 400)
        {
            var found = new Dictionary<string, ParamInfo>(StringComparer.Ordinal);
            var enumLike = new HashSet<string>(StringComparer.Ordinal);
            var types = new Dictionary<long, Element>();

            int stride = Math.Max(1, elements.Count / Math.Max(1, sample));
            for (int i = 0; i < elements.Count; i += stride)
            {
                var e = elements[i];
                Collect(e, onType: false, found, enumLike);
                var typeId = e.GetTypeId();
                if (typeId != ElementId.InvalidElementId && !types.ContainsKey(typeId.Value()) && types.Count < 200)
                {
                    var t = doc.GetElement(typeId);
                    if (t != null) types[typeId.Value()] = t;
                }
            }
            foreach (var t in types.Values) Collect(t, onType: true, found, enumLike);

            foreach (var key in enumLike)
                if (found.TryGetValue(key, out var p) && p.ValueKind == ValueKind.Integer) p.ValueKind = ValueKind.Number;

            var list = found.Values.ToList();
            list.Sort((a, b) =>
            {
                int c = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                return c != 0 ? c : a.OnType.CompareTo(b.OnType);
            });
            return list;
        }

        private static void Collect(Element e, bool onType, Dictionary<string, ParamInfo> found, HashSet<string> enumLike)
        {
            foreach (Parameter p in e.Parameters)
            {
                var def = p.Definition;
                if (def == null || string.IsNullOrEmpty(def.Name) || p.StorageType == StorageType.None) continue;
                var key = Key(p, onType);
                if (found.TryGetValue(key, out var existing))
                {
                    // One editable sample is enough to call the column editable.
                    if (existing.Kind == ColumnKind.ReadOnly && !p.IsReadOnly) existing.Kind = onType ? ColumnKind.Type : ColumnKind.Instance;
                }
                else
                {
                    var vk = ValueKindOf(p);
                    var kind = p.IsReadOnly ? ColumnKind.ReadOnly : onType ? ColumnKind.Type : ColumnKind.Instance;
                    found[key] = new ParamInfo(key, def.Name, kind, vk, Compat.GroupLabel(def), onType);
                }

                if (p.StorageType == StorageType.Integer && p.HasValue && !Compat.IsYesNo(def))
                {
                    var shown = p.AsValueString();
                    if (shown != null && shown != p.AsInteger().ToString(CultureInfo.InvariantCulture)) enumLike.Add(key);
                }
            }
        }

        public static string Key(Parameter p, bool onType)
        {
            var prefix = onType ? "t:" : "i:";
            if (p.Definition is InternalDefinition id && id.BuiltInParameter != BuiltInParameter.INVALID)
                return prefix + "bip:" + ((int)id.BuiltInParameter).ToString(CultureInfo.InvariantCulture);
            if (p.IsShared)
                return prefix + "guid:" + p.GUID.ToString("D");
            return prefix + "name:" + p.Definition.Name;
        }

        public static ValueKind ValueKindOf(Parameter p)
        {
            switch (p.StorageType)
            {
                case StorageType.String: return ValueKind.Text;
                case StorageType.Double: return ValueKind.Number;
                case StorageType.ElementId: return ValueKind.ElementId;
                case StorageType.Integer: return Compat.IsYesNo(p.Definition) ? ValueKind.YesNo : ValueKind.Integer;
                default: return ValueKind.Text;
            }
        }

        /// <summary>Find a parameter on an element (not its type) from a column key.</summary>
        public static Parameter? Resolve(Element e, string key)
        {
            if (key.Length < 3) return null;
            var rest = key.Substring(2);
            if (rest.StartsWith("bip:", StringComparison.Ordinal) && int.TryParse(rest.Substring(4), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bip))
                return e.get_Parameter((BuiltInParameter)bip);
            if (rest.StartsWith("guid:", StringComparison.Ordinal) && Guid.TryParse(rest.Substring(5), out var guid))
                return e.get_Parameter(guid);
            if (rest.StartsWith("name:", StringComparison.Ordinal))
                return e.LookupParameter(rest.Substring(5));
            return null;
        }

        public static bool IsTypeKey(string key) => key.StartsWith("t:", StringComparison.Ordinal);

        /// <summary>The display text of a parameter, the way the user sees it in Properties.</summary>
        public static string Text(Parameter p)
        {
            switch (p.StorageType)
            {
                case StorageType.String:
                    return p.AsString() ?? string.Empty;
                case StorageType.Integer:
                    if (Compat.IsYesNo(p.Definition)) return p.HasValue ? (p.AsInteger() == 1 ? "Yes" : "No") : string.Empty;
                    return p.AsValueString() ?? p.AsInteger().ToString(CultureInfo.InvariantCulture);
                case StorageType.Double:
                    return p.AsValueString() ?? string.Empty;
                case StorageType.ElementId:
                    var id = p.AsElementId();
                    if (id == null || id == ElementId.InvalidElementId) return string.Empty;
                    return p.AsValueString() ?? id.Value().ToString(CultureInfo.InvariantCulture);
                default:
                    return string.Empty;
            }
        }

        public static string FamilyName(Document doc, Element e)
        {
            if (e is FamilyInstance fi) return fi.Symbol?.FamilyName ?? string.Empty;
            var t = doc.GetElement(e.GetTypeId()) as ElementType;
            return t?.FamilyName ?? string.Empty;
        }

        public static string TypeName(Document doc, Element e)
        {
            var t = doc.GetElement(e.GetTypeId());
            return t?.Name ?? string.Empty;
        }

        /// <summary>
        /// Build a table: identity columns (id, category, family, type) then the given parameters.
        /// Type values are read once per type, which is most of the cost on large categories.
        /// </summary>
        public static ParamTable Read(Document doc, string tableName, IReadOnlyList<Element> elements, IReadOnlyList<ParamColumn> columns, Action<double>? progress = null)
        {
            var table = new ParamTable(tableName);
            table.Columns.Add(TableWorkbook.IdColumn());
            table.Columns.Add(new ParamColumn(CategoryKey, "Category", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn(FamilyKey, "Family", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn(TypeKey, "Type", ColumnKind.Identity));
            foreach (var c in columns)
                if (table.IndexOfKey(c.Key) < 0) table.Columns.Add(new ParamColumn(c.Key, c.Name, c.Kind, c.ValueKind));

            int fixedCount = 4;
            int n = table.Columns.Count;
            var typeCache = new Dictionary<long, string?[]>();

            for (int r = 0; r < elements.Count; r++)
            {
                var e = elements[r];
                var typeId = e.GetTypeId();
                long tid = typeId == ElementId.InvalidElementId ? -1 : typeId.Value();
                Element? type = tid >= 0 ? doc.GetElement(typeId) : null;

                if (tid >= 0 && !typeCache.TryGetValue(tid, out var typeValues))
                {
                    typeValues = new string?[n];
                    if (type != null)
                    {
                        typeValues[2] = (type as ElementType)?.FamilyName ?? string.Empty;
                        typeValues[3] = type.Name;
                        for (int c = fixedCount; c < n; c++)
                        {
                            var key = table.Columns[c].Key;
                            if (!IsTypeKey(key)) continue;
                            var p = Resolve(type, key);
                            typeValues[c] = p == null ? null : Text(p);
                        }
                    }
                    typeCache[tid] = typeValues;
                }

                var values = new string?[n];
                values[0] = e.Id.Value().ToString(CultureInfo.InvariantCulture);
                values[1] = e.Category?.Name ?? string.Empty;
                var tv = tid >= 0 ? typeCache[tid] : null;
                values[2] = tv?[2] ?? (e is FamilyInstance fi ? fi.Symbol?.FamilyName : null) ?? string.Empty;
                values[3] = tv?[3] ?? string.Empty;

                for (int c = fixedCount; c < n; c++)
                {
                    var key = table.Columns[c].Key;
                    if (IsTypeKey(key))
                    {
                        values[c] = tv?[c];
                    }
                    else
                    {
                        var p = Resolve(e, key);
                        values[c] = p == null ? null : Text(p);
                    }
                }

                table.Rows.Add(new ParamRow(e.Id.Value(), tid, values));
                if (progress != null && (r & 1023) == 0) progress((double)r / Math.Max(1, elements.Count));
            }

            return table;
        }

        /// <summary>The outcome of writing a change set.</summary>
        internal sealed class WriteResult
        {
            public int Written;
            public List<string> Failures { get; } = new List<string>();
        }

        /// <summary>Write every change in one transaction, so the whole import is one undo step.</summary>
        public static WriteResult Apply(Document doc, IReadOnlyList<CellChange> changes, string transactionName, Action<double>? progress = null)
        {
            var result = new WriteResult();
            using var t = new Transaction(doc, transactionName);
            var options = t.GetFailureHandlingOptions();
            options.SetFailuresPreprocessor(new QuietWarnings());
            t.SetFailureHandlingOptions(options);
            t.Start();

            for (int i = 0; i < changes.Count; i++)
            {
                var c = changes[i];
                var e = doc.GetElement(Compat.Id(c.TargetId));
                if (e == null)
                {
                    result.Failures.Add(Where(c) + "the element no longer exists.");
                    continue;
                }
                var p = Resolve(e, c.Column.Key);
                if (p == null)
                {
                    result.Failures.Add(Where(c) + "the parameter was not found.");
                    continue;
                }
                if (p.IsReadOnly)
                {
                    result.Failures.Add(Where(c) + "the parameter is read-only.");
                    continue;
                }
                if (Set(p, c.NewValue, out var why)) result.Written++;
                else result.Failures.Add(Where(c) + why);

                if (progress != null && (i & 255) == 0) progress((double)i / Math.Max(1, changes.Count));
            }

            if (result.Written > 0) t.Commit();
            else t.RollBack();
            return result;
        }

        private static string Where(CellChange c) =>
            c.Table + " row " + c.SourceRow.ToString(CultureInfo.InvariantCulture) + ", " + c.Column.Name + ": ";

        /// <summary>Set a parameter from display text.</summary>
        public static bool Set(Parameter p, string value, out string why)
        {
            why = string.Empty;
            try
            {
                switch (p.StorageType)
                {
                    case StorageType.String:
                        return Ok(p.Set(value), "Revit refused the value.", out why);
                    case StorageType.Integer:
                        if (Compat.IsYesNo(p.Definition))
                        {
                            TableDiff.ParseYesNo(value, out var yes);
                            return Ok(p.Set(yes ? 1 : 0), "Revit refused the value.", out why);
                        }
                        if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i))
                            return Ok(p.Set(i), "Revit refused the value.", out why);
                        return Ok(p.SetValueString(value), "'" + value + "' is not one of this parameter's values.", out why);
                    case StorageType.Double:
                        if (value.Trim().Length == 0) { why = "a measured value cannot be empty."; return false; }
                        return Ok(p.SetValueString(value), "Revit could not read '" + value + "' in the project's units.", out why);
                    case StorageType.ElementId:
                        why = "element references cannot be set from text.";
                        return false;
                    default:
                        why = "the parameter has no storage.";
                        return false;
                }
            }
            catch (Exception ex)
            {
                why = ex.Message;
                return false;
            }
        }

        private static bool Ok(bool success, string failure, out string why)
        {
            why = success ? string.Empty : failure;
            return success;
        }
    }

    /// <summary>Deletes warnings so a batch write is not interrupted by a dialog per element.</summary>
    internal sealed class QuietWarnings : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
        {
            foreach (var f in failuresAccessor.GetFailureMessages())
                if (f.GetSeverity() == FailureSeverity.Warning) failuresAccessor.DeleteWarning(f);
            return FailureProcessingResult.Continue;
        }
    }

    /// <summary>An element's values by parameter name, for the rule engine. Type values are cached per type.</summary>
    internal sealed class ElementValues : IValueSource
    {
        public const string CategoryName = "Category";
        public const string FamilyName = "Family";
        public const string TypeName = "Type";
        public const string FamilyAndType = "Family and Type";
        public const string LevelName = "Level";
        public const string IdName = "Element Id";

        public static readonly string[] Pseudo = { CategoryName, FamilyName, TypeName, FamilyAndType, LevelName, IdName };

        private readonly Document _doc;
        private readonly Dictionary<(long, string), string?> _typeCache = new Dictionary<(long, string), string?>();
        private readonly Dictionary<long, string> _levels = new Dictionary<long, string>();
        private Element? _e;

        public ElementValues(Document doc) { _doc = doc; }

        public ElementValues For(Element e)
        {
            _e = e;
            return this;
        }

        public bool TryGet(string parameter, out string? value)
        {
            value = null;
            var e = _e;
            if (e == null) return false;

            switch (parameter)
            {
                case CategoryName: value = e.Category?.Name ?? string.Empty; return true;
                case FamilyName: value = ModelData.FamilyName(_doc, e); return true;
                case TypeName: value = ModelData.TypeName(_doc, e); return true;
                case FamilyAndType: value = ModelData.FamilyName(_doc, e) + ": " + ModelData.TypeName(_doc, e); return true;
                case IdName: value = e.Id.Value().ToString(CultureInfo.InvariantCulture); return true;
                case LevelName:
                    var lid = e.LevelId;
                    if (lid == null || lid == ElementId.InvalidElementId)
                    {
                        var p = e.get_Parameter(BuiltInParameter.FAMILY_LEVEL_PARAM) ?? e.get_Parameter(BuiltInParameter.SCHEDULE_LEVEL_PARAM);
                        if (p == null) return false;
                        value = ModelData.Text(p);
                        return true;
                    }
                    if (!_levels.TryGetValue(lid.Value(), out var name))
                    {
                        name = _doc.GetElement(lid)?.Name ?? string.Empty;
                        _levels[lid.Value()] = name;
                    }
                    value = name;
                    return true;
            }

            var own = e.LookupParameter(parameter);
            if (own != null) { value = ModelData.Text(own); return true; }

            var typeId = e.GetTypeId();
            if (typeId == ElementId.InvalidElementId) return false;
            var key = (typeId.Value(), parameter);
            if (!_typeCache.TryGetValue(key, out value))
            {
                var t = _doc.GetElement(typeId);
                var tp = t?.LookupParameter(parameter);
                value = tp == null ? null : ModelData.Text(tp);
                _typeCache[key] = value;
            }
            return value != null;
        }
    }
}
