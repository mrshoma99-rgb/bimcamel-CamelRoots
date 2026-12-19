using System.Collections.Generic;
using CamelRoots.Core.Params;
using Xunit;

public class ParamRenameTests
{
    [Fact]
    public void ReplacesEveryMatchIgnoringCase()
    {
        Assert.Equal("Leaf_width", ParamRename.Replace("leaf width", "leaf ", "Leaf_"));
        Assert.Equal("W-a-W", ParamRename.Replace("WxaxW", "X", "-"));
        Assert.Equal("Same", ParamRename.Replace("Same", "", "z"));
    }

    [Fact]
    public void FlagsClashesAndBadNames()
    {
        var lines = new List<ParamRenameLine>
        {
            new ParamRenameLine("Width", "Leaf Width"),    // ok
            new ParamRenameLine("Height", "Depth"),        // Depth stays: clash
            new ParamRenameLine("Frame", "Frame:Type"),    // bad character
            new ParamRenameLine("A", "Shared"),
            new ParamRenameLine("B", "shared"),            // two lines to one name
            new ParamRenameLine("Depth2", "Depth2"),       // unchanged
            new ParamRenameLine("Leaf Width", "Old Leaf"), // frees its name for Width
        };
        int n = ParamRename.Check(lines, new[] { "Width", "Height", "Depth", "Frame", "A", "B", "Depth2", "Leaf Width" });
        Assert.Null(lines[0].Problem);
        Assert.Contains("already named", lines[1].Problem);
        Assert.Contains("does not allow", lines[2].Problem);
        Assert.Null(lines[3].Problem);
        Assert.Contains("Two parameters", lines[4].Problem);
        Assert.False(lines[5].Changes);
        Assert.Equal(3, n);
    }
}
