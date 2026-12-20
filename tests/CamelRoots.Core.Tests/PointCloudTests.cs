using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using CamelRoots.Core.Points;
using Xunit;

namespace CamelRoots.Core.Tests;

public class PointCloudTests
{
    private static List<CloudPoint> Parse(string s, out int skipped) => AsciiCloud.Read(new StringReader(s), out skipped);

    [Fact]
    public void Pts_header_ignored_and_not_skipped()
    {
        var p = Parse("3\n1 2 3\n4 5 6\n", out int sk);
        Assert.Equal(2, p.Count);
        Assert.Equal(0, sk);
        Assert.Equal(-1, p[0].Color);
        Assert.Equal(-1, p[0].Intensity);
    }

    [Fact]
    public void Separators_comma_tab_mixed()
    {
        var p = Parse("1,2,3\n4\t5\t6\n7 ,  8\t, 9\n", out int sk);
        Assert.Equal(3, p.Count);
        Assert.Equal(0, sk);
        Assert.Equal(9, p[2].Z);
    }

    [Fact]
    public void Extra_columns()
    {
        var p = Parse("1 2 3 0.5\n1 2 3 255 128 0\n1 2 3 0.25 10 20 30 99\n", out _);
        Assert.Equal(0.5, p[0].Intensity); Assert.Equal(-1, p[0].Color);
        Assert.Equal(0xFF8000, p[1].Color); Assert.Equal(-1, p[1].Intensity);
        Assert.Equal(0.25, p[2].Intensity); Assert.Equal((10 << 16) | (20 << 8) | 30, p[2].Color);
    }

    [Fact]
    public void Colour_clamped_and_bad_extra_ignored()
    {
        var p = Parse("1 2 3 300 -5 128\n1 2 3 x 1 2 3\n1 2 3 abc\n", out int sk);
        Assert.Equal(0xFF0080, p[0].Color);
        Assert.Equal(-1, p[1].Intensity); Assert.Equal(0x010203, p[1].Color);
        Assert.Equal(3, p.Count); Assert.Equal(-1, p[2].Intensity);
        Assert.Equal(0, sk);
    }

    [Fact]
    public void Skipped_comments_blank_exponent()
    {
        var p = Parse("# c\n// c\n\n1 2\na b c\n1e2 -2.5E-1 +3\nx 1 2\n  \n1.5 2.5 3.5\n", out int sk);
        Assert.Equal(2, p.Count);
        Assert.Equal(3, sk);
        Assert.Equal(100, p[0].X); Assert.Equal(-0.25, p[0].Y); Assert.Equal(3, p[0].Z);
        Assert.Equal(1.5, p[1].X);
    }

    [Fact]
    public void Perf_half_million_lines()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 500000; i++) sb.Append(i * 0.001).Append(' ').Append(i % 77 * 0.5).Append(' ').Append(1.25).Append(' ').Append(i % 255).Append(' ').Append(10).Append(' ').Append(20).Append('\n');
        var text = sb.ToString();
        var sw = Stopwatch.StartNew();
        var p = Parse(text, out int sk);
        sw.Stop();
        Assert.Equal(500000, p.Count);
        Assert.Equal(0, sk);
        Assert.True(sw.Elapsed.TotalSeconds < 3, sw.Elapsed.ToString());
    }

    [Fact]
    public void ReadFile_works()
    {
        var f = Path.GetTempFileName();
        try { File.WriteAllText(f, "1\n1 2 3\n"); Assert.Single(AsciiCloud.ReadFile(f, out _)); }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Writers_pts_xyz()
    {
        var pts = new List<CloudPoint> { new CloudPoint(1, 2.123456, 3), new CloudPoint(4, 5, 6, 0x102030, 0.5) };
        var sw = new StringWriter(); CloudWriters.WritePts(sw, pts);
        var lines = sw.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("2", lines[0]);
        Assert.Equal("1 2.1235 3 0 255 255 255", lines[1]);
        Assert.Equal("4 5 6 0.5 16 32 48", lines[2]);
        var sx = new StringWriter(); CloudWriters.WriteXyz(sx, pts);
        var xl = sx.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("1 2.1235 3", xl[0]);
        Assert.Equal("4 5 6 16 32 48", xl[1]);
    }

    [Fact]
    public void Writers_roundtrip_through_reader()
    {
        var pts = new List<CloudPoint> { new CloudPoint(1, 2, 3, 0x010203, 4) };
        var sw = new StringWriter(); CloudWriters.WritePts(sw, pts);
        var back = Parse(sw.ToString(), out int sk);
        Assert.Equal(0, sk);
        Assert.Equal(0x010203, back[0].Color); Assert.Equal(4, back[0].Intensity);
    }

    [Fact]
    public void FormatOf_extensions()
    {
        Assert.Equal(CloudFormat.Pts, CloudWriters.FormatOf("a.PTS"));
        Assert.Equal(CloudFormat.Xyz, CloudWriters.FormatOf("a.xyz"));
        Assert.Equal(CloudFormat.Dxf, CloudWriters.FormatOf(@"x/a.Dxf"));
        Assert.Throws<ArgumentException>(() => CloudWriters.FormatOf("a.rcp"));
    }

    private static List<CloudPoint> Slope()
    {
        var l = new List<CloudPoint>();
        for (int i = 0; i < 80; i++) for (int j = 0; j < 80; j++) l.Add(new CloudPoint(i * 0.25, j * 0.25, i * 0.125));
        return l;
    }

    [Fact]
    public void Dxf_contains_expected()
    {
        var pts = new List<CloudPoint> { new CloudPoint(1, 2, 3), new CloudPoint(4, 5, 6) };
        var mesh = CloudMesh.HeightField(Slope(), CloudDensity.Low);
        var sw = new StringWriter(); CloudWriters.WriteDxf(sw, pts, mesh);
        var lines = sw.ToString().Split('\n').Select(s => s.TrimEnd('\r')).ToList();
        Assert.Contains("$INSUNITS", lines);
        Assert.Contains("AC1009", lines);
        Assert.Equal(2, lines.Count(l => l == "POINT"));
        Assert.Equal(mesh.Triangles.Count, lines.Count(l => l == "3DFACE"));
        Assert.True(mesh.Triangles.Count > 0);
        Assert.Contains("EOF", lines);
        var empty = new StringWriter(); CloudWriters.WriteDxf(empty, null, null);
        Assert.Contains("EOF", empty.ToString());
    }

    [Fact]
    public void HeightField_sloped_plane_normals_up()
    {
        var mesh = CloudMesh.HeightField(Slope(), CloudDensity.Low);
        Assert.True(mesh.Triangles.Count > 0);
        foreach (var t in mesh.Triangles)
        {
            var a = mesh.Vertices[t.A]; var b = mesh.Vertices[t.B]; var c = mesh.Vertices[t.C];
            double nz = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            Assert.True(nz > 0);
        }
    }

    [Fact]
    public void HeightField_takes_highest_point()
    {
        var pts = Slope(); pts.Add(new CloudPoint(5.1, 5.1, 50));
        var mesh = CloudMesh.HeightField(pts, CloudDensity.Low);
        Assert.Contains(mesh.Vertices, v => v.Z == 50);
    }

    [Fact]
    public void Flat_and_tiny_give_empty_mesh()
    {
        var flat = new List<CloudPoint>();
        for (int i = 0; i < 10; i++) for (int j = 0; j < 10; j++) flat.Add(new CloudPoint(i, j, 2));
        Assert.True(CloudMesh.IsFlat(Box3.Of(flat)));
        Assert.Empty(CloudMesh.HeightField(flat, CloudDensity.Medium).Triangles);
        Assert.Empty(CloudMesh.HeightField(Slope().Take(2).ToList(), CloudDensity.Low).Vertices);
        Assert.False(CloudMesh.IsFlat(Box3.Of(Slope())));
        Assert.True(CloudMesh.IsFlat(Box3.Of(new List<CloudPoint>())));
    }

    [Fact]
    public void Density_values()
    {
        Assert.Equal(60, CloudMesh.GridCells(CloudDensity.Low));
        Assert.Equal(150, CloudMesh.GridCells(CloudDensity.Medium));
        Assert.Equal(400, CloudMesh.GridCells(CloudDensity.High));
        Assert.Equal(200000, CloudMesh.MaxPoints(CloudDensity.Low));
        Assert.Equal(5000000, CloudMesh.MaxPoints(CloudDensity.High));
    }

    [Fact]
    public void Thin_keeps_order_and_cap()
    {
        var pts = Enumerable.Range(0, 1000).Select(i => new CloudPoint(i, 0, 0)).ToList();
        var t = CloudMesh.Thin(pts, 100);
        Assert.True(t.Count <= 100 && t.Count > 50);
        Assert.Equal(0, t[0].X);
        Assert.True(t.Zip(t.Skip(1), (a, b) => a.X < b.X).All(x => x));
        Assert.Equal(1000, CloudMesh.Thin(pts, 5000).Count);
        Assert.Equal(t.Select(p => p.X), CloudMesh.Thin(pts, 100).Select(p => p.X));
    }

    [Fact]
    public void Box_and_band_planes()
    {
        var box = CloudFilter.Box(10, 10, 0, 0, 0, 5); // swapped
        Assert.Equal(6, box.Count);
        bool In(IEnumerable<Plane3> pl, double x, double y, double z) => pl.All(p => p.Keeps(x, y, z));
        Assert.True(In(box, 5, 5, 2));
        Assert.True(In(box, 0, 10, 5));
        Assert.False(In(box, -1, 5, 2));
        Assert.False(In(box, 11, 5, 2));
        Assert.False(In(box, 5, 11, 2));
        Assert.False(In(box, 5, 5, 6));
        Assert.False(In(box, 5, 5, -1));
        Assert.Equal(4, CloudFilter.Box(0, 0, 1, 1, null, null).Count);
        var band = CloudFilter.Band(8, 2);
        Assert.Equal(2, band.Count);
        Assert.True(In(band, 100, 100, 5));
        Assert.False(In(band, 0, 0, 9));
        Assert.False(In(band, 0, 0, 1));
        var all = CloudFilter.Combine(box, band);
        Assert.Equal(8, all.Count);
        Assert.False(In(all, 5, 5, 1));
        Assert.True(In(all, 5, 5, 3));
        Assert.Empty(CloudFilter.Combine(null, null));
    }

    private static LevelRange Levels() => new LevelRange(new[]
    {
        new LevelInfo("L3", 9), new LevelInfo("L1", 0), new LevelInfo("L2", 3), new LevelInfo("L4", 12), new LevelInfo("L5", 15),
    });

    [Fact]
    public void LevelRange_sorted_and_spaces()
    {
        var r = Levels();
        Assert.Equal(new[] { "L1", "L2", "L3", "L4", "L5" }, r.Levels.Select(l => l.Name));
        Assert.Equal(4, r.Spaces);
        Assert.True(r.IsEmpty);
        Assert.Null(r.Bottom); Assert.Null(r.Top);
        Assert.Equal(-1, r.First); Assert.Equal(-1, r.Last);
    }

    [Fact]
    public void LevelRange_click_shift_drag_clear()
    {
        var r = Levels();
        r.Click(1); Assert.Equal((1, 1), (r.First, r.Last));
        r.Click(1); Assert.True(r.IsEmpty);
        r.Click(1); r.Click(2); Assert.Equal((2, 2), (r.First, r.Last));
        r.ShiftClick(0); Assert.Equal((0, 2), (r.First, r.Last));
        r.ShiftClick(3); Assert.Equal((0, 3), (r.First, r.Last));
        r.Click(1); Assert.Equal((1, 1), (r.First, r.Last)); // several selected -> only it
        r.ShiftClick(2); r.Click(0); Assert.Equal((0, 0), (r.First, r.Last));
        r.Clear(); r.ShiftClick(2); Assert.Equal((2, 2), (r.First, r.Last));
        r.Drag(3, 1); Assert.Equal((1, 3), (r.First, r.Last));
        Assert.True(r.Selected(2)); Assert.False(r.Selected(0));
        r.Clear(); Assert.True(r.IsEmpty); Assert.False(r.Selected(0));
    }

    [Fact]
    public void LevelRange_offsets_and_text()
    {
        var r = Levels();
        r.Drag(1, 2); r.BottomOffset = 0.5; r.TopOffset = -1.25;
        Assert.Equal(3.5, r.Bottom); Assert.Equal(10.75, r.Top);
        var text = r.ToText();
        Assert.Equal("1;2;0.5;-1.25", text);
        var r2 = Levels(); LevelRange.Apply(r2, text);
        Assert.Equal((1, 2), (r2.First, r2.Last)); Assert.Equal(0.5, r2.BottomOffset); Assert.Equal(-1.25, r2.TopOffset);
        LevelRange.Apply(r2, "garbage"); LevelRange.Apply(r2, null); LevelRange.Apply(r2, "a;b;c;d");
        Assert.Equal((1, 2), (r2.First, r2.Last));
        LevelRange.Apply(r2, "0;99;0;0"); Assert.Equal((0, 3), (r2.First, r2.Last));
        LevelRange.Apply(r2, "-1;-1;0;0"); Assert.True(r2.IsEmpty);
    }

    [Fact]
    public void LevelColors_endpoints()
    {
        Assert.Equal(0x2060FF, LevelColors.For(0, 5));
        Assert.Equal(0xFF2020, LevelColors.For(4, 5));
        Assert.Equal(0x2060FF, LevelColors.For(0, 1));
        var mid = LevelColors.For(2, 5);
        Assert.NotEqual(0x2060FF, mid); Assert.NotEqual(0xFF2020, mid);
        Assert.InRange(mid, 0, 0xFFFFFF);
    }

    [Fact]
    public void History_undo_redo_limit_reset()
    {
        var h = new CloudHistory<int>(0);
        Assert.False(h.CanUndo); Assert.False(h.CanRedo);
        Assert.Equal(0, h.Undo()); Assert.Equal(0, h.Redo());
        h.Push(1); h.Push(2);
        Assert.Equal(1, h.Undo()); Assert.True(h.CanRedo);
        Assert.Equal(2, h.Redo());
        h.Undo(); h.Push(3);
        Assert.False(h.CanRedo); Assert.Equal(3, h.Current);
        h.Limit = 2;
        for (int i = 10; i < 20; i++) h.Push(i);
        int steps = 0; while (h.CanUndo) { h.Undo(); steps++; }
        Assert.Equal(2, steps);
        Assert.Equal(17, h.Current);
        Assert.Equal(99, h.Reset(99));
        Assert.False(h.CanUndo); Assert.False(h.CanRedo);
    }

    [Fact]
    public void Store_round_trip_awkward_names()
    {
        var s = new CloudStore();
        s.Boundaries.Add(new CloudBoundary { Name = "A;b=c\tline\nbreak\\ \r end", MinX = 0.1, MinY = -2.5e-7, MaxX = 1.0 / 3, MaxY = 1e10, MinZ = 1.5, MaxZ = null, Empty = true });
        s.Boundaries.Add(new CloudBoundary { Name = "", MinX = 1, MinY = 2, MaxX = 3, MaxY = 4 });
        var v = new ViewPreset { Name = "V;1\n", Color = CloudColorMode.Intensity, Halftone = true, PointSize = 4 };
        v.Visible["Cat;=\\x"] = true; v.Visible["Other\ty"] = false;
        s.ViewPresets.Add(v);
        s.ModelPresets.Add(new ModelPreset { Name = "M\n;=", Levels = "1;2;0.5;0", Boundary = "A;b=c\tline\nbreak\\ \r end" });
        var text = s.ToText();
        var t = CloudStore.Parse(text);
        Assert.Equal(text, t.ToText());
        Assert.Equal(2, t.Boundaries.Count);
        Assert.Equal(s.Boundaries[0].Name, t.Boundaries[0].Name);
        Assert.Equal(1.0 / 3, t.Boundaries[0].MaxX);
        Assert.Equal(-2.5e-7, t.Boundaries[0].MinY);
        Assert.Null(t.Boundaries[0].MaxZ); Assert.Equal(1.5, t.Boundaries[0].MinZ);
        Assert.True(t.Boundaries[0].Empty);
        Assert.Equal("V;1\n", t.ViewPresets[0].Name);
        Assert.True(t.ViewPresets[0].Visible["cat;=\\x"]);
        Assert.False(t.ViewPresets[0].Visible["Other\ty"]);
        Assert.Equal(CloudColorMode.Intensity, t.ViewPresets[0].Color);
        Assert.Equal("M\n;=", t.ModelPresets[0].Name);
        Assert.Equal(s.ModelPresets[0].Boundary, t.ModelPresets[0].Boundary);
    }

    [Fact]
    public void Store_bad_text_and_unknown_lines()
    {
        Assert.Empty(CloudStore.Parse(null).Boundaries);
        Assert.Empty(CloudStore.Parse("junk").Boundaries);
        var s = CloudStore.Parse("CRCLOUD1\nZ\tfoo\nB\tx\tnope\n");
        Assert.Empty(s.Boundaries);
    }

    [Fact]
    public void UniqueName_duplicate_scope()
    {
        Assert.Equal("Boundary", CloudStore.UniqueName("Boundary", new string[0]));
        Assert.Equal("Boundary 2", CloudStore.UniqueName("Boundary", new[] { "boundary" }));
        Assert.Equal("Boundary 3", CloudStore.UniqueName("Boundary", new[] { "Boundary", "BOUNDARY 2" }));

        var s = new CloudStore();
        var a = CloudStore.FromScopeBox("A", 5, 5, 9, 0, 0, 1, true);
        var b = CloudStore.FromScopeBox("B", 0, 0, 0, 1, 1, 1, false);
        s.Boundaries.Add(a); s.Boundaries.Add(b);
        var d1 = s.Duplicate(a); var d2 = s.Duplicate(a);
        Assert.Equal("A copy", d1.Name); Assert.Equal("A copy 2", d2.Name);
        Assert.Equal(new[] { "A", "A copy 2", "A copy", "B" }, s.Boundaries.Select(x => x.Name));
        Assert.Equal((0.0, 0.0, 5.0, 5.0), (a.MinX, a.MinY, a.MaxX, a.MaxY));
        Assert.Equal(1, a.MinZ); Assert.Equal(9, a.MaxZ);
        Assert.Null(b.MinZ); Assert.Null(b.MaxZ);
        Assert.Equal(6, a.Planes().Count); Assert.Equal(4, b.Planes().Count);
    }
}
