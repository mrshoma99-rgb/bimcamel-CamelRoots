using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Gltf;
using CamelRoots.Core.Thumbs;
using CamelRoots.Model;
using Point3 = CamelRoots.Core.Measure.Point3;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── glTF Export ──────────────────────────────────────────────────────

        private readonly Dictionary<long, List<ElementId>> _gltfFamilies = new Dictionary<long, List<ElementId>>();
        private readonly Dictionary<long, string> _gltfCategory = new Dictionary<long, string>();

        private IEnumerable<Element> ModelElementsIn(Scope scope)
        {
            IEnumerable<Element> all;
            if (scope == Scope.Selection)
                all = _uidoc.Selection.GetElementIds().Select(id => _doc.GetElement(id)).Where(e => e != null);
            else
                all = new FilteredElementCollector(_doc, _doc.ActiveView.Id).WhereElementIsNotElementType();
            return all.Where(e => e.Category != null && e.Category.CategoryType == CategoryType.Model && !(e is RevitLinkInstance) && e.Category.BuiltIn() != BuiltInCategory.OST_Cameras);
        }

        private static string FamilyOf(Element e, Document doc)
        {
            if (e is FamilyInstance fi) return fi.Symbol?.FamilyName ?? e.Name;
            var t = doc.GetElement(e.GetTypeId()) as ElementType;
            return t?.FamilyName is string f && f.Length > 0 ? f : e.Category?.Name ?? "";
        }

        public List<CheckNode> GltfTree(Scope scope)
        {
            _gltfFamilies.Clear();
            _gltfCategory.Clear();
            var roots = new List<CheckNode>();
            long key = 1;
            foreach (var cat in ModelElementsIn(scope).GroupBy(e => e.Category.Name).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
            {
                var root = new CheckNode(cat.Key, -1, cat.Count().ToString(System.Globalization.CultureInfo.InvariantCulture));
                foreach (var fam in cat.GroupBy(e => FamilyOf(e, _doc)).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase))
                {
                    _gltfFamilies[key] = fam.Select(e => e.Id).ToList();
                    _gltfCategory[key] = cat.Key;
                    root.Add(new CheckNode(fam.Key, key++, fam.Count().ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
                roots.Add(root);
            }
            return roots;
        }

        public WriteResult ExportGltf(IReadOnlyCollection<long> families, Scope scope, bool links, GltfOptions options, string path, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var view = _doc.ActiveView;
            var materials = new List<GltfMaterial>();
            var materialIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            var meshes = new List<GltfMesh>();
            var ids = families.Where(_gltfFamilies.ContainsKey).SelectMany(f => _gltfFamilies[f]).ToList();
            var cats = new HashSet<string>(families.Where(_gltfCategory.ContainsKey).Select(f => _gltfCategory[f]), StringComparer.Ordinal);
            var geo = new Options { ComputeReferences = false, IncludeNonVisibleObjects = false };
            if (scope == Scope.ActiveView && !(view is ViewSheet)) geo.View = view; else geo.DetailLevel = ViewDetailLevel.Fine;

            int n = 0, total = Math.Max(1, ids.Count);
            foreach (var id in ids)
            {
                if (n++ % 50 == 0) progress?.Invoke(0.9 * n / total);
                var e = _doc.GetElement(id);
                if (e == null) continue;
                try
                {
                    if (AddElement(e, _doc, Transform.Identity, geo, options.Normals, materials, materialIndex, meshes, "")) r.Written++;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex) { r.Failures.Add(e.Name + ": " + ex.Message); }
            }

            if (links && scope == Scope.ActiveView)
            {
                foreach (RevitLinkInstance link in new FilteredElementCollector(_doc, view.Id).OfClass(typeof(RevitLinkInstance)))
                {
                    var ldoc = link.GetLinkDocument();
                    if (ldoc == null) continue;
                    var t = link.GetTotalTransform();
                    var lgeo = new Options { ComputeReferences = false, DetailLevel = view.DetailLevel };
                    foreach (var e in new FilteredElementCollector(ldoc).WhereElementIsNotElementType())
                    {
                        if (e.Category == null || e.Category.CategoryType != CategoryType.Model || !cats.Contains(e.Category.Name)) continue;
                        try { if (AddElement(e, ldoc, t, lgeo, options.Normals, materials, materialIndex, meshes, ldoc.Title)) r.Written++; }
                        catch (Autodesk.Revit.Exceptions.ApplicationException ex) { r.Failures.Add(ldoc.Title + " · " + e.Name + ": " + ex.Message); }
                    }
                }
            }

            if (materials.Count == 0) materials.Add(new GltfMaterial { Name = "Default" });
            GltfWriter.Write(meshes, materials, options, path);
            progress?.Invoke(1);
            return r;
        }

        private static bool AddElement(Element e, Document doc, Transform outer, Options geo, bool normals,
            List<GltfMaterial> materials, Dictionary<string, int> materialIndex, List<GltfMesh> meshes, string link)
        {
            var g = e.get_Geometry(geo);
            if (g == null) return false;
            // One mesh per element and material, so ByMaterial merges cleanly and ByElement keeps colours.
            var byMaterial = new Dictionary<int, GltfMesh>();
            GltfMesh For(ElementId materialId)
            {
                int m = Material(doc, materialId, e, materials, materialIndex);
                if (!byMaterial.TryGetValue(m, out var mesh))
                {
                    mesh = new GltfMesh { Name = e.Name + " [" + e.Id.Value() + "]", ElementId = e.Id.Value(), Category = e.Category?.Name ?? "", Material = m, Normals = normals ? new List<float>() : null };
                    mesh.Extras["family"] = FamilyOf(e, doc);
                    if (link.Length > 0) mesh.Extras["link"] = link;
                    byMaterial[m] = mesh;
                }
                return mesh;
            }
            Walk(g, outer, For);
            int before = meshes.Count;
            foreach (var m in byMaterial.Values) if (m.Indices.Count > 0) meshes.Add(m);
            return meshes.Count > before;
        }

        private static void Walk(GeometryElement g, Transform t, Func<ElementId, GltfMesh> mesh)
        {
            foreach (var o in g)
            {
                switch (o)
                {
                    case Solid s when s.Faces.Size > 0 && s.Volume >= 0:
                        foreach (Face f in s.Faces)
                        {
                            Mesh tri;
                            try { tri = f.Triangulate(); } catch (Autodesk.Revit.Exceptions.ApplicationException) { continue; }
                            if (tri != null) AddMesh(tri, t, mesh(f.MaterialElementId));
                        }
                        break;
                    case Mesh m:
                        AddMesh(m, t, mesh(m.MaterialElementId));
                        break;
                    case GeometryInstance gi:
                        var inner = gi.GetSymbolGeometry();
                        if (inner != null) Walk(inner, t.Multiply(gi.Transform), mesh);
                        break;
                }
            }
        }

        /// <summary>Revit is Z-up in feet; glTF is Y-up in metres.</summary>
        private static void AddMesh(Mesh m, Transform t, GltfMesh into)
        {
            const float M = 0.3048f;
            bool flat = into.Normals != null;
            int baseIndex = into.Positions.Count / 3;
            void Put(XYZ p)
            {
                var q = t.OfPoint(p);
                into.Positions.Add((float)q.X * M);
                into.Positions.Add((float)q.Z * M);
                into.Positions.Add((float)-q.Y * M);
            }
            if (!flat)
            {
                for (int i = 0; i < m.Vertices.Count; i++) Put(m.Vertices[i]);
                for (int i = 0; i < m.NumTriangles; i++)
                {
                    var tri = m.get_Triangle(i);
                    into.Indices.Add(baseIndex + (int)tri.get_Index(0));
                    into.Indices.Add(baseIndex + (int)tri.get_Index(1));
                    into.Indices.Add(baseIndex + (int)tri.get_Index(2));
                }
                return;
            }
            // With normals, each triangle gets its own corners and its face normal (flat shading).
            for (int i = 0; i < m.NumTriangles; i++)
            {
                var tri = m.get_Triangle(i);
                XYZ a = t.OfPoint(tri.get_Vertex(0)), b = t.OfPoint(tri.get_Vertex(1)), c = t.OfPoint(tri.get_Vertex(2));
                var nrm = (b - a).CrossProduct(c - a);
                nrm = nrm.GetLength() > 1e-12 ? nrm.Normalize() : XYZ.BasisZ;
                foreach (var p in new[] { tri.get_Vertex(0), tri.get_Vertex(1), tri.get_Vertex(2) })
                {
                    Put(p);
                    into.Normals!.Add((float)nrm.X);
                    into.Normals.Add((float)nrm.Z);
                    into.Normals.Add((float)-nrm.Y);
                }
                int k = into.Positions.Count / 3 - 3;
                into.Indices.Add(k); into.Indices.Add(k + 1); into.Indices.Add(k + 2);
            }
        }

        private static int Material(Document doc, ElementId id, Element owner, List<GltfMaterial> materials, Dictionary<string, int> index)
        {
            if (id == ElementId.InvalidElementId && owner.Category?.Material is Material cm) id = cm.Id;
            var mat = doc.GetElement(id) as Material;
            string key = mat == null ? "<default>" : doc.Title + "|" + mat.Id.Value();
            if (index.TryGetValue(key, out var i)) return i;
            var g = new GltfMaterial { Name = mat?.Name ?? "Default" };
            if (mat != null && mat.Color.IsValid)
            {
                g.R = mat.Color.Red / 255f; g.G = mat.Color.Green / 255f; g.B = mat.Color.Blue / 255f;
                g.A = 1f - mat.Transparency / 100f;
            }
            materials.Add(g);
            index[key] = materials.Count - 1;
            return materials.Count - 1;
        }

        // ── Measure 3D ───────────────────────────────────────────────────────

        public Point3 FromOrigin(Point3 p, RefPoint origin)
        {
            const double Mm = 304.8;
            var q = new XYZ(p.X / Mm, p.Y / Mm, p.Z / Mm);
            if (origin == RefPoint.ProjectBasePoint)
            {
                foreach (BasePoint bp in new FilteredElementCollector(_doc).OfClass(typeof(BasePoint)))
                    if (!bp.IsShared) { q = q - bp.Position; break; }
            }
            else if (origin == RefPoint.SurveyPoint)
                q = _doc.ActiveProjectLocation.GetTotalTransform().Inverse.OfPoint(q);
            return new Point3(q.X * Mm, q.Y * Mm, q.Z * Mm);
        }

        // ── Family Previews ──────────────────────────────────────────────────

        public string? CurrentFamilyCategory => _doc.IsFamilyDocument ? _doc.OwnerFamily?.FamilyCategory?.Name ?? "" : null;

        public List<string> OpenFamilies() =>
            _doc.Application.Documents.Cast<Document>().Where(d => d.IsFamilyDocument).Select(d => d.Title).OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();

        public WriteResult UpdateCurrentPreview(ThumbnailSettings settings)
        {
            var r = new WriteResult();
            if (!_doc.IsFamilyDocument) { r.Failures.Add("The active document is not a family."); return r; }
            try
            {
                var view = PreparePreview(_doc, settings, r);
                if (view == null) return r;
                if (_doc.PathName.Length == 0) { r.Notes.Add("The family has never been saved; its preview view is set and is used when you save it."); r.Written = 1; return r; }
                _doc.Save(new SaveOptions { PreviewViewId = view.Id });
                r.Written = 1;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex) { r.Failures.Add(_doc.Title + ": " + ex.Message); }
            return r;
        }

        public WriteResult UpdatePreviews(IReadOnlyList<string> filesOrTitles, bool openFamilies, ThumbnailSettings settings, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var app = _doc.Application;
            int n = 0;
            foreach (var item in filesOrTitles)
            {
                progress?.Invoke((double)n++ / Math.Max(1, filesOrTitles.Count));
                Document? fam = null;
                bool opened = false;
                string name = openFamilies ? item : Path.GetFileName(item);
                try
                {
                    if (openFamilies) fam = app.Documents.Cast<Document>().FirstOrDefault(d => d.IsFamilyDocument && d.Title == item);
                    else { fam = app.OpenDocumentFile(item); opened = true; }
                    if (fam == null) { r.Failures.Add(name + ": not open."); continue; }
                    var view = PreparePreview(fam, settings, r);
                    if (view == null) continue;
                    if (openFamilies)
                    {
                        if (fam.PathName.Length == 0) { r.Notes.Add(name + ": never saved, so only its preview view was set."); r.Written++; continue; }
                        if (!fam.IsModifiable && !fam.IsReadOnly) fam.Save(new SaveOptions { PreviewViewId = view.Id });
                        r.Written++;
                        continue;
                    }
                    if (settings.SaveInPlace)
                    {
                        File.Copy(item, ThumbnailSettings.BackupPath(item), true);
                        fam.Save(new SaveOptions { PreviewViewId = view.Id });
                    }
                    else
                    {
                        var target = ThumbnailSettings.OutputPath(item, settings);
                        Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
                        fam.SaveAs(target, new SaveAsOptions { OverwriteExistingFile = true, PreviewViewId = view.Id });
                    }
                    r.Written++;
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex) { r.Failures.Add(name + ": " + ex.Message); }
                catch (IOException ex) { r.Failures.Add(name + ": " + ex.Message); }
                catch (UnauthorizedAccessException ex) { r.Failures.Add(name + ": " + ex.Message); }
                finally { if (opened && fam != null) fam.Close(false); }
            }
            progress?.Invoke(1);
            return r;
        }

        /// <summary>Find or make the preview view of a family and set it up; optionally save it as a PNG.</summary>
        private static View? PreparePreview(Document fam, ThumbnailSettings s, WriteResult r)
        {
            var cat = fam.OwnerFamily?.FamilyCategory;
            var bic = cat?.BuiltIn() ?? BuiltInCategory.INVALID;
            bool is3D = cat != null && cat.CategoryType == CategoryType.Model && bic != BuiltInCategory.OST_DetailComponents && bic != BuiltInCategory.OST_ProfileFamilies;
            var look = s.For(cat?.Name, is3D);
            View? view;
            using (var t = new Transaction(fam, "CamelRoots: preview view"))
            {
                t.Start();
                if (is3D)
                {
                    var v3 = new FilteredElementCollector(fam).OfClass(typeof(View3D)).Cast<View3D>().FirstOrDefault(v => !v.IsTemplate && v.Name == s.ViewName);
                    if (v3 == null)
                    {
                        var type = new FilteredElementCollector(fam).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().FirstOrDefault(x => x.ViewFamily == ViewFamily.ThreeDimensional);
                        if (type == null) { t.RollBack(); r.Failures.Add(fam.Title + ": no 3D view type."); return null; }
                        v3 = View3D.CreateIsometric(fam, type.Id);
                        try { v3.Name = s.ViewName; } catch (Autodesk.Revit.Exceptions.ArgumentException) { }
                    }
                    if (v3.IsPerspective == false) v3.SetOrientation(Orientation(look.ViewType));
                    view = v3;
                }
                else
                {
                    view = new FilteredElementCollector(fam).OfClass(typeof(View)).Cast<View>()
                        .FirstOrDefault(v => !v.IsTemplate && (v.ViewType == ViewType.FloorPlan || v.ViewType == ViewType.DraftingView || v.ViewType == ViewType.Elevation || v.ViewType == ViewType.Detail));
                    if (view == null) { t.RollBack(); r.Failures.Add(fam.Title + ": no plan or front view for the preview."); return null; }
                }
                try { view.DetailLevel = Detail(look.DetailLevel); } catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                try { view.DisplayStyle = Style(look.DisplayStyle); } catch (Autodesk.Revit.Exceptions.ArgumentException) { } catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                t.Commit();
            }
            if (s.SaveImages && Directory.Exists(s.ImageFolder))
            {
                try
                {
                    var o = new ImageExportOptions
                    {
                        ExportRange = ExportRange.SetOfViews,
                        FilePath = Path.Combine(s.ImageFolder, Path.GetFileNameWithoutExtension(fam.Title)),
                        HLRandWFViewsFileType = ImageFileType.PNG,
                        ShadowViewsFileType = ImageFileType.PNG,
                        ImageResolution = ImageResolution.DPI_150,
                        ZoomType = ZoomFitType.FitToPage,
                        PixelSize = 512,
                        FitDirection = s.KeepAspect ? FitDirectionType.Horizontal : FitDirectionType.Vertical,
                    };
                    o.SetViewsAndSheets(new List<ElementId> { view.Id });
                    fam.ExportImage(o);
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException ex) { r.Notes.Add(fam.Title + ": image not saved, " + ex.Message); }
            }
            return view;
        }

        private static ViewOrientation3D Orientation(string viewType)
        {
            XYZ forward;
            switch (viewType)
            {
                case "Front": forward = new XYZ(0, 1, 0); break;
                case "Back": forward = new XYZ(0, -1, 0); break;
                case "Left": forward = new XYZ(1, 0, 0); break;
                case "Right": forward = new XYZ(-1, 0, 0); break;
                case "Top": case "Plan": return new ViewOrientation3D(new XYZ(0, 0, 100), XYZ.BasisY, -XYZ.BasisZ);
                case "3D View: Front, Left": forward = new XYZ(1, 1, -1).Normalize(); break;
                default: forward = new XYZ(-1, 1, -1).Normalize(); break; // top, front, right
            }
            var horizontal = new XYZ(forward.X, forward.Y, 0);
            var right = horizontal.GetLength() < 1e-9 ? XYZ.BasisX : horizontal.Normalize().CrossProduct(XYZ.BasisZ);
            var up = right.CrossProduct(forward).Normalize();
            if (up.Z < 0) up = up.Negate();
            return new ViewOrientation3D(forward.Negate().Multiply(100), up, forward);
        }

        private static ViewDetailLevel Detail(string s) => s switch { "Coarse" => ViewDetailLevel.Coarse, "Medium" => ViewDetailLevel.Medium, _ => ViewDetailLevel.Fine };

        private static DisplayStyle Style(string s) => s switch
        {
            "Wireframe" => DisplayStyle.Wireframe,
            "Hidden Line" => DisplayStyle.HLR,
            "Shaded" => DisplayStyle.Shading,
            "Consistent Colors" => DisplayStyle.FlatColors,
            "Rendering" => DisplayStyle.Rendering,
            _ => DisplayStyle.Realistic,
        };
    }
}
