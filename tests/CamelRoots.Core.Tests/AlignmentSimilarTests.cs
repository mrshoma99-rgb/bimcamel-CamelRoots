using CamelRoots.Core.Sheets;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class AlignmentSimilarTests
    {
        [Theory]
        [InlineData("Floor Plan", 100, "Floor Plan", 100, true)]
        [InlineData("Floor Plan", 100, "Ceiling Plan", 100, true)]
        [InlineData("Floor Plan", 100, "Floor Plan", 50, false)]
        [InlineData("Floor Plan", 100, "Section", 100, false)]
        [InlineData("Drafting", 10, "Drafting", 5, true)]
        [InlineData("Elevation", 0, "Elevation", 50, true)]
        public void Similar(string a, int sa, string b, int sb, bool expected) =>
            Assert.Equal(expected, Alignment.IsSimilar(a, sa, b, sb));
    }
}
