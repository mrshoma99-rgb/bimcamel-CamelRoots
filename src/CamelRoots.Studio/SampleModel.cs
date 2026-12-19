using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Core.Numbering;
using CamelRoots.Core.Sheets;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    /// <summary>
    /// A small office building in memory: enough categories, parameters and values that every
    /// window looks the way it does on a real project. Deterministic, so screenshots are stable.
    /// Writes change the in-memory values, so the windows can be clicked through end to end.
    /// </summary>
    internal sealed partial class SampleModel : IModel
    {
        private sealed class Elem
        {
            public long Id;
            public CategoryInfo Category = null!;
            public string Family = "";
            public string Type = "";
            public long TypeId;
            public string Level = "";
            public Point2? At;
            public bool InView;
            public readonly Dictionary<string, string?> Values = new Dictionary<string, string?>(StringComparer.Ordinal);
        }

        private sealed class Spec
        {
            public Spec(string key, string name, ColumnKind kind, ValueKind vk, string group, Func<Elem, int, string?> value)
            {
                Key = key; Name = name; Kind = kind; ValueKind = vk; Group = group; Value = value;
            }
            public string Key, Name, Group;
            public ColumnKind Kind;
            public ValueKind ValueKind;
            public Func<Elem, int, string?> Value;
        }

        private static readonly string[] LevelNames = { "Level 0", "Level 1", "Level 2", "Level 3", "Roof" };

        private readonly List<CategoryInfo> _categories = new List<CategoryInfo>();
        private readonly Dictionary<long, Elem> _elements = new Dictionary<long, Elem>();
        private readonly Dictionary<long, List<Spec>> _specs = new Dictionary<long, List<Spec>>();
        private readonly Dictionary<long, Dictionary<string, string?>> _typeValues = new Dictionary<long, Dictionary<string, string?>>();
        private readonly List<NamedItem> _families = new List<NamedItem>(), _types = new List<NamedItem>(), _views = new List<NamedItem>(), _sheets = new List<NamedItem>();
        private readonly HashSet<string> _sheetNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private long _next = 310000;

        public List<long> SelectionIds { get; } = new List<long>();

        public SampleModel()
        {
            var common = new List<Spec>
            {
                S("i:bip:-1010106", "Comments", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => i % 7 == 0 ? "Check with structure" : i % 11 == 0 ? "Client change 04" : ""),
                S("i:bip:-1001203", "Mark", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => i % 9 == 4 ? "" : (i + 1).ToString(CultureInfo.InvariantCulture)),
                S("i:bip:-1012101", "Phase Created", ColumnKind.Instance, ValueKind.ElementId, "Phasing", (e, i) => i % 5 == 0 ? "Existing" : "New Construction"),
                S("i:bip:-1002068", "Workset", ColumnKind.ReadOnly, ValueKind.Text, "Identity Data", (e, i) => e.Category.Name.StartsWith("D", StringComparison.Ordinal) ? "Architecture - Doors" : "Shared Levels and Grids"),
                S("t:bip:-1002002", "Type Mark", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => e.Type.Substring(0, 1) + (e.TypeId % 10)),
                S("t:bip:-1010103", "Type Comments", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => ""),
                S("t:bip:-1010105", "Description", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => e.Family + " " + e.Type),
                S("t:bip:-1001405", "Cost", ColumnKind.Type, ValueKind.Number, "Identity Data", (e, i) => (120 + (e.TypeId % 7) * 35).ToString(CultureInfo.InvariantCulture) + ".00"),
                S("t:bip:-1002500", "Assembly Code", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => "B20" + (e.TypeId % 3 + 1) + "0"),
                S("t:bip:-1010101", "Manufacturer", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => e.TypeId % 2 == 0 ? "Hörmann" : "Generic"),
                S("i:guid:4b6f2c1e-7d2a-4c11-9b1f-5e0a3c2d7a10", "BC_Status", ColumnKind.Instance, ValueKind.Text, "General", (e, i) => i % 4 == 0 ? "For review" : "Approved"),
            };

            Add("Walls", 214, false, new[] { ("Basic Wall", "Exterior - Brick on CMU"), ("Basic Wall", "Interior - 138mm Partition"), ("Basic Wall", "Interior - 100mm Partition"), ("Curtain Wall", "Storefront") }, common, new[]
            {
                S("i:bip:-1004005", "Length", ColumnKind.ReadOnly, ValueKind.Number, "Dimensions", (e, i) => (2400 + (i * 397) % 9000).ToString(CultureInfo.InvariantCulture)),
                S("i:bip:-1001108", "Unconnected Height", ColumnKind.Instance, ValueKind.Number, "Constraints", (e, i) => "3200"),
                S("i:bip:-1001104", "Base Offset", ColumnKind.Instance, ValueKind.Number, "Constraints", (e, i) => "0"),
                S("i:bip:-1001109", "Room Bounding", ColumnKind.Instance, ValueKind.YesNo, "Constraints", (e, i) => "Yes"),
                S("i:bip:-1001120", "Structural", ColumnKind.Instance, ValueKind.YesNo, "Structural", (e, i) => e.Type.StartsWith("Exterior", StringComparison.Ordinal) ? "Yes" : "No"),
                S("t:bip:-1001101", "Width", ColumnKind.ReadOnly, ValueKind.Number, "Construction", (e, i) => e.Type.Contains("138") ? "138" : e.Type.Contains("100") ? "100" : "350"),
                S("t:bip:-1001102", "Function", ColumnKind.Type, ValueKind.Integer, "Construction", (e, i) => e.Type.StartsWith("Exterior", StringComparison.Ordinal) ? "Exterior" : "Interior"),
                S("t:bip:-1001103", "Fire Rating", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => e.Type.Contains("138") ? "60 min" : ""),
            });
            Add("Doors", 86, false, new[] { ("Single-Flush", "0915 x 2134mm"), ("Single-Flush", "0864 x 2032mm"), ("Double-Glass", "1830 x 2134mm"), ("Single-Flush Vision", "0915 x 2134mm") }, common, new[]
            {
                S("i:bip:-1001125", "Head Height", ColumnKind.Instance, ValueKind.Number, "Constraints", (e, i) => "2134"),
                S("i:bip:-1001222", "Frame Material", ColumnKind.Instance, ValueKind.Text, "Materials and Finishes", (e, i) => i % 3 == 0 ? "Steel" : "Timber"),
                S("i:bip:-1001223", "Finish", ColumnKind.Instance, ValueKind.Text, "Materials and Finishes", (e, i) => i % 2 == 0 ? "Painted RAL 9010" : "Oak veneer"),
                S("t:bip:-1001103", "Fire Rating", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => e.TypeId % 3 == 0 ? "FD60" : e.TypeId % 3 == 1 ? "FD30" : ""),
                S("t:bip:-1001301", "Width", ColumnKind.Type, ValueKind.Number, "Dimensions", (e, i) => e.Type.Substring(0, 4).TrimStart('0')),
                S("t:bip:-1001300", "Height", ColumnKind.Type, ValueKind.Number, "Dimensions", (e, i) => e.Type.Substring(7, 4)),
                S("i:bip:-1150420", "To Room: Number", ColumnKind.ReadOnly, ValueKind.Text, "Other", (e, i) => (100 + i % 48).ToString(CultureInfo.InvariantCulture)),
            });
            Add("Windows", 132, false, new[] { ("Fixed", "1200 x 1500mm"), ("Casement 3x3", "1800 x 1500mm"), ("Fixed", "0600 x 1500mm") }, common, new[]
            {
                S("i:bip:-1001364", "Sill Height", ColumnKind.Instance, ValueKind.Number, "Constraints", (e, i) => "900"),
                S("t:bip:-1001301", "Width", ColumnKind.Type, ValueKind.Number, "Dimensions", (e, i) => e.Type.Substring(0, 4).TrimStart('0')),
                S("t:bip:-1001300", "Height", ColumnKind.Type, ValueKind.Number, "Dimensions", (e, i) => "1500"),
                S("t:bip:-1001103", "Fire Rating", ColumnKind.Type, ValueKind.Text, "Identity Data", (e, i) => ""),
            });
            Add("Rooms", 48, false, new[] { ("Room", "") }, new List<Spec>(), new[]
            {
                S("i:bip:-1006901", "Number", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => (100 * (Array.IndexOf(LevelNames, e.Level) + 1) + i % 12 + 1).ToString(CultureInfo.InvariantCulture)),
                S("i:bip:-1006900", "Name", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => new[] { "Office", "Meeting", "Corridor", "WC", "Store", "Kitchen", "Reception", "Plant" }[i % 8]),
                S("i:bip:-1006904", "Department", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => i % 3 == 0 ? "Sales" : i % 3 == 1 ? "Engineering" : "Shared"),
                S("i:bip:-1006902", "Area", ColumnKind.ReadOnly, ValueKind.Number, "Dimensions", (e, i) => (8 + (i * 13) % 60).ToString(CultureInfo.InvariantCulture) + ".40 m²"),
                S("i:bip:-1006903", "Occupancy", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => i % 8 < 2 ? "B" : ""),
                S("i:bip:-1010106", "Comments", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => ""),
                S("i:bip:-1006905", "Base Finish", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => "Vinyl"),
            });
            Add("Furniture", 310, false, new[] { ("Desk", "1600 x 800mm"), ("Chair-Task", "Standard"), ("Table-Round", "1200mm Diameter"), ("Storage-Cabinet", "1000 x 450mm") }, common, Array.Empty<Spec>());
            Add("Floors", 12, false, new[] { ("Floor", "Concrete 250mm"), ("Floor", "Raised Access 150mm") }, common, Array.Empty<Spec>());
            Add("Structural Columns", 64, false, new[] { ("Concrete-Rectangular-Column", "400 x 400mm") }, common, Array.Empty<Spec>());
            Add("Ducts", 420, false, new[] { ("Rectangular Duct", "Mitered Elbows / Taps") }, common, Array.Empty<Spec>());
            Add("Pipes", 380, false, new[] { ("Pipe Types", "Copper"), ("Pipe Types", "PVC - DWV") }, common, Array.Empty<Spec>());
            Add("Lighting Fixtures", 156, false, new[] { ("Troffer", "600 x 600mm - 4 Lamp") }, common, Array.Empty<Spec>());
            Add("Plumbing Fixtures", 40, false, new[] { ("WC-Wall Hung", "Standard"), ("Sink-Vanity", "Round") }, common, Array.Empty<Spec>());
            Add("Generic Models", 18, false, new[] { ("Plinth", "Default") }, common, Array.Empty<Spec>());

            var notes = new List<Spec> { S("i:bip:-1010106", "Comments", ColumnKind.Instance, ValueKind.Text, "Identity Data", (e, i) => "") };
            Add("Text Notes", 90, true, new[] { ("Text", "2.5mm Arial") }, notes, Array.Empty<Spec>());
            Add("Dimensions", 260, true, new[] { ("Linear Dimension Style", "Diagonal - 2.5mm Arial") }, notes, Array.Empty<Spec>());
            Add("Room Tags", 48, true, new[] { ("Room Tag", "Name and Number") }, notes, Array.Empty<Spec>());
            Add("Door Tags", 86, true, new[] { ("Door Tag", "Standard") }, notes, Array.Empty<Spec>());
            Add("Grids", 14, true, new[] { ("Grid", "6.5mm Bubble") }, notes, Array.Empty<Spec>());
            Add("Levels", 5, true, new[] { ("Level", "8mm Head") }, notes, Array.Empty<Spec>());

            _categories.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));

            foreach (var (name, cat) in new[] { ("Single-Flush", "Doors"), ("Double-Glass", "Doors"), ("Single-Flush Vision", "Doors"), ("Fixed", "Windows"), ("Casement 3x3", "Windows"), ("Desk", "Furniture"), ("Chair-Task", "Furniture"), ("Table-Round", "Furniture"), ("Storage-Cabinet", "Furniture"), ("Troffer", "Lighting Fixtures"), ("WC-Wall Hung", "Plumbing Fixtures"), ("Sink-Vanity", "Plumbing Fixtures"), ("M_Concrete-Rectangular-Column", "Structural Columns"), ("Plinth", "Generic Models"), ("A1 Metric", "Title Blocks") })
                _families.Add(new NamedItem(_next++, name, "family", cat));
            foreach (var e in _elements.Values.GroupBy(x => x.TypeId).Select(g => g.First()))
                _types.Add(new NamedItem(e.TypeId, e.Type.Length == 0 ? e.Family : e.Type, "type|" + e.Family, e.Category.Name + " · " + e.Family));
            foreach (var level in LevelNames)
            {
                _views.Add(new NamedItem(_next++, level, "view|FloorPlan", "FloorPlan"));
                _views.Add(new NamedItem(_next++, level, "view|CeilingPlan", "CeilingPlan"));
                _views.Add(new NamedItem(_next++, level + " - Furniture", "view|FloorPlan", "FloorPlan"));
            }
            foreach (var v in new[] { "{3D}", "North Elevation", "South Elevation", "East Elevation", "West Elevation", "Section 1", "Section 2", "Stair Detail", "Door Schedule", "Room Schedule" })
                _views.Add(new NamedItem(_next++, v, "view|Other", v.Contains("Schedule") ? "Schedule" : v.Contains("Elevation") ? "Elevation" : v.Contains("Section") || v.Contains("Detail") ? "Section" : "ThreeD"));
            _views.Add(new NamedItem(_next++, "Arch Plan 1:100", "view|FloorPlan|template", "Template · FloorPlan"));
            var sheetNames = new[] { ("A-000", "Cover Sheet"), ("A-101", "Ground Floor Plan"), ("A-102", "First Floor Plan"), ("A-103", "Second Floor Plan"), ("A-201", "Elevations"), ("A-301", "Sections"), ("A-601", "Door Schedule") };
            foreach (var (n, t) in sheetNames)
            {
                _sheets.Add(new NamedItem(_next++, t, "sheet|" + n, n));
                _sheetNumbers.Add(n);
            }

            // A selection of doors on level 1, in pick order.
            SelectionIds.AddRange(_elements.Values.Where(e => e.Category.Name == "Doors" && e.Level == "Level 1").Select(e => e.Id).Take(14).Reverse());
        }

        private static string SampleDiscipline(string name)
        {
            var key = "OST_" + name.Replace(" ", "");
            var d = CamelRoots.Core.Frame.Disciplines.Of(key);
            if (d != CamelRoots.Core.Frame.Disciplines.General) return d;
            if (name.StartsWith("Duct", StringComparison.Ordinal) || name.StartsWith("Air", StringComparison.Ordinal) || name == "Mechanical Equipment") return CamelRoots.Core.Frame.Disciplines.Mechanical;
            if (name.StartsWith("Pipe", StringComparison.Ordinal) || name == "Plumbing Fixtures" || name == "Sprinklers") return CamelRoots.Core.Frame.Disciplines.Piping;
            if (name.StartsWith("Electrical", StringComparison.Ordinal) || name.StartsWith("Lighting", StringComparison.Ordinal) || name.StartsWith("Cable", StringComparison.Ordinal)) return CamelRoots.Core.Frame.Disciplines.Electrical;
            if (name.StartsWith("Structural", StringComparison.Ordinal)) return CamelRoots.Core.Frame.Disciplines.Structure;
            return d;
        }

        private static Spec S(string key, string name, ColumnKind kind, ValueKind vk, string group, Func<Elem, int, string?> value) =>
            new Spec(key, name, kind, vk, group, value);

        private void Add(string name, int count, bool annotation, (string Family, string Type)[] types, List<Spec> common, Spec[] own)
        {
            var c = new CategoryInfo(-2000000 - _categories.Count, name, annotation) { Discipline = SampleDiscipline(name) };
            _categories.Add(c);
            var specs = new List<Spec>();
            foreach (var s in own.Concat(common))
                if (specs.All(x => x.Key != s.Key)) specs.Add(s);
            _specs[c.Id] = specs;

            var typeIds = types.Select(_ => _next++).ToArray();
            for (int i = 0; i < count; i++)
            {
                int t = (i * 7 + i / 5) % types.Length;
                var level = LevelNames[Math.Min(LevelNames.Length - 1, i * LevelNames.Length / Math.Max(1, count))];
                double x = (i * 37 % 61) * 1.8, y = (i * 53 % 29) * 2.4;
                var e = new Elem
                {
                    Id = _next++,
                    Category = c,
                    Family = types[t].Family,
                    Type = types[t].Type,
                    TypeId = typeIds[t],
                    Level = level,
                    At = annotation ? (Point2?)null : new Point2(x, y),
                    InView = level == "Level 1" || annotation,
                };
                c.Elements.Add(e.Id);
                _elements[e.Id] = e;
                if (!_typeValues.TryGetValue(e.TypeId, out var tv)) _typeValues[e.TypeId] = tv = new Dictionary<string, string?>(StringComparer.Ordinal);
                foreach (var s in specs)
                {
                    if (s.Key.StartsWith("t:", StringComparison.Ordinal)) { if (!tv.ContainsKey(s.Key)) tv[s.Key] = s.Value(e, i); }
                    else e.Values[s.Key] = s.Value(e, i);
                }
            }
        }

        private string? ValueOf(Elem e, string key)
        {
            if (key.StartsWith("t:", StringComparison.Ordinal))
                return _typeValues.TryGetValue(e.TypeId, out var tv) && tv.TryGetValue(key, out var v) ? v : null;
            return e.Values.TryGetValue(key, out var iv) ? iv : null;
        }

        // ── IModel ──

        private string _title = "Riverside Office - Central";
        private HashSet<string>? _onlyCategories;
        public string Title => _title;
        public IReadOnlyList<long> Selection => IsReadOnly ? (IReadOnlyList<long>)Array.Empty<long>() : SelectionIds;
        public bool IsReadOnly { get; private set; }

        private static readonly (long Id, string Name, int Instances, string[] Categories)[] SampleLinks =
        {
            (900001, "Riverside Office - Structure", 1, new[] { "Structural Columns", "Floors", "Walls" }),
            (900002, "Riverside Office - MEP", 2, new[] { "Ducts", "Pipes", "Lighting Fixtures", "Plumbing Fixtures" }),
        };

        public List<LinkSource> Links() =>
            IsReadOnly ? new List<LinkSource>() : SampleLinks.Select(l => new LinkSource(l.Id, l.Name, l.Instances)).ToList();

        public IModel? OpenLink(long linkId)
        {
            foreach (var l in SampleLinks)
                if (l.Id == linkId)
                    return new SampleModel { _title = l.Name, IsReadOnly = true, _onlyCategories = new HashSet<string>(l.Categories) };
            return null;
        }

        public List<CategoryInfo> Categories(Scope scope, bool includeAnnotation)
        {
            var result = new List<CategoryInfo>();
            var selected = new HashSet<long>(SelectionIds);
            foreach (var c in _categories)
            {
                if (c.IsAnnotation && !includeAnnotation) continue;
                if (_onlyCategories != null && !_onlyCategories.Contains(c.Name)) continue;
                if (IsReadOnly) scope = Scope.WholeModel;
                var copy = new CategoryInfo(c.Id, c.Name, c.IsAnnotation);
                foreach (var id in c.Elements)
                {
                    var e = _elements[id];
                    if (scope == Scope.Selection && !selected.Contains(id)) continue;
                    if (scope == Scope.ActiveView && !e.InView) continue;
                    copy.Elements.Add(id);
                }
                if (copy.Count > 0) result.Add(copy);
            }
            return result;
        }

        public Dictionary<long, string> Labels(IReadOnlyList<long> ids, bool byType)
        {
            var map = new Dictionary<long, string>();
            foreach (var id in ids)
                if (_elements.TryGetValue(id, out var e))
                    map[id] = byType ? e.Family + ": " + e.Type : e.Category.Name == "Rooms" ? (100 + (int)(id % 40)).ToString(CultureInfo.InvariantCulture) + " - " + e.Type : e.Type + " " + id.ToString(CultureInfo.InvariantCulture);
            return map;
        }

        public List<ParamInfo> Parameters(CategoryInfo category, int sample = 400) =>
            _specs.TryGetValue(category.Id, out var specs)
                ? specs.Select(s => new ParamInfo(s.Key, s.Name, s.Kind, s.ValueKind, s.Group, s.Key.StartsWith("t:", StringComparison.Ordinal)))
                       .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList()
                : new List<ParamInfo>();

        public ParamTable Read(string tableName, IReadOnlyList<long> ids, IReadOnlyList<ParamColumn> columns, Action<double>? progress = null)
        {
            var table = new ParamTable(tableName);
            table.Columns.Add(TableWorkbook.IdColumn());
            table.Columns.Add(new ParamColumn("@category", "Category", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn("@family", "Family", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn("@type", "Type", ColumnKind.Identity));
            foreach (var c in columns) if (table.IndexOfKey(c.Key) < 0) table.Columns.Add(c);
            foreach (var id in ids)
            {
                if (!_elements.TryGetValue(id, out var e)) continue;
                var values = new string?[table.Columns.Count];
                values[0] = id.ToString(CultureInfo.InvariantCulture);
                values[1] = e.Category.Name;
                values[2] = e.Family;
                values[3] = e.Type;
                for (int c = 4; c < values.Length; c++) values[c] = ValueOf(e, table.Columns[c].Key);
                table.Rows.Add(new ParamRow(id, e.TypeId, values));
            }
            return table;
        }

        public ParamTable CurrentFor(ParamTable edited)
        {
            if (edited.IndexOfKey("@count") >= 0)
                return ReadTypes(edited.Name, edited.Rows.Select(r => r.ElementId).ToList(), edited.Columns.Where(c => c.Key.StartsWith("t:", StringComparison.Ordinal)).ToList());
            var columns = new List<ParamColumn>();
            var ids = edited.Rows.Select(r => r.ElementId).Where(_elements.ContainsKey).ToList();
            var specs = ids.Select(i => _elements[i].Category.Id).Distinct().SelectMany(c => _specs[c]).ToList();
            foreach (var c in edited.Columns)
            {
                if (c.Key.StartsWith("@", StringComparison.Ordinal)) continue;
                var s = specs.FirstOrDefault(x => x.Key == c.Key) ?? specs.FirstOrDefault(x => string.Equals(x.Name, c.Name, StringComparison.CurrentCultureIgnoreCase));
                if (s != null) columns.Add(new ParamColumn(s.Key, c.Name, s.Kind, s.ValueKind));
            }
            return Read(edited.Name, ids, columns);
        }

        public WriteResult Apply(IReadOnlyList<CellChange> changes, string undoName, Action<double>? progress = null)
        {
            var result = new WriteResult();
            foreach (var c in changes)
            {
                if ((c.IsType || !_elements.ContainsKey(c.TargetId)) && _typeValues.TryGetValue(c.TargetId, out var tv)) { tv[c.Column.Key] = c.NewValue; result.Written++; }
                else if (_elements.TryGetValue(c.TargetId, out var e)) { e.Values[c.Column.Key] = c.NewValue; result.Written++; }
                else result.Failures.Add(c.Table + " row " + c.SourceRow + ": the element no longer exists.");
            }
            return result;
        }

        public void Report(string title, string text) => MessageBox.Show(text, title);

        private sealed class Reader_ : IElementReader
        {
            private readonly SampleModel _m;
            private Elem? _e;
            public Reader_(SampleModel m) { _m = m; }
            public IElementReader For(long id) { _m._elements.TryGetValue(id, out _e); return this; }
            public string Family(long id) => _m._elements.TryGetValue(id, out var e) ? e.Family : "";
            public string Type(long id) => _m._elements.TryGetValue(id, out var e) ? e.Type : "";

            public bool TryGet(string parameter, out string? value)
            {
                value = null;
                var e = _e;
                if (e == null) return false;
                switch (parameter)
                {
                    case Pseudo.Category: value = e.Category.Name; return true;
                    case Pseudo.Family: value = e.Family; return true;
                    case Pseudo.Type: value = e.Type; return true;
                    case Pseudo.FamilyAndType: value = e.Family + ": " + e.Type; return true;
                    case Pseudo.Level: value = e.Level; return true;
                    case Pseudo.Id: value = e.Id.ToString(CultureInfo.InvariantCulture); return true;
                }
                var spec = _m._specs[e.Category.Id].FirstOrDefault(s => s.Name == parameter);
                if (spec == null) return false;
                value = _m.ValueOf(e, spec.Key);
                return value != null;
            }
        }

        public IElementReader Reader() => new Reader_(this);
        public void Select(IReadOnlyCollection<long> ids) { SelectionIds.Clear(); SelectionIds.AddRange(ids); }
        public string Isolate(IReadOnlyCollection<long> ids) => "Level 1 - Floor Plan";
        public void Colour(IReadOnlyList<KeyValuePair<Rgb, List<long>>> groups) { }
        public void ResetColours(IReadOnlyCollection<long> ids) { }

        public List<Located> Locate(CategoryInfo category) =>
            category.Elements.Select(id => _elements[id]).Select(e => new Located(e.Id, e.At, e.Level)).ToList();

        public Dictionary<long, string?> Values(IReadOnlyList<long> ids, string key) =>
            ids.ToDictionary(id => id, id => _elements.TryGetValue(id, out var e) ? ValueOf(e, key) : null);

        public HashSet<string> TakenValues(CategoryInfo category, string key, ICollection<long> run)
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var full = _categories.FirstOrDefault(c => c.Id == category.Id);
            if (full == null) return taken;
            foreach (var id in full.Elements)
            {
                if (run.Contains(id)) continue;
                var v = ValueOf(_elements[id], key);
                if (!string.IsNullOrEmpty(v)) taken.Add(v!);
            }
            return taken;
        }

        public IReadOnlyList<string> NumberKeys { get; } = new[] { "i:bip:-1006901", "i:bip:-1001203" };

        public List<NamedItem> Nameables(NameKind kind) => (kind switch
        {
            NameKind.Families => _families,
            NameKind.Types => _types,
            NameKind.Views => _views,
            _ => _sheets,
        }).ToList();

        public WriteResult Rename(IReadOnlyList<KeyValuePair<long, string>> order, string undoName)
        {
            var result = new WriteResult();
            foreach (var list in new[] { _families, _types, _views, _sheets })
                for (int i = 0; i < list.Count; i++)
                    foreach (var kv in order)
                        if (list[i].Id == kv.Key)
                        {
                            list[i] = new NamedItem(kv.Key, kv.Value, list[i].Scope, list[i].Category);
                            result.Written++;
                        }
            return result;
        }

        public List<KeyValuePair<string, long>> TitleBlocks() => new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("A1 Metric: A1", 900001),
            new KeyValuePair<string, long>("A0 Metric: A0", 900002),
            new KeyValuePair<string, long>("A3 Metric: A3", 900003),
        };

        public HashSet<string> SheetNumbers() => new HashSet<string>(_sheetNumbers, StringComparer.OrdinalIgnoreCase);

        public SheetsMade CreateSheets(IReadOnlyList<SheetEntry> entries, long titleBlockId, bool placeholders = false, Action<double>? progress = null)
        {
            foreach (var e in entries)
            {
                _sheetNumbers.Add(e.Number);
                _sheets.Add(new NamedItem(_next++, e.Name, "sheet|" + e.Number, e.Number));
            }
            return new SheetsMade { Made = entries.Count, Placed = entries.Count(e => e.ViewId > 0 && !placeholders) };
        }
    }
}
