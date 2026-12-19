using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class LengthTextTests
    {
        [Theory]
        [InlineData("300", "mm", 300)]
        [InlineData("300 mm", "ft", 300)]
        [InlineData("0.3m", "mm", 300)]
        [InlineData("30 cm", "mm", 300)]
        [InlineData("1'", "mm", 304.8)]
        [InlineData("1' 6\"", "mm", 457.2)]
        [InlineData("18 in", "mm", 457.2)]
        [InlineData("2", "ft", 609.6)]
        [InlineData("2,5", "m", 2500)]
        public void Parses(string text, string unit, double mm) =>
            Assert.Equal(mm, LengthText.ToMm(text, unit)!.Value, 6);

        [Theory]
        [InlineData("")]
        [InlineData("abc")]
        [InlineData("10 parsecs")]
        public void Rejects(string text) => Assert.Null(LengthText.ToMm(text, "mm"));

        [Fact]
        public void Shows() => Assert.Equal("1 ft", LengthText.Show(304.8, "ft"));
    }
}
