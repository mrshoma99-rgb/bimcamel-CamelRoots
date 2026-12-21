using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Data;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Gltf;
using CamelRoots.Core.Measure;
using CamelRoots.Core.Thumbs;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel
    {
        // ── glTF Export ──────────────────────────────────────────────────────

        private readonly Dictionary<long, List<long>> _gltfFamilies = new Dictionary<long, List<long>>();

        public List<CheckNode> GltfTree(Scope scope)
        {
            _gltfFamilies.Clear();
            var roots = new List<CheckNode>();
            long key = 1;
            foreach (var c in _categories.Where(c => !c.IsAnnotation).OrderBy(c => c.Name))
            {
                var elems = c.Elements.Select(id => _elements[id]).Where(e => scope != Scope.ActiveView || e.InView).ToList();
                if (scope == Scope.Selection) elems = elems.Where(e => SelectionIds.Contains(e.Id)).ToList();
                if (elems.Count == 0) continue;
                var root = new CheckNode(c.Name, -1, elems.Count.ToString());
                foreach (var g in elems.GroupBy(e => e.Family.Length > 0 ? e.Family : c.Name).OrderBy(g => g.Key))
                {
                    _gltfFamilies[key] = g.Select(e => e.Id).ToList();
                    root.Add(new CheckNode(g.Key, key++, g.Count().ToString()));
                }
                roots.Add(root);
            }
            return roots;
        }

        public WriteResult ExportGltf(IReadOnlyCollection<long> families, Scope scope, bool links, GltfOptions options, string path, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var meshes = new List<GltfMesh>();
            foreach (var f in families)
                if (_gltfFamilies.TryGetValue(f, out var ids))
                    foreach (var id in ids)
                    {
                        var e = _elements[id];
                        float x = (float)(e.At?.X ?? 0), z = (float)(e.At?.Y ?? 0);
                        meshes.Add(new GltfMesh
                        {
                            Name = e.Family + " " + id, ElementId = id, Category = e.Category.Name,
                            Positions = { x, 0, z, x + 1, 0, z, x, 1, z },
                            Indices = { 0, 1, 2 },
                        });
                    }
            GltfWriter.Write(meshes, new[] { new GltfMaterial { Name = "Default" } }, options, path);
            r.Written = meshes.Count;
            progress?.Invoke(1);
            return r;
        }

        // ── Measure 3D ───────────────────────────────────────────────────────

        public Point3 FromOrigin(Point3 p, RefPoint origin) =>
            origin == RefPoint.ProjectBasePoint ? new Point3(p.X - 12000, p.Y - 4000, p.Z) :
            origin == RefPoint.SurveyPoint ? new Point3(p.X + 512000, p.Y + 214000, p.Z + 32000) : p;

        // ── Family Previews ──────────────────────────────────────────────────

        public string? CurrentFamilyCategory => "Doors";

        public List<string> OpenFamilies() => new List<string> { "Single-Flush", "Double-Glass", "Desk" };

        public WriteResult UpdateCurrentPreview(ThumbnailSettings settings) => new WriteResult { Written = 1 };

        public WriteResult UpdatePreviews(IReadOnlyList<string> filesOrTitles, bool openFamilies, ThumbnailSettings settings, Action<double>? progress = null)
        {
            progress?.Invoke(1);
            return new WriteResult { Written = filesOrTitles.Count };
        }
    }
}
