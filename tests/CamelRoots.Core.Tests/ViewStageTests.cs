using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Views;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class ViewStageTests
    {
        private static List<StagedView> Rows() => new List<StagedView>
        {
            StagedView.Existing(1, "Level 0", "Floor Plan", false),
            StagedView.Existing(2, "Level 0", "Ceiling Plan", false),
            StagedView.Existing(3, "Level 1", "Floor Plan", false, new Dictionary<string, string> { ["Title on Sheet"] = "" }),
            StagedView.Existing(9, "Arch Plan", "Floor Plan", true),
        };

        [Fact]
        public void Same_name_is_fine_across_kinds_but_not_within_one()
        {
            var r = Rows();
            Assert.Empty(ViewStage.Problems(r));
            r[2].Name = "level 0";
            var p = ViewStage.Problems(r);
            Assert.Single(p);
            Assert.Contains("Floor Plan", p[r[2]]);
        }

        [Fact]
        public void Duplicates_are_named_past_taken_names()
        {
            var r = Rows();
            r.Add(StagedView.Existing(4, "Level 0 Copy 1", "Floor Plan", false));
            var copies = ViewStage.Duplicate(r[0], ViewDuplicate.WithDetailing, 2, r);
            Assert.Equal(new[] { "Level 0 Copy 2", "Level 0 Copy 3" }, copies.Select(c => c.Name));
            Assert.All(copies, c => { Assert.Equal(1, c.Source); Assert.Equal(StageState.ToCreate, c.State); });
            Assert.Equal("Level 0 - Dependent 1", ViewStage.Duplicate(r[0], ViewDuplicate.AsDependent, 1, r)[0].Name);
        }

        [Fact]
        public void Plan_orders_and_skips()
        {
            var r = Rows();
            r[1].MarkedForDelete = true;
            r[2].Values["Title on Sheet"] = "GA";
            r.AddRange(ViewStage.Duplicate(r[0], ViewDuplicate.Duplicate, 1, r));
            r.Add(StagedView.Copy(r[0], "", ViewDuplicate.Duplicate));
            var plan = ViewStage.Plan(r, out var problems);
            Assert.Single(problems);
            Assert.Equal(new[] { ViewChangeKind.Delete, ViewChangeKind.Update, ViewChangeKind.Duplicate }, plan.Select(c => c.Kind));
            Assert.Equal(new[] { "Title on Sheet" }, plan[1].Columns);
        }

        [Fact]
        public void Batch_rename_and_build()
        {
            var r = Rows();
            Assert.Equal(2, BatchNames.Rename(r.Take(2).Select(v => v.Values), StagedView.NameKey, "A-", "", "Level", "L"));
            Assert.Equal("A-L 0", r[0].Name);
            var parts = new[] { Sheets.BuildPart.Custom("FP"), Sheets.BuildPart.Counter(1, 1, 2) };
            BatchNames.BuildAll(r.Take(2).Select(v => v.Values).ToList(), StagedView.NameKey, parts, "_");
            Assert.Equal(new[] { "FP_01", "FP_02" }, r.Take(2).Select(v => v.Name));
        }

        [Fact]
        public void View_range_order()
        {
            var levels = new Dictionary<long, double> { [10] = 0, [11] = 3500 };
            Assert.Null(ViewRangeRules.Check(new RangePlane(11, 0), new RangePlane(10, 1200), new RangePlane(10, 0), new RangePlane(10, 0), levels));
            Assert.Null(ViewRangeRules.Check(new RangePlane(ViewRangeRules.Unlimited, 0), new RangePlane(10, 1200), new RangePlane(10, 0), new RangePlane(ViewRangeRules.Unlimited, 0), levels));
            Assert.Contains("cut plane is above", ViewRangeRules.Check(new RangePlane(10, 1000), new RangePlane(10, 1200), new RangePlane(10, 0), new RangePlane(10, 0), levels));
            Assert.Contains("depth", ViewRangeRules.Check(new RangePlane(11, 0), new RangePlane(10, 1200), new RangePlane(10, 0), new RangePlane(10, 100), levels));
        }
    }
}

namespace CamelRoots.Core.Tests
{
    public class RoomViewStatusTests
    {
        [Fact]
        public void Existing_counts_views_by_their_names()
        {
            var room = new Views.RoomRef(1, "101", "Office", "Level 1");
            var taken = new Dictionary<string, HashSet<string>>
            {
                ["Elevation"] = new HashSet<string> { "101 Office - Elevation A", "101 Office - Elevation B" },
                ["Floor Plan"] = new HashSet<string> { "101 Office - Plan" },
            };
            Assert.Equal(2, Views.RoomViews.Existing(room, "{number} {name}", Views.RoomViewKinds.Elevations, taken, 1));
            Assert.Equal(1, Views.RoomViews.Existing(room, "{number} {name}", Views.RoomViewKinds.Callout, taken, 1));
            Assert.Equal(0, Views.RoomViews.Existing(room, "{number} {name}", Views.RoomViewKinds.ThreeD, taken, 1));
        }
    }
}
