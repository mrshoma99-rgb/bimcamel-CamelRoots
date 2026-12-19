using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Core.Numbering;
using CamelRoots.Core.Sheets;
using CamelRoots.Model;

using Color = Autodesk.Revit.DB.Color;

namespace CamelRoots.Host
{
    /// <summary>The tool windows' view of a Revit document. Every call runs on Revit's API thread.</summary>
    internal sealed partial class RevitModel : IModel
    {
        private readonly UIDocument _uidoc;
        private readonly Document _doc;
        // Set for a linked model: _uidoc is then the host's, and nothing may be written.
        private readonly bool _isLink;

        // Elements seen by the last Categories call, so later reads by id skip GetElement.
        private readonly Dictionary<long, Element> _seen = new Dictionary<long, Element>();

        public RevitModel(UIDocument uidoc)
        {
            _uidoc = uidoc;
            _doc = uidoc.Document;
        }

        /// <summary>A read-only model over a loaded link document, shown from the host's window.</summary>
        private RevitModel(UIDocument host, Document link)
        {
            _uidoc = host;
            _doc = link;
            _isLink = true;
        }

        public bool IsReadOnly => _isLink;

        public List<LinkSource> Links()
        {
            var result = new List<LinkSource>();
            if (_isLink) return result;
            var byType = new Dictionary<long, (string Name, int Count)>();
            foreach (RevitLinkInstance inst in new FilteredElementCollector(_doc).OfClass(typeof(RevitLinkInstance)))
            {
                var linkDoc = inst.GetLinkDocument();
                if (linkDoc == null) continue;
                var typeId = inst.GetTypeId().Value();
                var name = Path.GetFileNameWithoutExtension(linkDoc.Title);
                byType[typeId] = byType.TryGetValue(typeId, out var seen) ? (seen.Name, seen.Count + 1) : (name, 1);
            }
            foreach (var kv in byType) result.Add(new LinkSource(kv.Key, kv.Value.Name, kv.Value.Count));
            result.Sort((a, b) => Core.Text.NaturalComparer.Instance.Compare(a.Name, b.Name));
            return result;
        }

        public IModel? OpenLink(long linkId)
        {
            if (_isLink) return null;
            foreach (RevitLinkInstance inst in new FilteredElementCollector(_doc).OfClass(typeof(RevitLinkInstance)))
            {
                if (inst.GetTypeId().Value() != linkId) continue;
                var linkDoc = inst.GetLinkDocument();
                if (linkDoc != null) return new RevitModel(_uidoc, linkDoc);
            }
            return null;
        }

        public string Title => string.IsNullOrEmpty(_doc.Title) ? "Model" : Path.GetFileNameWithoutExtension(_doc.Title);

        public IReadOnlyList<long> Selection => _isLink ? (IReadOnlyList<long>)Array.Empty<long>() : _uidoc.Selection.GetElementIds().Select(i => i.Value()).ToList();

        private Element? Get(long id)
        {
            if (_seen.TryGetValue(id, out var e) && e.IsValidObject) return e;
            return _doc.GetElement(Compat.Id(id));
        }

        private List<Element> Get(IReadOnlyList<long> ids)
        {
            var list = new List<Element>(ids.Count);
            foreach (var id in ids)
            {
                var e = Get(id);
                if (e != null) list.Add(e);
            }
            return list;
        }

        public List<CategoryInfo> Categories(Scope scope, bool includeAnnotation)
        {
            var elements = ModelData.Elements(_doc, _isLink ? null : _uidoc, scope, includeAnnotation);
            _seen.Clear();
            foreach (var e in elements) _seen[e.Id.Value()] = e;
            return ModelData.Categories(elements);
        }

        public Dictionary<long, string> Labels(IReadOnlyList<long> ids, bool byType)
        {
            var map = new Dictionary<long, string>(ids.Count);
            var typeNames = new Dictionary<long, string>();
            foreach (var e in Get(ids))
            {
                string label;
                if (byType)
                {
                    var tid = e.GetTypeId();
                    long key = tid.Value();
                    if (!typeNames.TryGetValue(key, out label!))
                    {
                        var t = _doc.GetElement(tid) as ElementType;
                        label = t == null ? e.Name : (string.IsNullOrEmpty(t.FamilyName) ? t.Name : t.FamilyName + ": " + t.Name);
                        typeNames[key] = label;
                    }
                }
                else if (e is SpatialElement sp)
                    label = (sp.Number ?? "") + " - " + (sp.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? sp.Name);
                else label = e.Name;
                map[e.Id.Value()] = label;
            }
            return map;
        }

        public List<ParamInfo> Parameters(CategoryInfo category, int sample = 400) =>
            ModelData.Parameters(_doc, Get(category.Elements), sample);

        public ParamTable Read(string tableName, IReadOnlyList<long> ids, IReadOnlyList<ParamColumn> columns, Action<double>? progress = null) =>
            ModelData.Read(_doc, tableName, Get(ids), columns, progress);

        public ParamTable CurrentFor(ParamTable edited)
        {
            // A sheet exported one row per type reads back against the types themselves.
            if (edited.IndexOfKey("@count") >= 0)
                return ReadTypes(edited.Name, edited.Rows.Select(r => r.ElementId).ToList(), edited.Columns.Where(c => ModelData.IsTypeKey(c.Key)).ToList());
            var elements = Get(edited.Rows.Select(r => r.ElementId).ToList());
            var available = ModelData.Parameters(_doc, elements);
            var byKey = available.ToDictionary(p => p.Key);
            var columns = new List<ParamColumn>();
            foreach (var c in edited.Columns)
            {
                if (c.Key.StartsWith("@", StringComparison.Ordinal)) continue;
                if (byKey.TryGetValue(c.Key, out var p)) columns.Add(p.ToColumn());
                else
                {
                    // A hand-made sheet: match the header to a parameter by name, instance first.
                    var named = available.Where(a => string.Equals(a.Name, c.Name, StringComparison.CurrentCultureIgnoreCase)).OrderBy(a => a.OnType).FirstOrDefault();
                    if (named != null) columns.Add(new ParamColumn(named.Key, c.Name, named.Kind, named.ValueKind));
                }
            }
            return ModelData.Read(_doc, edited.Name, elements, columns);
        }

        public WriteResult Apply(IReadOnlyList<CellChange> changes, string undoName, Action<double>? progress = null)
        {
            if (_isLink)
            {
                var r = new WriteResult();
                r.Failures.Add("A linked model is read only. Open it to change its values.");
                return r;
            }
            return ModelData.Apply(_doc, changes, undoName, progress);
        }

        public void Report(string title, string text) => TaskDialog.Show(title, text);

        // ── Smart Filter ──

        public IElementReader Reader() => new ElementValues(_doc);

        public void Select(IReadOnlyCollection<long> ids) =>
            _uidoc.Selection.SetElementIds(ids.Select(Compat.Id).ToList());

        public string Isolate(IReadOnlyCollection<long> ids)
        {
            var view = _doc.ActiveView;
            using (var t = new Transaction(_doc, "CamelRoots isolate"))
            {
                t.Start();
                view.IsolateElementsTemporary(ids.Select(Compat.Id).ToList());
                t.Commit();
            }
            _uidoc.RefreshActiveView();
            return view.Name;
        }

        public void Colour(IReadOnlyList<KeyValuePair<Rgb, List<long>>> groups)
        {
            var view = _doc.ActiveView;
            var solid = new FilteredElementCollector(_doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
                .FirstOrDefault(f => f.GetFillPattern().IsSolidFill && f.GetFillPattern().Target == FillPatternTarget.Drafting);
            using (var t = new Transaction(_doc, "CamelRoots colour by value"))
            {
                t.Start();
                foreach (var g in groups)
                {
                    var c = new Color(g.Key.R, g.Key.G, g.Key.B);
                    var ogs = new OverrideGraphicSettings();
                    ogs.SetProjectionLineColor(c);
                    if (solid != null)
                    {
                        ogs.SetSurfaceForegroundPatternId(solid.Id);
                        ogs.SetSurfaceForegroundPatternColor(c);
                        ogs.SetCutForegroundPatternId(solid.Id);
                        ogs.SetCutForegroundPatternColor(c);
                    }
                    foreach (var id in g.Value) view.SetElementOverrides(Compat.Id(id), ogs);
                }
                t.Commit();
            }
            _uidoc.RefreshActiveView();
        }

        public void ResetColours(IReadOnlyCollection<long> ids)
        {
            var view = _doc.ActiveView;
            using (var t = new Transaction(_doc, "CamelRoots reset colours"))
            {
                t.Start();
                var clean = new OverrideGraphicSettings();
                foreach (var id in ids) view.SetElementOverrides(Compat.Id(id), clean);
                t.Commit();
            }
            _uidoc.RefreshActiveView();
        }

        // ── Renumber ──

        public List<Located> Locate(CategoryInfo category)
        {
            var levels = new Dictionary<long, string>();
            var result = new List<Located>(category.Count);
            foreach (var e in Get(category.Elements))
                result.Add(new Located(e.Id.Value(), Where(e), LevelOf(e, levels)));
            return result;
        }

        private static Point2? Where(Element e)
        {
            switch (e.Location)
            {
                case LocationPoint lp: return new Point2(lp.Point.X, lp.Point.Y);
                case LocationCurve lc:
                    var m = lc.Curve.Evaluate(0.5, true);
                    return new Point2(m.X, m.Y);
            }
            var bb = e.get_BoundingBox(null);
            if (bb == null) return null;
            return new Point2((bb.Min.X + bb.Max.X) / 2, (bb.Min.Y + bb.Max.Y) / 2);
        }

        private string LevelOf(Element e, Dictionary<long, string> cache)
        {
            var id = e.LevelId;
            if (id == null || id == ElementId.InvalidElementId) return "";
            if (!cache.TryGetValue(id.Value(), out var name)) cache[id.Value()] = name = _doc.GetElement(id)?.Name ?? "";
            return name;
        }

        public Dictionary<long, string?> Values(IReadOnlyList<long> ids, string key)
        {
            var result = new Dictionary<long, string?>(ids.Count);
            foreach (var id in ids)
            {
                var e = Get(id);
                var p = e == null ? null : ModelData.Resolve(e, key);
                result[id] = p == null ? null : ModelData.Text(p);
            }
            return result;
        }

        public HashSet<string> TakenValues(CategoryInfo category, string key, ICollection<long> run)
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in new FilteredElementCollector(_doc).OfCategoryId(Compat.Id(category.Id)).WhereElementIsNotElementType())
            {
                if (run.Contains(e.Id.Value())) continue;
                var p = ModelData.Resolve(e, key);
                if (p != null) { var v = ModelData.Text(p); if (v.Length > 0) taken.Add(v); }
            }
            return taken;
        }

        public IReadOnlyList<string> NumberKeys { get; } = new[]
        {
            "i:bip:" + ((int)BuiltInParameter.ROOM_NUMBER).ToString(CultureInfo.InvariantCulture),
            "i:bip:" + ((int)BuiltInParameter.ALL_MODEL_MARK).ToString(CultureInfo.InvariantCulture),
        };

        // ── Rename ──

        public List<NamedItem> Nameables(NameKind kind)
        {
            var all = new List<NamedItem>();
            switch (kind)
            {
                case NameKind.Families:
                    foreach (var f in new FilteredElementCollector(_doc).OfClass(typeof(Family)).Cast<Family>())
                        all.Add(new NamedItem(f.Id.Value(), f.Name, "family", f.FamilyCategory?.Name ?? ""));
                    break;
                case NameKind.Types:
                    foreach (var t in new FilteredElementCollector(_doc).WhereElementIsElementType().Cast<ElementType>())
                    {
                        if (t.Category == null || string.IsNullOrEmpty(t.FamilyName)) continue;
                        all.Add(new NamedItem(t.Id.Value(), t.Name, "type|" + t.FamilyName, t.Category.Name + " · " + t.FamilyName));
                    }
                    break;
                case NameKind.Views:
                    foreach (var v in new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>())
                    {
                        if (v is ViewSheet || v.ViewType == ViewType.ProjectBrowser || v.ViewType == ViewType.SystemBrowser || v.ViewType == ViewType.Internal || v.ViewType == ViewType.Undefined) continue;
                        all.Add(new NamedItem(v.Id.Value(), v.Name, "view|" + v.ViewType + (v.IsTemplate ? "|template" : ""), (v.IsTemplate ? "Template · " : "") + v.ViewType));
                    }
                    break;
                default:
                    foreach (var s in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
                        all.Add(new NamedItem(s.Id.Value(), s.Name, "sheet|" + s.Id.Value(), s.SheetNumber));
                    break;
            }
            return all;
        }

        public WriteResult Rename(IReadOnlyList<KeyValuePair<long, string>> order, string undoName)
        {
            var result = new WriteResult();
            using (var t = new Transaction(_doc, undoName))
            {
                t.Start();
                foreach (var kv in order)
                {
                    var e = _doc.GetElement(Compat.Id(kv.Key));
                    if (e == null) continue;
                    try { e.Name = kv.Value; result.Written++; }
                    catch (Exception ex) { result.Failures.Add(kv.Value + ": " + ex.Message); }
                }
                t.Commit();
            }
            return result;
        }

        // ── Sheet Maker ──

        public List<KeyValuePair<string, long>> TitleBlocks() =>
            new FilteredElementCollector(_doc).OfCategory(BuiltInCategory.OST_TitleBlocks).WhereElementIsElementType()
                .Cast<FamilySymbol>().Select(s => new KeyValuePair<string, long>(s.FamilyName + ": " + s.Name, s.Id.Value())).ToList();

        public HashSet<string> SheetNumbers() =>
            new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber), StringComparer.OrdinalIgnoreCase);

        public SheetsMade CreateSheets(IReadOnlyList<SheetEntry> entries, long titleBlockId, bool placeholders = false, Action<double>? progress = null)
        {
            var r = new SheetsMade();
            var block = titleBlockId < 0 ? ElementId.InvalidElementId : Compat.Id(titleBlockId);
            using (var t = new Transaction(_doc, "CamelRoots create sheets"))
            {
                t.Start();
                var toPlace = new List<(ViewSheet Sheet, SheetEntry Entry)>();
                foreach (var e in entries)
                {
                    var sheet = placeholders ? ViewSheet.CreatePlaceholder(_doc) : ViewSheet.Create(_doc, block);
                    sheet.SheetNumber = e.Number;
                    if (e.Name.Length > 0) sheet.Name = e.Name;
                    r.Made++;
                    if (!placeholders && e.ViewId > 0) toPlace.Add((sheet, e));
                    if (progress != null && (r.Made & 15) == 0) progress((double)r.Made / entries.Count);
                }
                // One regenerate for all sheets, so each outline knows its title block.
                if (toPlace.Count > 0) _doc.Regenerate();
                foreach (var (sheet, e) in toPlace)
                {
                    try
                    {
                        if (Place(sheet, Compat.Id(e.ViewId))) r.Placed++;
                        else r.Failures.Add(e.Number + ": " + e.View + " can't go on a sheet.");
                    }
                    catch (Exception ex) { r.Failures.Add(e.Number + ": " + ex.Message); }
                }
                t.Commit();
            }
            return r;
        }

        /// <summary>Put a view at the middle of the sheet: a viewport, or for a schedule a schedule instance.</summary>
        private bool Place(ViewSheet sheet, ElementId viewId)
        {
            var o = sheet.Outline;
            var centre = new XYZ((o.Min.U + o.Max.U) / 2, (o.Min.V + o.Max.V) / 2, 0);
            if (_doc.GetElement(viewId) is ViewSchedule)
                return ScheduleSheetInstance.Create(_doc, sheet.Id, viewId, centre) != null;
            if (!Viewport.CanAddViewToSheet(_doc, sheet.Id, viewId)) return false;
            return Viewport.Create(_doc, sheet.Id, viewId, centre) != null;
        }
    }
}
