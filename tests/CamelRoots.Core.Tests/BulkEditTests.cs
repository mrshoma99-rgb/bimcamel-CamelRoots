using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Data;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class BulkEditTests
    {
        private static ParamTable Doors()
        {
            var t = new ParamTable("Doors");
            t.Columns.Add(TableWorkbook.IdColumn());
            t.Columns.Add(new ParamColumn("i:mark", "Mark", ColumnKind.Instance));
            t.Columns.Add(new ParamColumn("t:fire", "Fire Rating", ColumnKind.Type));
            t.Columns.Add(new ParamColumn("i:h", "Head Height", ColumnKind.Instance, ValueKind.Number));
            t.Rows.Add(new ParamRow(1, 10, new[] { "1", "D1", "", "2100" }));
            t.Rows.Add(new ParamRow(2, 10, new[] { "2", "D2", "", "2100" }));
            t.Rows.Add(new ParamRow(3, 11, new[] { "3", "D3", "FD30", null }));
            return t;
        }

        [Fact]
        public void Prefix_on_instance_values_changes_every_row()
        {
            var set = BulkEdit.Changes(Doors(), "i:mark", null, new ValueEdit { Op = EditOp.Affix, Prefix = "L1-" });
            Assert.Equal(new[] { "L1-D1", "L1-D2", "L1-D3" }, set.Changes.Select(c => c.NewValue).ToArray());
        }

        [Fact]
        public void Type_values_are_written_once_per_type()
        {
            var set = BulkEdit.Changes(Doors(), "t:fire", null, new ValueEdit { Op = EditOp.Set, Text = "FD60" });
            Assert.Equal(2, set.Changes.Count);
            Assert.All(set.Changes, c => Assert.True(c.IsType));
        }

        [Fact]
        public void Missing_parameter_is_noted_and_skipped()
        {
            var set = BulkEdit.Changes(Doors(), "i:h", null, new ValueEdit { Op = EditOp.Add, Number = 100 });
            Assert.Equal(2, set.Changes.Count);
            Assert.Equal("2200", set.Changes[0].NewValue);
            Assert.Contains(set.Notes, n => n.Row == 3);
        }

        [Fact]
        public void Only_limits_the_rows()
        {
            var set = BulkEdit.Changes(Doors(), "i:mark", null, new ValueEdit { Op = EditOp.Clear }, new HashSet<long> { 2 });
            Assert.Single(set.Changes);
            Assert.Equal(2, set.Changes[0].TargetId);
        }

        [Fact]
        public void Copy_from_another_column()
        {
            var set = BulkEdit.Changes(Doors(), "i:mark", "t:fire", new ValueEdit { Op = EditOp.CopyFrom, Prefix = "R-" });
            Assert.Contains(set.Changes, c => c.TargetId == 3 && c.NewValue == "R-FD30");
        }
    }
}

namespace CamelRoots.Core.Tests
{
    public class ScheduleWorkbookTests
    {
        [Theory]
        [InlineData("12", true)]
        [InlineData("-3.5", true)]
        [InlineData("0.25", true)]
        [InlineData("0", true)]
        [InlineData("007", false)]
        [InlineData("1e3", false)]
        [InlineData("12 mm", false)]
        [InlineData("1,200", false)]
        [InlineData("", false)]
        [InlineData("-", false)]
        public void Plain_numbers_only(string text, bool expected) =>
            Xunit.Assert.Equal(expected, CamelRoots.Core.Data.ScheduleWorkbook.IsPlainNumber(text, out _));

        [Fact]
        public void Writes_a_readable_workbook()
        {
            var ms = new System.IO.MemoryStream();
            CamelRoots.Core.Data.ScheduleWorkbook.Write(ms, new[]
            {
                new System.Collections.Generic.KeyValuePair<string, System.Collections.Generic.List<string?[]>>("Door Schedule", new System.Collections.Generic.List<string?[]> { new string?[] { "Mark", "Width" }, new string?[] { "D1", "900" } }),
            });
            ms.Position = 0;
            var sheet = CamelRoots.Core.Xlsx.XlsxReader.Read(new System.IO.MemoryStream(ms.ToArray()), "Door Schedule");
            Xunit.Assert.NotNull(sheet);
            Xunit.Assert.Equal("D1", sheet![1, 0]);
            Xunit.Assert.Equal("900", sheet[1, 1]);
        }
    }
}

namespace CamelRoots.Core.Tests
{
    public class ExportSetupTests
    {
        [Fact]
        public void Round_trips_and_replaces_by_name()
        {
            var a = new CamelRoots.Core.Text.ExportSetup { Name = "Issue set", Formats = 3, Folder = @"C:\Out", Pattern = "{number} - {name} [{Current Revision}]", CombinePdf = true, CombinedName = "Set", DwgSetup = "AIA", ImagePixels = 5000 };
            var text = CamelRoots.Core.Text.ExportSetups.Write(new[] { a, new CamelRoots.Core.Text.ExportSetup { Name = "issue SET", Formats = 1 } });
            var back = CamelRoots.Core.Text.ExportSetups.Parse(text);
            Assert.Single(back);
            Assert.Equal(1, back[0].Formats);
            var one = CamelRoots.Core.Text.ExportSetups.Parse(CamelRoots.Core.Text.ExportSetups.Write(new[] { a }))[0];
            Assert.Equal(@"C:\Out", one.Folder);
            Assert.Equal("{number} - {name} [{Current Revision}]", one.Pattern);
            Assert.True(one.CombinePdf);
            Assert.Equal(5000, one.ImagePixels);
        }
    }
}

namespace CamelRoots.Core.Tests
{
    public class BulkFormulaTests
    {
        private static CamelRoots.Core.Data.ParamTable Rooms()
        {
            var t = new CamelRoots.Core.Data.ParamTable("Rooms");
            t.Columns.Add(CamelRoots.Core.Data.TableWorkbook.IdColumn());
            t.Columns.Add(new CamelRoots.Core.Data.ParamColumn("i:num", "Number", CamelRoots.Core.Data.ColumnKind.Instance));
            t.Columns.Add(new CamelRoots.Core.Data.ParamColumn("i:name", "Name", CamelRoots.Core.Data.ColumnKind.Instance));
            t.Columns.Add(new CamelRoots.Core.Data.ParamColumn("i:lvl", "Level", CamelRoots.Core.Data.ColumnKind.ReadOnly));
            t.Rows.Add(new CamelRoots.Core.Data.ParamRow(1, -1, new[] { "1", "101", "Office", "Level 1" }));
            t.Rows.Add(new CamelRoots.Core.Data.ParamRow(2, -1, new[] { "2", "102", "WC", "Level 1" }));
            return t;
        }

        [Fact]
        public void Builds_values_from_other_columns()
        {
            var e = new CamelRoots.Core.Data.ValueEdit { Op = CamelRoots.Core.Data.EditOp.Formula, Text = "{level} - {Number} {value} #{nn}" };
            var set = CamelRoots.Core.Data.BulkEdit.Changes(Rooms(), "i:name", null, e);
            Assert.Equal("Level 1 - 101 Office #01", set.Changes[0].NewValue);
            Assert.Equal("Level 1 - 102 WC #02", set.Changes[1].NewValue);
        }

        [Fact]
        public void Unknown_tokens_are_reported()
        {
            var e = new CamelRoots.Core.Data.ValueEdit { Op = CamelRoots.Core.Data.EditOp.Formula, Text = "{Zone}-{Number}" };
            var set = CamelRoots.Core.Data.BulkEdit.Changes(Rooms(), "i:name", null, e);
            Assert.Contains(set.Notes, n => n.Column == "Zone");
            Assert.Equal(new[] { "Zone" }, CamelRoots.Core.Data.BulkEdit.Tokens("{Zone}-{Number}-{value}-{n}").GetRange(0, 1).ToArray());
            Assert.Equal(2, CamelRoots.Core.Data.BulkEdit.Tokens("{Zone}-{Number}-{value}-{n}").Count);
        }
    }
}
