using System.Collections.Generic;
using CamelRoots.Core.Cad;
using Xunit;

namespace CamelRoots.Core.Tests;

public class CadTracingTests
{
    [Fact]
    public void MapRoundTripsAndDropsUnknownStyles()
    {
        var m = new TracingMap();
        m["A-WALL"] = "<Wide Lines>";
        m["A-DOOR"] = "<Medium Lines>";
        m["A-HATCH"] = TracingMap.Skip;
        Assert.Equal(2, m.Count);
        var back = TracingMap.Parse(m.ToText());
        Assert.Equal("<Wide Lines>", back["a-wall"]);
        Assert.Equal(TracingMap.Skip, back["A-HATCH"]);
        var known = TracingMap.Parse(m.ToText(), new HashSet<string> { "<Wide Lines>" });
        Assert.Equal(TracingMap.Skip, known["A-DOOR"]);
    }

    [Fact]
    public void SegmentsMergeSlivers()
    {
        var pts = new List<(double, double)> { (0, 0), (1, 0), (1.0001, 0), (1, 1), (1, 1) };
        var s = CadTracing.Segments(pts);
        Assert.Equal(2, s.Count);
        Assert.Equal((1.0, 0.0, 1.0, 1.0), s[1]);
        Assert.Empty(CadTracing.Segments(new List<(double, double)> { (0, 0) }));
        // A short last step stretches the previous segment instead of vanishing.
        var t = CadTracing.Segments(new List<(double, double)> { (0, 0), (1, 0), (1.001, 0) });
        Assert.Single(t);
        Assert.Equal(1.001, t[0].X2, 6);
    }

    [Fact]
    public void StyleByLayerOrShape()
    {
        var m = new TracingMap();
        m["A-WALL"] = "Wide";
        m["Arc"] = "Thin";
        Assert.Equal("Wide", CadTracing.StyleFor(m, "A-WALL", CadShape.Arc, false));
        Assert.Equal("Thin", CadTracing.StyleFor(m, "A-WALL", CadShape.Arc, true));
    }
}
