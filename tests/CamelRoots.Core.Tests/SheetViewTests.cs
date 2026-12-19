using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Sheets;
using Xunit;

public class SheetViewTests
{
    private static readonly List<SheetView> Views = new List<SheetView>
    {
        new SheetView(1, "Level 1", "FloorPlan"),
        new SheetView(2, "Level 1", "CeilingPlan"),
        new SheetView(3, "Section A", "Section"),
        new SheetView(4, "Door Schedule", "Schedule", "A-900", repeatable: true),
        new SheetView(5, "Site", "FloorPlan", "A-001"),
    };

    [Fact]
    public void ThirdColumnIsTheView()
    {
        var e = SheetList.Parse("A-101\tGround floor\tSection A\nA-102;First;Door Schedule\nA-103, Roof").ToList();
        Assert.Equal(new[] { "Section A", "Door Schedule", "" }, e.Select(x => x.View));
        Assert.Equal(new[] { "Ground floor", "First", "Roof" }, e.Select(x => x.Name));
    }

    [Fact]
    public void ResolvesViewsAndFlagsProblems()
    {
        var e = SheetList.Parse("A-101\tA\tSection A\nA-102\tB\tLevel 1\nA-103\tC\tCeilingPlan: Level 1\nA-104\tD\tSite\nA-105\tE\tNothing\nA-106\tF\tSection A\nA-107\tG\tDoor Schedule").ToList();
        int ok = SheetList.Validate(e, new List<string>(), Views);
        Assert.Equal(3, e[0].ViewId);
        Assert.Contains("Several views", e[1].Problem);
        Assert.Equal(2, e[2].ViewId);
        Assert.Contains("already on sheet A-001", e[3].Problem);
        Assert.Contains("No view is named", e[4].Problem);
        Assert.Contains("two sheets", e[5].Problem);
        Assert.Equal(4, e[6].ViewId); // schedules go on any number of sheets
        Assert.Equal(3, ok);
    }
}
