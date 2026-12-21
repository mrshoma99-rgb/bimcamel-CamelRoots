using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class PaperSizeTests
    {
        [Theory]
        [InlineData(841, 594, "A1")]
        [InlineData(842.5, 593, "A1")]
        [InlineData(594, 841, "A1 portrait")]
        [InlineData(1189, 841, "A0")]
        [InlineData(863.6, 558.8, "ANSI D")]
        [InlineData(914.4, 609.6, "ARCH D")]
        [InlineData(800, 500, "800 × 500 mm")]
        [InlineData(0, 0, "")]
        [InlineData(double.NaN, 100, "")]
        public void Names(double w, double h, string expected) => Assert.Equal(expected, PaperSizes.Name(w, h));
    }
}
