using CamelRoots.Core.Data;
using Xunit;

namespace CamelRoots.Core.Tests;

public class ParamJoinTests
{
    private static JoinPart P(string n) => new JoinPart { Kind = JoinPartKind.Parameter, Value = n };
    private static JoinPart T(string n) => new JoinPart { Kind = JoinPartKind.Text, Value = n };
    private static JoinPart S(string n) => new JoinPart { Kind = JoinPartKind.Separator, Value = n };

    private static JoinLink Link() => new JoinLink
    {
        Id = 3, Name = "Case 01", OnType = true, Target = "Full",
        Categories = new List<string> { "Doors", "Walls" },
        Separator = "-",
        Parts = new List<JoinPart> { P("A"), P("B"), S(" / "), P("C"), T("x{y}z") },
    };

    [Fact]
    public void Formula_UsesDefaultSeparatorOnlyBetweenAdjacentParameters()
        => Assert.Equal("{A}-{B} / {C}xyz", Link().Formula());

    [Fact]
    public void Formula_EmptySeparatorMeansNone()
    {
        var l = Link(); l.Separator = "";
        Assert.Equal("{A}{B} / {C}xyz", l.Formula());
    }

    [Fact]
    public void Preview_ShowsMissingAsAngleBrackets()
    {
        var sample = new Dictionary<string, string> { ["a"] = "1", ["C"] = "3" };
        Assert.Equal("1-<B> / 3xyz", Link().Preview(sample));
    }

    [Fact]
    public void Sources_AreDistinctCaseInsensitive()
    {
        var l = new JoinLink { Parts = new List<JoinPart> { P("A"), T("t"), P("a"), P("B") } };
        Assert.Equal(new[] { "A", "B" }, l.Sources());
    }

    [Fact]
    public void Copy_IsDeep()
    {
        var l = Link();
        var c = l.Copy(9, "Copy");
        Assert.Equal(9, c.Id); Assert.Equal("Copy", c.Name);
        Assert.Equal(l.Formula(), c.Formula());
        c.Parts[0].Value = "Z"; c.Categories.Add("Floors");
        Assert.Equal("A", l.Parts[0].Value);
        Assert.Equal(2, l.Categories.Count);
    }

    [Fact]
    public void NextName_FindsFirstFree()
    {
        Assert.Equal("Case 01", ParamJoin.NextName(new string[0]));
        Assert.Equal("Case 03", ParamJoin.NextName(new[] { "case 01", "CASE 02", "Other" }));
        Assert.Equal("Case 01", ParamJoin.NextName(new[] { "Case 02" }));
    }

    [Fact]
    public void NextId_IsMaxPlusOne()
    {
        Assert.Equal(1, ParamJoin.NextId(new JoinLink[0]));
        Assert.Equal(8, ParamJoin.NextId(new[] { new JoinLink { Id = 2 }, new JoinLink { Id = 7 } }));
    }

    [Fact]
    public void ToText_Parse_RoundTripsNastyCharacters()
    {
        var l = new JoinLink
        {
            Id = 5, Name = "a=b|c;d\te\nf\\g", OnType = true, Enabled = false,
            Categories = new List<string> { "Doors;x", "A=B", "p|q", "line\nbreak" },
            Target = "T=1|2", Separator = "; | = \t",
            Parts = new List<JoinPart> { P("x=y"), T("a|b;c\nd\r\te\\"), S("\\n"), P("z") },
        };
        var plain = new JoinLink { Id = 6, Name = "Plain", Target = "T", Categories = new List<string> { "Walls" }, Parts = new List<JoinPart> { P("A") } };
        var back = ParamJoin.Parse(ParamJoin.ToText(new[] { l, plain }));
        Assert.Equal(2, back.Count);
        var b = back[0];
        Assert.Equal(l.Id, b.Id); Assert.Equal(l.Name, b.Name); Assert.True(b.OnType); Assert.False(b.Enabled);
        Assert.Equal(l.Categories, b.Categories); Assert.Equal(l.Target, b.Target); Assert.Equal(l.Separator, b.Separator);
        Assert.Equal(l.Parts.Count, b.Parts.Count);
        for (int i = 0; i < l.Parts.Count; i++)
        {
            Assert.Equal(l.Parts[i].Kind, b.Parts[i].Kind);
            Assert.Equal(l.Parts[i].Value, b.Parts[i].Value);
        }
        Assert.Equal("Plain", back[1].Name); Assert.True(back[1].Enabled);
    }

    [Fact]
    public void Parse_SkipsMalformedLinesAndNeverThrows()
    {
        var text = "garbage\n[link]\nid=abc\nname=Ok\nnonsense\npart=Bogus|x\npart=Text|hi\n=novalue\n[end]\n??\n";
        var links = ParamJoin.Parse(text);
        Assert.Single(links);
        Assert.Equal("Ok", links[0].Name);
        Assert.Single(links[0].Parts);
        Assert.Empty(ParamJoin.Parse(""));
        Assert.Empty(ParamJoin.Parse("\\\n\\"));
    }

    [Fact]
    public void Problems_ReportsEachIssue()
    {
        Assert.Empty(ParamJoin.Problems(Link(), new[] { "a", "b", "c", "Full" }));

        var empty = new JoinLink();
        var p = ParamJoin.Problems(empty, new string[0]);
        Assert.Equal(3, p.Count);

        var self = Link(); self.Target = "b";
        var ps = ParamJoin.Problems(self, new[] { "A", "B", "C" });
        Assert.Single(ps);
        Assert.Contains("feed itself", ps[0]);

        var unknown = ParamJoin.Problems(Link(), new[] { "A", "C" });
        Assert.Single(unknown);
        Assert.Contains("'B'", unknown[0]);
    }
}
