using System.Collections.Generic;
using CamelRoots.Core.Numbering;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class NumberRulesTests
    {
        private static Boxed Box(long id, double x0, double y0, double x1, double y1) =>
            new Boxed(id, new Rect2(x0, y0, x1, y1));

        [Fact]
        public void Crossing_orders_by_first_touch_along_two_segments()
        {
            var items = new[]
            {
                Box(3, 12, 4, 14, 6),   // on second segment (going up at x=13? path x=10)
                Box(1, 2, -1, 3, 1),    // on first segment
                Box(2, 9, 3, 11, 5),    // on second segment
            };
            var path = new[] { new Point2(0, 0), new Point2(10, 0), new Point2(10, 10) };
            Assert.Equal(new long[] { 1, 2 }, LineOrder.Crossing(items, path));
        }

        [Fact]
        public void Crossing_orders_three_items_and_breaks_ties_by_id()
        {
            var items = new[]
            {
                Box(9, 9, 5, 11, 6),
                Box(5, 4, -1, 6, 1),
                Box(4, 4, -1, 6, 1),
                Box(7, 9, 2, 11, 3),
            };
            var path = new[] { new Point2(0, 0), new Point2(10, 0), new Point2(10, 10) };
            Assert.Equal(new long[] { 4, 5, 7, 9 }, LineOrder.Crossing(items, path));
        }

        [Fact]
        public void Crossing_leaves_out_item_missed_by_path()
        {
            var items = new[] { Box(1, 20, 20, 30, 30), Box(2, 1, -1, 2, 1) };
            var path = new[] { new Point2(0, 0), new Point2(10, 0) };
            Assert.Equal(new long[] { 2 }, LineOrder.Crossing(items, path));
        }

        [Fact]
        public void Crossing_includes_segment_entirely_inside_box()
        {
            var items = new[] { Box(1, 0, 0, 10, 10) };
            var path = new[] { new Point2(2, 2), new Point2(4, 4) };
            Assert.Equal(new long[] { 1 }, LineOrder.Crossing(items, path));
        }

        [Fact]
        public void Vertex_orders_by_vertex_then_id_and_lists_item_once()
        {
            var items = new[]
            {
                Box(8, 0, 0, 5, 5),     // hit by vertex 0 and 1
                Box(3, 4, 4, 6, 6),     // hit by vertices 1 (and not 0)
                Box(2, 9, 9, 12, 12),   // hit by vertex 2
                Box(1, 50, 50, 60, 60), // never
            };
            var path = new[] { new Point2(1, 1), new Point2(5, 5), new Point2(10, 10) };
            Assert.Equal(new long[] { 8, 3, 2 }, LineOrder.Vertex(items, path));
        }

        [Fact]
        public void Rect_normalises_and_contains_is_inclusive()
        {
            var r = new Rect2(5, 5, 0, 0);
            Assert.Equal(0, r.MinX);
            Assert.Equal(5, r.MaxY);
            Assert.True(r.Contains(new Point2(5, 0)));
            Assert.False(r.Contains(new Point2(5.1, 0)));
        }

        private static string? Val(long id, string name)
        {
            if (name == "Level") return id < 10 ? "L01" : "L02";
            if (name == "Empty") return "";
            return null;
        }

        [Fact]
        public void Compose_parameter_custom_counter_with_padding()
        {
            var rule = new NumberRule { CounterDigits = 3 };
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = "Level" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Custom, Text = "D" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter });
            Assert.Equal(new[] { "L01-D-001", "L01-D-002" }, NumberRule.Compose(rule, new long[] { 1, 2 }, Val));
        }

        [Fact]
        public void Compose_applies_start_and_step()
        {
            var rule = new NumberRule { CounterStart = 10, CounterStep = 5, Separator = "_" };
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Custom, Text = "x" });
            Assert.Equal(new[] { "10_x", "15_x", "20_x" }, NumberRule.Compose(rule, new long[] { 1, 2, 3 }, Val));
        }

        [Fact]
        public void Compose_skips_empty_parts()
        {
            var rule = new NumberRule();
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = "Empty" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = "Missing" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Custom, Text = "A" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter });
            Assert.Equal(new[] { "A-1" }, NumberRule.Compose(rule, new long[] { 1 }, Val));
        }

        [Fact]
        public void Compose_restarts_counter_when_reset_parameter_changes()
        {
            var rule = new NumberRule();
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = "Level" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter });
            rule.ResetOn.Add("Level");
            Assert.Equal(new[] { "L01-1", "L01-2", "L02-1", "L02-2" },
                NumberRule.Compose(rule, new long[] { 1, 2, 10, 11 }, Val));
        }

        private static NumberRule Sample()
        {
            var rule = new NumberRule { Separator = " | ", CounterStart = 4, CounterStep = 2, CounterDigits = 3 };
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = "Level" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Custom, Text = "a=b:c\\d\nz" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter });
            rule.ResetOn.Add("Level");
            return rule;
        }

        [Fact]
        public void Describe_is_short_and_readable()
        {
            var rule = new NumberRule { CounterDigits = 3 };
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Parameter, Text = "Level" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Custom, Text = "D" });
            rule.Parts.Add(new RulePart { Kind = RulePartKind.Counter });
            Assert.Equal("Level - Custom(D) - Counter(001)", rule.Describe());
        }

        [Fact]
        public void Text_round_trips()
        {
            var a = Sample();
            var b = NumberRule.Parse(a.ToText());
            Assert.NotNull(b);
            Assert.Equal(a.ToText(), b!.ToText());
            Assert.Equal(" | ", b.Separator);
            Assert.Equal(4, b.CounterStart);
            Assert.Equal(2, b.CounterStep);
            Assert.Equal(3, b.CounterDigits);
            Assert.Equal(new List<string> { "Level" }, b.ResetOn);
            Assert.Equal(3, b.Parts.Count);
            Assert.Equal("a=b:c\\d\nz", b.Parts[1].Text);
            Assert.Equal(RulePartKind.Counter, b.Parts[2].Kind);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("hello world")]
        [InlineData("numberrule=2")]
        [InlineData("sep=-\npart=Custom:x")]
        [InlineData("numberrule=1\nstart=abc")]
        [InlineData("numberrule=1\npart=Bogus:x")]
        [InlineData("numberrule=1\nunknown=1")]
        public void Parse_of_garbage_returns_null(string? text)
        {
            Assert.Null(NumberRule.Parse(text));
        }
    }
}
