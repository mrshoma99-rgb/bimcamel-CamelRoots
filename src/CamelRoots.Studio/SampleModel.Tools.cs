using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CamelRoots.Core.Data;
using CamelRoots.Core.Params;
using CamelRoots.Core.Points;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Tables;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    /// <summary>The sample building's views, sheets, parameters, points and schedules.</summary>
    internal sealed partial class SampleModel
    {
        private List<ProjectParam>? _params;
        private List<ViewItem>? _viewItems;
        private List<SheetItem>? _sheetItems;
        private readonly List<CloudItem> _clouds = new List<CloudItem>
        {
            new CloudItem { Id = 950001, Name = "Survey_2026-03_Exterior.rcp", Visible = true, Status = "Loaded", Path = @"S:\Survey\2026-03\Survey_2026-03_Exterior.rcp" },
            new CloudItem { Id = 950002, Name = "Survey_2026-03_Level1.rcp", Visible = true, Status = "Loaded" },
            new CloudItem { Id = 950003, Name = "Survey_2026-03_Roof.rcp", Visible = false, Status = "Loaded" },
            new CloudItem { Id = 950004, Name = "Scan_Plantroom.rcs", Visible = true, Status = "Not found", Path = @"C:\Users\Public\Scans\Scan_Plantroom.rcs" },
        };

        // ── Parameter Manager ──

        public List<ProjectParam> ProjectParameters()
        {
            if (_params != null) return _params;
            var doors = new[] { "Doors" };
            _params = new List<ProjectParam>
            {
                new ProjectParam("BC_Status", true, true, "Text", "General", new[] { "Doors", "Windows", "Walls", "Rooms", "Furniture" }, new Guid("4b6f2c1e-7d2a-4c11-9b1f-5e0a3c2d7a10")),
                new ProjectParam("BC_Fire_Door", false, true, "Yes/No", "Identity Data", doors, Guid.NewGuid()),
                new ProjectParam("BC_Acoustic_Rating", false, true, "Integer", "Identity Data", new[] { "Doors", "Walls" }, Guid.NewGuid()),
                new ProjectParam("BC_Room_Finish", true, true, "Text", "Identity Data", new[] { "Rooms" }, Guid.NewGuid()),
                new ProjectParam("Cost Centre", true, false, "Text", "Identity Data", new[] { "Rooms", "Furniture" }, null),
                new ProjectParam("Supplier Ref", false, false, "Text", "Identity Data", new[] { "Furniture", "Lighting Fixtures", "Plumbing Fixtures" }, null),
                new ProjectParam("Install Date", true, false, "Text", "Construction", new[] { "Ducts", "Pipes", "Lighting Fixtures" }, null),
                new ProjectParam("Load Bearing Check", true, false, "Yes/No", "Structural", new[] { "Walls", "Structural Columns" }, null),
                new ProjectParam("Clear Height", true, false, "Length", "Dimensions", new[] { "Rooms" }, null),
                new ProjectParam("Classification Uniclass", false, true, "Text", "IFC Parameters", new[] { "Doors", "Windows", "Walls", "Floors", "Furniture", "Ducts", "Pipes" }, Guid.NewGuid()),
            };
            return _params;
        }

        public string? SharedParameterFile => @"C:\BIMCamel\Shared Parameters\BIMCamel_SharedParameters.txt";

        public List<SharedDef> ReadSharedFile(string path)
        {
            if (File.Exists(path))
            {
                var file = Core.Params.SharedParameterFile.Load(path);
                return file.Parameters.Select(p => new SharedDef(p.Guid, p.Name, file.Group(p.GroupId)?.Name ?? "", p.DataType)).ToList();
            }
            var sample = new List<SharedDef>();
            foreach (var (g, names) in new[]
            {
                ("BIMCamel", new[] { "BC_Status", "BC_Reviewer", "BC_Review_Date", "BC_Package", "BC_Zone" }),
                ("Doors", new[] { "BC_Fire_Door", "BC_Acoustic_Rating", "BC_Ironmongery_Set", "BC_Door_Leaf_Width", "BC_Vision_Panel" }),
                ("Rooms", new[] { "BC_Room_Finish", "BC_Ceiling_Finish", "BC_Wall_Finish", "BC_Occupant_Count" }),
                ("Classification", new[] { "Classification Uniclass", "Classification OmniClass", "BC_COBie_Category" }),
            })
                foreach (var n in names)
                    sample.Add(new SharedDef(n == "BC_Status" ? new Guid("4b6f2c1e-7d2a-4c11-9b1f-5e0a3c2d7a10") : GuidFor(n), n, g,
                        n.Contains("Width") ? "LENGTH" : n.Contains("Count") || n.Contains("Rating") ? "INTEGER" : n.Contains("Vision") || n.Contains("Fire") ? "YESNO" : "TEXT"));
            return sample;
        }

        private static Guid GuidFor(string name)
        {
            var b = new byte[16];
            for (int i = 0; i < name.Length; i++) b[i % 16] ^= (byte)(name[i] * (i + 7));
            return new Guid(b);
        }

        public List<KeyValuePair<string, long>> BindableCategories() =>
            _categories.Where(c => !c.IsAnnotation).Select(c => new KeyValuePair<string, long>(c.Name, c.Id))
                .Concat(new[] { new KeyValuePair<string, long>("Sheets", -2003100), new KeyValuePair<string, long>("Views", -2000279), new KeyValuePair<string, long>("Project Information", -2003101) })
                .OrderBy(c => c.Key, StringComparer.CurrentCultureIgnoreCase).ToList();

        public List<string> ParameterGroups() => new List<string>
        {
            "Constraints", "Construction", "Data", "Dimensions", "General", "Graphics", "Identity Data", "IFC Parameters", "Materials and Finishes", "Other", "Phasing", "Structural", "Text",
        };

        public WriteResult Bind(string sharedFile, IReadOnlyList<Guid> guids, IReadOnlyList<long> categories, bool instance, string groupLabel)
        {
            var defs = ReadSharedFile(sharedFile).ToDictionary(d => d.Guid);
            var cats = BindableCategories().Where(c => categories.Contains(c.Value)).Select(c => c.Key).ToList();
            var r = new WriteResult();
            foreach (var g in guids)
                if (defs.TryGetValue(g, out var d))
                {
                    ProjectParameters().Add(new ProjectParam(d.Name, instance, true, d.DataType, groupLabel, cats, g));
                    r.Written++;
                }
            return r;
        }

        public WriteResult CreateShared(string sharedFile, IReadOnlyList<NewParameter> items) => new WriteResult { Written = items.Count };

        public WriteResult RemoveParameters(IReadOnlyList<string> names)
        {
            var r = new WriteResult { Written = ProjectParameters().RemoveAll(p => names.Contains(p.Name)) };
            return r;
        }

        public WriteResult ApplyParameters(string sharedFile, string sharedGroup, IReadOnlyList<ParamChange> changes) => new WriteResult { Written = changes.Count };

        // ── Views ──

        public List<ViewItem> Views()
        {
            if (_viewItems != null) return _viewItems;
            var list = new List<ViewItem>();
            var placed = new Dictionary<string, string> { ["Level 0"] = "A-101", ["Level 1"] = "A-102", ["Level 2"] = "A-103" };
            long id = 700000;
            foreach (var level in LevelNames)
            {
                list.Add(new ViewItem { Id = id++, Name = level, Kind = "Floor Plan", Level = level, Template = "Arch Plan 1:100", Sheet = placed.TryGetValue(level, out var s) ? s : "", CanHaveDependents = true, CanHide = true, CanPrint = true });
                list.Add(new ViewItem { Id = id++, Name = level, Kind = "Ceiling Plan", Level = level, Template = level == "Roof" ? "" : "Arch RCP 1:100", CanHaveDependents = true, CanHide = true, CanPrint = true });
                if (level != "Roof") list.Add(new ViewItem { Id = id++, Name = level + " - Furniture", Kind = "Floor Plan", Level = level, Template = "Arch Furniture 1:50", CanHaveDependents = true, CanHide = true, CanPrint = true });
            }
            foreach (var (n, k, sh) in new[] { ("{3D}", "3D View", ""), ("Coordination 3D", "3D View", ""), ("North Elevation", "Elevation", "A-201"), ("South Elevation", "Elevation", "A-201"), ("East Elevation", "Elevation", "A-201"), ("West Elevation", "Elevation", "A-201"),
                ("Section 1", "Section", "A-301"), ("Section 2", "Section", "A-301"), ("Stair Detail", "Detail", ""), ("Door Schedule", "Schedule", "A-601"), ("Room Schedule", "Schedule", ""), ("Window Schedule", "Schedule", ""), ("Wall Types Legend", "Legend", ""), ("Typical Details", "Drafting", "") })
                list.Add(new ViewItem { Id = id++, Name = n, Kind = k, Sheet = sh, CanHaveDependents = k != "Schedule" && k != "Legend" && k != "Drafting" && k != "3D View", CanHide = k != "Schedule", CanPrint = true });
            // Views an earlier run of Room Views made, so the status columns have something to show.
            var made = Rooms().Take(3).ToList();
            for (int r = 0; r < made.Count; r++)
            {
                string stem = made[r].Number + " " + made[r].Name;
                foreach (var side in r == 0 ? new[] { "A", "B", "C", "D" } : r == 1 ? new[] { "A", "B" } : new string[0])
                    list.Add(new ViewItem { Id = id++, Name = stem + " - Elevation " + side, Kind = "Elevation", Level = made[r].Level, CanHide = true, CanPrint = true });
                if (r == 0) list.Add(new ViewItem { Id = id++, Name = stem + " - Plan", Kind = "Floor Plan", Level = made[r].Level, CanHide = true, CanPrint = true });
                if (r == 2) list.Add(new ViewItem { Id = id++, Name = stem + " - 3D", Kind = "3D View", CanHide = true, CanPrint = true });
            }
            foreach (var t in new[] { ("Arch Plan 1:100", "Floor Plan"), ("Arch Furniture 1:50", "Floor Plan"), ("Arch RCP 1:100", "Ceiling Plan"), ("Arch Section 1:50", "Section"), ("Coordination 3D", "3D View") })
                list.Add(new ViewItem { Id = id++, Name = t.Item1, Kind = t.Item2, IsTemplate = true });
            foreach (var s in _sheets)
                list.Add(new ViewItem { Id = s.Id, Name = s.Name, Kind = "Sheet", Sheet = s.Category, IsSheet = true, CanPrint = true, Paper = list.Count % 5 == 0 ? "A0" : list.Count % 3 == 0 ? "A3" : "A1", Orientation = "Landscape", Revision = "P0" + (s.Id % 4 + 1) });
            _viewItems = list;
            return list;
        }

        // ── View Manager ──

        public long ActiveView => 700000;

        public List<string> ViewParameters() => new List<string> { "Title on Sheet", "Scale", "Detail Level", "Phase", "Sheet Number", "Referencing Sheet", "Dependency", "Sub-Discipline" };

        public List<ViewRecord> ViewRecords(IReadOnlyCollection<string> parameters)
        {
            var list = new List<ViewRecord>();
            var views = Views().Where(v => !v.IsSheet).ToList();
            foreach (var v in views)
            {
                var rec = new ViewRecord
                {
                    Id = v.Id, Name = v.Name, Kind = v.Kind, IsTemplate = v.IsTemplate, Template = v.IsTemplate ? "" : v.Template, Sheet = v.Sheet,
                    Discipline = v.Kind == "Schedule" || v.Kind == "Legend" ? "" : v.Name.Contains("Structure") ? "Structural" : "Architectural",
                    Associated = v.IsTemplate ? views.Count(x => x.Template == v.Name) : 0,
                };
                foreach (var p in parameters)
                    rec.Values[p] = p switch
                    {
                        "Title on Sheet" => v.Sheet.Length > 0 ? v.Name.ToUpperInvariant() : "",
                        "Scale" => v.Kind == "Schedule" || v.Kind == "Legend" ? "" : v.Name.Contains("Furniture") ? "1 : 50" : "1 : 100",
                        "Detail Level" => v.Kind == "Schedule" ? "" : "Medium",
                        "Phase" => "New Construction",
                        "Sheet Number" => v.Sheet,
                        "Referencing Sheet" => v.Kind == "Section" ? "A-101" : "",
                        "Dependency" => "Independent",
                        _ => "",
                    };
                list.Add(rec);
            }
            return list;
        }

        public WriteResult ApplyViews(IReadOnlyList<Core.Views.ViewChange> changes, Action<double>? progress = null) => new WriteResult { Written = changes.Count };

        public List<TemplateProperty> TemplateProperties(long template)
        {
            var names = new[] { "View Scale", "Scale Value 1:", "Display Model", "Detail Level", "Parts Visibility", "Phase Filter", "Discipline", "Show Hidden Lines", "Color Scheme Location", "Color Scheme", "Depth Clipping", "Far Clipping", "Underlay Orientation", "View Range", "Orientation", "Phase", "Sun Settings", "Visual Style" };
            var values = new[] { "1 : 100", "100", "Normal", "Medium", "Show Original", "Show All", "Architectural", "By Discipline", "Background", "<none>", "No clip", "No clip", "Look down", "Edit…", "Project North", "New Construction", "<In-session, Lighting>", "Hidden Line" };
            var list = names.Select((n, i) => new TemplateProperty { Id = 900000 + i, Name = n, Value = values[i], Included = i % 7 != 3 }).ToList();
            list.Add(new TemplateProperty { Id = 900100, Name = "V/G Overrides Model", Overrides = "Model categories", Value = "", Included = true });
            list.Add(new TemplateProperty { Id = 900101, Name = "V/G Overrides Annotation", Overrides = "Annotation categories", Value = "", Included = true });
            list.Add(new TemplateProperty { Id = 900102, Name = "V/G Overrides Filters", Overrides = "Filters", Value = "6 filters", Included = true });
            list.Add(new TemplateProperty { Id = 900103, Name = "V/G Overrides Import", Overrides = "Imported categories", Value = "", Included = false });
            list.Add(new TemplateProperty { Id = 900104, Name = "V/G Overrides RVT Links", Overrides = "Revit links", Value = "", Included = true });
            return list;
        }

        public WriteResult TransferTemplate(long origin, IReadOnlyList<long> properties, IReadOnlyList<long> destinations, FilterMerge merge) => new WriteResult { Written = destinations.Count };

        public Dictionary<long, double> LevelElevations() => LevelNames.Select((l, i) => (Id: 600000L + i, Elevation: i * 3500.0)).ToDictionary(x => x.Id, x => x.Elevation);

        public List<ViewRangeRecord> ViewRanges()
        {
            var levels = LevelElevations().Keys.OrderBy(k => k).ToList();
            var list = new List<ViewRangeRecord>();
            foreach (var v in Views().Where(v => (v.Kind == "Floor Plan" || v.Kind == "Ceiling Plan") && !v.IsTemplate))
            {
                int i = Array.IndexOf(LevelNames, v.Level);
                if (i < 0) continue;
                long here = levels[i], above = i + 1 < levels.Count ? levels[i + 1] : -2;
                bool rcp = v.Kind == "Ceiling Plan";
                list.Add(new ViewRangeRecord
                {
                    Id = v.Id, Name = v.Name, Kind = v.Kind, Level = here, FromTemplate = v.Name.Contains("Furniture"),
                    Top = new Core.Views.RangePlane(above, 0),
                    Cut = new Core.Views.RangePlane(here, rcp ? 2300 : 1200),
                    Bottom = new Core.Views.RangePlane(here, rcp ? 2300 : 0),
                    Depth = rcp ? new Core.Views.RangePlane(above, 0) : new Core.Views.RangePlane(here, 0),
                });
            }
            return list;
        }

        public WriteResult SetViewRanges(IReadOnlyList<ViewRangeRecord> ranges) => new WriteResult { Written = ranges.Count };

        public List<KeyValuePair<string, long>> CategoriesOf(IReadOnlyList<long> elements) => new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("Doors", -2000023), new KeyValuePair<string, long>("Furniture", -2000080), new KeyValuePair<string, long>("Walls", -2000011),
        };

        public WriteResult HideCategoriesInViews(IReadOnlyList<long> categories, IReadOnlyList<long> views, bool hide) => new WriteResult { Written = views.Count };

        public List<KeyValuePair<string, long>> Levels() => LevelNames.Select((l, i) => new KeyValuePair<string, long>(l, 600000 + i)).ToList();

        public List<KeyValuePair<string, long>> PlanTypes() => new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("Floor Plan", 610001),
            new KeyValuePair<string, long>("Ceiling Plan", 610002),
            new KeyValuePair<string, long>("Structural Plan", 610003),
            new KeyValuePair<string, long>("Area Plan (Gross Building)", 610004),
        };

        public List<KeyValuePair<string, long>> Templates() =>
            Views().Where(v => v.IsTemplate).Select(v => new KeyValuePair<string, long>(v.Name, v.Id)).ToList();

        public WriteResult CreatePlans(IReadOnlyList<PlanRequest> plans, long templateId)
        {
            var levels = Levels().ToDictionary(l => l.Value, l => l.Key);
            var types = PlanTypes().ToDictionary(t => t.Value, t => t.Key);
            var template = Views().FirstOrDefault(v => v.Id == templateId)?.Name ?? "";
            foreach (var p in plans)
                Views().Add(new ViewItem { Id = _next++, Name = p.Name, Kind = types.TryGetValue(p.ViewType, out var k) ? k : "Floor Plan", Level = levels.TryGetValue(p.Level, out var l) ? l : "", Template = template, CanHaveDependents = true, CanHide = true, CanPrint = true });
            return new WriteResult { Written = plans.Count };
        }

        public WriteResult Duplicate(IReadOnlyList<KeyValuePair<long, string>> views, DuplicateMode mode)
        {
            var byId = Views().ToDictionary(v => v.Id);
            foreach (var kv in views)
                if (byId.TryGetValue(kv.Key, out var v))
                    Views().Add(new ViewItem { Id = _next++, Name = kv.Value, Kind = v.Kind, Level = v.Level, Template = v.Template, CanHaveDependents = mode != DuplicateMode.AsDependent, CanHide = v.CanHide, CanPrint = true });
            return new WriteResult { Written = views.Count };
        }

        public WriteResult ApplyTemplate(IReadOnlyList<long> views, long templateId)
        {
            var name = templateId < 0 ? "" : Views().FirstOrDefault(v => v.Id == templateId)?.Name ?? "";
            int n = 0;
            foreach (var v in Views()) if (views.Contains(v.Id)) { v.Template = name; n++; }
            return new WriteResult { Written = n };
        }

        public WriteResult DeleteViews(IReadOnlyList<long> views) => new WriteResult { Written = Views().RemoveAll(v => views.Contains(v.Id)) };

        public void OpenLater(long view) { }

        public WriteResult HideElementsInViews(IReadOnlyList<long> elements, IReadOnlyList<long> views, bool hide) => new WriteResult { Written = views.Count };

        public List<KeyValuePair<string, long>> ScopeBoxes() => new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("Zone A - North", 660001),
            new KeyValuePair<string, long>("Zone B - Core", 660002),
            new KeyValuePair<string, long>("Zone C - South", 660003),
        };

        public List<CamelRoots.Core.Views.RoomRef> Rooms()
        {
            var names = new[] { "Office", "Office", "Meeting", "Corridor", "Toilet", "Store", "Kitchen", "Plant" };
            var list = new List<CamelRoots.Core.Views.RoomRef>();
            int i = 0;
            foreach (var e in _elements.Values.Where(x => x.Category.Name == "Rooms").OrderBy(x => x.Level).ThenBy(x => x.Id))
            {
                int floor = e.Level.Length > 0 && char.IsDigit(e.Level[e.Level.Length - 1]) ? e.Level[e.Level.Length - 1] - '0' : 0;
                list.Add(new CamelRoots.Core.Views.RoomRef(e.Id, (floor * 100 + 1 + (i % 12)).ToString(System.Globalization.CultureInfo.InvariantCulture), names[i % names.Length], e.Level));
                i++;
            }
            return list;
        }

        public WriteResult ViewsPerRoom(IReadOnlyList<CamelRoots.Core.Views.RoomViewName> views, double offsetMm, long templateId) => new WriteResult { Written = views.Count };

        public WriteResult DependentsByScopeBox(IReadOnlyList<(long View, long ScopeBox, string Name)> items)
        {
            var byId = Views().ToDictionary(v => v.Id);
            foreach (var it in items)
                if (byId.TryGetValue(it.View, out var v))
                    Views().Add(new ViewItem { Id = _next++, Name = it.Name, Kind = v.Kind, Level = v.Level, Template = v.Template, CanHide = true, CanPrint = true });
            return new WriteResult { Written = items.Count };
        }

        // ── Align Views ──

        public List<SheetItem> Sheets()
        {
            if (_sheetItems != null) return _sheetItems;
            _sheetItems = new List<SheetItem>();
            long vp = 800000;
            int i = 0;
            foreach (var s in _sheets)
            {
                var item = new SheetItem { Id = s.Id, Number = s.Category, Name = s.Name };
                // Plans sit at slightly different places on each sheet, as they do on a real project.
                double dx = ((i * 37) % 11 - 5) * 6, dy = ((i * 23) % 9 - 4) * 7;
                if (s.Name.Contains("Plan"))
                    item.Viewports.Add(new ViewportItem { Id = vp++, View = (s.Name.StartsWith("Ground") ? "Level 0" : s.Name.StartsWith("First") ? "Level 1" : s.Name.StartsWith("Second") ? "Level 2" : "Level 3"), Kind = "Floor Plan", Box = new Box2(60 + dx, 80 + dy, 560 + dx, 520 + dy), OriginX = 120 + dx + i * 3, OriginY = 140 + dy - i * 2, Scale = 100, ScopeBox = "Scope Box - Building" });
                else if (s.Name.Contains("Elevations"))
                {
                    item.Viewports.Add(new ViewportItem { Id = vp++, View = "North Elevation", Kind = "Elevation", Box = new Box2(40, 320, 400, 520) });
                    item.Viewports.Add(new ViewportItem { Id = vp++, View = "South Elevation", Kind = "Elevation", Box = new Box2(420, 322, 780, 522) });
                    item.Viewports.Add(new ViewportItem { Id = vp++, View = "East Elevation", Kind = "Elevation", Box = new Box2(40, 80, 400, 280) });
                }
                else if (s.Name.Contains("Section"))
                    item.Viewports.Add(new ViewportItem { Id = vp++, View = "Section 1", Kind = "Section", Box = new Box2(50, 200, 450, 500) });
                else if (s.Name.Contains("Schedule"))
                    item.Viewports.Add(new ViewportItem { Id = vp++, View = "Door Schedule", Kind = "Schedule", Box = new Box2(30, 300, 700, 560) });
                _sheetItems.Add(item);
                i++;
            }
            return _sheetItems;
        }

        public bool CanAlignTitles => true;

        public WriteResult MatchReference(long reference, IReadOnlyList<long> viewports, bool scopeBox, bool titles) => new WriteResult { Written = viewports.Count };

        public WriteResult MoveViewports(IReadOnlyList<(long Viewport, double DX, double DY)> moves)
        {
            int n = 0;
            foreach (var s in Sheets())
                for (int i = 0; i < s.Viewports.Count; i++)
                    foreach (var m in moves)
                        if (s.Viewports[i].Id == m.Viewport)
                        {
                            var b = s.Viewports[i].Box;
                            s.Viewports[i].Box = new Box2(b.MinX + m.DX, b.MinY + m.DY, b.MaxX + m.DX, b.MaxY + m.DY);
                            n++;
                        }
            return new WriteResult { Written = n };
        }

        // ── Section Box ──

        public List<KeyValuePair<string, long>> ThreeDViews() =>
            Views().Where(v => v.Kind == "3D View" && !v.IsTemplate).Select(v => new KeyValuePair<string, long>(v.Name, v.Id)).ToList();

        public string LengthUnit => "mm";

        public bool SelectionIsOnlyLinks => false;

        public WriteResult SectionBox(long view, double offsetMm, string duplicateName, bool isolate) => new WriteResult { Written = 1 };

        // ── Batch Export ──

        public ExportFormat Available => ExportFormat.Pdf | ExportFormat.Dwg | ExportFormat.Ifc | ExportFormat.Image | ExportFormat.Nwc | ExportFormat.Dwf | ExportFormat.Dgn;

        public List<string> DwgSetups() => new List<string> { "<in-session export setup>", "BIMCamel - AIA Layers", "BIMCamel - ISO 13567", "Consultant - Structure" };

        public Dictionary<string, string> ParameterValues(long id) => new Dictionary<string, string>
        {
            ["Current Revision"] = "P0" + (id % 4 + 1),
            ["Drawn By"] = "AN",
            ["Checked By"] = "MS",
            ["Sheet Issue Date"] = "2026-12-19",
            ["Approved By"] = "",
        };

        public List<string> DgnSetups() => new List<string> { "<in-session export setup>", "BIMCamel - V8 seed" };

        public List<string> PaperSizes() => new List<string> { "Default", "ISO A0", "ISO A1", "ISO A2", "ISO A3", "ISO A4", "ANSI D", "ARCH E1" };

        public WriteResult SavePrintSet(string name, List<long> ids) => new WriteResult { Written = ids.Count };

        public WriteResult Export(ExportJob job, Action<int, double>? progress = null)
        {
            for (int i = 0; i < job.Files.Count; i++)
            {
                progress?.Invoke(i, (double)i / job.Files.Count);
                System.Threading.Thread.Sleep(5);
            }
            progress?.Invoke(job.Files.Count, 1);
            return new WriteResult { Written = job.Files.Count };
        }

        // ── Table Import ──

        public List<KeyValuePair<string, long>> TextTypes() => new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("2.5mm Arial", 620001),
            new KeyValuePair<string, long>("3.5mm Arial", 620002),
            new KeyValuePair<string, long>("2.5mm Arial Narrow", 620003),
        };

        public double TextSize(long textType) => textType == 620002 ? 3.5 : 2.5;

        internal const string SampleFolder = @"C:\Projects\Riverside Tower";

        public List<ImportedTable> ImportedTables() => new List<ImportedTable>
        {
            new ImportedTable { ViewName = "Door Types", OnSheet = true, Link = new TableLink { Path = @".\Tables\Door Types.xlsx", Relative = true, Source = TableSource.Excel, Sheet = "Doors", View = TableViewKind.Legend, AutoSync = true, FileTicks = SampleTicks, ViewId = 980001, ViewName = "Door Types" } },
            new ImportedTable { ViewName = "Room Finishes", OnSheet = true, Link = new TableLink { Path = @".\Tables\Door Types.xlsx", Relative = true, Source = TableSource.Excel, Sheet = "Finishes", Region = RegionKind.Named, RegionName = "FinishTable", View = TableViewKind.Schedule, FileTicks = SampleTicks - 1, ViewId = 980002, ViewName = "Room Finishes" } },
            new ImportedTable { ViewName = "General Notes", Link = new TableLink { Path = SampleFolder + @"\Notes\General Notes.pdf", Source = TableSource.Pdf, RegionName = "1-2", View = TableViewKind.Drafting, Dpi = 300, FileTicks = SampleTicks, ViewId = 980003, ViewName = "General Notes" } },
            new ImportedTable { ViewName = "Client Logo", OnSheet = true, Link = new TableLink { Path = SampleFolder + @"\Images\Client Logo.png", Source = TableSource.Image, View = TableViewKind.Legend, Dpi = 150, FileTicks = SampleTicks, ViewId = 980004, ViewName = "Client Logo" } },
        };

        /// <summary>20 Nov 2026 09:41, the "last modified" of the sample files.</summary>
        internal static readonly long SampleTicks = new DateTime(2026, 11, 20, 8, 41, 12, DateTimeKind.Utc).Ticks;

        public string ModelFolder() => SampleFolder;

        public List<string> LineStyleNames() => new List<string> { "Thin Lines", "Medium Lines", "Wide Lines", "<Hidden>", "<Overhead>", "Dash 1mm", "CamelRoots Thin" };

        public bool HasLegendView() => true;

        public WriteResult ApplyTables(IReadOnlyList<TableJob> jobs, TableSettings settings, Action<double>? progress = null)
        {
            long next = 980100;
            foreach (var j in jobs) if (j.Link.ViewId < 0) j.Link.ViewId = next++;
            return new WriteResult { Written = jobs.Count };
        }

        public WriteResult DuplicateTableViews(IReadOnlyList<long> views) => new WriteResult { Written = views.Count };
        public WriteResult DeleteTableViews(IReadOnlyList<long> views) => new WriteResult { Written = views.Count };
        public WriteResult UnlinkTables(IReadOnlyList<long> views) => new WriteResult { Written = views.Count };
        public WriteResult SaveLinks(IReadOnlyList<TableLink> links) => new WriteResult { Written = links.Count };

        public List<KeyScheduleInfo> KeySchedules() => new List<KeyScheduleInfo>
        {
            new KeyScheduleInfo { Id = 990001, Name = "Room Finishes Key", Category = "Rooms", Fields = { "Key Name", "Floor Finish", "Base Finish", "Wall Finish", "Ceiling Finish" }, Keys = { "Office", "Corridor", "Toilet" } },
            new KeyScheduleInfo { Id = 990002, Name = "Door Hardware Key", Category = "Doors", Fields = { "Key Name", "Hardware Set", "Closer", "Lock Function" }, Keys = { "HW-01", "HW-02" } },
        };

        public WriteResult FillKeySchedule(long schedule, IReadOnlyList<CamelRoots.Core.Tables.KeyRow> rows, Action<double>? progress = null) =>
            new WriteResult { Written = rows.Where(r => r.Problem == null).Sum(r => r.Values.Count) };

        // ── Points ──

        public List<PlacedPoint> Points(CategoryInfo category)
        {
            var list = new List<PlacedPoint>();
            foreach (var id in category.Elements)
            {
                var e = _elements[id];
                if (e.At == null) continue;
                var x = 530400.0 + e.At.Value.X * 3.2808;
                var y = 181200.0 + e.At.Value.Y * 3.2808;
                var z = 39.37 + Array.IndexOf(LevelNames, e.Level) * 13.12;
                list.Add(new PlacedPoint { Id = id, Name = e.Values.TryGetValue("i:bip:-1001203", out var m) && !string.IsNullOrEmpty(m) ? m! : id.ToString(CultureInfo.InvariantCulture), Category = e.Category.Name, X = x, Y = y, Z = z });
            }
            return list;
        }

        public List<KeyValuePair<string, long>> MarkerTypes() => new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("BC_Survey_Point: Default", 630001),
            new KeyValuePair<string, long>("Generic Models: Setting Out Point", 630002),
            new KeyValuePair<string, long>("Site: Spot Marker", 630003),
        };

        public WriteResult PlacePoints(IReadOnlyList<SurveyPoint> points, LengthUnit unit, long markerType, string nameParameter) => new WriteResult { Written = points.Count(p => p.Problem == null) };

        public List<CloudItem> PointClouds() => _clouds;

        public WriteResult SetCloudVisibility(IReadOnlyList<long> clouds, bool visible, IReadOnlyList<long>? views = null)
        {
            int n = 0;
            if (views == null) foreach (var c in _clouds) if (clouds.Contains(c.Id)) { c.Visible = visible; n++; }
            return new WriteResult { Written = views?.Count ?? n };
        }

        public WriteResult LinkClouds(IReadOnlyList<string> paths, CamelRoots.Core.Points.CloudPlacement placement)
        {
            foreach (var p in paths)
                _clouds.Add(new CloudItem { Id = 950100 + _clouds.Count, Name = CamelRoots.Core.Points.CloudFiles.FileName(p), Visible = true, Status = "Loaded", Path = p });
            return new WriteResult { Written = paths.Count };
        }

        public WriteResult RelinkCloud(long cloud, string path)
        {
            foreach (var c in _clouds) if (c.Id == cloud) { c.Path = path; c.Status = "Loaded"; }
            return new WriteResult { Written = 1 };
        }

        public WriteResult RemoveClouds(IReadOnlyList<long> clouds) => new WriteResult { Written = _clouds.RemoveAll(c => clouds.Contains(c.Id)) };

        // ── Family Editor ──

        private static readonly (string Family, string Category, string[] Types)[] SampleFamilies =
        {
            ("Single-Flush", "Doors", new[] { "0762 x 2032mm", "0864 x 2032mm", "0915 x 2134mm" }),
            ("Single-Flush Vision", "Doors", new[] { "0915 x 2134mm" }),
            ("Double-Glass", "Doors", new[] { "1830 x 2134mm" }),
            ("Fixed", "Windows", new[] { "0610 x 1220mm", "0915 x 1220mm" }),
            ("Casement 3x3", "Windows", new[] { "1200 x 1500mm" }),
            ("Desk", "Furniture", new[] { "1600 x 800mm", "1400 x 700mm" }),
            ("Troffer", "Lighting Fixtures", new[] { "600 x 600mm - 4 Lamp", "600 x 1200mm - 2 Lamp" }),
        };

        public List<FamilyItem> Families() =>
            SampleFamilies.Select((f, i) => new FamilyItem { Id = 670000 + i, Name = f.Family, Category = f.Category, Types = f.Types.Length }).ToList();

        public List<ParamInfo> FamilyParameters(IReadOnlyList<long> families, Action<double>? progress = null) => new List<ParamInfo>
        {
            new ParamInfo("f:name:Width", "Width", ColumnKind.Type, ValueKind.Number, "Dimensions", true),
            new ParamInfo("f:name:Height", "Height", ColumnKind.Type, ValueKind.Number, "Dimensions", true),
            new ParamInfo("f:name:Rough Width", "Rough Width", ColumnKind.ReadOnly, ValueKind.Number, "Dimensions", true),
            new ParamInfo("f:name:Fire Rating", "Fire Rating", ColumnKind.Type, ValueKind.Text, "Identity Data", true),
            new ParamInfo("f:name:Manufacturer", "Manufacturer", ColumnKind.Type, ValueKind.Text, "Identity Data", true),
            new ParamInfo("f:name:Model", "Model", ColumnKind.Type, ValueKind.Text, "Identity Data", true),
            new ParamInfo("f:name:Cost", "Cost", ColumnKind.Type, ValueKind.Number, "Identity Data", true),
            new ParamInfo("f:name:Frame Material", "Frame Material", ColumnKind.Type, ValueKind.ElementId, "Materials and Finishes", true),
            new ParamInfo("f:name:Sill Height", "Sill Height", ColumnKind.Instance, ValueKind.Number, "Constraints", false),
        };

        public ParamTable ReadFamilies(IReadOnlyList<long> families, IReadOnlyList<ParamColumn> columns, Action<double>? progress = null)
        {
            var t = new ParamTable("Family types");
            t.Columns.Add(TableWorkbook.IdColumn());
            t.Columns.Add(new ParamColumn("@category", "Category", ColumnKind.Identity));
            t.Columns.Add(new ParamColumn("@family", "Family", ColumnKind.Identity));
            t.Columns.Add(new ParamColumn("@type", "Type", ColumnKind.Identity));
            t.Columns.AddRange(columns);
            long row = 0;
            foreach (var id in families)
            {
                var f = SampleFamilies[(int)(id - 670000)];
                foreach (var type in f.Types)
                {
                    row++;
                    var values = new string?[t.Columns.Count];
                    values[0] = row.ToString(CultureInfo.InvariantCulture);
                    values[1] = f.Category; values[2] = f.Family; values[3] = type;
                    var dims = type.Split(' ');
                    for (int c = 4; c < values.Length; c++)
                        values[c] = t.Columns[c].Name switch
                        {
                            "Width" => dims[0].TrimStart('0'),
                            "Height" => dims.Length > 2 ? dims[2].Replace("mm", "") : "",
                            "Rough Width" => dims[0].TrimStart('0'),
                            "Fire Rating" => f.Category == "Doors" ? (row % 2 == 0 ? "FD30" : "") : null,
                            "Manufacturer" => row % 3 == 0 ? "Hörmann" : "Generic",
                            "Cost" => (150 + row * 25).ToString(CultureInfo.InvariantCulture),
                            _ => "",
                        };
                    t.Rows.Add(new ParamRow(row, -1, values));
                }
            }
            return t;
        }

        public WriteResult ApplyFamilies(IReadOnlyList<CellChange> changes, Action<double>? progress = null) => new WriteResult { Written = changes.Count };

        public WriteResult RenameFamilyParameters(IReadOnlyList<long> families, IReadOnlyList<KeyValuePair<string, string>> renames, Action<double>? progress = null) =>
            new WriteResult { Written = renames.Count * families.Count };

        // ── Schedules and types ──

        public List<ScheduleItem> Schedules() => new List<ScheduleItem>
        {
            new ScheduleItem { Id = 640001, Name = "Door Schedule", Category = "Doors" },
            new ScheduleItem { Id = 640002, Name = "Room Schedule", Category = "Rooms" },
            new ScheduleItem { Id = 640003, Name = "Window Schedule", Category = "Windows" },
            new ScheduleItem { Id = 640004, Name = "Furniture Takeoff", Category = "Furniture" },
            new ScheduleItem { Id = 640005, Name = "Sheet List", Category = "Sheets" },
        };

        public List<string?[]> ReadSchedule(long id)
        {
            var s = Schedules().First(x => x.Id == id);
            var cat = _categories.FirstOrDefault(c => c.Name == s.Category);
            var rows = new List<string?[]> { new string?[] { "Mark", "Family", "Type", "Level", "Comments" } };
            if (cat == null) return rows;
            foreach (var eid in cat.Elements.Take(60))
            {
                var e = _elements[eid];
                rows.Add(new[] { ValueOf(e, "i:bip:-1001203"), e.Family, e.Type, e.Level, ValueOf(e, "i:bip:-1010106") });
            }
            return rows;
        }

        public ParamTable ReadScheduleTable(long id)
        {
            var s = Schedules().First(x => x.Id == id);
            var cat = _categories.FirstOrDefault(c => c.Name == s.Category);
            if (cat == null) return new ParamTable(s.Name);
            var cols = _specs[cat.Id].Where(x => x.Name == "Mark" || x.Name == "Comments" || x.Name == "Fire Rating" || x.Name == "Number" || x.Name == "Name" || x.Name == "Department")
                .Select(x => new ParamColumn(x.Key, x.Name, x.Kind, x.ValueKind)).ToList();
            return Read(s.Name, cat.Elements, cols);
        }

        public ParamTable ReadTypes(string tableName, IReadOnlyList<long> ids, IReadOnlyList<ParamColumn> typeColumns)
        {
            var table = new ParamTable(tableName);
            table.Columns.Add(TableWorkbook.IdColumn());
            table.Columns.Add(new ParamColumn("@family", "Family", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn("@type", "Type", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn("@count", "Instances", ColumnKind.Identity));
            foreach (var c in typeColumns) if (table.IndexOfKey(c.Key) < 0) table.Columns.Add(c);
            // Ids may be instances (export) or the types themselves (reading back an edited sheet).
            var instances = ids.SelectMany(i => _elements.TryGetValue(i, out var e) ? new[] { e } : _elements.Values.Where(x => x.TypeId == i).ToArray());
            foreach (var g in instances.GroupBy(e => e.TypeId))
            {
                var e = g.First();
                var values = new string?[table.Columns.Count];
                values[0] = g.Key.ToString(CultureInfo.InvariantCulture);
                values[1] = e.Family;
                values[2] = e.Type;
                values[3] = g.Count().ToString(CultureInfo.InvariantCulture);
                for (int c = 4; c < values.Length; c++) values[c] = ValueOf(e, table.Columns[c].Key);
                table.Rows.Add(new ParamRow(g.Key, -1, values));
            }
            return table;
        }

        // ── Sheet Maker: revisions ──

        private static readonly RevisionItem[] SampleRevisions =
        {
            new RevisionItem { Id = 800001, Sequence = 1, Number = "P01", Date = "2026-10-02", Description = "Issued for comment", Issued = true },
            new RevisionItem { Id = 800002, Sequence = 2, Number = "P02", Date = "2026-11-13", Description = "Client comments", Issued = true },
            new RevisionItem { Id = 800003, Sequence = 3, Number = "C01", Date = "2026-12-18", Description = "Issued for construction" },
            new RevisionItem { Id = 800004, Sequence = 4, Number = "C02", Date = "", Description = "Structural coordination" },
        };

        private readonly Dictionary<long, List<long>> _sheetRevisions = new Dictionary<long, List<long>>();

        public List<RevisionItem> Revisions() => SampleRevisions.ToList();

        public List<SheetRevisions> SheetRevisions()
        {
            var result = new List<SheetRevisions>();
            int i = 0;
            foreach (var s in _sheets)
            {
                if (!_sheetRevisions.TryGetValue(s.Id, out var extra))
                    _sheetRevisions[s.Id] = extra = i % 3 == 0 ? new List<long> { 800001, 800002 } : new List<long> { 800001 };
                var item = new SheetRevisions { Id = s.Id, Number = s.Category, Name = s.Name, Additional = extra.ToList() };
                if (i % 4 == 1) item.FromClouds.Add(800003);
                result.Add(item);
                i++;
            }
            return result;
        }

        public WriteResult SetSheetRevisions(IReadOnlyDictionary<long, List<long>> additional)
        {
            var r = new WriteResult();
            foreach (var kv in additional) { _sheetRevisions[kv.Key] = kv.Value.ToList(); r.Written++; }
            return r;
        }

        // ── Sheet Maker: the staging grid ──

        public List<string> SheetParameters() => new List<string> { "Approved By", "Checked By", "Designed By", "Drawn By", "Sheet Issue Date", "Discipline", "Sheet Group", "Current Revision" };

        public List<SheetRecord> Sheets(IReadOnlyCollection<string> parameters)
        {
            var views = Views();
            var revs = SheetRevisions().ToDictionary(r => r.Id);
            var result = new List<SheetRecord>();
            int i = 0;
            foreach (var sh in _sheets)
            {
                var rec = new SheetRecord { Id = sh.Id, Number = sh.Category, Name = sh.Name };
                rec.Views.AddRange(views.Where(v => !v.IsSheet && v.Sheet == sh.Category).Select(v => v.Id));
                if (revs.TryGetValue(sh.Id, out var rv)) { rec.Additional = rv.Additional; rec.FromClouds = rv.FromClouds; }
                foreach (var p in parameters)
                    rec.Values[p] = p switch
                    {
                        "Drawn By" => i % 2 == 0 ? "AN" : "MB",
                        "Checked By" => "KS",
                        "Designed By" => "AN",
                        "Approved By" => i < 4 ? "RD" : "",
                        "Discipline" => sh.Category.StartsWith("S", StringComparison.Ordinal) ? "Structure" : "Architecture",
                        "Sheet Group" => i < 5 ? "Plans" : "Elevations & Sections",
                        "Sheet Issue Date" => "2026-12-18",
                        "Current Revision" => rec.Additional.Concat(rec.FromClouds).Select(id => SampleRevisions.FirstOrDefault(r => r.Id == id)).Where(r => r != null).OrderBy(r => r!.Sequence).Select(r => r!.Number).LastOrDefault() ?? "",
                        _ => "",
                    };
                result.Add(rec);
                i++;
            }
            foreach (var (n, name) in new[] { ("X-001", "Fire Strategy - Level 0"), ("X-002", "Fire Strategy - Level 1"), ("X-010", "Consultant Drawing List") })
            {
                var rec = new SheetRecord { Id = 790000 + i++, Number = n, Name = name, IsPlaceholder = true };
                foreach (var p in parameters) rec.Values[p] = p == "Discipline" ? "Fire" : "";
                result.Add(rec);
            }
            return result;
        }

        public WriteResult ApplySheets(IReadOnlyList<Core.Sheets.SheetChange> changes, long titleBlock, Action<double>? progress = null) => new WriteResult { Written = changes.Count };

        // ── Batch Export: print sets ──

        public List<KeyValuePair<string, List<long>>> PrintSets()
        {
            var sheets = _sheets.Select(s => s.Id).ToList();
            return new List<KeyValuePair<string, List<long>>>
            {
                new KeyValuePair<string, List<long>>("Planning set", sheets.Take(4).ToList()),
                new KeyValuePair<string, List<long>>("Stage 4 issue", sheets.Skip(1).Take(5).ToList()),
                new KeyValuePair<string, List<long>>("Sections and elevations", sheets.Skip(4).Take(2).ToList()),
            };
        }

        // ── Model Audit ──

        public List<Core.Audit.TypeUse> FamilyTypeUse()
        {
            var placed = _elements.Values.GroupBy(e => e.TypeId).ToDictionary(g => g.Key, g => g.Count());
            var result = new List<Core.Audit.TypeUse>();
            long fam = 700000;
            foreach (var g in _elements.Values.Where(e => !e.Category.IsAnnotation).GroupBy(e => (e.Category.Name, e.Family)))
            {
                var types = g.GroupBy(e => e.TypeId).ToList();
                fam++;
                foreach (var t in types) result.Add(new Core.Audit.TypeUse(fam, g.Key.Family, t.Key, t.First().Type, g.Key.Name, placed[t.Key]));
                // Every other family carries a spare type nobody placed.
                if (fam % 2 == 0) result.Add(new Core.Audit.TypeUse(fam, g.Key.Family, fam * 10 + 1, "Spare " + (fam % 7), g.Key.Name, 0));
            }
            string[][] loaded =
            {
                new[] { "Furniture", "Sofa-Corbu", "Sofa-Corbu", "Sofa-Pensi" },
                new[] { "Furniture", "Chair-Breuer", "Chair-Breuer" },
                new[] { "Doors", "Door-Double-Sliding", "1800 x 2100", "2400 x 2100" },
                new[] { "Plumbing Fixtures", "Urinal-Wall", "Standard" },
                new[] { "Lighting Fixtures", "Pendant-Globe", "300mm", "450mm" },
                new[] { "Generic Models", "Reception Desk", "Reception Desk" },
            };
            foreach (var f in loaded)
            {
                fam++;
                for (int i = 2; i < f.Length; i++) result.Add(new Core.Audit.TypeUse(fam, f[1], fam * 10 + i, f[i], f[0], 0, inPlace: f[1] == "Reception Desk"));
            }
            return result;
        }

        public List<Core.Audit.WarningRecord> Warnings()
        {
            var ids = _elements.Keys.ToList();
            var list = new List<Core.Audit.WarningRecord>();
            for (int i = 0; i < 37; i++) list.Add(new Core.Audit.WarningRecord("Highlighted walls overlap. One of them may be ignored when Revit finds room boundaries. Use Cut Geometry to embed one wall within the other.", new[] { ids[i * 3], ids[i * 3 + 1] }));
            for (int i = 0; i < 12; i++) list.Add(new Core.Audit.WarningRecord("There are identical instances in the same place. This will result in double counting in schedules.", new[] { ids[200 + i], ids[201 + i] }));
            for (int i = 0; i < 6; i++) list.Add(new Core.Audit.WarningRecord("Room is not in a properly enclosed region", new[] { ids[400 + i] }));
            for (int i = 0; i < 3; i++) list.Add(new Core.Audit.WarningRecord("Elements have duplicate 'Mark' values.", new[] { ids[500 + i], ids[510 + i] }));
            list.Add(new Core.Audit.WarningRecord("Line is slightly off axis and may cause inaccuracies.", new[] { ids[600] }));
            return list;
        }

        public WriteResult DeleteElements(IReadOnlyList<long> ids, string undoName) => new WriteResult { Written = ids.Count };
    }
}
