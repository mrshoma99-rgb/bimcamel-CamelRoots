using CamelRoots.Core.Styles;
using Xunit;

namespace CamelRoots.Core.Tests;

public class StyleMergeTests
{
    private static StyleEntry Line(long id, string name, string pattern, string weight, string color = "#000000") => new()
    {
        Id = id,
        Kind = StyleKind.LineStyles,
        Name = name,
        Color = color,
        Props = new List<KeyValuePair<string, string>>
        {
            new("Line Pattern", pattern),
            new("Weight", weight),
        },
    };

    private static StyleEntry Fam(long id, string name, string cat) => new()
    {
        Id = id,
        Kind = StyleKind.Families,
        Name = name,
        Group = cat,
    };

    private static StyleEntry Text(long id, string name) => new() { Id = id, Kind = StyleKind.TextStyles, Name = name };

    [Fact]
    public void Duplicates_LineStylesWithSameValuesFormGroup()
    {
        var all = new List<StyleEntry>
        {
            Line(1, "Thin A", "Solid", "1"),
            Line(2, "Thin B", "Solid", "1"),
            Line(3, "Thick", "Solid", "5"),
        };
        var d = StyleMerge.Duplicates(all);
        Assert.Equal(2, d.Count);
        Assert.Equal(1, d[1]);
        Assert.Equal(1, d[2]);
        Assert.False(d.ContainsKey(3));
    }

    [Fact]
    public void Duplicates_DifferentColourIsNotDuplicate()
    {
        var all = new List<StyleEntry>
        {
            Line(1, "A", "Solid", "1", "#FF0000"),
            Line(2, "B", "Solid", "1", "#00FF00"),
        };
        Assert.Empty(StyleMerge.Duplicates(all));
    }

    [Fact]
    public void Duplicates_PropsCompareTrimmedAndCaseInsensitive()
    {
        var all = new List<StyleEntry>
        {
            Line(1, "A", "Dash", "1"),
            Line(2, "B", "  dash ", "1"),
        };
        Assert.Equal(2, StyleMerge.Duplicates(all).Count);
    }

    [Fact]
    public void Duplicates_GroupsNumberedByFirstAppearance()
    {
        var all = new List<StyleEntry>
        {
            Line(1, "A", "Solid", "1"),
            Line(2, "B", "Dash", "2"),
            Line(3, "C", "Solid", "1"),
            Line(4, "D", "Dash", "2"),
        };
        var d = StyleMerge.Duplicates(all);
        Assert.Equal(1, d[1]);
        Assert.Equal(1, d[3]);
        Assert.Equal(2, d[2]);
        Assert.Equal(2, d[4]);
    }

    [Fact]
    public void Duplicates_DifferentKindsNeverMatch()
    {
        var a = Line(1, "A", "Solid", "1");
        var b = Line(2, "B", "Solid", "1");
        b.Kind = StyleKind.LinePatterns;
        Assert.Empty(StyleMerge.Duplicates(new[] { a, b }));
    }

    [Fact]
    public void Duplicates_FamiliesContainmentWithCopyMarkers()
    {
        var all = new List<StyleEntry>
        {
            Fam(1, "Chair", "Furniture"),
            Fam(2, "Chair 2", "Furniture"),
            Fam(3, "Chair (1)", "Furniture"),
            Fam(4, "Chair - Copy", "Furniture"),
            Fam(5, "Table", "Furniture"),
        };
        var d = StyleMerge.Duplicates(all);
        Assert.Equal(4, d.Count);
        Assert.All(new long[] { 1, 2, 3, 4 }, id => Assert.Equal(1, d[id]));
        Assert.False(d.ContainsKey(5));
    }

    [Fact]
    public void Duplicates_FamiliesContainedNameMatches()
    {
        var all = new List<StyleEntry>
        {
            Fam(1, "Office Chair", "Furniture"),
            Fam(2, "chair", "Furniture"),
        };
        Assert.Equal(2, StyleMerge.Duplicates(all).Count);
    }

    [Fact]
    public void Duplicates_FamiliesChainViaUnionFind()
    {
        // "Alpha" and "Zeta" are unrelated, but both sit inside "Alpha Zeta", so all three chain into one group.
        var all = new List<StyleEntry>
        {
            Fam(1, "Alpha", "Doors"),
            Fam(2, "Zeta", "Doors"),
            Fam(3, "Alpha Zeta", "Doors"),
        };
        var d = StyleMerge.Duplicates(all);
        Assert.Equal(3, d.Count);
        Assert.Equal(1, d[1]);
        Assert.Equal(1, d[2]);
        Assert.Equal(1, d[3]);
    }

    [Fact]
    public void Duplicates_FamiliesInDifferentCategoriesNeverMatch()
    {
        var all = new List<StyleEntry>
        {
            Fam(1, "Chair", "Furniture"),
            Fam(2, "Chair 2", "Casework"),
        };
        Assert.Empty(StyleMerge.Duplicates(all));
    }

    [Fact]
    public void Candidates_FiltersKindAndExcludesSource()
    {
        var src = Text(1, "Text 2");
        var all = new List<StyleEntry>
        {
            src,
            Text(2, "Text 10"),
            Text(3, "Text 3"),
            Line(4, "Line", "Solid", "1"),
        };
        var c = StyleMerge.Candidates(src, all);
        Assert.Equal(new long[] { 3, 2 }, c.Select(e => e.Id).ToArray());
    }

    [Fact]
    public void Candidates_NaturalSort()
    {
        var src = Text(1, "Source");
        var all = new List<StyleEntry> { src, Text(2, "Text 10"), Text(3, "Text 2") };
        var c = StyleMerge.Candidates(src, all);
        Assert.Equal(new[] { "Text 2", "Text 10" }, c.Select(e => e.Name).ToArray());
    }

    [Fact]
    public void Candidates_FamiliesAndDimensionStylesNeedSameGroup()
    {
        var src = Fam(1, "Chair", "Furniture");
        var all = new List<StyleEntry> { src, Fam(2, "Stool", "Furniture"), Fam(3, "Door", "Doors") };
        Assert.Equal(new long[] { 2 }, StyleMerge.Candidates(src, all).Select(e => e.Id).ToArray());

        var dim = new StyleEntry { Id = 10, Kind = StyleKind.DimensionStyles, Name = "D", Group = "Linear" };
        var dims = new List<StyleEntry>
        {
            dim,
            new() { Id = 11, Kind = StyleKind.DimensionStyles, Name = "E", Group = "Linear" },
            new() { Id = 12, Kind = StyleKind.DimensionStyles, Name = "F", Group = "Angular" },
        };
        Assert.Equal(new long[] { 11 }, StyleMerge.Candidates(dim, dims).Select(e => e.Id).ToArray());
    }

    [Fact]
    public void Plan_ResolvesChains()
    {
        var plan = StyleMerge.Plan(new[] { (1L, 2L), (2L, 3L) });
        Assert.Empty(plan.Errors);
        Assert.Equal(new[] { (1L, 3L), (2L, 3L) }, plan.Pairs.ToArray());
    }

    [Fact]
    public void Plan_LastPairForSourceWins()
    {
        var plan = StyleMerge.Plan(new[] { (1L, 2L), (1L, 3L) });
        Assert.Equal(new[] { (1L, 3L) }, plan.Pairs.ToArray());
    }

    [Fact]
    public void Plan_DropsSelfPairs()
    {
        var plan = StyleMerge.Plan(new[] { (1L, 1L), (2L, 3L) });
        Assert.Empty(plan.Errors);
        Assert.Equal(new[] { (2L, 3L) }, plan.Pairs.ToArray());
    }

    [Fact]
    public void Plan_TwoCycleReportedAndDropped()
    {
        var plan = StyleMerge.Plan(new[] { (5L, 3L), (3L, 5L), (7L, 8L) });
        Assert.Equal(new[] { "These styles replace each other: 3, 5" }, plan.Errors.ToArray());
        Assert.Equal(new[] { (7L, 8L) }, plan.Pairs.ToArray());
    }

    [Fact]
    public void Plan_ThreeCycleReportedAndDropped()
    {
        var plan = StyleMerge.Plan(new[] { (1L, 2L), (2L, 3L), (3L, 1L) });
        Assert.Single(plan.Errors);
        Assert.Equal("These styles replace each other: 1, 2, 3", plan.Errors[0]);
        Assert.Empty(plan.Pairs);
    }

    [Fact]
    public void Plan_PairsOrderedByFrom()
    {
        var plan = StyleMerge.Plan(new[] { (9L, 1L), (4L, 1L), (6L, 1L) });
        Assert.Equal(new long[] { 4, 6, 9 }, plan.Pairs.Select(p => p.From).ToArray());
    }

    [Fact]
    public void MatchType_ExactNameIgnoringCase()
    {
        Assert.Equal("Large", StyleMerge.MatchType("large", new[] { "Small", "Large" }));
    }

    [Fact]
    public void MatchType_FallsBackToFirstThenNull()
    {
        Assert.Equal("Small", StyleMerge.MatchType("Huge", new[] { "Small", "Large" }));
        Assert.Null(StyleMerge.MatchType("Huge", new List<string>()));
    }

    [Fact]
    public void CanDelete_OnlyUnusedNonBuiltIn()
    {
        Assert.True(StyleMerge.CanDelete(new StyleEntry { Instances = 0 }));
        Assert.False(StyleMerge.CanDelete(new StyleEntry { Instances = 2 }));
        Assert.False(StyleMerge.CanDelete(new StyleEntry { Instances = 0, BuiltIn = true }));
    }

    [Fact]
    public void Prop_ReturnsValueOrEmpty()
    {
        var e = Line(1, "A", "Dash", "3");
        Assert.Equal("Dash", e.Prop("Line Pattern"));
        Assert.Equal("", e.Prop("Missing"));
    }
}

public class StyleMergeSizeTests
{
    [Fact]
    public void SizesAreNotCopies()
    {
        var a = new CamelRoots.Core.Styles.StyleEntry { Id = 1, Kind = CamelRoots.Core.Styles.StyleKind.Families, Group = "Doors", Name = "Door 900" };
        var b = new CamelRoots.Core.Styles.StyleEntry { Id = 2, Kind = CamelRoots.Core.Styles.StyleKind.Families, Group = "Doors", Name = "Door 1200" };
        Assert.Empty(CamelRoots.Core.Styles.StyleMerge.Duplicates(new[] { a, b }));
    }
}
