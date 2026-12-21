using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Points
{
    public struct CloudPoint
    {
        public double X, Y, Z;
        /// <summary>0xRRGGBB, or -1 when the file has no colour.</summary>
        public int Color;
        /// <summary>-1 when none.</summary>
        public double Intensity;

        public CloudPoint(double x, double y, double z, int color = -1, double intensity = -1)
        {
            X = x; Y = y; Z = z; Color = color; Intensity = intensity;
        }
    }

    public sealed class Box3
    {
        public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;

        public static Box3 Of(IEnumerable<CloudPoint> points)
        {
            var b = new Box3();
            bool any = false;
            foreach (var p in points)
            {
                if (!any)
                {
                    b.MinX = b.MaxX = p.X; b.MinY = b.MaxY = p.Y; b.MinZ = b.MaxZ = p.Z;
                    any = true;
                    continue;
                }
                if (p.X < b.MinX) b.MinX = p.X; else if (p.X > b.MaxX) b.MaxX = p.X;
                if (p.Y < b.MinY) b.MinY = p.Y; else if (p.Y > b.MaxY) b.MaxY = p.Y;
                if (p.Z < b.MinZ) b.MinZ = p.Z; else if (p.Z > b.MaxZ) b.MaxZ = p.Z;
            }
            return b;
        }

        public bool Contains(double x, double y, double z) =>
            x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ;

        public double SizeX => MaxX - MinX;
        public double SizeY => MaxY - MinY;
        public double SizeZ => MaxZ - MinZ;
    }
}
