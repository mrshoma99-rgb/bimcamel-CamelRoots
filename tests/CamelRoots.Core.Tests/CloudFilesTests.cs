using System.Linq;
using CamelRoots.Core.Points;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class CloudFilesTests
    {
        [Fact]
        public void PlansEachFile()
        {
            var plans = CloudFiles.Plan(
                new[] { @"C:\scans\Site.rcp", @"C:\scans\site.RCP", @"C:\scans\Roof.rcs", @"C:\scans\notes.txt", "", @"D:\old\Level1.rcp" },
                new[] { "Level1.rcp" });
            Assert.Equal(5, plans.Count);
            Assert.True(plans[0].WillLink);
            Assert.Equal("Picked twice", plans[1].Problem);
            Assert.True(plans[2].WillLink);
            Assert.StartsWith("Not a ReCap", plans[3].Problem);
            Assert.Equal("Already linked in this project", plans[4].Problem);
            Assert.Equal("Roof.rcs", plans[2].Name);
        }

        [Fact]
        public void StripsQuotesFromPastedPaths() =>
            Assert.Equal(@"C:\a b\x.rcp", CloudFiles.Plan(new[] { "\"C:\\a b\\x.rcp\"" }, Enumerable.Empty<string>())[0].Path);
    }
}
