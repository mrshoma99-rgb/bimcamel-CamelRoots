using System.IO.Compression;
using CamelRoots.Core.Xlsx;
using Xunit;

namespace CamelRoots.Core.Tests;

public class XlsxTests
{
    [Fact]
    public void RoundTripsTextNumbersAndGaps()
    {
        using var ms = new MemoryStream();
        using (var w = new XlsxWriter(ms))
        {
            w.BeginSheet("Walls", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 3, ColumnWidths = new double[] { 12, 20 } });
            w.WriteRow(new XlsxCell[] { new("Id", CellStyle.Header), new("Name", CellStyle.Header), new("Width", CellStyle.Header) });
            w.WriteRow(new XlsxCell[] { new(101), "Basic Wall", "200 mm" });
            w.WriteRow(new XlsxCell[] { new(102), new((string?)null, CellStyle.Missing), new(0.3) });
            w.WriteRow(new XlsxCell[] { new(103), "  padded  ", "<&>\"'" });
            w.BeginSheet("Second");
            w.WriteRow(new XlsxCell[] { "only" });
        }

        ms.Position = 0;
        var sheets = XlsxReader.ReadAll(ms);
        Assert.Equal(new[] { "Walls", "Second" }, sheets.Select(s => s.Name));
        var s0 = sheets[0];
        Assert.Equal("Id", s0[0, 0]);
        Assert.Equal("101", s0[1, 0]);
        Assert.Equal("Basic Wall", s0[1, 1]);
        Assert.Equal("200 mm", s0[1, 2]);
        Assert.Null(s0[2, 1]);
        Assert.Equal("0.3", s0[2, 2]);
        Assert.Equal("  padded  ", s0[3, 1]);
        Assert.Equal("<&>\"'", s0[3, 2]);
        Assert.Equal("only", sheets[1][0, 0]);
    }

    [Fact]
    public void WritesAValidPackage()
    {
        using var ms = new MemoryStream();
        using (var w = new XlsxWriter(ms)) { w.BeginSheet("A"); w.WriteRow(new XlsxCell[] { "x" }); }
        ms.Position = 0;
        using var zip = new ZipArchive(ms);
        var names = zip.Entries.Select(e => e.FullName).ToHashSet();
        foreach (var required in new[] { "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/styles.xml", "xl/sharedStrings.xml", "xl/worksheets/sheet1.xml" })
            Assert.Contains(required, names);
    }

    [Fact]
    public void SharesRepeatedStrings()
    {
        using var ms = new MemoryStream();
        using (var w = new XlsxWriter(ms))
        {
            w.BeginSheet("A");
            for (int i = 0; i < 1000; i++) w.WriteRow(new XlsxCell[] { "Doors", "Single-Flush" });
        }
        ms.Position = 0;
        using var zip = new ZipArchive(ms);
        using var sr = new StreamReader(zip.GetEntry("xl/sharedStrings.xml")!.Open());
        var xml = sr.ReadToEnd();
        Assert.Contains("uniqueCount=\"2\"", xml);
    }

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "AA")]
    [InlineData(701, "ZZ")]
    [InlineData(702, "AAA")]
    public void ColumnNames(int index, string name)
    {
        Assert.Equal(name, XlsxWriter.ColumnName(index));
        Assert.Equal(index, XlsxReader.ColumnIndex(name + "7"));
    }

    [Fact]
    public void SheetNamesAreLegalAndUnique()
    {
        var taken = new List<string>();
        var a = XlsxWriter.SheetName("Doors/Windows: [All]?", taken); taken.Add(a);
        var b = XlsxWriter.SheetName("Doors/Windows: [All]?", taken); taken.Add(b);
        var c = XlsxWriter.SheetName(new string('x', 40), taken);
        Assert.Equal("Doors_Windows_ _All__", a);
        Assert.Equal("Doors_Windows_ _All__ (2)", b);
        Assert.Equal(31, c.Length);
    }

    [Fact]
    public void ReadsCellsWithoutReferencesAndInlineStrings()
    {
        // The shape some other tools write: inline strings, booleans, no r attributes.
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Put(zip, "xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Data\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Put(zip, "xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"x\" Target=\"/xl/worksheets/data.xml\"/></Relationships>");
            Put(zip, "xl/worksheets/data.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row><c t=\"inlineStr\"><is><t>a</t></is></c><c t=\"b\"><v>1</v></c><c><v>2.5</v></c></row><row r=\"3\"><c r=\"C3\"><v>0.29999999999999999</v></c></row></sheetData></worksheet>");
        }
        ms.Position = 0;
        var s = XlsxReader.Read(ms)!;
        Assert.Equal("a", s[0, 0]);
        Assert.Equal("TRUE", s[0, 1]);
        Assert.Equal("2.5", s[0, 2]);
        Assert.Empty(s.Rows[1]);
        Assert.Equal("0.3", s[2, 2]);
    }

    [Fact]
    public void ReadsRichTextSharedStrings()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            Put(zip, "xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheets><sheet name=\"S\" sheetId=\"1\"/></sheets></workbook>");
            Put(zip, "xl/sharedStrings.xml", "<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><si><r><t>Hel</t></r><r><t>lo</t></r></si><si><t/></si><si><t>x</t><rPh><t>ignored</t></rPh></si></sst>");
            Put(zip, "xl/worksheets/sheet1.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c><c r=\"B1\" t=\"s\"><v>1</v></c><c r=\"C1\" t=\"s\"><v>2</v></c></row></sheetData></worksheet>");
        }
        ms.Position = 0;
        var s = XlsxReader.Read(ms)!;
        Assert.Equal("Hello", s[0, 0]);
        Assert.Equal("", s[0, 1]);
        Assert.Equal("x", s[0, 2]);
    }

    private static void Put(ZipArchive zip, string name, string xml)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open());
        w.Write(xml);
    }
}
