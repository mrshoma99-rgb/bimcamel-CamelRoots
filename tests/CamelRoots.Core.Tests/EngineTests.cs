using CamelRoots.Core.Filtering;
using CamelRoots.Core.Naming;
using CamelRoots.Core.Numbering;
using CamelRoots.Core.Params;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests;

public class TextTests
{
    [Fact]
    public void NaturalOrder()
    {
        var list = new List<string?> { "A-10", "A-2", "a-1", "A-02", "Level 10", "Level 9", null, "B" };
        list.Sort(NaturalComparer.Instance);
        Assert.Equal(new string?[] { null, "a-1", "A-2", "A-02", "A-10", "B", "Level 9", "Level 10" }, list);
    }

    [Theory]
    [InlineData("door level 1", "Single Door - Level 1", true)]
    [InlineData("door -level", "Single Door - Level 1", false)]
    [InlineData("\"door - l\"", "Single Door - Level 1", true)]
    [InlineData("", "anything", true)]
    [InlineData("window", "Single Door", false)]
    public void Search(string query, string text, bool hit)
    {
        Assert.Equal(hit, SearchQuery.Parse(query).Matches(text));
    }

    [Fact]
    public void SearchAcrossFields()
    {
        var q = SearchQuery.Parse("walls 200");
        Assert.True(q.Matches(new[] { "Walls", "Generic 200mm" }));
        Assert.False(q.Matches(new[] { "Walls", "Generic 300mm" }));
    }
}

public class RuleTests
{
    private static IValueSource Wall() => new DictionarySource(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
    {
        ["Category"] = "Walls",
        ["Width"] = "200 mm",
        ["Height"] = "10' - 6\"",
        ["Comments"] = "",
        ["Mark"] = "W-12",
        ["Level"] = "Level 10",
    });

    [Theory]
    [InlineData("Category", Op.Equals, "walls", true)]
    [InlineData("Width", Op.Equals, "200", true)]
    [InlineData("Width", Op.Greater, "150", true)]
    [InlineData("Width", Op.Greater, "200", false)]
    [InlineData("Width", Op.GreaterOrEqual, "200 mm", true)]
    [InlineData("Height", Op.Greater, "10.4", true)]
    [InlineData("Height", Op.Less, "10.6", true)]
    [InlineData("Comments", Op.HasNoValue, "", true)]
    [InlineData("Comments", Op.HasValue, "", false)]
    [InlineData("Mark", Op.BeginsWith, "w-", true)]
    [InlineData("Mark", Op.Matches, @"^W-\d+$", true)]
    [InlineData("Level", Op.Greater, "Level 9", true)]
    [InlineData("Fire Rating", Op.Missing, "", true)]
    [InlineData("Fire Rating", Op.Equals, "60", false)]
    [InlineData("Fire Rating", Op.NotEquals, "60", true)]
    public void Conditions(string p, Op op, string value, bool expected)
    {
        Assert.Equal(expected, new Condition(p, op, value).Evaluate(Wall()));
    }

    [Fact]
    public void GroupsCombine()
    {
        var g = new RuleGroup
        {
            MatchAll = true,
            Conditions = { new Condition("Category", Op.Equals, "Walls") },
            Groups = new List<RuleGroup>
            {
                new RuleGroup { MatchAll = false, Conditions = { new Condition("Mark", Op.Equals, "nope"), new Condition("Width", Op.Less, "250") } },
            },
        };
        Assert.True(g.Evaluate(Wall()));
        g.Groups![0].Conditions[1].Value = "100";
        Assert.False(g.Evaluate(Wall()));
        Assert.Equal(new[] { "Category", "Mark", "Width" }, g.Parameters().OrderBy(x => x));
    }

    [Fact]
    public void MatchingKeepsOnlyPassingIdsInOrder()
    {
        var values = new Dictionary<long, Dictionary<string, string?>>
        {
            [3] = new() { ["Level"] = "Level 1" },
            [1] = new() { ["Level"] = "Level 2" },
            [2] = new() { ["Level"] = "Level 1" },
        };
        var g = new RuleGroup { Conditions = { new Condition("Level", Op.Equals, "Level 1") } };
        Assert.Equal(new long[] { 3, 2 }, g.Matching(new long[] { 3, 1, 2 }, id => new DictionarySource(values[id])));
    }

    [Fact]
    public void BlankConditionsPassEverything()
    {
        var g = new RuleGroup { MatchAll = false, Conditions = { new Condition("", Op.Equals, "x") } };
        Assert.False(g.HasRules);
        Assert.Equal(new long[] { 1, 2 }, g.Matching(new long[] { 1, 2 }, id => new DictionarySource(new Dictionary<string, string?>())));
    }

    [Fact]
    public void PresetsRoundTripAsJson()
    {
        var g = new RuleGroup { MatchAll = false, Conditions = { new Condition("Mark", Op.Contains, "W") { CaseSensitive = true } } };
        var back = RuleGroup.FromJson(g.ToJson());
        Assert.False(back.MatchAll);
        Assert.Equal(Op.Contains, back.Conditions[0].Op);
        Assert.True(back.Conditions[0].CaseSensitive);
    }

    [Theory]
    [InlineData("3000 mm", 3000)]
    [InlineData("12,5", 12.5)]
    [InlineData("-1.5 m", -1.5)]
    [InlineData("10'", 10)]
    [InlineData("10' - 6\"", 10.5)]
    [InlineData("1' 1 1/2\"", 1.125)]
    [InlineData("45°", 45)]
    [InlineData("12.5 m²", 12.5)]
    public void ParsesNumbers(string text, double value)
    {
        Assert.True(Numbers.TryParse(text, out var v));
        Assert.Equal(value, v, 9);
    }

    [Theory]
    [InlineData("A-101")]
    [InlineData("")]
    [InlineData("W1 W2")]
    public void DoesNotTreatIdentifiersAsNumbers(string text)
    {
        Assert.False(Numbers.TryParse(text, out _));
    }

    [Fact]
    public void ColoursAreStableAndDistinct()
    {
        var a = ValueColors.Assign(new[] { "B", "A", "", "A", "C" });
        Assert.Equal(new[] { "A", "B", "C", "" }, a.Select(x => x.Key));
        Assert.Equal(ValueColors.Empty.Hex, a[3].Value.Hex);
        var many = Enumerable.Range(0, 60).Select(ValueColors.At).Select(c => c.Hex).ToList();
        Assert.True(many.Distinct().Count() >= 55);
    }
}

public class NumberingTests
{
    [Theory]
    [InlineData("D-", 1, 1, 3, "", CounterStyle.Numeric, 0, "D-001")]
    [InlineData("D-", 1, 1, 3, "", CounterStyle.Numeric, 9, "D-010")]
    [InlineData("", 100, 10, 1, "A", CounterStyle.Numeric, 2, "120A")]
    [InlineData("Room ", 1, 1, 1, "", CounterStyle.UpperLetters, 26, "Room AA")]
    [InlineData("", 1, 1, 1, "", CounterStyle.LowerLetters, 1, "b")]
    public void Formats(string prefix, int start, int step, int digits, string suffix, CounterStyle style, int index, string expected)
    {
        var f = new NumberFormat { Prefix = prefix, Start = start, Step = step, Digits = digits, Suffix = suffix, Style = style };
        Assert.Equal(expected, f.Format(index));
    }

    [Fact]
    public void OrdersAlongAPath()
    {
        // An L-shaped path: right along y=0, then up along x=10.
        var path = new[] { new Point2(0, 0), new Point2(10, 0), new Point2(10, 10) };
        var items = new[]
        {
            new Placed(1, new Point2(10.5, 8)),
            new Placed(2, new Point2(2, 0.4)),
            new Placed(3, new Point2(9, 1)),
            new Placed(4, new Point2(5, -0.3)),
            new Placed(5, new Point2(50, 50)),
        };
        var off = new List<Placed>();
        var ordered = Order.AlongPath(items, path, maxOffset: 2, offPath: off);
        Assert.Equal(new long[] { 2, 4, 3, 1 }, ordered.Select(p => p.Id));
        Assert.Equal(5, Assert.Single(off).Id);
    }

    [Fact]
    public void ReadingOrder()
    {
        var items = new[]
        {
            new Placed(1, new Point2(5, 10)), new Placed(2, new Point2(0, 10.2)),
            new Placed(3, new Point2(3, 0)), new Placed(4, new Point2(1, 0.1)),
        };
        Assert.Equal(new long[] { 2, 1, 4, 3 }, Order.Reading(items, 0.5).Select(p => p.Id));
    }

    [Fact]
    public void PlanRestartsPerGroupAndFlagsClashes()
    {
        var ordered = new[]
        {
            new Placed(1, default, "L1"), new Placed(2, default, "L1"),
            new Placed(3, default, "L2"),
        };
        var current = new Dictionary<long, string?> { [1] = "1-01", [2] = "x", [3] = null };
        var f = new NumberFormat { Prefix = "{group}-", Digits = 2 };
        var plan = RenumberPlan.Build(ordered, current, f, new HashSet<string> { "L2-01" }, restartPerGroup: true);
        Assert.Equal(new[] { "L1-01", "L1-02", "L2-01" }, plan.Select(a => a.NewValue));
        Assert.True(plan[2].Clashes);
        Assert.False(plan[0].Clashes);
        Assert.True(plan[0].Changes);
    }

    [Theory]
    [InlineData("A-101", "A-102")]
    [InlineData("A-109", "A-110")]
    [InlineData("A-099", "A-100")]
    [InlineData("A-999", "A-1000")]
    [InlineData("101A", "102A")]
    [InlineData("B", "C")]
    [InlineData("A-Z", "A-AA")]
    [InlineData("Plan", "Plan1")]
    [InlineData("ab", "ac")]
    [InlineData("", "1")]
    public void NextInSeries(string value, string next)
    {
        Assert.Equal(next, Sequence.Next(value));
    }

    [Fact]
    public void SeriesSkipsTakenNumbers()
    {
        Assert.Equal(new[] { "A-101", "A-103", "A-104" }, Sequence.Series("A-101", 3, new[] { "a-102" }));
    }
}

public class RenameTests
{
    [Fact]
    public void StepsApplyInOrder()
    {
        var rule = new RenameRule
        {
            Steps =
            {
                RenameStep.Replace("door", "Door"),
                new RenameStep { Action = RenameAction.Tidy },
                RenameStep.Prefix("BC_"),
                RenameStep.Suffix("_{nn}"),
            },
        };
        Assert.Equal("BC_single Door_01", rule.Apply("  single   door ", 0));
        Assert.Equal("BC_double Door_12", rule.Apply("double door", 11));
    }

    [Fact]
    public void RegexReplaceAndCase()
    {
        var rule = new RenameRule { Steps = { RenameStep.Replace(@"(\d+)mm", "$1 mm", regex: true), new RenameStep { Action = RenameAction.Title } } };
        Assert.Equal("Generic 200 Mm Wall", rule.Apply("generic 200mm wall"));
        var bad = new RenameRule { Steps = { RenameStep.Replace("(", "x", regex: true) } };
        Assert.Equal("a(b", bad.Apply("a(b"));
    }

    [Fact]
    public void PreviewFindsDuplicatesInvalidAndUnchanged()
    {
        var items = new[]
        {
            new Nameable(1, "Door A", "Doors"), new Nameable(2, "Door B", "Doors"),
            new Nameable(3, "Door C", "Doors"), new Nameable(4, "Door A", "Windows"),
        };
        var others = new[] { new Nameable(9, "Item C", "Doors") };
        var rule = new RenameRule { Steps = { RenameStep.Replace("Door", "Item"), RenameStep.Replace("B", "A") } };
        var r = RenamePreview.Build(items, rule, others);
        Assert.Equal(RenameStatus.Duplicate, r[0].Status); // Item A twice in Doors
        Assert.Equal(RenameStatus.Duplicate, r[1].Status);
        Assert.Equal(RenameStatus.Duplicate, r[2].Status); // Item C is taken by an untouched item
        Assert.Equal(RenameStatus.Renamed, r[3].Status);   // other scope

        var invalid = RenamePreview.Build(new[] { new Nameable(1, "A", "") }, new RenameRule { Steps = { RenameStep.Suffix(":1") } });
        Assert.Equal(RenameStatus.Invalid, invalid[0].Status);

        var same = RenamePreview.Build(new[] { new Nameable(1, "A", "") }, new RenameRule());
        Assert.Equal(RenameStatus.Unchanged, same[0].Status);
    }

    [Fact]
    public void SwapsGoThroughATemporaryName()
    {
        var items = new[] { new Nameable(1, "A", ""), new Nameable(2, "B", ""), new Nameable(3, "C", "") };
        var results = new List<RenameResult>
        {
            new(items[0], "B", RenameStatus.Renamed, null),
            new(items[1], "A", RenameStatus.Renamed, null),
            new(items[2], "D", RenameStatus.Renamed, null),
        };
        var order = RenamePreview.WriteOrder(results);
        // Simulate applying, checking names stay unique at every step.
        var names = new Dictionary<long, string> { [1] = "A", [2] = "B", [3] = "C" };
        foreach (var (id, name) in order)
        {
            Assert.DoesNotContain(names.Where(kv => kv.Key != id), kv => kv.Value == name);
            names[id] = name;
        }
        Assert.Equal("B", names[1]);
        Assert.Equal("A", names[2]);
        Assert.Equal("D", names[3]);
    }

    [Fact]
    public void CleansForbiddenCharacters()
    {
        Assert.Equal("Level 1- Plan -A-", RevitNames.Clean("Level 1: Plan [A]"));
        Assert.False(RevitNames.IsValid("a{b", out _));
        Assert.False(RevitNames.IsValid("  ", out _));
    }
}

public class SheetTests
{
    [Fact]
    public void ParsesPastedLists()
    {
        var list = SheetList.Parse("A101\tGround Floor Plan\r\nA102;First Floor\n\nA103, Roof, Plan\nA104");
        Assert.Equal(new[] { "A101", "A102", "A103", "A104" }, list.Select(e => e.Number));
        Assert.Equal(new[] { "Ground Floor Plan", "First Floor", "Roof, Plan", "" }, list.Select(e => e.Name));
        Assert.Equal(4, list[2].Line);
    }

    [Fact]
    public void ValidatesAgainstExistingAndItself()
    {
        var list = SheetList.Parse("A101\tX\nA102\tY\nA102\tZ\n\tNo number\nA1:3\tBad");
        int ok = SheetList.Validate(list, new[] { "a101" });
        Assert.Equal(1, ok);
        Assert.Contains("already exists", list[0].Problem);
        Assert.Null(list[1].Problem);
        Assert.Contains("twice", list[2].Problem);
        Assert.Contains("empty", list[3].Problem);
        Assert.NotNull(list[4].Problem);
    }

    [Fact]
    public void SeriesNamesFromPattern()
    {
        var s = SheetList.Series("M-201", 3, "Mechanical Level {n}", new[] { "M-202" });
        Assert.Equal(new[] { "M-201", "M-203", "M-204" }, s.Select(e => e.Number));
        Assert.Equal("Mechanical Level 3", s[2].Name);
    }
}

public class SharedParameterTests
{
    private const string Old2020 =
        "# This is a Revit shared parameter file.\r\n# Do not edit manually.\r\n*META\tVERSION\tMINVERSION\r\nMETA\t2\t1\r\n" +
        "*GROUP\tID\tNAME\r\nGROUP\t1\tIdentity\r\nGROUP\t2\tFire\r\n" +
        "*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE\r\n" +
        "PARAM\t6f7b4e8a-3c62-4d1a-9b0e-0c1f2a3b4c5d\tBC_Code\tTEXT\t\t1\t1\tClassification code\t1\r\n" +
        "PARAM\t1e2d3c4b-5a69-4788-9900-aabbccddeeff\tFire Rating\tINTEGER\t\t2\t0\t\t0\r\n" +
        "PARAM\tnot-a-guid\tBroken\tTEXT\t\t1\t1\t\t1\r\n";

    [Fact]
    public void ParsesByHeaderAndToleratesOldFiles()
    {
        var notes = new List<string>();
        var f = SharedParameterFile.Parse(Old2020, notes);
        Assert.Equal(2, f.Groups.Count);
        Assert.Equal(2, f.Parameters.Count);
        Assert.Single(notes);
        var code = f.Parameters[0];
        Assert.Equal("BC_Code", code.Name);
        Assert.Equal("Classification code", code.Description);
        Assert.False(code.HideWhenNoValue);
        var fire = f.Parameters[1];
        Assert.False(fire.Visible);
        Assert.False(fire.UserModifiable);
        Assert.Equal("Fire", f.Group(fire.GroupId)!.Name);
    }

    [Fact]
    public void WritesWhatItReads()
    {
        var f = SharedParameterFile.Parse(Old2020);
        f.GroupNamed("New Group");
        f.Parameters.Add(new SharedParameter { Guid = Guid.NewGuid(), Name = "Tab\tName", DataType = "LENGTH", GroupId = f.GroupNamed("New Group").Id, HideWhenNoValue = true });
        var back = SharedParameterFile.Parse(f.ToString());
        Assert.Equal(3, back.Groups.Count);
        Assert.Equal(3, back.Parameters.Count);
        Assert.Equal("Tab Name", back.Parameters[2].Name);
        Assert.True(back.Parameters[2].HideWhenNoValue);
        Assert.Equal(3, back.Parameters[2].GroupId);
    }

    [Fact]
    public void LoadsUtf16FilesAsRevitWritesThem()
    {
        var path = Path.GetTempFileName();
        try
        {
            SharedParameterFile.Parse(Old2020).Save(path);
            var bytes = File.ReadAllBytes(path);
            Assert.Equal(0xFF, bytes[0]);
            Assert.Equal(2, SharedParameterFile.Load(path).Parameters.Count);
        }
        finally { File.Delete(path); }
    }
}
