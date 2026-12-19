using CamelRoots.Core.Audit;
using CamelRoots.Core.Xlsx;
using Xunit;

namespace CamelRoots.Core.Tests;

public class AuditTests
{
    private static List<TypeUse> Uses() => new()
    {
        new TypeUse(1, "Door-Single", 11, "0915 x 2134", "Doors", 40),
        new TypeUse(1, "Door-Single", 12, "0813 x 2134", "Doors", 0),
        new TypeUse(2, "Desk", 21, "1600", "Furniture", 0),
        new TypeUse(2, "Desk", 22, "1800", "Furniture", 0),
        new TypeUse(3, "Reception", 31, "Reception", "Casework", 0, inPlace: true),
    };

    [Fact]
    public void UnusedFamiliesGoWholeAndUsedOnesLoseOnlyUnusedTypes()
    {
        var plan = PurgePlan.Plan(Uses());
        Assert.Equal(2, plan.Count);
        var door = plan.Single(p => p.Family == "Door-Single");
        Assert.False(door.WholeFamily);
        Assert.Equal(12, door.Id);
        var desk = plan.Single(p => p.Family == "Desk");
        Assert.True(desk.WholeFamily);
        Assert.Equal(2, desk.Id);
        Assert.Equal(2, desk.Types);
    }

    [Fact]
    public void InPlaceFamiliesAreNeverPurged()
    {
        Assert.DoesNotContain(PurgePlan.Plan(Uses()), p => p.Family == "Reception");
    }

    [Fact]
    public void WarningsGroupByTextMostFrequentFirst()
    {
        var groups = Warnings.Group(new[]
        {
            new WarningRecord("Room is not enclosed", new long[] { 5 }),
            new WarningRecord("Walls overlap", new long[] { 1, 2 }),
            new WarningRecord("Walls overlap ", new long[] { 2, 3 }),
        });
        Assert.Equal(2, groups.Count);
        Assert.Equal("Walls overlap", groups[0].Description);
        Assert.Equal(2, groups[0].Count);
        Assert.Equal(new long[] { 1, 2, 3 }, groups[0].Elements);
        Assert.Equal("Room is not enclosed", groups[1].Description);
    }

    [Fact]
    public void ReportHasASheetPerFinding()
    {
        var r = new AuditResult { Model = "Riverside" };
        r.Unused.AddRange(PurgePlan.Plan(Uses()));
        r.LooseViews.Add(new LooseView(90, "Level 1 - Working", "Floor Plan"));
        r.Warnings.AddRange(Warnings.Group(new[] { new WarningRecord("Walls overlap", new long[] { 1 }) }));
        using var ms = new MemoryStream();
        r.Write(ms);
        ms.Position = 0;
        var sheets = XlsxReader.ReadAll(ms);
        Assert.Equal(new[] { "Summary", "Unused families", "Views on no sheet", "Warnings" }, sheets.Select(s => s.Name));
        Assert.Equal(3, sheets[1].Rows.Count);
        Assert.Equal("Level 1 - Working", sheets[2].Rows[1][0]);
        Assert.Equal(3, r.UnusedTypes);
    }
}
