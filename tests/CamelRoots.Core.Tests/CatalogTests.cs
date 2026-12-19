using System.Collections.Generic;
using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class CatalogTests
    {
        [Fact]
        public void TranslatesAndFallsBackToEnglish()
        {
            var c = Catalog.Parse("# Italian\r\nExport = Esporta\r\nAll = Tutti\r\n\r\nbroken line\r\n");
            Assert.Equal(2, c.Count);
            Assert.Equal("Esporta", c["Export"]);
            Assert.Equal("Cancel", c["Cancel"]);
            Assert.Equal("", c[""]);
        }

        [Fact]
        public void EscapesRoundTrip()
        {
            var text = Catalog.Write(new[] { new KeyValuePair<string, string>("a = b\nc", "x \\ y") });
            var c = Catalog.Parse(text);
            Assert.Equal("x \\ y", c["a = b\nc"]);
        }

        [Fact]
        public void UserEntriesWin()
        {
            var shipped = Catalog.Parse("Export = Esporta\nAll = Tutti");
            var user = Catalog.Parse("Export = Esportazione");
            var c = shipped.Merge(user);
            Assert.Equal("Esportazione", c["Export"]);
            Assert.Equal("Tutti", c["All"]);
        }

        [Fact]
        public void EqualsWithoutSpacesStaysInText() =>
            Assert.Equal("Rinomina?", Catalog.Parse("Rename=x = Rinomina?")["Rename=x"]);
    }
}
