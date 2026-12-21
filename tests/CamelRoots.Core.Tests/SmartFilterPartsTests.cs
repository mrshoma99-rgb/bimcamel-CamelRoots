using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Filtering;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class SmartFilterPartsTests
    {
        [Fact]
        public void Groups_elements_by_type_and_sorts_naturally()
        {
            var g = TypeGroups.Group(new[]
            {
                new ElementKey(1, "Doors", "Single", "Type 10"),
                new ElementKey(2, "Doors", "Single", "Type 9"),
                new ElementKey(3, "Doors", "Single", "Type 9"),
                new ElementKey(4, "Doors", "Single", "Type 9", link: "Site.rvt"),
                new ElementKey(5, "Walls", "Basic Wall", "Generic"),
            });
            Assert.Equal(4, g.Count);
            Assert.Equal("Type 9", g[0].Type);
            Assert.Equal(new long[] { 2, 3 }, g[0].Ids);
            Assert.Equal("Site.rvt", g[1].Link);
            Assert.Equal("Type 10", g[2].Type);
        }

        [Fact]
        public void Negated_begins_and_ends()
        {
            var src = new DictionarySource(new Dictionary<string, string?> { ["Mark"] = "D-101" });
            Assert.False(new Condition("Mark", Op.NotBeginsWith, "d-").Evaluate(src));
            Assert.True(new Condition("Mark", Op.NotEndsWith, "102").Evaluate(src));
            Assert.True(new Condition("Absent", Op.NotBeginsWith, "x").Evaluate(src));
            Assert.Contains(Op.NotEndsWith, FilterOps.For(false));
            Assert.DoesNotContain(Op.Contains, FilterOps.For(true));
        }

        private static readonly List<LevelRef> Refs = new List<LevelRef>
        {
            new LevelRef { Kind = LevelRefKind.Level, Name = "Level 0", Id = 10, ElevationMm = 0 },
            new LevelRef { Kind = LevelRefKind.Level, Name = "Level 1", Id = 11, ElevationMm = 3500 },
            new LevelRef { Kind = LevelRefKind.ReferencePlane, Name = "", Id = 20, ElevationMm = 2000 },
        };

        [Fact]
        public void Between_two_levels_with_and()
        {
            var rules = new List<LevelRule>
            {
                new LevelRule { Kind = LevelRefKind.Level, Above = true, Name = "level 0" },
                new LevelRule { Kind = LevelRefKind.Level, Above = false, Name = "Level 1" },
            };
            Assert.True(LevelRules.Matches(0, 2100, rules, true, Refs));
            Assert.True(LevelRules.Matches(-0.5, 3500.5, rules, true, Refs));
            Assert.False(LevelRules.Matches(0, 4000, rules, true, Refs));
            Assert.True(LevelRules.Matches(0, 4000, rules, false, Refs));
        }

        [Fact]
        public void Unnamed_plane_by_id_and_unknown_names()
        {
            var rules = new List<LevelRule> { new LevelRule { Kind = LevelRefKind.ReferencePlane, Above = false, Id = 20 } };
            Assert.True(LevelRules.Matches(0, 1900, rules, true, Refs));
            Assert.False(LevelRules.Matches(0, 2100, rules, true, Refs));
            var bad = new List<LevelRule> { new LevelRule { Name = "Roof" } };
            Assert.False(LevelRules.Matches(0, 1, bad, true, Refs));
            Assert.Equal(new[] { "Roof" }, LevelRules.Unknown(bad, Refs));
        }

        [Fact]
        public void Contain_values_for_multiple_rooms()
        {
            var by = ContainValues.ByElement(new[]
            {
                new KeyValuePair<string, IReadOnlyCollection<long>>("101 Office", new long[] { 1, 2 }),
                new KeyValuePair<string, IReadOnlyCollection<long>>("102 Meeting", new long[] { 2 }),
            });
            Assert.Equal("101 Office", ContainValues.Resolve(by, MultipleContainers.First)[2]);
            Assert.Equal("101 Office; 102 Meeting", ContainValues.Resolve(by, MultipleContainers.JoinAll)[2]);
            var skip = ContainValues.Resolve(by, MultipleContainers.Skip);
            Assert.False(skip.ContainsKey(2));
            Assert.Equal("101 Office", skip[1]);
        }

        [Fact]
        public void Gradient_places_numbers_by_value()
        {
            var ramp = ColorRamp.Defaults[0];
            var c = ramp.Spread(new[] { "0", "50", "100" });
            Assert.Equal(ramp.From.Hex, c[0].Hex);
            Assert.Equal(ramp.To.Hex, c[2].Hex);
            Assert.Equal(ramp.At(0.5).Hex, c[1].Hex);
            var t = ramp.Spread(new[] { "A", "B", "C", "D", "E" });
            Assert.Equal(ramp.To.Hex, t[4].Hex);
            Assert.Equal(ColorRamp.Random(5, 3).Select(x => x.Hex), ColorRamp.Random(5, 3).Select(x => x.Hex));
            Assert.Equal(5, ColorRamp.Random(5, 3).Select(x => x.Hex).Distinct().Count());
        }
    }
}

namespace CamelRoots.Core.Tests
{
    using CamelRoots.Core.Numbering;

    public class Polygon2Tests
    {
        [Fact]
        public void Square_with_a_hole()
        {
            var outer = new[] { new Point2(0, 0), new Point2(10, 0), new Point2(10, 10), new Point2(0, 10) };
            var hole = new[] { new Point2(4, 4), new Point2(6, 4), new Point2(6, 6), new Point2(4, 6) };
            var loops = new IReadOnlyList<Point2>[] { outer, hole };
            Assert.True(Polygon2.Contains(loops, new Point2(2, 2)));
            Assert.False(Polygon2.Contains(loops, new Point2(5, 5)));
            Assert.False(Polygon2.Contains(loops, new Point2(12, 5)));
        }
    }
}
