using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class PatternPartsTests
    {
        [Theory]
        [InlineData("{level} - {type}")]
        [InlineData("Plan {n}")]
        [InlineData("{number}{name}")]
        [InlineData("plain")]
        [InlineData("{ broken")]
        [InlineData("a {} b")]
        [InlineData("{a{b}c}")]
        [InlineData("")]
        public void RoundTrips(string pattern) => Assert.Equal(pattern, PatternParts.Join(PatternParts.Split(pattern)));

        [Fact]
        public void SplitsTokensAndText()
        {
            var p = PatternParts.Split("{level} - {type}");
            Assert.Equal(new[] { PatternPart.Token("level"), PatternPart.Literal(" - "), PatternPart.Token("type") }, p);
        }

        [Fact]
        public void BracesWithoutNameStayText()
        {
            var p = PatternParts.Split("a {} b");
            Assert.Single(p);
            Assert.False(p[0].IsToken);
        }

        [Theory]
        [InlineData(0, 3, "bca")]
        [InlineData(2, 0, "cab")]
        [InlineData(0, 1, "abc")]
        [InlineData(1, 0, "bac")]
        [InlineData(0, 99, "bca")]
        [InlineData(5, 0, "abc")]
        public void Moves(int from, int to, string expected)
        {
            var l = new List<char> { 'a', 'b', 'c' };
            PatternParts.Move(l, from, to);
            Assert.Equal(expected, new string(l.ToArray()));
        }

        [Fact]
        public void SeparatorOnlyAfterToken()
        {
            Assert.Equal("", PatternParts.SeparatorBefore(new List<PatternPart>()));
            Assert.Equal(" - ", PatternParts.SeparatorBefore(PatternParts.Split("{a}")));
            Assert.Equal("", PatternParts.SeparatorBefore(PatternParts.Split("{a}_")));
        }

        [Fact]
        public void JoinDropsEmptyText() =>
            Assert.Equal("{a}{b}", PatternParts.Join(new[] { PatternPart.Token("a"), PatternPart.Literal(""), PatternPart.Token("b") }));
    }
}
