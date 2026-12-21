using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Families;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel
    {
        // ── Family library ──

        public int RevitYear => 2027;

        private List<FamilyTypeRow>? _familyTypes;

        public List<FamilyTypeRow> FamilyTypes(Scope scope, bool includeLinks)
        {
            if (_familyTypes == null)
            {
                _familyTypes = new List<FamilyTypeRow>();
                long id = 671000;
                for (int i = 0; i < SampleFamilies.Length; i++)
                    foreach (var t in SampleFamilies[i].Types)
                        _familyTypes.Add(new FamilyTypeRow { FamilyId = 670000 + i, TypeId = id++, Family = SampleFamilies[i].Family, Type = t, Category = SampleFamilies[i].Category, Kind = FamilyKind.Loadable });
                foreach (var (f, t, c) in new[] { ("M_Door Tag", "Standard", "Door Tags"), ("M_Room Tag", "Room Tag With Area", "Room Tags"), ("M_Section Head", "Filled", "Section Marks") })
                    _familyTypes.Add(new FamilyTypeRow { FamilyId = id + 500, TypeId = id++, Family = f, Type = t, Category = c, Kind = FamilyKind.Loadable });
                foreach (var (f, t, c) in new[] { ("Basic Wall", "Generic - 200mm", "Walls"), ("Basic Wall", "Exterior - Brick on Block", "Walls"), ("Floor", "Concrete 250mm", "Floors"), ("Basic Roof", "Timber Rafter 300mm", "Roofs") })
                    _familyTypes.Add(new FamilyTypeRow { FamilyId = -1, TypeId = id++, Family = f, Type = t, Category = c, Kind = FamilyKind.System });
                _familyTypes.Add(new FamilyTypeRow { FamilyId = id, TypeId = id++, Family = "WC Pod", Type = "WC Pod", Category = "Model Groups", Kind = FamilyKind.ModelGroup });
            }
            var list = _familyTypes.ToList();
            if (includeLinks)
                list.AddRange(new[] { ("Structural Column", "UC 305x305x97", "Structural Columns"), ("Beam", "UB 406x178x60", "Structural Framing") }
                    .Select((x, i) => new FamilyTypeRow { FamilyId = 690000 + i, TypeId = 691000 + i, Family = x.Item1, Type = x.Item2, Category = x.Item3, Kind = FamilyKind.Loadable, Link = "Structure.rvt", LinkId = 9001 }));
            return list;
        }

        public WriteResult RenameFamilyNames(IReadOnlyList<KeyValuePair<long, string>> renames) => new WriteResult { Written = renames.Count };

        public WriteResult ExportFamilies(IReadOnlyList<ExportTarget> rows, LibraryPrefs prefs, Action<double>? progress = null) => new WriteResult { Written = rows.Count };

        public Dictionary<string, int> FileYears(IReadOnlyList<string> paths) =>
            paths.ToDictionary(p => p, p => p.Contains("Casework") ? 2026 : p.Contains("Legacy") ? 2021 : 2024, StringComparer.OrdinalIgnoreCase);

        public WriteResult LoadFamilies(IReadOnlyList<string> paths, Action<double>? progress = null) => new WriteResult { Written = paths.Count };

        public bool IsWorkshared => true;

        private readonly List<KeyValuePair<string, long>> _worksets = new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("Shared Levels and Grids", 1),
            new KeyValuePair<string, long>("Workset1", 2),
            new KeyValuePair<string, long>("A-Doors", 3),
            new KeyValuePair<string, long>("A-Furniture", 4),
            new KeyValuePair<string, long>("A-Walls", 5),
        };

        public List<KeyValuePair<string, long>> Worksets() => _worksets.ToList();

        public WriteResult CreateWorkset(string name) { _worksets.Add(new KeyValuePair<string, long>(name, _worksets.Count + 1)); return new WriteResult { Written = 1 }; }

        public WriteResult RenameWorkset(long id, string name)
        {
            int i = _worksets.FindIndex(w => w.Value == id);
            if (i >= 0) _worksets[i] = new KeyValuePair<string, long>(name, id);
            return new WriteResult { Written = 1 };
        }

        public List<WorksetRow> ElementWorksets(Scope scope, IReadOnlyCollection<long> categories)
        {
            var cats = new HashSet<long>(categories);
            return _elements.Values.Where(e => cats.Contains(e.Category.Id)).Take(400)
                .Select((e, i) => new WorksetRow { Id = e.Id, Category = e.Category.Name, Family = e.Category.Name == "Doors" ? (i % 3 == 0 ? "Fire Door 60" : "Single-Flush") : e.Category.Name, Type = "Type " + (i % 4 + 1), Level = e.Level, Workset = i % 5 == 0 ? 3 : 2 })
                .ToList();
        }

        public WriteResult SetWorksets(IReadOnlyList<KeyValuePair<long, long>> elementToWorkset) => new WriteResult { Written = elementToWorkset.Count };

        public Dictionary<long, HealthResult> CheckHealth(IReadOnlyList<FamilyTypeRow> types, Action<double>? progress, Func<bool> cancelled)
        {
            var map = new Dictionary<long, HealthResult>();
            int i = 0;
            foreach (var t in types.Where(t => t.Kind == FamilyKind.Loadable))
            {
                var r = new HealthResult { SizeMb = 0.3 + (i * 37 % 23) / 10.0 };
                if (i % 5 == 1) r.Warnings.Add("Line in Elevation view is slightly off axis and may cause inaccuracies.");
                if (i % 7 == 3) { r.Errors.Add("File not found: C:\\Library\\Old\\" + t.Family + ".rfa"); r.SizeMb = null; }
                map[t.TypeId] = r;
                i++;
            }
            return map;
        }

        // ── Project Standards ──

        public List<OpenProject> OpenProjects() => new List<OpenProject>
        {
            new OpenProject { Key = "Office Block - Central", Title = "Office Block - Central", IsActive = true },
            new OpenProject { Key = "Office Block - Fit-out", Title = "Office Block - Fit-out" },
            new OpenProject { Key = "BIMCamel Template 2027", Title = "BIMCamel Template 2027" },
        };

        public List<StandardItem> StandardItems(string project)
        {
            var list = new List<StandardItem>();
            long id = 880000;
            void Add(string group, params string[] names) { foreach (var n in names) list.Add(new StandardItem { Id = id++, Group = group, Name = n }); }
            Add("Families: Doors", "Single-Flush", "Single-Flush Vision", "Double-Glass");
            Add("Families: Windows", "Fixed", "Casement 3x3");
            Add("Families: Furniture", "Desk", "Chair-Task");
            Add("System Types: Walls", "Generic - 200mm", "Exterior - Brick on Block", "Interior - 138mm Partition");
            Add("System Types: Floors", "Concrete 250mm", "Timber Joist 225mm");
            Add("View Templates", "Arch Plan 1:100", "Arch Furniture 1:50", "Arch RCP 1:100", "Arch Section 1:50");
            Add("Sheets", "A-101 - Ground Floor Plan", "A-102 - First Floor Plan", "A-201 - Elevations");
            Add("Schedules", "Door Schedule", "Room Schedule", "Window Schedule");
            Add("Drafting Views", "Typical Details", "Stair Detail");
            Add("Legends", "Wall Types Legend");
            Add("Filters", "Fire Rated Walls", "Existing", "Demolished");
            Add("Scope Boxes", "Scope Box - Building", "Scope Box - Core");
            Add("Text Types", "2.5mm Arial", "3.5mm Arial", "5mm Arial Bold");
            Add("Materials", "Concrete - Cast In Situ", "Brick, Common", "Glass");
            return list;
        }

        public WriteResult RenameStandards(string project, IReadOnlyList<KeyValuePair<long, string>> renames) => new WriteResult { Written = renames.Count };

        public Dictionary<string, List<long>> Clashes(string source, IReadOnlyList<long> items, IReadOnlyList<string> targets) =>
            targets.ToDictionary(t => t, t => items.Where((x, i) => i % 3 == 0).ToList());

        public WriteResult Transfer(string source, IReadOnlyList<long> items, IReadOnlyList<string> targets, Func<string, long, ClashChoice> onClash, Action<double>? progress = null) =>
            new WriteResult { Written = items.Count * targets.Count };
    }
}
