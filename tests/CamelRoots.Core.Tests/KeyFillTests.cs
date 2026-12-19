using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Tables;
using Xunit;

public class KeyFillTests
{
    private static readonly string[] Fields = { "Key Name", "Floor Finish", "Wall Finish", "Ceiling Finish" };

    [Fact]
    public void AddsNewKeysAndUpdatesKnownOnes()
    {
        var table = new List<string?[]>
        {
            new string?[] { "Wall finish", "Key Name", "Colour", "Floor Finish" },
            new string?[] { "Paint", "Office", "White", "Carpet" },
            new string?[] { "Tiles", "Toilet", "Grey", "Ceramic" },
            new string?[] { null, null, null, null },
            new string?[] { "Paint", "", "", "" },
            new string?[] { "Paint", "office", "", "Vinyl" },
        };
        var p = KeyFill.Plan(table, "Key Name", Fields, new[] { "Office", "Corridor" });
        Assert.Equal(new[] { "Key Name", "Wall Finish", "Floor Finish" }, p.Matched);
        Assert.Equal(new[] { "Colour" }, p.Unknown);
        Assert.Equal(4, p.Rows.Count);
        Assert.False(p.Rows[0].IsNew);
        Assert.Equal("Carpet", p.Rows[0].Values["Floor Finish"]);
        Assert.True(p.Rows[1].IsNew);
        Assert.Equal(6, p.Rows[3].Line);
        Assert.Contains("empty", p.Rows[2].Problem);
        Assert.Contains("twice", p.Rows[3].Problem);
        Assert.Equal((1, 1, 2), (p.New, p.Updated, p.Skipped));
    }

    [Fact]
    public void FirstColumnIsTheKeyWhenNoHeaderSaysSo()
    {
        var p = KeyFill.Plan(new List<string?[]> { new string?[] { "Name", "Floor Finish" }, new string?[] { "Lobby", "Stone" } }, "Key Name", Fields, new string[0]);
        Assert.Equal("Lobby", p.Rows.Single().Key);
        Assert.Equal("Stone", p.Rows[0].Values["Floor Finish"]);
    }
}
