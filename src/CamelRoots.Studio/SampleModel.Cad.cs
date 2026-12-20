using System.Collections.Generic;
using CamelRoots.Core.Cad;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel
    {
        private List<CadLinkInfo>? _cad;

        public List<CadLinkInfo> CadLinks(bool shapes)
        {
            if (_cad != null) return _cad;
            long id = 990000;
            CadLayerInfo L(string name, string color, bool visible = true, int lines = 0, int arcs = 0, int polys = 0, int hatch = 0)
            {
                var l = new CadLayerInfo { Id = id++, Name = name, Color = color, Visible = visible };
                if (lines > 0) l.Shapes[CadShape.Line] = lines;
                if (arcs > 0) l.Shapes[CadShape.Arc] = arcs;
                if (polys > 0) l.Shapes[CadShape.PolyLine] = polys;
                if (hatch > 0) l.Shapes[CadShape.Hatch] = hatch;
                return l;
            }
            _cad = new List<CadLinkInfo>
            {
                new CadLinkInfo { Id = id++, Name = "Survey_2026-03.dwg", IsLinked = true, Layers =
                {
                    L("0", "#FFFFFF", true, 12), L("C-TOPO-MAJR", "#7F3F00", true, 0, 0, 84), L("C-TOPO-MINR", "#C0C0C0", false, 0, 0, 312),
                    L("C-PROP-LINE", "#FF0000", true, 24, 2), L("C-ROAD-EDGE", "#808080", true, 40, 18, 6), L("C-TREE", "#00FF00", true, 0, 146),
                    L("C-ANNO-TEXT", "#FFFF00", false), L("C-UTIL-DRAN", "#007FFF", true, 33, 0, 12), L("Defpoints", "#FFFFFF", false, 4),
                } },
                new CadLinkInfo { Id = id++, Name = "Kitchen_layout_rev C.dwg", IsLinked = false, Layers =
                {
                    L("A-FURN", "#00FFFF", true, 210, 44, 18), L("A-FURN-HATCH", "#808080", true, 0, 0, 0, 22), L("A-WALL", "#FFFFFF", true, 96),
                } },
            };
            return _cad;
        }

        public WriteResult SetLayersVisible(IReadOnlyList<long> layers, bool visible) => new WriteResult { Written = layers.Count };
        public WriteResult SetLayerColor(long layer, string color) => new WriteResult { Written = 1 };

        public List<(long Id, string Name)> TraceTargets(bool legend) => legend
            ? new List<(long, string)> { (1, "Door legend"), (2, "Survey key") }
            : new List<(long, string)> { (3, "Site detail 01") };

        public WriteResult TraceCad(long cad, IReadOnlyCollection<string> layers, TracingMap map, bool byShape, bool legend, long target, string newName) =>
            new WriteResult { Written = 120 };
    }
}
