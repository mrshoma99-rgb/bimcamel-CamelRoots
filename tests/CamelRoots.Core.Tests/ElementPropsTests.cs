using CamelRoots.Core.Data;
using Xunit;

namespace CamelRoots.Core.Tests;

public class ElementPropsTests
{
    private static PropDef F(string k) => ElementProps.Find(k)!;

    [Fact]
    public void All_HasGroupsInOrderWithCounts()
    {
        var all = ElementProps.All;
        Assert.Equal(61, all.Count);
        var groups = all.Select(a => a.Group).Distinct().ToList();
        Assert.Equal(new[] { "Location Point", "Line Ends", "Bounding Box", "Identity", "Orientation", "Rotation" }, groups);
        Assert.Equal(new[] { 9, 18, 27, 2, 4, 1 }, groups.Select(g => all.Count(a => a.Group == g)).ToArray());
        Assert.Equal("LocationPoint_InternalOrigin_X", all[0].Key);
        Assert.Equal("Location X (Internal Origin)", all[0].Label);
        Assert.Equal("LocationPoint_SurveyPoint_Z", all[8].Key);
        Assert.Equal("LineStart_InternalOrigin_X", all[9].Key);
        Assert.Equal("LineEnd_InternalOrigin_X", all[12].Key);
        Assert.Equal("BBoxMin_InternalOrigin_X", all[27].Key);
        Assert.Equal("BBoxCenter_SurveyPoint_Z", all[53].Key);
        Assert.Equal(new[] { "ElementId", "UniqueId", "FacingFlipped", "HandFlipped", "Mirrored", "WallFlipped", "Rotation" }, all.Skip(54).Select(a => a.Key).ToArray());
        Assert.Equal(all.Count, all.Select(a => a.Key).Distinct().Count());
    }

    [Fact]
    public void Flags_AndLabels()
    {
        Assert.True(F("LineEnd_ProjectBasePoint_Z").IsLength);
        Assert.Equal("End Z (Project Base Point)", F("LineEnd_ProjectBasePoint_Z").Label);
        Assert.Equal("Start X (Survey Point)", F("LineStart_SurveyPoint_X").Label);
        Assert.False(F("Rotation").IsLength);
        Assert.False(F("ElementId").IsLength);
        Assert.Equal("GUID (Unique ID)", F("UniqueId").Label);
        Assert.True(F("WallFlipped").IsYesNo);
        Assert.Equal("Flipped (walls)", F("WallFlipped").Label);
        Assert.All(ElementProps.All.Where(a => a.Group == "Orientation"), a => Assert.True(a.IsYesNo));
        Assert.Equal("Mirrored", ElementProps.DefaultParameterName(F("Mirrored")));
    }

    [Fact]
    public void Find_ReturnsNullForUnknown()
    {
        Assert.NotNull(ElementProps.Find("Rotation"));
        Assert.Null(ElementProps.Find("Nope"));
        Assert.Null(ElementProps.Find(""));
    }

    [Fact]
    public void Parse_ReturnsPointAndAxis()
    {
        Assert.Equal((RefPoint.SurveyPoint, "Y"), ElementProps.Parse("BBoxCenter_SurveyPoint_Y"));
        Assert.Equal((RefPoint.InternalOrigin, "X"), ElementProps.Parse("LocationPoint_InternalOrigin_X"));
        Assert.Equal((RefPoint.ProjectBasePoint, "Z"), ElementProps.Parse("LineEnd_ProjectBasePoint_Z"));
        Assert.Null(ElementProps.Parse("Rotation"));
        Assert.Null(ElementProps.Parse("ElementId"));
        Assert.Null(ElementProps.Parse("LocationPoint_Nowhere_X"));
    }

    [Theory]
    [InlineData(12345.0, "mm", 0, "12345")]
    [InlineData(12345.0, "cm", 1, "1234.5")]
    [InlineData(12345.0, "m", 3, "12.345")]
    [InlineData(304.8, "ft", 2, "1")]
    [InlineData(254.0, "in", 2, "10")]
    [InlineData(1000.0, "weird", 2, "1000")]
    [InlineData(12.5, "mm", 3, "12.5")]
    [InlineData(1234567.891, "mm", 1, "1234567.9")]
    [InlineData(1.0, "mm", 99, "1")]
    [InlineData(1.6, "mm", -3, "2")]
    [InlineData(0.0, "mm", 2, "0")]
    [InlineData(-0.0004, "mm", 2, "0")]
    public void Format_Lengths(double mm, string unit, int decimals, string expected)
        => Assert.Equal(expected, ElementProps.Format(F("LocationPoint_InternalOrigin_X"), mm, null, unit, decimals, false));

    [Fact]
    public void Format_RotationIsNotConverted()
        => Assert.Equal("90.5", ElementProps.Format(F("Rotation"), 90.5, null, "m", 3, false));

    [Fact]
    public void Format_YesNo()
    {
        Assert.Equal("1", ElementProps.Format(F("Mirrored"), 1, null, "mm", 2, false));
        Assert.Equal("0", ElementProps.Format(F("Mirrored"), 0, null, "mm", 2, false));
        Assert.Equal("Yes", ElementProps.Format(F("Mirrored"), 1, null, "mm", 2, true));
        Assert.Equal("No", ElementProps.Format(F("Mirrored"), 0, null, "mm", 2, true));
    }

    [Fact]
    public void Format_TextAndNull()
    {
        Assert.Equal("a-b", ElementProps.Format(F("UniqueId"), null, "a-b", "m", 2, false));
        Assert.Equal("123", ElementProps.Format(F("ElementId"), null, "123", "mm", 2, false));
        Assert.Equal("", ElementProps.Format(F("Rotation"), null, null, "mm", 2, false));
    }
}
