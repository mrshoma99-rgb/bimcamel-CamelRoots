using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.PointClouds;
using CamelRoots.Core.Points;

using RevitPoint = Autodesk.Revit.DB.PointClouds.CloudPoint;

namespace CamelRoots.Host
{
    /// <summary>
    /// A point cloud engine for .pts and .xyz text files (metres), so Revit can show them as a
    /// point cloud. The file is read once per session and held in memory; Revit asks for points by
    /// filter as it draws. The engine is registered once, the first time it is needed or when the
    /// add-in starts, so a project that holds such a cloud draws it on opening.
    /// </summary>
    internal sealed class AsciiCloudEngine : IPointCloudEngine
    {
        public const string Name = "camelroots-ascii";
        private static bool _registered;

        public static void Register()
        {
            if (_registered) return;
            try { PointCloudEngineRegistry.RegisterPointCloudEngine(Name, new AsciiCloudEngine(), true); }
            catch (Autodesk.Revit.Exceptions.ArgumentException) { /* already registered */ }
            _registered = true;
        }

        public IPointCloudAccess CreatePointCloudAccess(string identifier) => new Access(identifier);

        public void Free() { }

        private sealed class Access : IPointCloudAccess
        {
            private readonly string _path;
            private readonly RevitPoint[] _points;
            private readonly Outline _extent;

            public Access(string path)
            {
                _path = path;
                var read = File.Exists(path) ? AsciiCloud.ReadFile(path, out _) : new List<Core.Points.CloudPoint>();
                const double ftPerM = 1 / 0.3048;
                _points = new RevitPoint[read.Count];
                double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
                for (int i = 0; i < read.Count; i++)
                {
                    var p = read[i];
                    double x = p.X * ftPerM, y = p.Y * ftPerM, z = p.Z * ftPerM;
                    int rgb = p.Color < 0 ? 0xC8C8C8 : p.Color;
                    // ABGR: red in the low byte.
                    int abgr = unchecked((int)0xFF000000) | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);
                    _points[i] = new RevitPoint((float)x, (float)y, (float)z, abgr);
                    if (x < minX) minX = x; if (y < minY) minY = y; if (z < minZ) minZ = z;
                    if (x > maxX) maxX = x; if (y > maxY) maxY = y; if (z > maxZ) maxZ = z;
                }
                _extent = read.Count == 0 ? new Outline(XYZ.Zero, new XYZ(1, 1, 1)) : new Outline(new XYZ(minX, minY, minZ), new XYZ(maxX, maxY, maxZ));
            }

            public string GetName() => Path.GetFileName(_path);
            public PointCloudColorEncoding GetColorEncoding() => PointCloudColorEncoding.ABGR;
            /// <summary>The points are held in feet already.</summary>
            public double GetUnitsToFeetConversionFactor() => 1;
            public Outline GetExtent() => _extent;
            public XYZ GetOffset() => XYZ.Zero;
            public double GetScale() => 1;

            public IPointSetIterator CreatePointSetIterator(PointCloudFilter rFilter, ElementId viewId) => new Iterator(_points, rFilter);
            public IPointSetIterator CreatePointSetIterator(PointCloudFilter rFilter, double density, ElementId viewId) => new Iterator(_points, rFilter);

            public int ReadPoints(PointCloudFilter rFilter, ElementId viewId, IntPtr buffer, int nBufferSize) => new Iterator(_points, rFilter).ReadPoints(buffer, nBufferSize);

            public void Free() { }
        }

        private sealed class Iterator : IPointSetIterator
        {
            private static readonly int Size = Marshal.SizeOf(typeof(RevitPoint));
            private readonly RevitPoint[] _points;
            private readonly PointCloudFilter? _filter;
            private int _next;

            public Iterator(RevitPoint[] points, PointCloudFilter? filter) { _points = points; _filter = filter; }

            public int ReadPoints(IntPtr buffer, int nBufferSize)
            {
                int n = 0;
                while (n < nBufferSize && _next < _points.Length)
                {
                    var p = _points[_next++];
                    if (_filter != null && !_filter.TestPoint(p)) continue;
                    Marshal.StructureToPtr(p, buffer + n * Size, false);
                    n++;
                }
                return n;
            }

            public void Free() { }
        }
    }
}
