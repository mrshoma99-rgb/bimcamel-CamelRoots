using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel : ISmartFilterModel
    {
        // ── Smart Filter ──
        // Ids: containers 820000+, reference planes 830000+, rule filters 840000+, saved selections 850000+.

        private readonly Dictionary<long, string> _textValues = new Dictionary<long, string>();
        private List<SavedSelectionItem>? _selections;

        public List<ElementKey> Describe(IReadOnlyCollection<long> ids)
        {
            var list = new List<ElementKey>(ids.Count);
            foreach (var id in ids)
            {
                if (!_elements.TryGetValue(id, out var e)) continue;
                // Plinths stand in for an in-place reception desk.
                bool inPlace = e.Family == "Plinth" || (e.Category.Name == "Furniture" && e.Family == "Table-Round" && e.Type.StartsWith("1200", StringComparison.Ordinal));
                var family = e.Family == "Plinth" ? "Reception Desk" : e.Family;
                list.Add(new ElementKey(e.Id, e.Category.Name, family, e.Type, inPlace));
            }
            return list;
        }

        private static int LevelIndex(string level) { int i = Array.IndexOf(LevelNames, level); return i < 0 ? 0 : i; }

        public List<ContainerItem> Containers(ContainerKind kind, Scope scope)
        {
            var list = new List<ContainerItem>();
            switch (kind)
            {
                case ContainerKind.Rooms:
                case ContainerKind.Spaces:
                    foreach (var r in Rooms())
                        list.Add(new ContainerItem { Id = kind == ContainerKind.Rooms ? r.Id : r.Id + 20000, Number = r.Number, Name = r.Name, Level = r.Level });
                    break;
                case ContainerKind.Areas:
                    long id = 820500;
                    for (int l = 0; l < LevelNames.Length - 1; l++)
                    {
                        list.Add(new ContainerItem { Id = id++, Number = (l + 1).ToString(CultureInfo.InvariantCulture), Name = "Gross Area", Level = LevelNames[l] });
                        list.Add(new ContainerItem { Id = id++, Number = (l + 1) + "N", Name = "Net Lettable Area", Level = LevelNames[l] });
                    }
                    break;
                case ContainerKind.Mass:
                    list.Add(new ContainerItem { Id = 820600, Number = "", Name = "Mass - Podium", Level = LevelNames[0] });
                    list.Add(new ContainerItem { Id = 820601, Number = "", Name = "Mass - Tower", Level = LevelNames[1] });
                    break;
                case ContainerKind.Zones:
                    list.Add(new ContainerItem { Id = 820700, Number = "1", Name = "Open Plan Zone", Level = LevelNames[1] });
                    list.Add(new ContainerItem { Id = 820701, Number = "2", Name = "Core and Circulation", Level = LevelNames[1] });
                    break;
                case ContainerKind.ScopeBox:
                    foreach (var s in ScopeBoxes())
                        list.Add(new ContainerItem { Id = s.Value, Number = "", Name = s.Key, Level = "" });
                    break;
            }
            return list;
        }

        public Dictionary<long, List<long>> Contained(ContainerKind kind, IReadOnlyCollection<long> containers, IReadOnlyCollection<long> elements)
        {
            var ids = containers.OrderBy(c => c).ToList();
            var result = ids.ToDictionary(c => c, c => new List<long>());
            if (ids.Count == 0) return result;
            foreach (var el in elements.OrderBy(x => x))
            {
                if (!_elements.TryGetValue(el, out var e) || e.Category.IsAnnotation) continue;
                // Rooms, spaces and areas only hold elements on their own level; keep the rule stable by id.
                int n = ids.Count;
                int first = (int)(el % n);
                result[ids[first]].Add(el);
                if (el % 10 == 0 && n > 1) result[ids[(first + 1) % n]].Add(el); // a few sit in two containers
            }
            return result;
        }

        public List<LevelRef> LevelRefs()
        {
            var list = new List<LevelRef>();
            for (int i = 0; i < LevelNames.Length; i++)
                list.Add(new LevelRef { Kind = LevelRefKind.Level, Name = LevelNames[i], Id = 600000 + i, ElevationMm = i * 3500.0 });
            list.Add(new LevelRef { Kind = LevelRefKind.ReferencePlane, Name = "Datum +1000", Id = 830001, ElevationMm = 1000 });
            list.Add(new LevelRef { Kind = LevelRefKind.ReferencePlane, Name = "", Id = 830002, ElevationMm = 5250 });
            return list.OrderBy(r => r.ElevationMm).ToList();
        }

        public Dictionary<long, KeyValuePair<double, double>> Heights(IReadOnlyCollection<long> ids)
        {
            var result = new Dictionary<long, KeyValuePair<double, double>>();
            foreach (var id in ids)
            {
                if (!_elements.TryGetValue(id, out var e) || e.Category.IsAnnotation) continue;
                double b = LevelIndex(e.Level) * 3500.0;
                double bottom = b, top;
                switch (e.Category.Name)
                {
                    case "Doors": top = b + 2100; break;
                    case "Windows": bottom = b + 900; top = b + 2100; break;
                    case "Furniture": top = b + 750; break;
                    case "Walls": top = b + 3500; break;
                    case "Floors": bottom = b - 250; top = b; break;
                    case "Structural Columns": top = b + 3500; break;
                    case "Rooms": top = b + 3500; break;
                    case "Lighting Fixtures": bottom = b + 3000; top = b + 3050; break;
                    case "Ducts": bottom = b + 2700; top = b + 3000; break;
                    case "Pipes": bottom = b + 2600; top = b + 2700; break;
                    case "Plumbing Fixtures": top = b + 850; break;
                    default: top = b + 1000; break;
                }
                result[id] = new KeyValuePair<double, double>(bottom, top);
            }
            return result;
        }

        private static readonly (long Id, string Name, string[] Categories)[] RuleDefs =
        {
            (840001, "Fire Rated Doors", new[] { "Doors" }),
            (840002, "Interior Walls", new[] { "Walls" }),
            (840003, "Exterior Walls", new[] { "Walls" }),
            (840004, "Glazing", new[] { "Windows", "Doors" }),
        };

        public List<RuleFilterItem> RuleFilters()
        {
            var list = new List<RuleFilterItem>();
            foreach (var d in RuleDefs)
            {
                var f = new RuleFilterItem { Id = d.Id, Name = d.Name };
                foreach (var c in _categories.Where(c => d.Categories.Contains(c.Name))) f.Categories.Add(c.Id);
                list.Add(f);
            }
            return list;
        }

        public HashSet<long> Passing(long filterId, IReadOnlyCollection<long> elements)
        {
            var set = new HashSet<long>();
            foreach (var id in elements)
            {
                if (!_elements.TryGetValue(id, out var e)) continue;
                bool ok;
                switch (filterId)
                {
                    case 840001: ok = e.Category.Name == "Doors" && e.Id % 3 != 0; break;
                    case 840002: ok = e.Category.Name == "Walls" && e.Type.StartsWith("Interior", StringComparison.Ordinal); break;
                    case 840003: ok = e.Category.Name == "Walls" && !e.Type.StartsWith("Interior", StringComparison.Ordinal); break;
                    case 840004: ok = (e.Category.Name == "Windows" || (e.Category.Name == "Doors" && e.Family.Contains("Glass"))) && e.Id % 5 != 0; break;
                    default: ok = false; break;
                }
                if (ok) set.Add(id);
            }
            return set;
        }

        private List<SavedSelectionItem> SelectionList()
        {
            if (_selections != null) return _selections;
            _selections = new List<SavedSelectionItem>();
            long id = 850001;
            foreach (var (name, cat, take) in new[] { ("Level 1 doors for review", "Doors", 14), ("Client change 04", "Windows", 9), ("Coordination clashes", "Ducts", 22) })
            {
                var s = new SavedSelectionItem { Id = id++, Name = name };
                s.Ids.AddRange(_elements.Values.Where(e => e.Category.Name == cat).OrderBy(e => e.Id).Take(take).Select(e => e.Id));
                _selections.Add(s);
            }
            return _selections;
        }

        public List<SavedSelectionItem> Selections() => SelectionList().ToList();

        public WriteResult SaveSelection(string name, IReadOnlyCollection<long> ids)
        {
            var all = SelectionList();
            var existing = all.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
                all.Add(existing = new SavedSelectionItem { Id = 850001 + all.Count, Name = name });
            existing.Ids.Clear();
            existing.Ids.AddRange(ids);
            return new WriteResult { Written = ids.Count };
        }

        public WriteResult SetText(string parameter, IReadOnlyDictionary<long, string> values)
        {
            foreach (var kv in values) _textValues[kv.Key] = kv.Value;
            return new WriteResult { Written = values.Count };
        }

        public List<KeyValuePair<string, long>> ColourableViews() =>
            Views().Where(v => !v.IsTemplate && !v.IsSheet && (v.Kind == "Floor Plan" || v.Kind == "Ceiling Plan" || v.Kind == "3D View"))
                .Take(8).Select(v => new KeyValuePair<string, long>(v.Kind == "Ceiling Plan" ? v.Name + " (RCP)" : v.Name, v.Id)).ToList();

        public void Show(IReadOnlyCollection<long> ids) { }

        public long ActiveViewId => ActiveView;

        public WriteResult ColourIn(IReadOnlyCollection<long> views, IReadOnlyList<KeyValuePair<Rgb, List<long>>> groups, bool edges) =>
            new WriteResult { Written = groups.Sum(g => g.Value.Count) * Math.Max(1, views.Count) };

        public WriteResult ResetColoursIn(IReadOnlyCollection<long> views, IReadOnlyCollection<long> ids) =>
            new WriteResult { Written = ids.Count * Math.Max(1, views.Count) };
    }
}

namespace CamelRoots.Studio
{
    using CamelRoots.Core.Numbering;

    internal sealed partial class SampleModel
    {
        public Dictionary<long, Rect2> PlanBoxes(IReadOnlyCollection<long> ids)
        {
            var map = new Dictionary<long, Rect2>(ids.Count);
            foreach (var id in ids)
                if (_elements.TryGetValue(id, out var e) && e.At != null)
                    map[id] = new Rect2(e.At.Value.X - 1.5, e.At.Value.Y - 1.5, e.At.Value.X + 1.5, e.At.Value.Y + 1.5);
            return map;
        }
    }
}
