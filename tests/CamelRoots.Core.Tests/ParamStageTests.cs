using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Params;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class ParamStageTests
    {
        private static StagedParam Fire() => StagedParam.Existing("Fire Rating", "Text", "Identity Data", false, true, Guid.NewGuid(), new[] { "Doors", "Walls" });

        [Fact]
        public void StatesFollowEdits()
        {
            var p = Fire();
            Assert.Equal(StageState.Unchanged, p.State);
            p.Categories.Add("Windows");
            Assert.Equal(StageState.Modified, p.State);
            p.Categories.Remove("windows");
            Assert.Equal(StageState.Unchanged, p.State);
            p.Instance = true;
            Assert.Equal(StageState.Modified, p.State);
            p.MarkedForDelete = true;
            Assert.Equal(StageState.ToDelete, p.State);
            p.Revert();
            Assert.Equal(StageState.Unchanged, p.State);
            Assert.False(p.Instance);
            Assert.Equal(StageState.ToCreate, StagedParam.New("X", "Text", "", true).State);
        }

        [Fact]
        public void PlanRefusesBadRows()
        {
            var rows = new List<StagedParam>
            {
                Fire(),
                StagedParam.New("Fire Rating", "Text", "", true, null, new[] { "Doors" }),
                StagedParam.New("", "Text", "", true, null, new[] { "Doors" }),
                StagedParam.New("Bad:Name", "Text", "", true, null, new[] { "Doors" }),
                StagedParam.New("No Cats", "Text", "", true),
                StagedParam.New("Good", "Length", "Dimensions", true, null, new[] { "Doors" }),
                StagedParam.New("good", "Length", "Dimensions", true, null, new[] { "Doors" }),
            };
            var old = StagedParam.Existing("Old", "Text", "", true, false, null, new[] { "Rooms" });
            old.MarkedForDelete = true;
            rows.Add(old);
            var moved = Fire();
            moved.Categories.Clear();
            rows.Add(moved);
            var (changes, problems) = ParamStage.Plan(rows);
            Assert.Equal(new[] { ParamChangeKind.Create, ParamChangeKind.Delete }, changes.Select(c => c.Kind));
            Assert.Equal("Good", changes[0].Param.Name);
            Assert.Equal(6, problems.Count);
        }

        [Fact]
        public void DeletingANewRowDropsIt()
        {
            var p = StagedParam.New("Temp", "Text", "", true, null, new[] { "Doors" });
            p.MarkedForDelete = true;
            Assert.Empty(ParamStage.Plan(new[] { p }).Changes);
        }

        [Fact]
        public void ModifyOnlyRenamesNewRows()
        {
            var rows = new[] { Fire(), StagedParam.New("Door Width", "Length", "", false) };
            Assert.Equal(1, ParamStage.Modify(rows, "BC_", "_T", "Door", "Dr"));
            Assert.Equal("BC_Dr Width_T", rows[1].Name);
            Assert.Equal("Fire Rating", rows[0].Name);
        }

        [Fact]
        public void DuplicateTakesAFreeName()
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Fire Rating", "Fire Rating - Copy" };
            var d = Fire().Duplicate(taken);
            Assert.Equal("Fire Rating - Copy (2)", d.Name);
            Assert.Equal(StageState.ToCreate, d.State);
            Assert.Contains("Walls", d.Categories);
            Assert.Null(d.Guid);
        }

        [Fact]
        public void ExcelRoundTrip()
        {
            var path = Path.Combine(Path.GetTempPath(), "camelroots-params-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                var a = Fire();
                ParamStage.WriteExcel(path, new[] { a, StagedParam.New("Cost Code", "Integer", "Data", true, null, new[] { "Furniture" }) });
                var problems = new List<string>();
                var back = ParamStage.ReadExcel(path, problems);
                Assert.Empty(problems);
                Assert.Equal(2, back.Count);
                Assert.Equal(a.Guid, back[0].Guid);
                Assert.False(back[0].Instance);
                Assert.Equal(new[] { "Doors", "Walls" }, back[0].Categories.OrderBy(c => c));
                Assert.Equal("Integer", back[1].DataType);
                Assert.True(back[1].Instance);
            }
            finally { File.Delete(path); }
        }
    }
}
