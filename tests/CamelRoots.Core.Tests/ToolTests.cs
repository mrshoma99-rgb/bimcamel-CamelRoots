using CamelRoots.Core.Data;
using CamelRoots.Core.Params;
using CamelRoots.Core.Points;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Tables;
using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class ParamDefinitionTests
    {
        [Fact]
        public void ParsesPastedRowsWithTypesAndGroups()
        {
            var list = ParamDefinitions.Parse("BC_Status\tText\tBIMCamel\nBC_Load;Number\nBC_Fire, yes/no, Safety\n\n", "General");
            Assert.Equal(3, list.Count);
            Assert.Equal(SpecKind.Text, list[0].Kind);
            Assert.Equal("BIMCamel", list[0].Group);
            Assert.Equal(SpecKind.Number, list[1].Kind);
            Assert.Equal("General", list[1].Group);
            Assert.Equal(SpecKind.YesNo, list[2].Kind);
            Assert.All(list, p => Assert.Null(p.Problem));
        }

        [Fact]
        public void FlagsBadNamesTypesAndDuplicates()
        {
            var list = ParamDefinitions.Parse("A:B\nGood\tWeird\nDup\ndup\nTaken", "G", new[] { "Taken" });
            Assert.Contains("allow", list[0].Problem);
            Assert.Contains("Unknown type", list[1].Problem);
            Assert.Null(list[2].Problem);
            Assert.Contains("twice", list[3].Problem);
            Assert.Contains("already exists", list[4].Problem);
        }

        [Fact]
        public void AddsToSharedFileAndRoundTrips()
        {
            var file = new SharedParameterFile();
            var defs = ParamDefinitions.Parse("BC_Length\tLength\tDims\nBC_Note", "General");
            var added = ParamDefinitions.AddTo(file, defs);
            Assert.Equal(2, added.Count);
            Assert.Equal(2, file.Groups.Count);
            var back = SharedParameterFile.Parse(file.ToString());
            Assert.Equal("LENGTH", back.Parameters.Find(p => p.Name == "BC_Length")!.DataType);
            Assert.Equal("Dims", back.Group(back.Parameters.Find(p => p.Name == "BC_Length")!.GroupId)!.Name);
        }
    }

    public class ValueEditTests
    {
        private static string? Run(ValueEdit e, string? v, string? src = null) => e.Apply(v, src, out _);

        [Fact]
        public void SetsReplacesAndAffixes()
        {
            Assert.Equal("X", Run(new ValueEdit { Op = EditOp.Set, Text = "X" }, "old"));
            Assert.Equal("D-101", Run(new ValueEdit { Op = EditOp.Replace, Text = "Door ", With = "D-" }, "Door 101"));
            Assert.Equal("L1-101-A", Run(new ValueEdit { Op = EditOp.Affix, Prefix = "L1-", Suffix = "-A" }, "101"));
            Assert.Equal("D101", Run(new ValueEdit { Op = EditOp.Replace, Text = @"^\D+", With = "D", Regex = true }, "Door101"));
            Assert.Equal("", Run(new ValueEdit { Op = EditOp.Clear }, "x"));
        }

        [Fact]
        public void ArithmeticKeepsUnitsAndPrecision()
        {
            Assert.Equal("3300 mm", Run(new ValueEdit { Op = EditOp.Add, Number = 100 }, "3200 mm"));
            Assert.Equal("2.75", Run(new ValueEdit { Op = EditOp.Add, Number = 0.25 }, "2.5"));
            Assert.Equal("3201", Run(new ValueEdit { Op = EditOp.Multiply, Number = 1.5 }, "2134"));
            Assert.Equal("3.75 m²", Run(new ValueEdit { Op = EditOp.Multiply, Number = 1.5 }, "2.50 m²"));
            Assert.Null(Run(new ValueEdit { Op = EditOp.Add, Number = 1 }, "abc"));
            Assert.Null(Run(new ValueEdit { Op = EditOp.Add, Number = 1 }, "3' 6\""));
        }

        [Fact]
        public void CopiesFromSourceWithAffix()
        {
            var e = new ValueEdit { Op = EditOp.CopyFrom, Prefix = "R" };
            Assert.Equal("R101", Run(e, "anything", "101"));
            Assert.Null(e.Apply("x", null, out var why));
            Assert.NotNull(why);
        }

        [Fact]
        public void BadPatternReportsInsteadOfThrowing()
        {
            var e = new ValueEdit { Op = EditOp.Replace, Text = "(", Regex = true };
            Assert.Null(e.Apply("x", null, out var why));
            Assert.Contains("pattern", why);
        }
    }

    public class NamePatternTests
    {
        [Fact]
        public void FormatsTokensAndPositions()
        {
            var t = new System.Collections.Generic.Dictionary<string, string> { ["level"] = "Level 1", ["type"] = "Floor Plan" };
            Assert.Equal("Level 1 - Floor Plan", NamePattern.Format("{level} - {type}", t));
            Assert.Equal("Sheet 007", NamePattern.Format("Sheet {nnn}", t, 7));
            Assert.Equal("Level 1 {typo}", NamePattern.Format("{LEVEL} {typo}", t));
        }

        [Fact]
        public void UniqueAddsCounters()
        {
            var taken = new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { "A", "A (2)" };
            Assert.Equal("A (3)", NamePattern.Unique("A", taken));
            Assert.Equal("B", NamePattern.Unique("B", taken));
            Assert.Equal("b (2)", NamePattern.Unique("b", taken));
        }

        [Fact]
        public void FileNamesAreWindowsSafe()
        {
            Assert.Equal("A-101 - Plan- Level 1", NamePattern.FileName("A-101 - Plan: Level 1"));
            Assert.Equal("_CON", NamePattern.FileName("CON"));
            Assert.Equal("Untitled", NamePattern.FileName(" ..."));
        }
    }

    public class AlignmentTests
    {
        [Fact]
        public void MovesTargetAnchorOntoReference()
        {
            var r = new Box2(1, 1, 3, 2);
            var t = new Box2(5, 5, 8, 9);
            Assert.Equal((-4.5, -5.5), Alignment.Move(r, t, Anchor.Centre));
            Assert.Equal((-4.0, -7.0), Alignment.Move(r, t, Anchor.TopLeft));
            Assert.True(Alignment.IsNoMove(Alignment.Move(r, r, Anchor.BottomRight)));
        }
    }

    public class TableLayoutTests
    {
        [Fact]
        public void LaysOutTextAndGrid()
        {
            var rows = new System.Collections.Generic.List<string?[]>
            {
                new[] { "Code", "Description", null },
                new[] { "D1", "Single door, 915", "" },
                new[] { "D2", null, null },
            };
            var t = TableLayout.Compute(rows, textHeight: 2.5, charWidth: 0.6, padding: 1.5, minColumn: 8);
            Assert.Equal(2, t.ColumnWidths.Count); // the empty third column is dropped
            Assert.Equal(5, t.Texts.Count);
            Assert.Equal(4 + 3, t.Lines.Count);   // 4 horizontal, 3 vertical
            Assert.True(t.ColumnWidths[1] > t.ColumnWidths[0]);
            Assert.Equal(t.ColumnWidths[0] + 1.5, t.Texts[1].X, 6);
        }
    }

    public class CoordinateTests
    {
        [Fact]
        public void ParsesPointsWithHeaderAndVariants()
        {
            var p = Coordinates.Parse("Name,X,Y,Z\nSP1,100.5,200,10\nSP2;1,5;2;3\n7\t8\t9\nbad,x,y");
            Assert.Equal(4, p.Count);
            Assert.Equal(100.5, p[0].X);
            Assert.Equal(1.5, p[1].X);
            Assert.Equal("P1", p[2].Name);
            Assert.Equal(7, p[2].X);
            Assert.NotNull(p[3].Problem);
        }

        [Fact]
        public void SharedAndInternalRoundTrip()
        {
            double a = 0.3;
            var i = Coordinates.SharedToInternal(1000, 2000, 50, 900, 1800, 40, a);
            var s = Coordinates.InternalToShared(i.X, i.Y, i.Z, 900, 1800, 40, a);
            Assert.Equal(1000, s.X, 6);
            Assert.Equal(2000, s.Y, 6);
            Assert.Equal(50, s.Z, 6);
        }

        [Fact]
        public void UnitsConvert()
        {
            Assert.Equal(1.0, Coordinates.ToFeet(304.8, LengthUnit.Millimetres), 9);
            Assert.Equal(0.3048, Coordinates.FromFeet(1, LengthUnit.Metres), 9);
        }
    }
}
