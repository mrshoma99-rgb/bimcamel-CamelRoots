using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Data;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel
    {
        // ── Parameter Fill ───────────────────────────────────────────────────

        public Dictionary<long, Dictionary<string, (double? Number, string? Text)>> ElementProperties(
            IReadOnlyList<long> ids, IReadOnlyCollection<string> keys, Action<double>? progress = null)
        {
            var result = new Dictionary<long, Dictionary<string, (double? Number, string? Text)>>();
            // Project base point sits 12 m east and 4 m north of the internal origin; survey point further away.
            const double pbX = 12000, pbY = 4000, spX = 512000, spY = 214000, spZ = 32000;
            int n = 0;
            foreach (var id in ids)
            {
                progress?.Invoke(ids.Count == 0 ? 1 : (double)n++ / ids.Count);
                if (!_elements.TryGetValue(id, out var e)) continue;
                var props = new Dictionary<string, (double?, string?)>(StringComparer.Ordinal);
                double x = (e.At?.X ?? 0) * 1000, y = (e.At?.Y ?? 0) * 1000;
                double z = e.Level.Contains("2") ? 3600 : e.Level.Contains("1") ? 0 : 7200;
                foreach (var key in keys)
                {
                    var def = ElementProps.Find(key);
                    if (def == null) continue;
                    var parsed = ElementProps.Parse(key);
                    if (parsed != null)
                    {
                        if (e.At == null) continue;
                        string prefix = key.Substring(0, key.IndexOf('_'));
                        double px = x, py = y, pz = z;
                        if (prefix == "LineStart") px -= 1500;
                        else if (prefix == "LineEnd") px += 1500;
                        else if (prefix == "BBoxMin") { px -= 450; py -= 100; }
                        else if (prefix == "BBoxMax") { px += 450; py += 100; pz += 2100; }
                        else if (prefix == "BBoxCenter") pz += 1050;
                        var (point, axis) = parsed.Value;
                        if (point == RefPoint.ProjectBasePoint) { px -= pbX; py -= pbY; }
                        else if (point == RefPoint.SurveyPoint) { px += spX; py += spY; pz += spZ; }
                        double v = axis == "X" ? px : axis == "Y" ? py : pz;
                        props[key] = (Math.Round(v, 3), null);
                        continue;
                    }
                    switch (key)
                    {
                        case "ElementId": props[key] = (null, id.ToString()); break;
                        case "UniqueId": props[key] = (null, "8f3a" + id.ToString("x8") + "-0000-4c1e-9b7a-" + (id * 7919).ToString("x12")); break;
                        case "FacingFlipped": props[key] = (id % 3 == 0 ? 1 : 0, null); break;
                        case "HandFlipped": props[key] = (id % 5 == 0 ? 1 : 0, null); break;
                        case "Mirrored": props[key] = (id % 7 == 0 ? 1 : 0, null); break;
                        case "WallFlipped": if (e.Category.Name == "Walls") props[key] = (id % 2, null); break;
                        case "Rotation": props[key] = ((id % 4) * 90, null); break;
                    }
                }
                result[id] = props;
            }
            progress?.Invoke(1);
            return result;
        }
    }
}
