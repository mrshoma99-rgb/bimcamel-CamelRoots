using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CamelRoots.Core.Points
{
    public enum CloudFormat { Pts = 0, Xyz = 1, Dxf = 2 }

    public static class CloudWriters
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static CloudFormat FormatOf(string path)
        {
            var ext = (Path.GetExtension(path ?? "") ?? "").ToLowerInvariant();
            switch (ext)
            {
                case ".pts": return CloudFormat.Pts;
                case ".xyz": return CloudFormat.Xyz;
                case ".dxf": return CloudFormat.Dxf;
                default: throw new ArgumentException("Unsupported point cloud export format: " + ext, nameof(path));
            }
        }

        private static string F(double v)
        {
            var s = v.ToString("0.####", Inv);
            return s == "-0" ? "0" : s;
        }

        public static void WritePts(TextWriter w, IReadOnlyList<CloudPoint> points)
        {
            w.Write(points.Count.ToString(Inv)); w.Write('\n');
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                double inten = p.Intensity < 0 ? 0 : p.Intensity;
                int r = 255, g = 255, b = 255;
                if (p.Color >= 0) { r = (p.Color >> 16) & 255; g = (p.Color >> 8) & 255; b = p.Color & 255; }
                w.Write(F(p.X)); w.Write(' '); w.Write(F(p.Y)); w.Write(' '); w.Write(F(p.Z)); w.Write(' ');
                w.Write(F(inten)); w.Write(' ');
                w.Write(r.ToString(Inv)); w.Write(' '); w.Write(g.ToString(Inv)); w.Write(' '); w.Write(b.ToString(Inv));
                w.Write('\n');
            }
        }

        public static void WriteXyz(TextWriter w, IReadOnlyList<CloudPoint> points)
        {
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                w.Write(F(p.X)); w.Write(' '); w.Write(F(p.Y)); w.Write(' '); w.Write(F(p.Z));
                if (p.Color >= 0)
                {
                    w.Write(' '); w.Write(((p.Color >> 16) & 255).ToString(Inv));
                    w.Write(' '); w.Write(((p.Color >> 8) & 255).ToString(Inv));
                    w.Write(' '); w.Write((p.Color & 255).ToString(Inv));
                }
                w.Write('\n');
            }
        }

        private static void G(TextWriter w, int code, string value) { w.Write(code.ToString(Inv)); w.Write('\n'); w.Write(value); w.Write('\n'); }
        private static string R(double v) => v.ToString("R", Inv);

        private static void Vertex(TextWriter w, int k, double x, double y, double z)
        {
            G(w, 10 + k, R(x)); G(w, 20 + k, R(y)); G(w, 30 + k, R(z));
        }

        public static void WriteDxf(TextWriter w, IReadOnlyList<CloudPoint>? points, Mesh? mesh)
        {
            G(w, 0, "SECTION"); G(w, 2, "HEADER");
            G(w, 9, "$ACADVER"); G(w, 1, "AC1009");
            G(w, 9, "$INSUNITS"); G(w, 70, "6");
            G(w, 0, "ENDSEC");

            G(w, 0, "SECTION"); G(w, 2, "TABLES");
            G(w, 0, "TABLE"); G(w, 2, "LAYER"); G(w, 70, "2");
            foreach (var name in new[] { "POINTS", "MESH" })
            {
                G(w, 0, "LAYER"); G(w, 2, name); G(w, 70, "0"); G(w, 62, "7"); G(w, 6, "CONTINUOUS");
            }
            G(w, 0, "ENDTAB");
            G(w, 0, "ENDSEC");

            G(w, 0, "SECTION"); G(w, 2, "ENTITIES");
            if (points != null)
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    G(w, 0, "POINT"); G(w, 8, "POINTS");
                    Vertex(w, 0, p.X, p.Y, p.Z);
                }
            if (mesh != null)
                foreach (var t in mesh.Triangles)
                {
                    var a = mesh.Vertices[t.A]; var b = mesh.Vertices[t.B]; var c = mesh.Vertices[t.C];
                    G(w, 0, "3DFACE"); G(w, 8, "MESH");
                    Vertex(w, 0, a.X, a.Y, a.Z);
                    Vertex(w, 1, b.X, b.Y, b.Z);
                    Vertex(w, 2, c.X, c.Y, c.Z);
                    Vertex(w, 3, c.X, c.Y, c.Z);
                }
            G(w, 0, "ENDSEC");
            G(w, 0, "EOF");
        }
    }
}
