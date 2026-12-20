using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Cleanup;
using CamelRoots.Core.Frame;
using Xunit;

namespace CamelRoots.Core.Tests;

public class CheckTreeTests
{
    private static CheckNode Sample()
    {
        var root = new CheckNode("Views");
        var plans = root.Add(new CheckNode("Floor Plan"));
        plans.Add(new CheckNode("Level 1", 1));
        plans.Add(new CheckNode("Level 2", 2));
        root.Add(new CheckNode("Section 1", 3));
        return root;
    }

    [Fact]
    public void GroupTickFollowsLeaves()
    {
        var root = Sample();
        Assert.False(root.Checked);
        root.Children[0].Children[0].SetChecked(true);
        Assert.Null(root.Checked);
        Assert.Null(root.Children[0].Checked);
        root.SetChecked(true);
        Assert.True(root.Checked);
        Assert.Equal((3, 3), root.Count());
    }

    [Fact]
    public void FlattenShowsOpenGroupsOnly()
    {
        var root = Sample();
        var f = new CheckTreeFilter();
        Assert.Single(CheckTree.Flatten(new[] { root }, f));
        root.Expanded = true;
        Assert.Equal(new[] { "Views", "Floor Plan", "Section 1" }, CheckTree.Flatten(new[] { root }, f).Select(r => r.Node.Label));
    }

    [Fact]
    public void SearchOpensMatchesAndHidesEmptyGroups()
    {
        var root = Sample();
        var rows = CheckTree.Flatten(new[] { root }, new CheckTreeFilter { Search = "level 2" });
        Assert.Equal(new[] { "Views", "Floor Plan", "Level 2" }, rows.Select(r => r.Node.Label));
        Assert.Equal(new[] { 0, 1, 2 }, rows.Select(r => r.Depth));
        // A group name matches all its leaves.
        Assert.Equal(4, CheckTree.Flatten(new[] { root }, new CheckTreeFilter { Search = "floor" }).Count);
        Assert.Empty(CheckTree.Flatten(new[] { root }, new CheckTreeFilter { Search = "nothing" }));
    }

    [Fact]
    public void HideUncheckedAndTicked()
    {
        var root = Sample();
        root.Children[1].SetChecked(true);
        var f = new CheckTreeFilter { HideUnchecked = true };
        root.Expanded = true;
        Assert.Equal(new[] { "Views", "Section 1" }, CheckTree.Flatten(new[] { root }, f).Select(r => r.Node.Label));
        Assert.Equal(new long[] { 3 }, CheckTree.Ticked(new[] { root }));
    }
}

public class PurgeTests
{
    private static List<PurgeItem> Items() => new List<PurgeItem>
    {
        new PurgeItem { Id = 1, Kind = PurgeKind.Views, Group = "Floor Plan", Name = "Level 10" },
        new PurgeItem { Id = 2, Kind = PurgeKind.Views, Group = "Floor Plan", Name = "Level 2", Used = true, Note = "on A101" },
        new PurgeItem { Id = 3, Kind = PurgeKind.Views, Group = "Section", Name = "Section 1" },
        new PurgeItem { Id = 4, Kind = PurgeKind.Sheets, Name = "A101 - Plans", Used = true },
        new PurgeItem { Id = 5, Kind = PurgeKind.Families, Group = "Doors", Name = "Single Flush" },
        new PurgeItem { Id = 6, Kind = PurgeKind.Views, Group = "Floor Plan", Name = "Level 1", Locked = true },
    };

    [Fact]
    public void TreeGroupsSortsAndTicksUnused()
    {
        var roots = Purge.Tree(Items(), new HashSet<PurgeKind> { PurgeKind.Views, PurgeKind.Sheets });
        Assert.Equal(new[] { "Views", "Sheets" }, roots.Select(r => r.Label));
        var plans = roots[0].Children[0];
        Assert.Equal("Floor Plan", plans.Label);
        Assert.Equal(new[] { "Level 1", "Level 2", "Level 10" }, plans.Children.Select(c => c.Label));
        Assert.Equal(new long[] { 1, 3 }, CheckTree.Ticked(roots).OrderBy(i => i));
        // A kind with a single group has no sub-level.
        Assert.True(roots[1].Children[0].IsLeaf);
    }

    [Fact]
    public void UnusedOnlyHidesUsed()
    {
        var roots = Purge.Tree(Items(), new HashSet<PurgeKind>(Purge.SideBar));
        foreach (var r in roots) r.SetChecked(true);
        var f = Purge.Filter("", unusedOnly: true, hideUnchecked: false);
        Assert.DoesNotContain(2L, CheckTree.Ticked(roots, f));
        Assert.DoesNotContain(4L, CheckTree.Ticked(roots, f));
        Assert.Equal(new[] { "Views: 2", "Families: 1" }, Purge.Summary(roots, f));
    }

    [Fact]
    public void ConfirmNeedsTheWord()
    {
        Assert.True(Purge.Confirmed("DELETE"));
        Assert.True(Purge.Confirmed(" DELETE "));
        Assert.False(Purge.Confirmed("delete"));
        Assert.False(Purge.Confirmed(""));
    }

    [Fact]
    public void SheetsGoBeforeViewsAndFamiliesLast()
    {
        var order = Purge.DeleteOrder(Items()).Select(i => i.Kind).ToList();
        Assert.Equal(PurgeKind.Sheets, order[0]);
        Assert.Equal(PurgeKind.Families, order[order.Count - 1]);
    }
}
