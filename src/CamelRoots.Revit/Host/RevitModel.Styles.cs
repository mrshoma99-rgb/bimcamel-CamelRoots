using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Styles;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── Style Merge ──
        // Each kind: list (with instance counts), users (what Sync moves), and the move itself.

        public List<StyleEntry> Styles(StyleKind kind)
        {
            var list = kind switch
            {
                StyleKind.LineStyles => LineStyles(),
                StyleKind.LinePatterns => LinePatterns(),
                StyleKind.FilledRegions => FilledRegionTypes(),
                StyleKind.FillPatterns => FillPatterns(),
                StyleKind.DimensionStyles => TypedStyles<DimensionType, Dimension>(kind),
                StyleKind.TextStyles => TypedStyles<TextNoteType, TextNote>(kind),
                StyleKind.Materials => Materials(),
                StyleKind.Families => FamilyStyles(),
                _ => new List<StyleEntry>(),
            };
            return list.OrderBy(e => e.Group, Core.Text.NaturalComparer.Instance).ThenBy(e => e.Name, Core.Text.NaturalComparer.Instance).ToList();
        }

        public List<long> StyleUsers(StyleKind kind, long id) => Users(kind).TryGetValue(id, out var u) ? u : new List<long>();

        public WriteResult MergeStyles(StyleKind kind, IReadOnlyList<(long From, long To)> pairs, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots style merge");
            try
            {
                switch (kind)
                {
                    case StyleKind.LineStyles: MergeLineStyles(pairs, r); break;
                    case StyleKind.LinePatterns: MergeLinePatterns(pairs, r); break;
                    case StyleKind.FillPatterns: MergeFillPatterns(pairs, r); break;
                    case StyleKind.Materials: MergeMaterials(pairs, r); break;
                    case StyleKind.Families: MergeFamilies(pairs, r, progress); break;
                    default: MergeTypes(kind, pairs, r, progress); break;
                }
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            Finish(t, r);
            return r;
        }

        public WriteResult DeleteStyles(StyleKind kind, IReadOnlyList<long> ids)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots delete styles");
            foreach (var id in ids)
            {
                var e = _doc.GetElement(Compat.Id(id));
                if (e == null) continue;
                // A line style is a sub-category: deleting its graphics style alone is refused.
                var target = e is GraphicsStyle gs && gs.GraphicsStyleCategory != null ? gs.GraphicsStyleCategory.Id : e.Id;
                try { _doc.Delete(target); r.Written++; }
                catch (Exception ex) { r.Failures.Add(e.Name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        private Dictionary<long, List<long>> Users(StyleKind kind)
        {
            var d = new Dictionary<long, List<long>>();
            void Add(long style, long user) { if (!d.TryGetValue(style, out var l)) d[style] = l = new List<long>(); l.Add(user); }
            switch (kind)
            {
                case StyleKind.LineStyles:
                    foreach (CurveElement c in new FilteredElementCollector(_doc).OfClass(typeof(CurveElement)))
                        if (c.LineStyle != null) Add(c.LineStyle.Id.Value(), c.Id.Value());
                    break;
                case StyleKind.FilledRegions:
                    foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(FilledRegion))) Add(e.GetTypeId().Value(), e.Id.Value());
                    break;
                case StyleKind.DimensionStyles:
                    foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(Dimension))) Add(e.GetTypeId().Value(), e.Id.Value());
                    break;
                case StyleKind.TextStyles:
                    foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(TextNote))) Add(e.GetTypeId().Value(), e.Id.Value());
                    break;
                case StyleKind.Families:
                    foreach (FamilyInstance fi in new FilteredElementCollector(_doc).OfClass(typeof(FamilyInstance)))
                    {
                        var f = fi.Symbol?.Family;
                        if (f != null) Add(f.Id.Value(), fi.Id.Value());
                    }
                    break;
                case StyleKind.FillPatterns:
                    foreach (FilledRegionType ft in new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)))
                        foreach (var p in new[] { ft.ForegroundPatternId, ft.BackgroundPatternId }.Distinct())
                            if (p != ElementId.InvalidElementId) Add(p.Value(), ft.Id.Value());
                    foreach (Material m in new FilteredElementCollector(_doc).OfClass(typeof(Material)))
                        foreach (var p in new[] { m.SurfaceForegroundPatternId, m.SurfaceBackgroundPatternId, m.CutForegroundPatternId, m.CutBackgroundPatternId }.Distinct())
                            if (p != ElementId.InvalidElementId) Add(p.Value(), m.Id.Value());
                    break;
                case StyleKind.Materials:
                    foreach (var u in MaterialUses()) Add(u.Material, u.User);
                    break;
            }
            return d;
        }

        private static int Count(Dictionary<long, List<long>> users, long id) => users.TryGetValue(id, out var l) ? l.Count : 0;

        private static string Hex(Color? c) => c != null && c.IsValid ? "#" + c.Red.ToString("X2") + c.Green.ToString("X2") + c.Blue.ToString("X2") : "";

        private static string Hex(int revitColor) => "#" + (revitColor & 0xFF).ToString("X2") + ((revitColor >> 8) & 0xFF).ToString("X2") + ((revitColor >> 16) & 0xFF).ToString("X2");

        private string NameOf(ElementId id) => id == ElementId.InvalidElementId ? "" : _doc.GetElement(id)?.Name ?? "";

        private static string MmText(double feet) => (feet * MmPerFoot).ToString("0.##", CultureInfo.InvariantCulture) + " mm";

        private static void Props(StyleEntry e, params string[] values)
        {
            var keys = StyleColumns.For(e.Kind);
            for (int i = 0; i < keys.Count && i < values.Length; i++) e.Props.Add(new KeyValuePair<string, string>(keys[i], values[i] ?? ""));
        }

        // ── Line styles: sub-categories of Lines ──

        private List<StyleEntry> LineStyles()
        {
            var users = Users(StyleKind.LineStyles);
            var list = new List<StyleEntry>();
            var lines = _doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
            foreach (Category sub in lines.SubCategories)
            {
                var gs = sub.GetGraphicsStyle(GraphicsStyleType.Projection);
                if (gs == null) continue;
                var pat = sub.GetLinePatternId(GraphicsStyleType.Projection);
                var e = new StyleEntry
                {
                    Id = gs.Id.Value(), Kind = StyleKind.LineStyles, Name = sub.Name, Color = Hex(sub.LineColor),
                    Instances = Count(users, gs.Id.Value()), BuiltIn = sub.Id.Value() < 0,
                };
                Props(e, pat == LinePatternElement.GetSolidPatternId() || pat == ElementId.InvalidElementId ? "Solid" : NameOf(pat),
                    (sub.GetLineWeight(GraphicsStyleType.Projection) ?? 0).ToString(CultureInfo.InvariantCulture));
                list.Add(e);
            }
            return list;
        }

        private void MergeLineStyles(IReadOnlyList<(long From, long To)> pairs, WriteResult r)
        {
            var map = pairs.ToDictionary(p => p.From, p => _doc.GetElement(Compat.Id(p.To)) as GraphicsStyle);
            foreach (CurveElement c in new FilteredElementCollector(_doc).OfClass(typeof(CurveElement)).ToList())
            {
                if (c.LineStyle == null || !map.TryGetValue(c.LineStyle.Id.Value(), out var to) || to == null) continue;
                try { c.LineStyle = to; r.Written++; }
                catch (Exception ex) { r.Failures.Add(c.Id.Value() + ": " + ex.Message); }
            }
        }

        // ── Line patterns, used by categories and sub-categories ──

        private IEnumerable<(Category Cat, GraphicsStyleType Kind)> CategoryPatternSlots()
        {
            foreach (Category c in _doc.Settings.Categories)
            {
                foreach (var k in new[] { GraphicsStyleType.Projection, GraphicsStyleType.Cut }) yield return (c, k);
                foreach (Category sub in c.SubCategories)
                    foreach (var k in new[] { GraphicsStyleType.Projection, GraphicsStyleType.Cut }) yield return (sub, k);
            }
        }

        private List<StyleEntry> LinePatterns()
        {
            var uses = new Dictionary<long, int>();
            foreach (var (cat, k) in CategoryPatternSlots())
            {
                ElementId id;
                try { id = cat.GetLinePatternId(k); } catch (Exception) { continue; }
                if (id != ElementId.InvalidElementId) Bump(uses, id.Value());
            }
            var list = new List<StyleEntry>();
            foreach (LinePatternElement lp in new FilteredElementCollector(_doc).OfClass(typeof(LinePatternElement)))
            {
                var segs = lp.GetLinePattern().GetSegments().Select(s => s.Type == LinePatternSegmentType.Dot ? "dot" : (s.Type == LinePatternSegmentType.Dash ? "dash " : "space ") + (s.Length * MmPerFoot).ToString("0.##", CultureInfo.InvariantCulture));
                var e = new StyleEntry { Id = lp.Id.Value(), Kind = StyleKind.LinePatterns, Name = lp.Name, Instances = uses.TryGetValue(lp.Id.Value(), out var n) ? n : 0 };
                Props(e, string.Join(", ", segs));
                list.Add(e);
            }
            return list;
        }

        private void MergeLinePatterns(IReadOnlyList<(long From, long To)> pairs, WriteResult r)
        {
            var map = pairs.ToDictionary(p => p.From, p => Compat.Id(p.To));
            foreach (var (cat, k) in CategoryPatternSlots())
            {
                ElementId id;
                try { id = cat.GetLinePatternId(k); } catch (Exception) { continue; }
                if (id == ElementId.InvalidElementId || !map.TryGetValue(id.Value(), out var to)) continue;
                try { cat.SetLinePatternId(to, k); r.Written++; }
                catch (Exception ex) { r.Failures.Add(cat.Name + ": " + ex.Message); }
            }
        }

        // ── Filled regions ──

        private List<StyleEntry> FilledRegionTypes()
        {
            var users = Users(StyleKind.FilledRegions);
            var list = new List<StyleEntry>();
            foreach (FilledRegionType ft in new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)))
            {
                var e = new StyleEntry { Id = ft.Id.Value(), Kind = StyleKind.FilledRegions, Name = ft.Name, Color = Hex(ft.ForegroundPatternColor), Instances = Count(users, ft.Id.Value()) };
                Props(e, NameOf(ft.ForegroundPatternId), NameOf(ft.BackgroundPatternId), ft.LineWeight.ToString(CultureInfo.InvariantCulture));
                list.Add(e);
            }
            return list;
        }

        // ── Fill patterns, used by filled region types and materials ──

        private List<StyleEntry> FillPatterns()
        {
            var users = Users(StyleKind.FillPatterns);
            var list = new List<StyleEntry>();
            foreach (FillPatternElement fp in new FilteredElementCollector(_doc).OfClass(typeof(FillPatternElement)))
            {
                var p = fp.GetFillPattern();
                var id = fp.Id.Value();
                int regions = 0, materials = 0;
                if (users.TryGetValue(id, out var u))
                    foreach (var x in u) { if (_doc.GetElement(Compat.Id(x)) is Material) materials++; else regions++; }
                var e = new StyleEntry { Id = id, Kind = StyleKind.FillPatterns, Name = fp.Name, Group = "", Instances = regions + materials, BuiltIn = p.IsSolidFill };
                Props(e, p.Target == FillPatternTarget.Model ? "Model" : "Drafting", p.IsSolidFill ? "Yes" : "No",
                    regions + materials == 0 ? "" : regions + " filled region types, " + materials + " materials");
                list.Add(e);
            }
            return list;
        }

        private void MergeFillPatterns(IReadOnlyList<(long From, long To)> pairs, WriteResult r)
        {
            var map = pairs.ToDictionary(p => p.From, p => Compat.Id(p.To));
            ElementId Swap(ElementId id) => id != ElementId.InvalidElementId && map.TryGetValue(id.Value(), out var to) ? to : id;
            foreach (FilledRegionType ft in new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)))
            {
                var fg = Swap(ft.ForegroundPatternId); var bg = Swap(ft.BackgroundPatternId);
                if (fg == ft.ForegroundPatternId && bg == ft.BackgroundPatternId) continue;
                try { ft.ForegroundPatternId = fg; ft.BackgroundPatternId = bg; r.Written++; }
                catch (Exception ex) { r.Failures.Add(ft.Name + ": " + ex.Message); }
            }
            foreach (Material m in new FilteredElementCollector(_doc).OfClass(typeof(Material)))
            {
                var a = Swap(m.SurfaceForegroundPatternId); var b = Swap(m.SurfaceBackgroundPatternId);
                var c = Swap(m.CutForegroundPatternId); var d = Swap(m.CutBackgroundPatternId);
                if (a == m.SurfaceForegroundPatternId && b == m.SurfaceBackgroundPatternId && c == m.CutForegroundPatternId && d == m.CutBackgroundPatternId) continue;
                try { m.SurfaceForegroundPatternId = a; m.SurfaceBackgroundPatternId = b; m.CutForegroundPatternId = c; m.CutBackgroundPatternId = d; r.Written++; }
                catch (Exception ex) { r.Failures.Add(m.Name + ": " + ex.Message); }
            }
        }

        // ── Dimension and text types: the element just changes type ──

        private List<StyleEntry> TypedStyles<TType, TUser>(StyleKind kind) where TType : ElementType where TUser : Element
        {
            var users = Users(kind);
            var list = new List<StyleEntry>();
            foreach (TType t in new FilteredElementCollector(_doc).OfClass(typeof(TType)))
            {
                if (string.IsNullOrEmpty(t.Name)) continue;
                var color = t.get_Parameter(BuiltInParameter.LINE_COLOR);
                var e = new StyleEntry { Id = t.Id.Value(), Kind = kind, Name = t.Name, Instances = Count(users, t.Id.Value()), Color = color != null && color.HasValue ? Hex(color.AsInteger()) : "" };
                var size = t.get_Parameter(BuiltInParameter.TEXT_SIZE);
                var font = t.get_Parameter(BuiltInParameter.TEXT_FONT)?.AsString() ?? "";
                var sizeText = size != null && size.HasValue ? MmText(size.AsDouble()) : "";
                if (t is DimensionType dt)
                {
                    e.Group = Spaced(dt.StyleType.ToString());
                    Props(e, sizeText, font);
                }
                else
                {
                    var width = t.get_Parameter(BuiltInParameter.TEXT_WIDTH_SCALE);
                    var arrow = t.get_Parameter(BuiltInParameter.LEADER_ARROWHEAD);
                    Props(e, font, sizeText, width != null && width.HasValue ? width.AsDouble().ToString("0.##", CultureInfo.InvariantCulture) : "", arrow != null ? NameOf(arrow.AsElementId()) : "");
                }
                list.Add(e);
            }
            return list;
        }

        private void MergeTypes(StyleKind kind, IReadOnlyList<(long From, long To)> pairs, WriteResult r, Action<double>? progress)
        {
            var users = Users(kind);
            int done = 0, total = pairs.Count;
            foreach (var (from, to) in pairs)
            {
                progress?.Invoke((double)done++ / Math.Max(1, total));
                if (!users.TryGetValue(from, out var list)) continue;
                var target = Compat.Id(to);
                foreach (var id in list)
                {
                    var e = _doc.GetElement(Compat.Id(id));
                    if (e == null) continue;
                    try { e.ChangeTypeId(target); r.Written++; }
                    catch (Exception ex) { r.Failures.Add(id + ": " + ex.Message); }
                }
            }
        }

        // ── Materials: types' material parameters, compound layers and category materials ──

        /// <summary>(user, material, parameter id or 0, compound layer index or -1).</summary>
        private List<(long User, long Material, long Param, int Layer)> MaterialUses()
        {
            var mats = new HashSet<long>(new FilteredElementCollector(_doc).OfClass(typeof(Material)).Select(m => m.Id.Value()));
            var uses = new List<(long, long, long, int)>();
            foreach (var t in new FilteredElementCollector(_doc).WhereElementIsElementType())
            {
                foreach (Parameter p in t.Parameters)
                {
                    if (p.StorageType != StorageType.ElementId || p.IsReadOnly) continue;
                    var v = p.AsElementId();
                    if (v != null && mats.Contains(v.Value())) uses.Add((t.Id.Value(), v.Value(), p.Id.Value(), -1));
                }
                if (t is HostObjAttributes host && host.GetCompoundStructure() is CompoundStructure cs)
                    for (int i = 0; i < cs.LayerCount; i++)
                    {
                        var m = cs.GetMaterialId(i);
                        if (m != ElementId.InvalidElementId && mats.Contains(m.Value())) uses.Add((t.Id.Value(), m.Value(), 0, i));
                    }
            }
            return uses;
        }

        private List<StyleEntry> Materials()
        {
            var count = new Dictionary<long, int>();
            foreach (var u in MaterialUses()) Bump(count, u.Material);
            var list = new List<StyleEntry>();
            foreach (Material m in new FilteredElementCollector(_doc).OfClass(typeof(Material)))
            {
                var e = new StyleEntry { Id = m.Id.Value(), Kind = StyleKind.Materials, Name = m.Name, Color = Hex(m.Color), Instances = count.TryGetValue(m.Id.Value(), out var n) ? n : 0 };
                Props(e, m.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION)?.AsString() ?? "", m.MaterialClass, NameOf(m.AppearanceAssetId));
                list.Add(e);
            }
            return list;
        }

        private void MergeMaterials(IReadOnlyList<(long From, long To)> pairs, WriteResult r)
        {
            var map = pairs.ToDictionary(p => p.From, p => Compat.Id(p.To));
            foreach (var g in MaterialUses().Where(u => map.ContainsKey(u.Material)).GroupBy(u => u.User))
            {
                var t = _doc.GetElement(Compat.Id(g.Key));
                if (t == null) continue;
                try
                {
                    CompoundStructure? cs = (t as HostObjAttributes)?.GetCompoundStructure();
                    foreach (var u in g)
                    {
                        if (u.Layer >= 0 && cs != null) cs.SetMaterialId(u.Layer, map[u.Material]);
                        else if (u.Layer < 0) foreach (Parameter p in t.Parameters) if (p.Id.Value() == u.Param) p.Set(map[u.Material]);
                    }
                    if (cs != null && g.Any(u => u.Layer >= 0)) ((HostObjAttributes)t).SetCompoundStructure(cs);
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(t.Name + ": " + ex.Message); }
            }
        }

        // ── Families: each instance moves to the new family's type of the same name ──

        private List<StyleEntry> FamilyStyles()
        {
            var users = Users(StyleKind.Families);
            var list = new List<StyleEntry>();
            foreach (Family f in new FilteredElementCollector(_doc).OfClass(typeof(Family)))
            {
                if (f.IsInPlace || !f.IsEditable || f.FamilyCategory == null) continue;
                var types = f.GetFamilySymbolIds().Select(i => _doc.GetElement(i)?.Name ?? "").Where(n => n.Length > 0).ToList();
                var e = new StyleEntry { Id = f.Id.Value(), Kind = StyleKind.Families, Name = f.Name, Group = f.FamilyCategory.Name, Instances = Count(users, f.Id.Value()), Types = types };
                Props(e, types.Count.ToString(CultureInfo.InvariantCulture), Spaced(f.FamilyPlacementType.ToString()));
                list.Add(e);
            }
            return list;
        }

        private void MergeFamilies(IReadOnlyList<(long From, long To)> pairs, WriteResult r, Action<double>? progress)
        {
            var users = Users(StyleKind.Families);
            int done = 0;
            foreach (var (from, to) in pairs)
            {
                progress?.Invoke((double)done++ / Math.Max(1, pairs.Count));
                if (!(_doc.GetElement(Compat.Id(to)) is Family target) || !users.TryGetValue(from, out var list)) continue;
                var symbols = target.GetFamilySymbolIds().Select(i => _doc.GetElement(i)).OfType<FamilySymbol>().ToList();
                var names = symbols.Select(s => s.Name).ToList();
                foreach (var id in list)
                {
                    if (!(_doc.GetElement(Compat.Id(id)) is FamilyInstance fi)) continue;
                    var name = StyleMerge.MatchType(fi.Symbol.Name, names);
                    var sym = symbols.FirstOrDefault(s => s.Name == name);
                    if (sym == null) continue;
                    try
                    {
                        if (!sym.IsActive) sym.Activate();
                        fi.ChangeTypeId(sym.Id);
                        r.Written++;
                    }
                    catch (Exception ex) { r.Failures.Add(fi.Id.Value() + ": " + ex.Message); }
                }
            }
        }
    }
}
