using System.Text.RegularExpressions;
using CamelRoots.Core.Text;
using Xunit;

namespace CamelRoots.Core.Tests;

/// <summary>Every shipped catalogue parses, and keeps the {0} holes of the English text.</summary>
public class ShippedLanguageTests
{
    private static string LangFolder()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "src", "CamelRoots.UI", "Resources", "lang")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return Path.Combine(dir!, "src", "CamelRoots.UI", "Resources", "lang");
    }

    public static IEnumerable<object[]> Languages() =>
        Directory.GetFiles(LangFolder(), "*.txt")
            .Where(f => Path.GetFileName(f) != "template.txt")
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    [Theory]
    [MemberData(nameof(Languages))]
    public void CatalogueKeepsPlaceholders(string code)
    {
        var text = File.ReadAllText(Path.Combine(LangFolder(), code + ".txt"));
        var catalog = Catalog.Parse(text);
        Assert.True(catalog.Count > 100, code + " has only " + catalog.Count + " entries");
        var holes = new Regex(@"\{\d+\}");
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("#") || !line.Contains(" = ")) continue;
            var parts = line.Split(" = ", 2);
            var en = holes.Matches(parts[0]).Select(m => m.Value).OrderBy(x => x);
            var tr = holes.Matches(parts[1]).Select(m => m.Value).OrderBy(x => x);
            Assert.Equal(en, tr);
        }
    }

    [Fact]
    public void ItalianTranslatesTheCommonWords()
    {
        var it = Catalog.Parse(File.ReadAllText(Path.Combine(LangFolder(), "it.txt")));
        Assert.Equal("Esporta in Excel", it.Translate("Export to Excel"));
        Assert.Equal("Cerca {0}", it.Translate("Search {0}"));
        Assert.Equal("Data Link", it.Translate("Data Link"));
    }
}
