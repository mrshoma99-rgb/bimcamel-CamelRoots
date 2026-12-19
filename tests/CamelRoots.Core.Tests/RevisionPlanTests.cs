using CamelRoots.Core.Sheets;
using Xunit;

namespace CamelRoots.Core.Tests;

public class RevisionPlanTests
{
    private static readonly long[] Order = { 30, 10, 20 };

    private static Dictionary<long, IReadOnlyCollection<long>> Current() => new()
    {
        [1] = new long[] { 10 },
        [2] = new long[0],
        [3] = new long[] { 10, 20 },
    };

    [Fact]
    public void AddingSkipsSheetsThatAlreadyHaveIt()
    {
        var plan = RevisionPlan.Plan(Current(), new long[] { 1, 2, 3 }, new long[] { 20 }, Order, add: true);
        Assert.Equal(new long[] { 1, 2 }, plan.Keys.OrderBy(k => k));
        Assert.Equal(new long[] { 10, 20 }, plan[1]);
        Assert.Equal(new long[] { 20 }, plan[2]);
    }

    [Fact]
    public void ListsFollowRevisionSequence()
    {
        var plan = RevisionPlan.Plan(Current(), new long[] { 3 }, new long[] { 30 }, Order, add: true);
        Assert.Equal(new long[] { 30, 10, 20 }, plan[3]);
    }

    [Fact]
    public void RemovingTouchesOnlySheetsThatHadIt()
    {
        var plan = RevisionPlan.Plan(Current(), new long[] { 1, 2, 3 }, new long[] { 10 }, Order, add: false);
        Assert.Equal(new long[] { 1, 3 }, plan.Keys.OrderBy(k => k));
        Assert.Empty(plan[1]);
        Assert.Equal(new long[] { 20 }, plan[3]);
    }

    [Fact]
    public void UnknownSheetsStartEmpty()
    {
        var plan = RevisionPlan.Plan(Current(), new long[] { 9, 9 }, new long[] { 20 }, Order, add: true);
        Assert.Single(plan);
        Assert.Equal(new long[] { 20 }, plan[9]);
    }
}
