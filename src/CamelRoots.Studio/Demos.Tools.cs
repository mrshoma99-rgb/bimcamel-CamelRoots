using CamelRoots.Core.Families;
using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Data;
using CamelRoots.Core.Params;
using CamelRoots.Model;
using CamelRoots.UI;

// Studio-only halves of the newer tool windows, as in Demos.cs.

namespace CamelRoots.Tools
{
    internal sealed partial class ParameterManagerWindow
    {
        internal void DemoTab(int i) => ShowTab(i);

        /// <summary>Stage a few changes: two new parameters, one re-bound and one to delete.</summary>
        internal void DemoStage()
        {
            foreach (var (name, type, cats) in new[] { ("BC_Fire_Door", "Yes/No", new[] { "Doors" }), ("BC_Handover_Zone", "Text", new string[0]) })
                Track(new StageRow(StagedParam.New(name, type, "Identity Data", true, null, cats)) { On = true });
            var first = _all.FirstOrDefault(r => r.Param.Exists);
            if (first != null) { first.Param.Categories.Add("Windows"); first.On = true; }
            var last = _all.LastOrDefault(r => r.Param.Exists && r != first);
            if (last != null) last.Param.MarkedForDelete = true;
            foreach (var r in _all) r.Changed();
            Refilter();
            if (_catGrid != null) RefilterCats();
        }

        internal void DemoShared(string path)
        {
            ShowTab(2);
            if (_sharedField != null) _sharedField.Text = path;
            LoadShared(force: true);
        }
    }

    internal sealed partial class BulkEditWindow
    {
        internal void DemoPreview() => Preview();

        internal void Demo(string[] categories, string parameter)
        {
            foreach (var c in _categories) c.On = categories.Contains(c.Name);
            var p = _params.FirstOrDefault(x => x.Name == parameter);
            if (_paramGrid != null && p != null) _paramGrid.SelectedItem = p;
        }

        internal void DemoWhere(bool matchAll, params Core.Filtering.Condition[] conditions)
        {
            var g = new Core.Filtering.RuleGroup { MatchAll = matchAll };
            g.Conditions.AddRange(conditions);
            _where.Load(g);
        }
    }

    internal sealed partial class IdsCheckerWindow
    {
        internal void DemoLoad(bool check, int highlight = -1, bool map = true)
        {
            using var s = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(CamelRoots.Studio.SampleModel.SampleIds));
            Load(Core.Ids.IdsReader.Read(s), @"C:\Projects\Riverside\Riverside handover.ids");
            // As a user would: the door colour comes from Comments, the window frame from Frame Material.
            if (map) DemoMap(("Internal Face Color", "Comments"), ("Framing Material", "Frame Material"));
            if (!check) return;
            Run(_model.IdsElements(Scope.WholeModel));
            if (highlight >= 0) Highlight(highlight);
        }

        internal void DemoTab(int i) => ShowTab(i);

        internal System.Windows.Window DemoCreate()
        {
            var plan = Core.Ids.IdsParamPlan.For(_mapping, e => IfcCategories().TryGetValue(e, out var c) ? c : new List<string>());
            return BuildCreateWindow(plan, out _);
        }
    }

    internal sealed partial class ModelAuditWindow
    {
        internal void DemoTickUnused(int count)
        {
            foreach (var u in _unused.Where(u => u.Item.WholeFamily).Take(count)) u.On = true;
        }

        internal void DemoWarnings()
        {
            ShowTab(2);
            if (_warnings.Count > 0) _warnings[0].On = true;
        }
    }

    internal sealed partial class SheetMakerWindow
    {
        /// <summary>A grid with staged work on every tab: copies of a sheet, a rename, a delete, views and revisions.</summary>
        internal void DemoStage(int tab)
        {
            SetColumns(false, new[] { "Drawn By", "Checked By", "Sheet Group" });
            SetColumns(true, new[] { "Discipline", "Drawn By" });
            var a101 = _all.First(r => r.Number == "A-101");
            foreach (var s in Core.Sheets.SheetStage.Duplicate(a101.Sheet, 3, new Core.Sheets.SheetCopyOptions(), _all.Select(a => a.Sheet)))
            {
                var row = Add(s, a101.Number);
                row.Name = row.Number == "A-104" ? "Level 3" : row.Number == "A-105" ? "Level 4" : "Roof";
                row.On = true;
            }
            var a102 = _all.First(r => r.Number == "A-102");
            a102.Name = a102.Name + " - General Arrangement";
            a102["Checked By"] = "RD";
            var last = _all.Where(r => !r.Sheet.IsPlaceholder && r.Sheet.Id > 0).Last();
            last.Sheet.MarkedForDelete = true;
            last.Changed();
            var views = _views.Where(v => v.Kind == "Floor Plan" && v.Sheet.Length == 0 && !v.Name.Contains("Furniture")).ToList();
            int i = 0;
            foreach (var r in _all.Where(r => r.Sheet.Id == 0).ToList())
            {
                if (i < views.Count) r.Sheet.Views.Add(views[i++].Id);
                var legend = _views.FirstOrDefault(v => v.Kind == "Legend");
                if (legend != null) r.Sheet.Views.Add(legend.Id);
                r.Sheet.Revisions.Add(_revisionList[0].Id);
                r.Changed();
            }
            var a103 = _all.FirstOrDefault(r => r.Number == "A-103");
            if (a103 != null) { a103.Sheet.Revisions.Add(_revisionList[2].Id); a103.Changed(); }
            var ph = Add(Core.Sheets.StagedSheet.New("X-003", "Fire Strategy - Level 2", true));
            ph["Discipline"] = "Fire";
            ph.On = true;
            _showExisting = tab == 1 ? false : _showExisting;
            ShowTab(tab);
            Refilter();
            Counts();
        }
    }

    internal sealed partial class ViewMakerWindow
    {
        internal void DemoRooms(int count)
        {
            ShowTab(0);
            int n = 0;
            DemoRooms(r => n++ < count);
        }

        internal void DemoPlans(string[] levels, string[] types)
        {
            ShowTab(1);
            foreach (var l in _levels) l.On = levels.Contains(l.Name);
            foreach (var t in _types) t.On = types.Contains(t.Name);
        }

        internal void DemoScope(Func<ViewItem, bool> which)
        {
            ShowTab(2);
            _scopeList?.Tick(which);
            foreach (var b in _boxes) b.On = true;
        }

    }

    internal sealed partial class ViewManagerWindow
    {
        /// <summary>Staged work on every tab: a rename, copies, a delete, values, a transfer and ranges.</summary>
        internal void DemoStage(int tab)
        {
            var views = _all.Where(r => !r.View.IsTemplate).ToList();
            foreach (var r in views.Where(r => r.Kind == "Floor Plan").Take(3)) r.On = true;
            DuplicateTicked(Core.Views.ViewDuplicate.AsDependent);
            var first = views.First(r => r.Kind == "Floor Plan");
            first.Name = first.Name + " - GA";
            first["Title on Sheet"] = "GROUND FLOOR GA";
            var gone = views.FirstOrDefault(r => r.Kind == "Drafting");
            if (gone != null) { gone.View.MarkedForDelete = true; gone.Changed(); }
            var tpl = _all.Where(r => r.View.IsTemplate).ToList();
            if (tpl.Count > 1) { tpl[1].Name = "Arch Plan 1:50 - Furniture"; tpl[0].On = true; }
            foreach (var r in _ranges.Where(r => r.Kind == "Floor Plan").Take(4)) r.On = true;
            var rr = _ranges.FirstOrDefault(r => r.Kind == "Floor Plan" && !r.Locked);
            if (rr != null) rr.CutOffset = "1500";
            ShowTab(tab);
            if (tab == 2)
            {
                var origin = _origins.FirstOrDefault();
                if (origin != null && _originGrid != null) _originGrid.SelectedItem = origin;
                foreach (var p in _properties.Take(6)) p.On = true;
                foreach (var p in _properties.Where(p => p.Item.Overrides == "Filters" || p.Item.Overrides == "Model categories")) p.On = true;
                foreach (var d in _destinations.Take(2)) d.On = true;
            }
            Refilter();
            Counts();
        }
    }

    internal sealed partial class AlignViewsWindow
    {
        internal void Demo(string referenceSheet)
        {
            var s = _sheets.FirstOrDefault(x => x.Number == referenceSheet);
            if (s == null) return;
            PickSheet(s);
            DemoTick(v => true);
        }
    }

    internal sealed partial class BatchExportWindow
    {
        /// <summary>Tick some sheets and formats, then open a tab (and a format's settings).</summary>
        internal void Demo(int tab, Core.Export.ExportKind[] formats, int sheets, Core.Export.ExportKind? show = null)
        {
            _formats.Clear();
            foreach (var f in formats) _formats.Add(f);
            int n = 0;
            foreach (var r in _all) if (r.View.IsSheet && n++ < sheets) r.On = true;
            var view3d = _all.FirstOrDefault(r => r.View.Kind == "3D View");
            if (view3d != null && formats.Contains(Core.Export.ExportKind.Ifc)) view3d.On = true;
            ShowTab(tab);
            if (show != null) ShowFormat(show.Value);
        }
    }

    internal sealed partial class PointsWindow
    {
        internal void DemoExport(string[] categories)
        {
            foreach (var c in _categories) c.On = categories.Contains(c.Name);
        }

        internal void DemoTab(int i) => ShowTab(i);

        internal void DemoPlace(string text)
        {
            ShowTab(1);
            if (_paste != null) _paste.Text = text;
        }

        internal void DemoClouds()
        {
            ShowTab(2);
            LinkPaths(new[] { @"S:\Survey\2026-12\Basement.rcp", @"S:\Survey\2026-03\Survey_2026-03_Exterior.rcp", @"S:\Survey\notes.txt" });
            if (_clouds.Count > 2) _clouds[2].On = true;
        }
    }

    internal sealed partial class FamilyEditorWindow
    {
        private const string DemoRepo = @"C:\BIMCamel\Family Library";

        internal void DemoExport()
        {
            if (!_prefs.Repositories.Contains(DemoRepo)) _prefs.Repositories.Add(DemoRepo);
            LoadExportRows();
            foreach (var r in _exportAll.Skip(4)) r.On = false;
            ShowTab(0);
        }

        internal void DemoImport()
        {
            if (!_prefs.Repositories.Contains(DemoRepo)) _prefs.Repositories.Add(DemoRepo);
            RefreshRepoNames();
            DemoLibrary = new List<LibraryEntry>();
            foreach (var (folder, name) in new[] {
                ("Doors", "Single-Flush"), ("Doors", "Single-Flush Vision"), ("Doors", "Double-Glass"), ("Doors", "Sliding Door"),
                ("Furniture", "Desk"), ("Furniture", "Chair-Task"), ("Furniture", "Table-Meeting"),
                ("Lighting Fixtures", "Downlight-Round"), ("Lighting Fixtures", "Linear Pendant"),
                ("Windows", "Fixed"), ("Windows", "Casement Double") })
                DemoLibrary.Add(new LibraryEntry { Repository = DemoRepo, Folder = folder, Path = System.IO.Path.Combine(DemoRepo, folder, name + ".rfa") });
            ShowTab(1);
            ScanImport();
            foreach (var r in _importAll.Take(3)) r.On = true;
            CountImport();
        }

        internal void DemoEdit()
        {
            ShowTab(2);
            foreach (var r in _nameAll.Where(r => r.Family.StartsWith("Single", StringComparison.Ordinal)))
                r.Family = "BC_" + r.Family;
            CountNames();
        }

        internal void DemoWorksets()
        {
            ShowTab(3);
            foreach (var c in _wsCats.Where(c => c.Name == "Doors" || c.Name == "Furniture")) c.On = true;
            LoadWsRows();
            var first = _wsAll.Take(3).ToList();
            foreach (var r in first) { r.On = true; if (_wsNames.Count > 1) r.Workset = _wsNames[1]; }
            CountWs();
        }

        internal void DemoHealth()
        {
            ShowTab(4);
            CheckHealthNow();
        }

        internal void DemoRename(string[] families, string find, string with)
        {
            foreach (var f in _families) f.On = families.Contains(f.Name);
            LoadParams();
            ShowTab(6);
            if (_findField != null && _withField != null) { _withField.Text = with; _findField.Text = find; }
            var height = _renames.FirstOrDefault(r => r.Current == "Height");
            if (height != null) { height.Next = "Leaf Height"; CheckRenames(); }
        }

        internal void DemoValues(string[] families, string[] parameters)
        {
            foreach (var f in _families) f.On = families.Contains(f.Name);
            LoadParams();
            foreach (var p in _params) p.On = parameters.Contains(p.Name);
            ShowTab(5);
        }
    }

    internal sealed partial class DataLinkWindow
    {
        internal void DemoLink(string link)
        {
            if (_sourceCombo == null) return;
            foreach (var item in _sourceCombo.Items)
                if (item is string s && s.StartsWith(link, StringComparison.Ordinal)) { _sourceCombo.SelectedItem = s; break; }
        }

        internal void DemoSchedules(string[] names)
        {
            ShowTab(3);
            foreach (var s in _schedules) s.On = names.Contains(s.Name);
        }

        internal void DemoElements(string[] categories, int types, string[] parameters)
        {
            ShowTab(2);
            foreach (var c in _elCategories) c.On = categories.Contains(c.Name);
            LoadTypes();
            foreach (var t in _elTypes.Take(types)) t.On = true;
            RefreshAvailable();
            PickParams(parameters);
        }

        internal void DemoSpatial(int rooms, string[] parameters)
        {
            ShowTab(4);
            foreach (var r in _spaces.Take(rooms)) r.On = true;
            RefreshAvailable();
            PickParams(parameters);
        }

        private void PickParams(string[] parameters)
        {
            _selected.Clear();
            RefreshAvailable();
            foreach (var name in parameters)
            {
                var p = _available.FirstOrDefault(a => a.Name == name);
                if (p != null) p.On = true;
            }
            AddPicked();
        }
    }
}
