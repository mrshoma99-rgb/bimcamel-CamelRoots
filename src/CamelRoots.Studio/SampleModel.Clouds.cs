using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Points;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    /// <summary>The point cloud tools over a made-up scan of the sample building.</summary>
    internal sealed partial class SampleModel
    {
        private CloudStore _cloudStore = SampleStore();
        private CloudDisplay _cloudDisplay = new CloudDisplay();
        private List<Plane3> _cloudFilter = new List<Plane3>();

        private static CloudStore SampleStore()
        {
            var s = new CloudStore();
            s.Boundaries.Add(new CloudBoundary { Name = "East wing", MinX = 0, MinY = 0, MaxX = 24000, MaxY = 18000 });
            s.Boundaries.Add(new CloudBoundary { Name = "Stair core", MinX = 24000, MinY = 6000, MaxX = 30000, MaxY = 12000, MinZ = 0, MaxZ = 16000 });
            s.Boundaries.Add(new CloudBoundary { Name = "Car park ramp", MinX = 60000, MinY = 0, MaxX = 70000, MaxY = 8000, Empty = true });
            s.ViewPresets.Add(new ViewPreset { Name = "Survey check", Color = CloudColorMode.ByLevels });
            s.ModelPresets.Add(new ModelPreset { Name = "Level 1 east", Levels = "1;1;0;0", Boundary = "East wing" });
            return s;
        }

        public string ActiveViewName() => "Level 1";
        public bool ViewTakesBox() => true;

        public List<LevelInfo> StoryLevels() => LevelNames.Select((n, i) => new LevelInfo(n, i * 4000.0)).ToList();

        public List<ScopeBoxInfo> ScopeBoxBounds() => ScopeBoxes().Select((s, i) => new ScopeBoxInfo { Name = s.Key, MinX = i * 20000, MinY = 0, MinZ = 0, MaxX = i * 20000 + 18000, MaxY = 16000, MaxZ = 16000 }).ToList();

        public CloudStore LoadCloudStore() => CloudStore.Parse(_cloudStore.ToText());
        public WriteResult SaveCloudStore(CloudStore store) { _cloudStore = CloudStore.Parse(store.ToText()); return new WriteResult { Written = 1 }; }

        public WriteResult FilterClouds(IReadOnlyList<Plane3> planes) { _cloudFilter = planes.ToList(); return new WriteResult { Written = _clouds.Count }; }

        /// <summary>The scan covers x 0-40 m, y 0-20 m, up to the top of Level 3; nothing above.</summary>
        public bool AnyPointInside(IReadOnlyList<Plane3> planes)
        {
            for (double x = 500; x < 40000; x += 1000)
                for (double y = 500; y < 20000; y += 1000)
                    for (double z = 200; z < 15800; z += 400)
                        if (planes.All(p => p.Keeps(x, y, z))) return true;
            return false;
        }

        public CloudDisplay ReadCloudDisplay() => new CloudDisplay { Color = _cloudDisplay.Color, Halftone = _cloudDisplay.Halftone };
        public WriteResult SetCloudDisplay(CloudDisplay display, IReadOnlyList<LevelInfo> levels) { _cloudDisplay = display; return new WriteResult { Written = 1 }; }
        public void SelectElements(IReadOnlyList<long> ids) { }
        public WriteResult IsolateInView(long cloud) => new WriteResult { Written = 1 };
        public void ZoomTo(long cloud) { }

        public List<CloudPoint> ReadCloudPoints(IReadOnlyList<long>? clouds, CloudDensity density)
        {
            var list = new List<CloudPoint>();
            for (double x = 0; x < 40000; x += 500)
                for (double y = 0; y < 20000; y += 500)
                    list.Add(new CloudPoint(x, y, 3000 + Math.Sin(x / 5000) * 400, 0x8899AA));
            return list.Where(p => _cloudFilter.All(f => f.Keeps(p.X, p.Y, p.Z))).ToList();
        }

        public WriteResult ImportAsciiCloud(string path) => new WriteResult { Written = 1 };
        public WriteResult DxfToFamily(string template, string dxf, bool originToOrigin) => new WriteResult { Written = 1 };
        public string FamilyTemplateFolder() => @"C:\ProgramData\Autodesk\RVT 2027\Family Templates\English";
    }

    /// <summary>The Studio runs model work at once, and has no view to draw in.</summary>
    internal sealed class StudioRunner : IModelRunner
    {
        public void Run(Action work) => work();
        public void PickBox(Action<(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)?> done) => done((2000, 2000, 0, 14000, 10000, 0));
    }
}
