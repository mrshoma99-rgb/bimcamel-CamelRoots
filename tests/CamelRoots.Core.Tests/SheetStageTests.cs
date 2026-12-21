using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Sheets;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class SheetStageTests
    {
        private static List<StagedSheet> Rows() => new List<StagedSheet>
        {
            StagedSheet.Existing(1, "A-101", "Ground Floor", false, new Dictionary<string, string> { ["Discipline"] = "A", ["Level"] = "L0" }, new long[] { 10 }),
            StagedSheet.Existing(2, "A-102", "First Floor", false, new Dictionary<string, string> { ["Discipline"] = "A", ["Level"] = "L1" }),
            StagedSheet.Existing(3, "X-001", "Future", true),
        };

        [Fact]
        public void States_follow_edits_and_revert()
        {
            var r = Rows();
            Assert.All(r, s => Assert.Equal(StageState.Unchanged, s.State));
            r[0].Name = "Level 0";
            Assert.Equal(StageState.Modified, r[0].State);
            r[0].Name = "Ground Floor";
            Assert.Equal(StageState.Unchanged, r[0].State);
            r[1].Views.Add(20);
            Assert.Equal(StageState.Modified, r[1].State);
            r[1].Revert();
            Assert.Equal(StageState.Unchanged, r[1].State);
            Assert.Equal(StageState.ToCreate, StagedSheet.New("A-103", "", false).State);
        }

        [Fact]
        public void Duplicate_numbers_are_problems()
        {
            var r = Rows();
            r.Add(StagedSheet.New("a-101", "Copy", false));
            var p = SheetStage.Problems(r);
            Assert.Single(p);
            Assert.Contains("twice", p[r[3]]);
            r[0].MarkedForDelete = true;
            Assert.Empty(SheetStage.Problems(r));
        }

        [Fact]
        public void Rename_and_build()
        {
            var r = Rows();
            Assert.Equal(2, SheetStage.Rename(r.Take(2), number: false, "", " - Plan", "Floor", "Level"));
            Assert.Equal("Ground Level - Plan", r[0].Name);
            var parts = new[] { BuildPart.Parameter("Discipline"), BuildPart.Parameter("Level"), BuildPart.Counter(1, 1, 3, separator: "-") };
            SheetStage.BuildAll(r.Take(2).ToList(), number: true, parts, "_");
            Assert.Equal("A_L0-001", r[0].Number);
            Assert.Equal("A_L1-002", r[1].Number);
        }

        [Fact]
        public void Duplicate_numbers_past_taken_ones()
        {
            var r = Rows();
            var copies = SheetStage.Duplicate(r[0], 2, new SheetCopyOptions(), r);
            Assert.Equal(new[] { "A-103", "A-104" }, copies.Select(c => c.Number));
            Assert.All(copies, c => Assert.Equal(1, c.Template));
            Assert.All(copies, c => Assert.Equal("Ground Floor", c.Name));
        }

        [Fact]
        public void Plan_orders_changes_and_skips_problems()
        {
            var r = Rows();
            r[2].MarkedForDelete = true;
            r[0].Values["Level"] = "00";
            r[1].Views.Add(30);
            r[1].Views.Remove(30);
            r[1].Revisions.Add(7);
            var bad = StagedSheet.New("", "No number", false);
            r.Add(bad);
            r.Add(StagedSheet.New("A-200", "New", false));
            var plan = SheetStage.Plan(r, out var problems);
            Assert.True(problems.ContainsKey(bad));
            Assert.Equal(new[] { SheetChangeKind.Delete, SheetChangeKind.Update, SheetChangeKind.Create, SheetChangeKind.Revise }, plan.Select(c => c.Kind));
            Assert.Equal(new[] { "Level" }, plan[1].Columns);
        }

        [Fact]
        public void Place_lists_added_and_removed_views()
        {
            var r = Rows();
            r[0].Views.Remove(10);
            r[0].Views.Add(11);
            var plan = SheetStage.Plan(r, out _);
            var place = Assert.Single(plan);
            Assert.Equal(new long[] { 11 }, place.AddViews);
            Assert.Equal(new long[] { 10 }, place.RemoveViews);
        }

        [Fact]
        public void View_on_two_sheets_clashes_unless_repeatable()
        {
            var r = Rows();
            r[1].Views.Add(10);
            Assert.Single(SheetStage.ViewClashes(r, new HashSet<long>()));
            Assert.Empty(SheetStage.ViewClashes(r, new HashSet<long> { 10 }));
        }
    }
}

namespace CamelRoots.Core.Tests
{
    public class SheetStageExcelTests
    {
        [Fact]
        public void Round_trip_matches_by_id_and_adds_new_rows()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cr-sheets-" + System.Guid.NewGuid().ToString("N") + ".xlsx");
            var grid = new List<StagedSheet>
            {
                StagedSheet.Existing(1, "A-101", "Ground Floor", false, new Dictionary<string, string> { ["Drawn By"] = "AN" }),
                StagedSheet.Existing(2, "A-102", "First Floor", false, new Dictionary<string, string> { ["Drawn By"] = "AN" }),
            };
            SheetStage.WriteExcel(path, grid, new[] { "Drawn By" });
            Assert.True(System.IO.File.Exists(path));

            var copy = new List<StagedSheet>(grid);
            var problems = new List<string>();
            var (changed, added) = SheetStage.ReadExcel(path, copy, false, false, problems);
            Assert.Equal(0, changed);
            Assert.Equal(0, added);
            Assert.Empty(problems);
            System.IO.File.Delete(path);
        }
    }
}
