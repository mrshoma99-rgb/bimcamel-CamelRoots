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
        internal void DemoLoad(bool check, string? highlight = null)
        {
            using var s = new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(CamelRoots.Studio.SampleModel.SampleIds));
            Load(Core.Ids.IdsReader.Read(s), @"C:\Projects\Riverside\Riverside handover.ids");
            if (!check) return;
            Run(_model.IdsElements(Scope.WholeModel));
            if (highlight != null && _specGrid != null) _specGrid.SelectedItem = _specs.FirstOrDefault(r => r.Result.Spec.Name == highlight);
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
        internal void DemoRevisions(string[] sheetNumbers, string[] revisionNumbers)
        {
            ShowTab(1);
            foreach (var s in _sheets) s.On = sheetNumbers.Contains(s.Item.Number);
            foreach (var r in _revisions) r.On = revisionNumbers.Contains(r.Item.Number);
        }
    }

    internal sealed partial class ViewMakerWindow
    {
        internal void DemoRooms(int count)
        {
            ShowTab(4);
            foreach (var r in _rooms.Take(count)) r.On = true;
            Status(RoomStatus());
        }

        internal void DemoPlans(string[] levels, string[] types)
        {
            foreach (var l in _levels) l.On = levels.Contains(l.Name);
            foreach (var t in _types) t.On = types.Contains(t.Name);
        }

        internal void DemoScope(Func<ViewItem, bool> which)
        {
            ShowTab(3);
            _scopeList?.Tick(which);
            foreach (var b in _boxes) b.On = true;
        }

        internal void DemoDuplicate(Func<ViewItem, bool> which)
        {
            ShowTab(1);
            _dupList.Tick(which);
        }
    }

    internal sealed partial class ViewManagerWindow
    {
        internal void DemoTick(Func<ViewItem, bool> which) => _list.Tick(which);

        internal void DemoHide(Func<ViewItem, bool> which)
        {
            ShowTab(1);
            _hideList.Tick(which);
        }
    }

    internal sealed partial class AlignViewsWindow
    {
        internal void Demo(string referenceSheet)
        {
            var r = _rows.FirstOrDefault(x => x.Sheet.Number == referenceSheet);
            if (r == null) return;
            if (_grid != null) _grid.SelectedItem = r;
            SetReference(r);
            TickMatching();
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
        internal void Demo(string[] families, string[] parameters)
        {
            foreach (var f in _families) f.On = families.Contains(f.Name);
            LoadParams();
            foreach (var p in _params) p.On = parameters.Contains(p.Name);
        }

        internal void DemoRename(string[] families, string find, string with)
        {
            foreach (var f in _families) f.On = families.Contains(f.Name);
            LoadParams();
            ShowTab(1);
            if (_findField != null && _withField != null) { _withField.Text = with; _findField.Text = find; }
            var height = _renames.FirstOrDefault(r => r.Current == "Height");
            if (height != null) { height.Next = "Leaf Height"; CheckRenames(); }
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
