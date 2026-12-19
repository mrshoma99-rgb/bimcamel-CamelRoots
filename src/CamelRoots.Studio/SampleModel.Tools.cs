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
            new CloudItem { Id = 950001, Name = "Survey_2026-03_Exterior.rcp", Visible = true, Status = "Loaded" },
            new CloudItem { Id = 950002, Name = "Survey_2026-03_Level1.rcp", Visible = true, Status = "Loaded" },
            new CloudItem { Id = 950003, Name = "Survey_2026-03_Roof.rcp", Visible = false, Status = "Loaded" },
            new CloudItem { Id = 950004, Name = "Scan_Plantroom.rcs", Visible = true, Status = "Not found" },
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
            foreach (var t in new[] { ("Arch Plan 1:100", "Floor Plan"), ("Arch Furniture 1:50", "Floor Plan"), ("Arch RCP 1:100", "Ceiling Plan"), ("Arch Section 1:50", "Section"), ("Coordination 3D", "3D View") })
                list.Add(new ViewItem { Id = id++, Name = t.Item1, Kind = t.Item2, IsTemplate = true });
            foreach (var s in _sheets)
                list.Add(new ViewItem { Id = s.Id, Name = s.Name, Kind = "Sheet", Sheet = s.Category, IsSheet = true, CanPrint = true });
            _viewItems = list;
            return list;
        }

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

        public WriteResult HideInViews(IReadOnlyList<long> elements, IReadOnlyList<long> views, bool hide) => new WriteResult { Written = views.Count };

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
                    item.Viewports.Add(new ViewportItem { Id = vp++, View = (s.Name.StartsWith("Ground") ? "Level 0" : s.Name.StartsWith("First") ? "Level 1" : s.Name.StartsWith("Second") ? "Level 2" : "Level 3"), Kind = "Floor Plan", Box = new Box2(60 + dx, 80 + dy, 560 + dx, 520 + dy) });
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

        // ── Batch Export ──

        public ExportFormat Available => ExportFormat.Pdf | ExportFormat.Dwg | ExportFormat.Ifc | ExportFormat.Image | ExportFormat.Nwc;

        public List<string> DwgSetups() => new List<string> { "<in-session export setup>", "BIMCamel - AIA Layers", "BIMCamel - ISO 13567", "Consultant - Structure" };

        public Dictionary<string, string> ParameterValues(long id) => new Dictionary<string, string>
        {
            ["Current Revision"] = "P0" + (id % 4 + 1),
            ["Drawn By"] = "AN",
            ["Checked By"] = "MS",
            ["Sheet Issue Date"] = "2026-12-19",
            ["Approved By"] = "",
        };

        public WriteResult Export(ExportJob job, Action<double, string>? progress = null)
        {
            int n = 0;
            foreach (var item in job.Items)
            {
                progress?.Invoke((double)n++ / job.Items.Count, item.Value);
                System.Threading.Thread.Sleep(5);
            }
            return new WriteResult { Written = job.Items.Count };
        }

        // ── Table Import ──

        public List<KeyValuePair<string, long>> TextTypes() => new List<KeyValuePair<string, long>>
        {
            new KeyValuePair<string, long>("2.5mm Arial", 620001),
            new KeyValuePair<string, long>("3.5mm Arial", 620002),
            new KeyValuePair<string, long>("2.5mm Arial Narrow", 620003),
        };

        public double TextSize(long textType) => textType == 620002 ? 3.5 : 2.5;

        public string CreateTable(string viewName, TableLayout layout, long textType, int scale) => viewName;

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

        public WriteResult SetCloudVisibility(IReadOnlyList<long> clouds, bool visible)
        {
            int n = 0;
            foreach (var c in _clouds) if (clouds.Contains(c.Id)) { c.Visible = visible; n++; }
            return new WriteResult { Written = n };
        }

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
    }
}
