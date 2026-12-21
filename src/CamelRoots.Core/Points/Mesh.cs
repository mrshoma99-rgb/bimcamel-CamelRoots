using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Points
{
    public enum CloudDensity { Low = 0, Medium = 1, High = 2 }

    public sealed class Mesh
    {
        public List<(double X, double Y, double Z)> Vertices { get; } = new List<(double X, double Y, double Z)>();
        public List<(int A, int B, int C)> Triangles { get; } = new List<(int A, int B, int C)>();
    }

    public static class CloudMesh
    {
        public static int GridCells(CloudDensity d) => d == CloudDensity.Low ? 60 : d == CloudDensity.High ? 400 : 150;

        public static int MaxPoints(CloudDensity d) => d == CloudDensity.Low ? 200000 : d == CloudDensity.High ? 5000000 : 1000000;

        public static bool IsFlat(Box3 box)
        {
            double plan = Math.Max(box.SizeX, box.SizeY);
            if (plan < 1e-9 && box.SizeZ < 1e-9) return true;
            return box.SizeZ < 0.01 * plan;
        }

        public static Mesh HeightField(IReadOnlyList<CloudPoint> points, CloudDensity density)
        {
            var mesh = new Mesh();
            if (points == null || points.Count < 3) return mesh;
            var box = Box3.Of(points);
            if (IsFlat(box)) return mesh;
            double longer = Math.Max(box.SizeX, box.SizeY);
            if (longer <= 0) return mesh;
            int cells = GridCells(density);
            double cs = longer / cells;
            int nx = Math.Max(1, (int)Math.Ceiling(box.SizeX / cs - 1e-9));
            int ny = Math.Max(1, (int)Math.Ceiling(box.SizeY / cs - 1e-9));
            var z = new double[nx * ny];
            var filled = new bool[nx * ny];
            for (int k = 0; k < points.Count; k++)
            {
                var p = points[k];
                int i = (int)((p.X - box.MinX) / cs); if (i >= nx) i = nx - 1; if (i < 0) i = 0;
                int j = (int)((p.Y - box.MinY) / cs); if (j >= ny) j = ny - 1; if (j < 0) j = 0;
                int idx = j * nx + i;
                if (!filled[idx] || p.Z > z[idx]) { z[idx] = p.Z; filled[idx] = true; }
            }
            var vi = new int[nx * ny];
            for (int j = 0; j < ny; j++)
                for (int i = 0; i < nx; i++)
                {
                    int idx = j * nx + i;
                    if (!filled[idx]) { vi[idx] = -1; continue; }
                    vi[idx] = mesh.Vertices.Count;
                    mesh.Vertices.Add((box.MinX + (i + 0.5) * cs, box.MinY + (j + 0.5) * cs, z[idx]));
                }
            for (int j = 0; j + 1 < ny; j++)
                for (int i = 0; i + 1 < nx; i++)
                {
                    int a = vi[j * nx + i], b = vi[j * nx + i + 1], c = vi[(j + 1) * nx + i + 1], d = vi[(j + 1) * nx + i];
                    if (a < 0 || b < 0 || c < 0 || d < 0) continue;
                    mesh.Triangles.Add((a, b, c));
                    mesh.Triangles.Add((a, c, d));
                }
            return mesh;
        }

        public static List<CloudPoint> Thin(IReadOnlyList<CloudPoint> points, int max)
        {
            var result = new List<CloudPoint>();
            if (points == null || max <= 0) return result;
            if (points.Count <= max) { result.AddRange(points); return result; }
            int k = (points.Count + max - 1) / max;
            for (int i = 0; i < points.Count; i += k) result.Add(points[i]);
            return result;
        }
    }
}
