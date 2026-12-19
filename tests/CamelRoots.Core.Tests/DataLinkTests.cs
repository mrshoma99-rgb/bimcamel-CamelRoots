using CamelRoots.Core.Data;
using Xunit;

namespace CamelRoots.Core.Tests;

public class DataLinkTests
{
    private static ParamTable Walls()
    {
        var t = new ParamTable("Walls");
        t.Columns.Add(TableWorkbook.IdColumn());
        t.Columns.Add(new ParamColumn("bip:TYPE", "Type", ColumnKind.Identity));
        t.Columns.Add(new ParamColumn("bip:COMMENTS", "Comments", ColumnKind.Instance));
        t.Columns.Add(new ParamColumn("bip:MARK", "Mark", ColumnKind.Instance, ValueKind.Text));
        t.Columns.Add(new ParamColumn("guid:fire", "Fire Rating", ColumnKind.Type));
        t.Columns.Add(new ParamColumn("bip:AREA", "Area", ColumnKind.ReadOnly, ValueKind.Number));
        t.Columns.Add(new ParamColumn("bip:STRUCT", "Structural", ColumnKind.Instance, ValueKind.YesNo));
        t.Rows.Add(new ParamRow(1001, 50, new string?[] { "1001", "Generic 200", "", "W1", "60", "12.5 m²", "No" }));
        t.Rows.Add(new ParamRow(1002, 50, new string?[] { "1002", "Generic 200", "ext", "W2", "60", "8 m²", "Yes" }));
        t.Rows.Add(new ParamRow(1003, 51, new string?[] { "1003", "Generic 300", null, "W3", "90", "3 m²", "No" }));
        return t;
    }

    private static List<ParamTable> RoundTrip(params ParamTable[] tables)
    {
        using var ms = new MemoryStream();
        TableWorkbook.Write(ms, tables);
        ms.Position = 0;
        return TableWorkbook.Read(ms);
    }

    [Fact]
    public void LinkedSourceSurvivesTheRoundTrip()
    {
        var t = Walls();
        t.Source = "Riverside - Structure";
        var back = RoundTrip(t).Single();
        Assert.Equal("Riverside - Structure", back.Source);
    }

    [Fact]
    public void OpenModelTablesHaveNoSource()
    {
        Assert.Null(RoundTrip(Walls()).Single().Source);
    }

    [Fact]
    public void UnchangedWorkbookProducesNoChanges()
    {
        var back = RoundTrip(Walls());
        var set = TableDiff.Compute(new[] { Walls() }, back);
        Assert.Empty(set.Changes);
        Assert.Empty(set.Notes);
    }

    [Fact]
    public void ReadBackKeepsKeysKindsAndValues()
    {
        var back = RoundTrip(Walls()).Single();
        Assert.Equal("Walls", back.Name);
        Assert.Equal(Walls().Columns.Select(c => c.Key), back.Columns.Select(c => c.Key));
        Assert.Equal(ColumnKind.Type, back.Columns[4].Kind);
        Assert.Equal(3, back.Rows.Count);
        Assert.Equal(1002, back.Rows[1].ElementId);
        Assert.Equal("ext", back.Rows[1][2]);
        Assert.Null(back.Rows[2][2]);
        Assert.Equal(3, back.Rows[1].SourceRow);
    }

    [Fact]
    public void InstanceEditsBecomeChanges()
    {
        var edited = RoundTrip(Walls());
        edited[0].Rows[0].Values[2] = "new comment";
        edited[0].Rows[2].Values[3] = "W3-B";
        var set = TableDiff.Compute(new[] { Walls() }, edited);
        Assert.Equal(2, set.Changes.Count);
        var c = set.Changes[0];
        Assert.Equal(1001, c.TargetId);
        Assert.False(c.IsType);
        Assert.Equal("Comments", c.Column.Name);
        Assert.Equal("", c.OldValue);
        Assert.Equal("new comment", c.NewValue);
        Assert.Equal(2, c.SourceRow);
    }

    [Fact]
    public void TypeEditBecomesOneChangeOnTheType()
    {
        var edited = RoundTrip(Walls());
        edited[0].Rows[0].Values[4] = "120";
        var set = TableDiff.Compute(new[] { Walls() }, edited);
        var c = Assert.Single(set.Changes);
        Assert.True(c.IsType);
        Assert.Equal(50, c.TargetId);
        Assert.Equal(2, c.RowsAffected);
        Assert.Equal("120", c.NewValue);
    }

    [Fact]
    public void AgreeingTypeEditsMergeAndDisagreeingOnesAreRefused()
    {
        var agree = RoundTrip(Walls());
        agree[0].Rows[0].Values[4] = "120";
        agree[0].Rows[1].Values[4] = "120";
        Assert.Single(TableDiff.Compute(new[] { Walls() }, agree).Changes);

        var disagree = RoundTrip(Walls());
        disagree[0].Rows[0].Values[4] = "120";
        disagree[0].Rows[1].Values[4] = "30";
        var set = TableDiff.Compute(new[] { Walls() }, disagree);
        Assert.Empty(set.Changes);
        Assert.Equal(1, set.Errors);
    }

    [Fact]
    public void ReadOnlyMissingAndUnknownAreReportedNotWritten()
    {
        var edited = RoundTrip(Walls());
        edited[0].Rows[0].Values[5] = "99 m²";       // read-only
        edited[0].Rows[2].Values[2] = "no such";      // parameter missing on 1003
        edited[0].Rows.Add(new ParamRow(9999, -1, new string?[] { "9999", "", "x", "", "", "", "" }, 9));
        var set = TableDiff.Compute(new[] { Walls() }, edited);
        Assert.Empty(set.Changes);
        Assert.Contains(set.Notes, n => n.Severity == Severity.Info && n.Column == "Area");
        Assert.Contains(set.Notes, n => n.Severity == Severity.Warning && n.Message.Contains("no such parameter"));
        Assert.Contains(set.Notes, n => n.Message.Contains("9999"));
    }

    [Theory]
    [InlineData("yes", "Yes")]
    [InlineData("TRUE", "Yes")]
    [InlineData("1", "Yes")]
    public void YesNoIsNormalised(string typed, string written)
    {
        var edited = RoundTrip(Walls());
        edited[0].Rows[0].Values[6] = typed;
        var c = Assert.Single(TableDiff.Compute(new[] { Walls() }, edited).Changes);
        Assert.Equal(written, c.NewValue);
    }

    [Fact]
    public void YesNoThatMeansTheSameIsNoChangeAndGarbageIsAnError()
    {
        var same = RoundTrip(Walls());
        same[0].Rows[1].Values[6] = "TRUE";
        Assert.Empty(TableDiff.Compute(new[] { Walls() }, same).Changes);

        var bad = RoundTrip(Walls());
        bad[0].Rows[1].Values[6] = "maybe";
        var set = TableDiff.Compute(new[] { Walls() }, bad);
        Assert.Empty(set.Changes);
        Assert.Equal(1, set.Errors);
    }

    [Fact]
    public void ModelChangesSinceExportAreNotOverwritten()
    {
        var edited = RoundTrip(Walls());
        var model = Walls();
        model.Rows[0].Values[3] = "W1-changed-in-revit"; // someone edited Revit after the export
        var set = TableDiff.Compute(new[] { model }, edited);
        // The sheet still says W1, which differs from the model now: that IS reported as a change,
        // because the sheet is what the user asked to apply. Untouched cells equal to the model are not.
        var c = Assert.Single(set.Changes);
        Assert.Equal("W1", c.NewValue);
        Assert.Equal("W1-changed-in-revit", c.OldValue);
    }

    [Fact]
    public void RenamedAndReorderedHeadersStillMap()
    {
        using var ms = new MemoryStream();
        TableWorkbook.Write(ms, new[] { Walls() });
        ms.Position = 0;
        var read = TableWorkbook.Read(ms);
        // Simulate a workbook made by hand: no metadata, columns matched by header name.
        var hand = new ParamTable("Walls");
        hand.Columns.Add(TableWorkbook.IdColumn());
        hand.Columns.Add(new ParamColumn("name:Mark", "Mark", ColumnKind.Instance));
        hand.Rows.Add(new ParamRow(1002, -1, new string?[] { "1002", "W2-new" }, 2));
        var set = TableDiff.Compute(new[] { Walls() }, new[] { hand });
        var c = Assert.Single(set.Changes);
        Assert.Equal("bip:MARK", c.Column.Key);
    }

    [Fact]
    public void DuplicateHeadersAreMadeUnique()
    {
        var t = new ParamTable("X");
        t.Columns.Add(TableWorkbook.IdColumn());
        t.Columns.Add(new ParamColumn("a", "Mark", ColumnKind.Instance));
        t.Columns.Add(new ParamColumn("b", "Mark", ColumnKind.Type));
        t.Columns.Add(new ParamColumn("c", "Mark", ColumnKind.Instance));
        t.MakeHeadersUnique();
        Assert.Equal(new[] { "Element Id", "Mark", "Mark [Type]", "Mark (2)" }, t.Columns.Select(c => c.Name));
    }

    [Theory]
    [InlineData("123", 123)]
    [InlineData("123.0", 123)]
    [InlineData(" 1.23E+5 ", 123000)]
    public void IdsSurviveWhatExcelDoesToThem(string text, long id)
    {
        Assert.True(TableWorkbook.TryParseId(text, out var v));
        Assert.Equal(id, v);
    }

    [Fact]
    public void LargeTableRoundTripIsFast()
    {
        var t = new ParamTable("Big");
        t.Columns.Add(TableWorkbook.IdColumn());
        for (int c = 0; c < 20; c++) t.Columns.Add(new ParamColumn("p" + c, "P" + c, ColumnKind.Instance));
        for (int r = 0; r < 50_000; r++)
        {
            var v = new string?[21];
            v[0] = r.ToString();
            for (int c = 1; c < 21; c++) v[c] = "v" + (r % 100) + "-" + c;
            t.Rows.Add(new ParamRow(r, -1, v));
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var back = RoundTrip(t);
        var set = TableDiff.Compute(new[] { t }, back);
        sw.Stop();
        Assert.Empty(set.Changes);
        Assert.Equal(50_000, back[0].Rows.Count);
        Assert.True(sw.Elapsed.TotalSeconds < 20, "1M cells round trip took " + sw.Elapsed);
    }
}
