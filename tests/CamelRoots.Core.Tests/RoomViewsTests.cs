using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Views;
using Xunit;

public class RoomViewsTests
{
    [Fact]
    public void NamesFourElevationsACalloutAndA3D()
    {
        var rooms = new[] { new RoomRef(1, "101", "Office", "Level 1"), new RoomRef(2, "102", "Office", "Level 1") };
        var taken = new Dictionary<string, HashSet<string>> { ["3D View"] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "101 Office - 3D" } };
        var v = RoomViews.Plan(rooms, "{number} {name}", RoomViewKinds.Elevations | RoomViewKinds.Callout | RoomViewKinds.ThreeD, taken);
        Assert.Equal(12, v.Count);
        Assert.Equal(new[] { "101 Office - Elevation A", "101 Office - Elevation B", "101 Office - Elevation C", "101 Office - Elevation D" },
            v.Where(x => x.Room == 1 && x.Kind == RoomViewKinds.Elevations).Select(x => x.Name));
        Assert.Equal("101 Office - 3D (2)", v.Single(x => x.Room == 1 && x.Kind == RoomViewKinds.ThreeD).Name);
        Assert.Equal("102 Office - Plan", v.Single(x => x.Room == 2 && x.Kind == RoomViewKinds.Callout).Name);
    }

    [Fact]
    public void EmptyPatternFallsBackToNumberAndName()
    {
        var v = RoomViews.Plan(new[] { new RoomRef(1, "7", "Store", "L0") }, "", RoomViewKinds.ThreeD, new Dictionary<string, HashSet<string>>());
        Assert.Equal("7 Store - 3D", v.Single().Name);
    }
}
