using System.IO.Compression;
using System.Text;
using CamelRoots.Core.Tables;
using CamelRoots.Core.Xlsx;
using Xunit;

namespace CamelRoots.Core.Tests;

public class StyledTableTests
{
    // ------------------------------------------------------------------ CellRange

    [Theory]
    [InlineData("A1:D20", 0, 0, 19, 3, null)]
    [InlineData("$A$1:$D$20", 0, 0, 19, 3, null)]
    [InlineData("B3", 2, 1, 2, 1, null)]
    [InlineData("d4:b2", 1, 1, 3, 3, null)]
    [InlineData("'My Sheet'!$A$1:$C$4", 0, 0, 3, 2, "My Sheet")]
    [InlineData("'Bob''s'!B2", 1, 1, 1, 1, "Bob's")]
    [InlineData("Sheet1!A1:B2", 0, 0, 1, 1, "Sheet1")]
    [InlineData("Sheet1!A:C", 0, 0, 1048575, 2, "Sheet1")]
    [InlineData("2:5", 1, 0, 4, 16383, null)]
    [InlineData("'S 1'!$3:$4", 2, 0, 3, 16383, "S 1")]
    [InlineData("XFD1048576", 1048575, 16383, 1048575, 16383, null)]
    public void CellRangeParses(string text, int top, int left, int bottom, int right, string? sheet)
    {
        Assert.True(CellRange.TryParse(text, out var r, out var s));
        Assert.Equal((top, left, bottom, right), (r.Top, r.Left, r.Bottom, r.Right));
        Assert.Equal(sheet, s);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("1")]
    [InlineData("A:5")]
    [InlineData("A1:B2:C3")]
    [InlineData("A0")]
    [InlineData("XFE1")]
    [InlineData("'Unclosed!A1")]
    [InlineData("'Sheet'A1")]
    [InlineData("hello world")]
    [InlineData("!A1")]
    public void CellRangeRejects(string? text)
    {
        Assert.False(CellRange.TryParse(text, out _, out var s));
        Assert.Null(s);
    }

    [Fact]
    public void CellRangeBasics()
    {
        var r = new CellRange(1, 2, 4, 6);
        Assert.Equal(4, r.Rows);
        Assert.Equal(5, r.Columns);
        Assert.True(r.Contains(1, 2));
        Assert.True(r.Contains(4, 6));
        Assert.False(r.Contains(0, 2));
        Assert.False(r.Contains(4, 7));
        Assert.Equal("C2:G5", r.ToString());
        Assert.Equal("B3", new CellRange(2, 1, 2, 1).ToString());
        Assert.Equal("AA1:AB2", new CellRange(0, 26, 1, 27).ToString());
        Assert.True(CellRange.TryParse(r.ToString(), out var back, out _));
        Assert.Equal(r.ToString(), back.ToString());
    }

    [Fact]
    public void PageListParses()
    {
        Assert.True(PageList.TryParse("1, 3, 5-7", 10, out var p));
        Assert.Equal(new[] { 1, 3, 5, 6, 7 }, p);
        Assert.True(PageList.TryParse("7,1,1,2-3", 10, out p));
        Assert.Equal(new[] { 1, 2, 3, 7 }, p);
        Assert.True(PageList.TryParse(null, 3, out p));
        Assert.Equal(new[] { 1, 2, 3 }, p);
        Assert.True(PageList.TryParse("  ", 2, out p));
        Assert.Equal(new[] { 1, 2 }, p);
        Assert.True(PageList.TryParse(" 2 - 3 ", 3, out p));
        Assert.Equal(new[] { 2, 3 }, p);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("a")]
    [InlineData("1,,2")]
    [InlineData("3-1")]
    [InlineData("2-9")]
    [InlineData("1-")]
    [InlineData("-2")]
    public void PageListRejects(string text)
    {
        Assert.False(PageList.TryParse(text, 3, out var p));
        Assert.Empty(p);
    }

    // ------------------------------------------------------------------ styled reader

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private static void Add(ZipArchive zip, string name, string xml)
    {
        var e = zip.CreateEntry(name);
        using var w = new StreamWriter(e.Open(), new UTF8Encoding(false));
        w.Write(xml);
    }

    private static MemoryStream Workbook(string? theme = null, string? sheet1Extra = null)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "xl/workbook.xml",
                $@"<workbook xmlns=""{Main}"" xmlns:r=""http://schemas.openxmlformats.org/officeDocument/2006/relationships"">
<sheets><sheet name=""Data"" sheetId=""1"" r:id=""rId1""/><sheet name=""Other Sheet"" sheetId=""2"" r:id=""rId2""/></sheets>
<definedNames>
<definedName name=""_xlnm.Print_Area"" localSheetId=""0"">Data!$A$1:$C$2,Data!$E$1:$F$2</definedName>
<definedName name=""_xlnm._FilterDatabase"" localSheetId=""0"" hidden=""1"">Data!$A$1:$B$4</definedName>
<definedName name=""Totals"">'Other Sheet'!$B$2:$B$5</definedName>
<definedName name=""Multi"">Data!$A$1,Data!$B$2</definedName>
<definedName name=""Const"">42</definedName>
<definedName name=""Local"" localSheetId=""1"">'Other Sheet'!$A$1</definedName>
</definedNames></workbook>");
            Add(zip, "xl/_rels/workbook.xml.rels",
                @"<Relationships xmlns=""http://schemas.openxmlformats.org/package/2006/relationships"">
<Relationship Id=""rId1"" Target=""worksheets/sheet1.xml""/><Relationship Id=""rId2"" Target=""/xl/worksheets/sheet2.xml""/></Relationships>");
            Add(zip, "xl/styles.xml",
                $@"<styleSheet xmlns=""{Main}"">
<numFmts count=""1""><numFmt numFmtId=""164"" formatCode=""0.0""/></numFmts>
<fonts count=""2"">
<font><sz val=""11""/><name val=""Calibri""/></font>
<font><b/><i/><u/><strike/><sz val=""14""/><color rgb=""FFFF0000""/><name val=""Arial""/></font>
</fonts>
<fills count=""8"">
<fill><patternFill patternType=""none""/></fill>
<fill><patternFill patternType=""gray125""/></fill>
<fill><patternFill patternType=""solid""><fgColor rgb=""FFFFFF00""/><bgColor indexed=""64""/></patternFill></fill>
<fill><patternFill patternType=""solid""><fgColor indexed=""10""/></patternFill></fill>
<fill><patternFill patternType=""solid""><fgColor theme=""4"" tint=""0.39997558519241921""/></patternFill></fill>
<fill><patternFill patternType=""solid""><fgColor rgb=""FFD9D9D9""/></patternFill></fill>
<fill><patternFill patternType=""solid""><fgColor theme=""1""/></patternFill></fill>
<fill><patternFill patternType=""solid""><fgColor theme=""4""/></patternFill></fill>
</fills>
<borders count=""4"">
<border><left/><right/><top/><bottom/><diagonal/></border>
<border><left style=""thin""><color auto=""1""/></left><right style=""thin""><color auto=""1""/></right><top style=""thin""><color auto=""1""/></top><bottom style=""thin""><color auto=""1""/></bottom><diagonal/></border>
<border><left style=""mediumDashed""><color rgb=""FFC00000""/></left><right/><top/><bottom/><diagonal/></border>
<border><left/><right/><top/><bottom style=""thick""><color indexed=""64""/></bottom><diagonal/></border>
</borders>
<cellXfs count=""11"">
<xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/>
<xf fontId=""1"" fillId=""0"" borderId=""0""/>
<xf fontId=""0"" fillId=""2"" borderId=""0""/>
<xf fontId=""0"" fillId=""3"" borderId=""0""/>
<xf fontId=""0"" fillId=""4"" borderId=""0""/>
<xf fontId=""0"" fillId=""0"" borderId=""1""/>
<xf fontId=""0"" fillId=""0"" borderId=""2""><alignment horizontal=""center"" vertical=""top"" wrapText=""1""/></xf>
<xf fontId=""0"" fillId=""5"" borderId=""0""/>
<xf fontId=""0"" fillId=""0"" borderId=""3""><alignment horizontal=""centerContinuous""/></xf>
<xf fontId=""0"" fillId=""6"" borderId=""0""/>
<xf fontId=""0"" fillId=""7"" borderId=""0""/>
</cellXfs>
<dxfs count=""1""><dxf><font><b/></font><fill><patternFill><bgColor rgb=""FF00FF00""/></patternFill></fill></dxf></dxfs>
</styleSheet>");
            if (theme != null) Add(zip, "xl/theme/theme1.xml", theme);
            Add(zip, "xl/worksheets/sheet1.xml",
                $@"<worksheet xmlns=""{Main}"">
<sheetFormatPr defaultRowHeight=""18""/>
<cols><col min=""1"" max=""1"" width=""10"" customWidth=""1""/><col min=""2"" max=""3"" width=""20"" customWidth=""1""/><col min=""4"" max=""4"" width=""12"" hidden=""1""/></cols>
<sheetData>
<row r=""1"" ht=""30"" customHeight=""1""><c r=""A1"" s=""1"" t=""inlineStr""><is><t>Title</t></is></c><c r=""B1"" s=""2""/><c r=""C1"" s=""3""/><c r=""D1"" s=""4""/><c r=""E1"" s=""9""/><c r=""F1"" s=""10""/></row>
<row r=""2""><c r=""A2"" s=""5""><v>12.5</v></c><c r=""B2"" s=""6"" t=""inlineStr""><is><t>wrapped</t></is></c><c r=""C2"" s=""7""/><c r=""D2"" s=""8""/></row>
<row r=""3"" hidden=""1""><c r=""A3"" t=""inlineStr""><is><t>secret</t></is></c></row>
<row r=""4""><c r=""A4""/><c r=""B4"" s=""0""><v>1</v></c></row>
</sheetData>
<mergeCells count=""1""><mergeCell ref=""A1:B1""/></mergeCells>{sheet1Extra}
</worksheet>");
            Add(zip, "xl/worksheets/sheet2.xml",
                $@"<worksheet xmlns=""{Main}""><sheetFormatPr baseColWidth=""8"" defaultRowHeight=""15""/><sheetData/></worksheet>");
        }
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public void ReadsSheetsAndTextAndFonts()
    {
        var wb = XlsxStyledReader.Read(Workbook());
        Assert.Equal(new[] { "Data", "Other Sheet" }, wb.Sheets.Select(s => s.Name));
        Assert.NotNull(wb.Sheet("DATA"));
        Assert.Null(wb.Sheet("nope"));

        var d = wb.Sheet("Data")!;
        var a1 = d.Cell(0, 0)!;
        Assert.Equal("Title", a1.Text);
        Assert.True(a1.Bold);
        Assert.True(a1.Italic);
        Assert.True(a1.Underline);
        Assert.True(a1.Strike);
        Assert.Equal("Arial", a1.FontName);
        Assert.Equal(14, a1.FontSize);
        Assert.Equal("FF0000", a1.FontColor);
        Assert.False(a1.IsNumber);

        var a2 = d.Cell(1, 0)!;
        Assert.Equal("12.5", a2.Text);
        Assert.True(a2.IsNumber);
        Assert.False(a2.Bold);
        Assert.Equal("Calibri", a2.FontName);
        Assert.Equal(11, a2.FontSize);
        Assert.Null(a2.FontColor);

        Assert.Null(d.Cell(3, 0)); // plain empty cell: not stored
        Assert.Equal("1", d.Cell(3, 1)!.Text);
    }

    [Fact]
    public void ReadsFillsInAllColourForms()
    {
        var d = XlsxStyledReader.Read(Workbook()).Sheet("Data")!;
        Assert.Equal("FFFF00", d.Cell(0, 1)!.Fill);          // rgb
        Assert.Null(d.Cell(0, 1)!.Text);                       // formatting-only cell kept
        Assert.Equal("FF0000", d.Cell(0, 2)!.Fill);          // indexed 10
        Assert.Equal("8FAADC", d.Cell(0, 3)!.Fill);          // theme 4 (accent1) tint +0.4
        Assert.Equal("D9D9D9", d.Cell(1, 2)!.Fill);
        Assert.Equal("000000", d.Cell(0, 4)!.Fill);          // theme 1 = dk1
        Assert.Equal("4472C4", d.Cell(0, 5)!.Fill);          // default accent1
        Assert.Null(d.Cell(0, 0)!.Fill);
    }

    [Fact]
    public void ThemeFileOverridesDefaultColours()
    {
        const string theme = @"<a:theme xmlns:a=""http://schemas.openxmlformats.org/drawingml/2006/main""><a:themeElements><a:clrScheme name=""x"">
<a:dk1><a:sysClr val=""windowText"" lastClr=""101010""/></a:dk1><a:lt1><a:sysClr val=""window"" lastClr=""FFFFFF""/></a:lt1>
<a:dk2><a:srgbClr val=""112233""/></a:dk2><a:lt2><a:srgbClr val=""EEEEEE""/></a:lt2>
<a:accent1><a:srgbClr val=""00B050""/></a:accent1><a:accent2><a:srgbClr val=""ED7D31""/></a:accent2>
</a:clrScheme></a:themeElements></a:theme>";
        var d = XlsxStyledReader.Read(Workbook(theme)).Sheet("Data")!;
        Assert.Equal("00B050", d.Cell(0, 5)!.Fill);
        Assert.Equal("101010", d.Cell(0, 4)!.Fill);
    }

    [Fact]
    public void ReadsBordersAndAlignment()
    {
        var d = XlsxStyledReader.Read(Workbook()).Sheet("Data")!;
        var a2 = d.Cell(1, 0)!;
        foreach (var b in new[] { a2.Left, a2.Right, a2.Top, a2.Bottom })
        {
            Assert.Equal(BorderLine.Thin, b.Line);
            Assert.Null(b.Color);
        }
        Assert.Equal(HAlign.General, a2.HAlign);
        Assert.Equal(VAlign.Bottom, a2.VAlign);

        var b2 = d.Cell(1, 1)!;
        Assert.Equal(BorderLine.Dashed, b2.Left.Line);
        Assert.Equal("C00000", b2.Left.Color);
        Assert.Equal(BorderLine.None, b2.Right.Line);
        Assert.Equal(HAlign.Center, b2.HAlign);
        Assert.Equal(VAlign.Top, b2.VAlign);
        Assert.True(b2.Wrap);

        var d2 = d.Cell(1, 3)!;
        Assert.Equal(BorderLine.Thick, d2.Bottom.Line);
        Assert.Null(d2.Bottom.Color);
        Assert.Equal(HAlign.Center, d2.HAlign);
    }

    [Fact]
    public void ReadsGeometry()
    {
        var d = XlsxStyledReader.Read(Workbook()).Sheet("Data")!;
        Assert.Equal(10, d.ColumnWidths[0]);
        Assert.Equal(20, d.ColumnWidths[1]);
        Assert.Equal(20, d.ColumnWidths[2]);
        Assert.Contains(3, d.HiddenColumns);
        Assert.DoesNotContain(0, d.HiddenColumns);
        Assert.Equal(30, d.RowHeights[0]);
        Assert.Equal(18, d.DefaultRowHeight);
        Assert.Contains(2, d.HiddenRows);
        Assert.Single(d.Merges);
        Assert.Equal("A1:B1", d.Merges[0].ToString());
        Assert.Equal("A1:F4", d.UsedRange!.Value.ToString());

        var o = XlsxStyledReader.Read(Workbook()).Sheet("Other Sheet")!;
        Assert.Null(o.UsedRange);
        Assert.Equal(8.7109375, o.DefaultColumnWidth, 6);
        Assert.Equal(15, o.DefaultRowHeight);
    }

    [Fact]
    public void ReadsDefinedNames()
    {
        var wb = XlsxStyledReader.Read(Workbook());
        Assert.Equal("A1:C2", wb.Sheet("Data")!.PrintArea!.Value.ToString());
        Assert.Null(wb.Sheet("Other Sheet")!.PrintArea);

        Assert.True(wb.Names.TryGetValue("TOTALS", out var t)); // case-insensitive
        Assert.Equal("Other Sheet", t.Sheet);
        Assert.Equal("B2:B5", t.Range.ToString());
        Assert.False(wb.Names.ContainsKey("Multi"));
        Assert.False(wb.Names.ContainsKey("Const"));
        Assert.DoesNotContain(wb.Names.Keys, k => k.StartsWith("_xlnm", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(new[] { "Local", "Totals" }, wb.NamesOn("other sheet"));
        Assert.Empty(wb.NamesOn("Data"));
    }

    [Fact]
    public void ReadsLargeSheetQuickly()
    {
        var sb = new StringBuilder($@"<worksheet xmlns=""{Main}""><sheetData>");
        for (int r = 1; r <= 10000; r++)
        {
            sb.Append($@"<row r=""{r}"">");
            for (int c = 0; c < 8; c++) sb.Append($@"<c r=""{(char)('A' + c)}{r}"" s=""5"" t=""inlineStr""><is><t>v{r}</t></is></c>");
            sb.Append("</row>");
        }
        sb.Append("</sheetData></worksheet>");
        using var src = Workbook();
        var ms = new MemoryStream();
        using (var zin = new ZipArchive(src, ZipArchiveMode.Read))
        using (var zout = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var e in zin.Entries)
            {
                if (e.FullName == "xl/worksheets/sheet1.xml") continue;
                var ne = zout.CreateEntry(e.FullName);
                using var i = e.Open();
                using var o = ne.Open();
                i.CopyTo(o);
            }
            Add(zout, "xl/worksheets/sheet1.xml", sb.ToString());
        }
        ms.Position = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var d = XlsxStyledReader.Read(ms).Sheet("Data")!;
        sw.Stop();
        Assert.Equal(80000, d.Cells.Count);
        Assert.Equal("v10000", d.Cell(9999, 7)!.Text);
        Assert.True(sw.ElapsedMilliseconds < 5000, "took " + sw.ElapsedMilliseconds + " ms");
    }

    [Fact]
    public void ReadFileWorksWhileFileIsOpen()
    {
        var path = Path.Combine(Path.GetTempPath(), "styled_" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            using (var ms = Workbook()) File.WriteAllBytes(path, ms.ToArray());
            using var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            var wb = XlsxStyledReader.ReadFile(path);
            Assert.Equal(2, wb.Sheets.Count);
        }
        finally { File.Delete(path); }
    }

    // ------------------------------------------------------------------ layout

    private static StyledCell Cell(string? text = null, string? fill = null, bool number = false) =>
        new StyledCell { Text = text, Fill = fill, IsNumber = number };

    private static StyledSheet Sheet(params (int r, int c, StyledCell cell)[] cells)
    {
        var s = new StyledSheet("T");
        foreach (var (r, c, cell) in cells) s.Cells[((long)r << 20) | (uint)c] = cell;
        return s;
    }

    private static StyledCell Border(BorderLine l, string? color = null, bool top = false, bool left = false, bool right = false, bool bottom = false)
    {
        var c = Cell();
        if (top) { c.Top.Line = l; c.Top.Color = color; }
        if (left) { c.Left.Line = l; c.Left.Color = color; }
        if (right) { c.Right.Line = l; c.Right.Color = color; }
        if (bottom) { c.Bottom.Line = l; c.Bottom.Color = color; }
        return c;
    }

    private const double Col10 = 70 * 25.4 / 96;   // width 10 -> 70 px
    private const double Col843 = 59 * 25.4 / 96;  // default 8.43 -> 59 px
    private const double Row15 = 15 * 25.4 / 72;

    [Fact]
    public void ColumnAndRowSizesInMillimetres()
    {
        var s = Sheet((0, 0, Cell("x")));
        s.ColumnWidths[0] = 10;
        s.RowHeights[1] = 30;
        var t = StyledTable.Lay(s, new CellRange(0, 0, 1, 1));
        Assert.Equal(new[] { Col10, Col843 }, t.ColumnWidths.ToArray());
        Assert.Equal(new[] { Row15, 2 * Row15 }, t.RowHeights.ToArray());
        Assert.Equal(Col10 + Col843, t.Width, 6);
        Assert.Equal(3 * Row15, t.Height, 6);
        Assert.Equal(18.52, Col10, 2);
    }

    [Fact]
    public void ZoomScalesEverything()
    {
        var s = Sheet((0, 0, Cell("x")));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 0, 0), new LayoutOptions { Zoom = 2 });
        Assert.Equal(2 * Col843, t.Width, 6);
        Assert.Equal(2 * Row15, t.Height, 6);
        Assert.Equal(2 * 11 * 25.4 / 72, t.Texts[0].SizeMm, 6);
    }

    [Fact]
    public void HiddenRowsAndColumnsAreSkipped()
    {
        var s = Sheet((0, 0, Cell("a")), (0, 1, Cell("b")), (0, 2, Cell("c")), (1, 0, Cell("hidden row")));
        s.HiddenColumns.Add(1);
        s.HiddenRows.Add(1);
        var t = StyledTable.Lay(s, new CellRange(0, 0, 1, 2));
        Assert.Equal(2, t.ColumnWidths.Count);
        Assert.Single(t.RowHeights);
        Assert.Equal(new[] { "a", "c" }, t.Texts.Select(x => x.Text));
        Assert.Equal(Col843, t.Texts[1].Left, 6);
        Assert.Equal(2 * Col843, t.Width, 6);
    }

    [Fact]
    public void TextRulesAlignmentTrimAndColour()
    {
        var bold = Cell("Hello  \t ");
        bold.Bold = true; bold.Italic = true; bold.FontColor = "FF0000"; bold.FontSize = 14; bold.FontName = "Arial";
        bold.HAlign = HAlign.Center; bold.VAlign = VAlign.Center; bold.Wrap = true;
        var s = Sheet((0, 0, bold), (0, 1, Cell("12", number: true)), (0, 2, Cell("txt")), (0, 3, Cell("   ")), (0, 4, Cell()));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 0, 4));
        Assert.Equal(3, t.Texts.Count);
        var a = t.Texts[0];
        Assert.Equal("Hello", a.Text);
        Assert.Equal(HAlign.Center, a.HAlign);
        Assert.Equal(VAlign.Center, a.VAlign);
        Assert.True(a.Wrap);
        Assert.Equal("FF0000", a.Color);
        Assert.Equal(14 * 25.4 / 72, a.SizeMm, 6);
        Assert.Equal("Arial 4.94mm Bold Italic #FF0000", a.StyleKey);
        Assert.Equal(HAlign.Right, t.Texts[1].HAlign);
        Assert.Equal(HAlign.Left, t.Texts[2].HAlign);
        Assert.Equal("000000", t.Texts[2].Color);
        Assert.Equal("Calibri 3.88mm", t.Texts[2].StyleKey);
        Assert.Equal(new[] { "Arial 4.94mm Bold Italic #FF0000", "Calibri 3.88mm" }, t.TextStyles.ToArray());
        Assert.Equal(0, a.Row);
        Assert.Equal(0, a.Column);
        Assert.Equal(Col843, a.Width, 6);
    }

    [Fact]
    public void StyleKeys()
    {
        Assert.Equal("Calibri 3.88mm Bold Italic #FF0000", StyledTable.TextStyleKey("Calibri", 11 * 25.4 / 72, true, true, false, "FF0000"));
        Assert.Equal("Arial 2.5mm Underline", StyledTable.TextStyleKey("Arial", 2.5, false, false, true, "000000"));
        Assert.Equal("Thin", StyledTable.LineStyleKey(BorderLine.Thin, "000000"));
        Assert.Equal("Medium #C00000", StyledTable.LineStyleKey(BorderLine.Medium, "C00000"));
    }

    [Fact]
    public void MergedCellTextUsesMergedRect()
    {
        var anchor = Cell("Merged");
        var s = Sheet((0, 0, anchor), (0, 1, Cell("hidden under merge")), (1, 0, Cell("below")));
        s.Merges.Add(new CellRange(0, 0, 1, 1));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 2, 2));
        var m = t.Texts.Single(x => x.Text == "Merged");
        Assert.Equal(0, m.Left, 6);
        Assert.Equal(0, m.Top, 6);
        Assert.Equal(2 * Col843, m.Width, 6);
        Assert.Equal(2 * Row15, m.Height, 6);
        Assert.DoesNotContain(t.Texts, x => x.Text == "hidden under merge");
        Assert.DoesNotContain(t.Texts, x => x.Text == "below");
    }

    [Fact]
    public void MergeCrossingRegionEdgeIsClipped()
    {
        var s = Sheet((0, 0, Cell("M", fill: "FFFF00")));
        s.Merges.Add(new CellRange(0, 0, 3, 3));
        var t = StyledTable.Lay(s, new CellRange(1, 1, 2, 2));
        Assert.Equal(2 * Col843, t.Width, 6);
        var m = t.Texts.Single();
        Assert.Equal(0, m.Left, 6);
        Assert.Equal(0, m.Top, 6);
        Assert.Equal(2 * Col843, m.Width, 6);
        Assert.Equal(2 * Row15, m.Height, 6);
        Assert.Equal(0, m.Row);
        var f = t.Fills.Single();
        Assert.Equal(2 * Col843, f.Width, 6);
        Assert.Equal(2 * Row15, f.Height, 6);
    }

    [Fact]
    public void CellsOutsideRegionAreClipped()
    {
        var s = Sheet((0, 0, Cell("out")), (1, 1, Border(BorderLine.Thin, null, true, true, true, true)), (5, 5, Cell("far")));
        var t = StyledTable.Lay(s, new CellRange(1, 1, 1, 1));
        Assert.Empty(t.Texts);
        Assert.Equal(4, t.Lines.Count);
        foreach (var l in t.Lines)
        {
            Assert.InRange(l.X1, 0, Col843 + 1e-6);
            Assert.InRange(l.X2, 0, Col843 + 1e-6);
            Assert.InRange(l.Y1, 0, Row15 + 1e-6);
            Assert.InRange(l.Y2, 0, Row15 + 1e-6);
        }
    }

    [Fact]
    public void SharedEdgeStrongestWinsAndIsDrawnOnce()
    {
        var s = Sheet((0, 0, Border(BorderLine.Thin, null, right: true)), (0, 1, Border(BorderLine.Thick, "C00000", left: true)));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 0, 1));
        var line = Assert.Single(t.Lines);
        Assert.Equal(BorderLine.Thick, line.Line);
        Assert.Equal("C00000", line.Color);
        Assert.Equal("Thick #C00000", line.StyleKey);
        Assert.Equal(Col843, line.X1, 6);
        Assert.Equal(Col843, line.X2, 6);
        Assert.Equal(0, line.Y1, 6);
        Assert.Equal(Row15, line.Y2, 6);
        Assert.Equal(new[] { "Thick #C00000" }, t.LineStyles.ToArray());
    }

    [Theory]
    [InlineData(BorderLine.Thick, BorderLine.Medium, BorderLine.Thick)]
    [InlineData(BorderLine.Medium, BorderLine.Double, BorderLine.Medium)]
    [InlineData(BorderLine.Double, BorderLine.Thin, BorderLine.Double)]
    [InlineData(BorderLine.Thin, BorderLine.Dashed, BorderLine.Thin)]
    [InlineData(BorderLine.Dashed, BorderLine.Dotted, BorderLine.Dashed)]
    [InlineData(BorderLine.Dotted, BorderLine.Hair, BorderLine.Dotted)]
    [InlineData(BorderLine.None, BorderLine.Hair, BorderLine.Hair)]
    public void StrengthOrder(BorderLine a, BorderLine b, BorderLine winner)
    {
        // a on the lower cell's top edge, b on the upper cell's bottom edge; either order gives the same result.
        var s = Sheet((0, 0, Border(b, null, bottom: true)), (1, 0, Border(a, null, top: true)));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 1, 0));
        Assert.Equal(winner, Assert.Single(t.Lines).Line);
        var s2 = Sheet((0, 0, Border(a, null, bottom: true)), (1, 0, Border(b, null, top: true)));
        Assert.Equal(winner, Assert.Single(StyledTable.Lay(s2, new CellRange(0, 0, 1, 0)).Lines).Line);
    }

    [Fact]
    public void CollinearSegmentsAreJoined()
    {
        var s = Sheet(
            (0, 0, Border(BorderLine.Thin, null, bottom: true)),
            (0, 1, Border(BorderLine.Thin, null, bottom: true)),
            (0, 2, Border(BorderLine.Thin, null, bottom: true)),
            (0, 3, Border(BorderLine.Thin, "FF0000", bottom: true)),
            (0, 4, Border(BorderLine.Medium, null, bottom: true)));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 0, 4));
        Assert.Equal(3, t.Lines.Count);
        Assert.Equal(0, t.Lines[0].X1, 6);
        Assert.Equal(3 * Col843, t.Lines[0].X2, 6);
        Assert.Equal(Row15, t.Lines[0].Y1, 6);
        Assert.Equal("Thin #FF0000", t.Lines[1].StyleKey);
        Assert.Equal(Col843, t.Lines[1].X2 - t.Lines[1].X1, 6);
        Assert.Equal(BorderLine.Medium, t.Lines[2].Line);
    }

    [Fact]
    public void VerticalSegmentsAreJoined()
    {
        var s = Sheet((0, 0, Border(BorderLine.Thin, null, left: true)), (1, 0, Border(BorderLine.Thin, null, left: true)), (2, 0, Border(BorderLine.Thin, null, left: true)));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 2, 0));
        var l = Assert.Single(t.Lines);
        Assert.Equal(0, l.Y1, 6);
        Assert.Equal(3 * Row15, l.Y2, 6);
        Assert.Equal(0, l.X1, 6);
        Assert.Equal(0, l.X2, 6);
    }

    [Fact]
    public void BordersInsideMergeAreNotDrawnButOuterEdgeIs()
    {
        var all = (Func<StyledCell>)(() => Border(BorderLine.Thin, null, true, true, true, true));
        var s = Sheet((0, 0, all()), (0, 1, all()), (1, 0, all()), (1, 1, all()));
        s.Merges.Add(new CellRange(0, 0, 1, 1));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 1, 1));
        Assert.Equal(4, t.Lines.Count); // just the outline, each side one line
        Assert.Equal(2, t.Lines.Count(l => l.Y1 == l.Y2));
        Assert.Equal(2, t.Lines.Count(l => l.X1 == l.X2));
        Assert.All(t.Lines.Where(l => l.Y1 == l.Y2), l => Assert.Equal(2 * Col843, l.X2 - l.X1, 6));
        Assert.All(t.Lines.Where(l => l.X1 == l.X2), l => Assert.Equal(2 * Row15, l.Y2 - l.Y1, 6));
    }

    [Fact]
    public void BorderOnHiddenColumnIsNotDrawnAndNeighboursShareTheEdge()
    {
        var s = Sheet((0, 0, Border(BorderLine.Thin, null, right: true)), (0, 1, Border(BorderLine.Thick, null, left: true, right: true)), (0, 2, Border(BorderLine.Thin, null, left: true)));
        s.HiddenColumns.Add(1);
        var t = StyledTable.Lay(s, new CellRange(0, 0, 0, 2));
        var l = Assert.Single(t.Lines);
        Assert.Equal(BorderLine.Thin, l.Line);
        Assert.Equal(Col843, l.X1, 6);
    }

    [Fact]
    public void FillsAreMergedHorizontally()
    {
        var s = Sheet((0, 0, Cell(fill: "FFFF00")), (0, 1, Cell(fill: "FFFF00")), (0, 2, Cell(fill: "00FF00")), (0, 3, Cell(fill: "00FF00")),
                      (1, 0, Cell(fill: "FFFF00")), (1, 2, Cell(fill: "FFFF00")));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 1, 3));
        Assert.Equal(4, t.Fills.Count);
        Assert.Equal(("FFFF00", 2 * Col843), (t.Fills[0].Color, t.Fills[0].Width));
        Assert.Equal(("00FF00", 2 * Col843), (t.Fills[1].Color, t.Fills[1].Width));
        Assert.Equal(Col843 * 2, t.Fills[1].Left, 6);
        Assert.Equal(Col843, t.Fills[2].Width, 6);
        Assert.Equal(Row15, t.Fills[2].Top, 6);
        Assert.Equal(Row15, t.Fills[0].Height, 6);
    }

    [Fact]
    public void BackgroundModes()
    {
        var s = Sheet((0, 0, Cell(fill: "D9D9D9")), (0, 1, Cell(fill: "FFFF00")), (0, 2, Cell(fill: "808088")), (0, 3, Cell(fill: "808089")));
        var rect = new CellRange(0, 0, 0, 3);
        Assert.Equal(new[] { "D9D9D9", "FFFF00", "808088", "808089" }, StyledTable.Lay(s, rect).Fills.Select(f => f.Color));
        var gray = StyledTable.Lay(s, rect, new LayoutOptions { Backgrounds = BackgroundMode.KeepGrays });
        Assert.Equal(new[] { "D9D9D9", "808088" }, gray.Fills.Select(f => f.Color));
        Assert.Empty(StyledTable.Lay(s, rect, new LayoutOptions { Backgrounds = BackgroundMode.RemoveAll }).Fills);
    }

    [Fact]
    public void AllBlackForcesTextAndLineColours()
    {
        var c = Border(BorderLine.Thin, "FF0000", true, true, true, true);
        c.Text = "red"; c.FontColor = "FF0000"; c.Fill = "FFFF00";
        var s = Sheet((0, 0, c));
        var t = StyledTable.Lay(s, new CellRange(0, 0, 0, 0), new LayoutOptions { TextLines = TextLineMode.AllBlack });
        Assert.Equal("000000", t.Texts[0].Color);
        Assert.Equal("Calibri 3.88mm", t.Texts[0].StyleKey);
        Assert.All(t.Lines, l => Assert.Equal("000000", l.Color));
        Assert.Equal(new[] { "Thin" }, t.LineStyles.ToArray());
        Assert.Equal("FFFF00", t.Fills[0].Color); // fills are not touched

        var keep = StyledTable.Lay(s, new CellRange(0, 0, 0, 0));
        Assert.Equal("FF0000", keep.Texts[0].Color);
        Assert.All(keep.Lines, l => Assert.Equal("FF0000", l.Color));
    }

    [Fact]
    public void GridWhenNoBorders()
    {
        var s = Sheet((0, 0, Cell("a")), (1, 1, Cell("b")));
        Assert.Empty(StyledTable.Lay(s, new CellRange(0, 0, 1, 1)).Lines);
        var t = StyledTable.Lay(s, new CellRange(0, 0, 1, 1), new LayoutOptions { GridWhenNoBorders = true });
        Assert.Equal(6, t.Lines.Count); // 3 horizontal + 3 vertical, each full length
        Assert.All(t.Lines, l => Assert.Equal(BorderLine.Thin, l.Line));
        Assert.Equal(3, t.Lines.Count(l => l.Y1 == l.Y2 && Math.Abs(l.X2 - l.X1 - 2 * Col843) < 1e-6));
        Assert.Equal(3, t.Lines.Count(l => l.X1 == l.X2 && Math.Abs(l.Y2 - l.Y1 - 2 * Row15) < 1e-6));

        // not used when the region already has a border
        var withBorder = Sheet((0, 0, Border(BorderLine.Thick, null, bottom: true)));
        var t2 = StyledTable.Lay(withBorder, new CellRange(0, 0, 1, 1), new LayoutOptions { GridWhenNoBorders = true });
        Assert.Single(t2.Lines);
    }

    [Fact]
    public void WholeColumnRegionIsLimitedToUsedRows()
    {
        var s = Sheet((0, 0, Cell("a")), (2, 1, Cell("b")), (9, 5, Cell("outside columns")));
        Assert.True(CellRange.TryParse("A:B", out var region, out _));
        var t = StyledTable.Lay(s, region);
        Assert.Equal(10, t.RowHeights.Count);
        Assert.Equal(2, t.ColumnWidths.Count);
        Assert.Equal(2, t.Texts.Count);
    }

    [Fact]
    public void EndToEndFromWorkbook()
    {
        var d = XlsxStyledReader.Read(Workbook()).Sheet("Data")!;
        var t = StyledTable.Lay(d, d.PrintArea!.Value);
        // A1:C2: A1:B1 merged title, hidden column D is outside; row heights 30 and the default 18 pt
        Assert.Equal(new[] { 30 * 25.4 / 72, 18 * 25.4 / 72 }, t.RowHeights.ToArray());
        var title = t.Texts.Single(x => x.Text == "Title");
        Assert.Equal(ColW(10) + ColW(20), title.Width, 6);
        Assert.Equal("Arial 4.94mm Bold Italic Underline #FF0000", title.StyleKey);
        Assert.Contains(t.Fills, f => f.Color == "FF0000");
        Assert.Equal(HAlign.Right, t.Texts.Single(x => x.Text == "12.5").HAlign);

        var full = StyledTable.Lay(d, d.UsedRange!.Value);
        Assert.Equal(5, full.ColumnWidths.Count); // A-F, D hidden
        Assert.Equal(3, full.RowHeights.Count);   // row 3 hidden
        Assert.DoesNotContain(full.Texts, x => x.Text == "secret");
    }

    private static double ColW(double chars) => Math.Truncate(((256 * chars + 18) / 256) * 7) * 25.4 / 96;

    // ------------------------------------------------------------------ table link

    [Fact]
    public void LinkRoundTripsWithSpecialCharacters()
    {
        var link = new TableLink
        {
            Path = @"C:\a;b=c\d\\e.xlsx",
            Relative = true,
            Source = TableSource.Excel,
            Sheet = "Sheet; =\\ 1",
            Region = RegionKind.Custom,
            RegionName = "'My;Sheet'!$A$1:$B$2",
            View = TableViewKind.Drafting,
            Scale = 50,
            Dpi = 600,
            AutoSync = true,
            BlackWhite = true,
            FileTicks = 638000000000000001,
            ViewId = 123456789012,
            ViewName = "Line1\nLine2 ünï ;=\\",
        };
        var text = link.ToText();
        Assert.StartsWith("tablelink=1;", text);
        Assert.DoesNotContain("\n", text);
        var back = TableLink.Parse(text)!;
        Assert.Equal(text, back.ToText());
        Assert.Equal(link.Path, back.Path);
        Assert.Equal(link.Sheet, back.Sheet);
        Assert.Equal(link.RegionName, back.RegionName);
        Assert.Equal(link.ViewName, back.ViewName);
        Assert.Equal(link.FileTicks, back.FileTicks);
        Assert.Equal(link.ViewId, back.ViewId);
        Assert.Equal(RegionKind.Custom, back.Region);
        Assert.Equal(TableViewKind.Drafting, back.View);
        Assert.True(back.Relative && back.AutoSync && back.BlackWhite);
        Assert.Equal((50, 600), (back.Scale, back.Dpi));
    }

    [Fact]
    public void LinkDefaultsRoundTripAndUnknownKeysAreIgnored()
    {
        var def = new TableLink();
        Assert.Equal(def.ToText(), TableLink.Parse(def.ToText())!.ToText());
        var l = TableLink.Parse("tablelink=1;future=zzz;path=x.csv;scale=5;bogus")!;
        Assert.Equal("x.csv", l.Path);
        Assert.Equal(5, l.Scale);
        Assert.Equal(-1, l.ViewId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("path=x")]
    [InlineData("other=1;path=x")]
    public void LinkParseRejectsForeignText(string? text) => Assert.Null(TableLink.Parse(text));

    [Fact]
    public void LinkStates()
    {
        var l = new TableLink { ViewId = -1, FileTicks = 5 };
        Assert.Equal(LinkState.New, l.StateFor(true, 5));
        Assert.Equal(LinkState.New, l.StateFor(false, 5));
        l.ViewId = 10;
        Assert.Equal(LinkState.Missing, l.StateFor(false, 5));
        Assert.Equal(LinkState.FileChanged, l.StateFor(true, 6));
        Assert.Equal(LinkState.UpToDate, l.StateFor(true, 5));
    }

    [Theory]
    [InlineData("a.xlsx", TableSource.Excel)]
    [InlineData("A.XLSM", TableSource.Excel)]
    [InlineData("a.csv", TableSource.Csv)]
    [InlineData("a.txt", TableSource.Csv)]
    [InlineData(@"C:\x\a.PDF", TableSource.Pdf)]
    [InlineData("a.png", TableSource.Image)]
    [InlineData("a.jpg", TableSource.Image)]
    [InlineData("a.jpeg", TableSource.Image)]
    [InlineData("a.bmp", TableSource.Image)]
    [InlineData("a.tif", TableSource.Image)]
    [InlineData("a.tiff", TableSource.Image)]
    public void SourceOfExtension(string path, TableSource expected) => Assert.Equal(expected, TableLink.SourceOf(path));

    [Fact]
    public void SourceOfUnknownThrows()
    {
        Assert.Throws<ArgumentException>(() => TableLink.SourceOf("a.docx"));
        Assert.Throws<ArgumentException>(() => TableLink.SourceOf("noext"));
        Assert.True(new TableLink { Source = TableSource.Pdf }.IsImage);
        Assert.True(new TableLink { Source = TableSource.Image }.IsImage);
        Assert.False(new TableLink { Source = TableSource.Csv }.IsImage);
    }

    [Theory]
    [InlineData(@"C:\Proj\Data\x.xlsx", @"C:\Proj\Data", @".\x.xlsx")]
    [InlineData(@"c:\proj\data\sub\x.xlsx", @"C:\Proj\Data\", @".\sub\x.xlsx")]
    [InlineData(@"C:\Proj\Other\a\x.xlsx", @"C:\Proj\Data", @"..\Other\a\x.xlsx")]
    [InlineData(@"C:\x.xlsx", @"C:\Proj\Data", @"..\..\x.xlsx")]
    [InlineData(@"D:\x.xlsx", @"C:\Proj", @"D:\x.xlsx")]
    [InlineData(@"\\srv\share\a\x.xlsx", @"\\srv\share\b", @"..\a\x.xlsx")]
    [InlineData(@"\\srv\other\x.xlsx", @"\\srv\share\b", @"\\srv\other\x.xlsx")]
    public void MakeRelative(string full, string baseFolder, string expected) =>
        Assert.Equal(expected, TableLink.MakeRelative(full, baseFolder));

    [Theory]
    [InlineData(@".\x.xlsx", @"C:\Proj\Data", @"C:\Proj\Data\x.xlsx")]
    [InlineData(@"..\a\x.xlsx", @"C:\Proj\Data\", @"C:\Proj\a\x.xlsx")]
    [InlineData(@"..\..\..\..\x.xlsx", @"C:\Proj\Data", @"C:\x.xlsx")]
    [InlineData(@"sub\.\y\..\x.xlsx", @"C:\Proj", @"C:\Proj\sub\x.xlsx")]
    [InlineData(@"D:\abs\x.xlsx", @"C:\Proj", @"D:\abs\x.xlsx")]
    [InlineData(@"..\a\x.xlsx", @"\\srv\share\b", @"\\srv\share\a\x.xlsx")]
    public void Resolve(string path, string baseFolder, string expected) =>
        Assert.Equal(expected, TableLink.Resolve(path, baseFolder));

    [Fact]
    public void RelativeRoundTrip()
    {
        var full = @"C:\Proj\Other\a\x.xlsx";
        var b = @"C:\Proj\Data";
        Assert.Equal(full, TableLink.Resolve(TableLink.MakeRelative(full, b), b));
    }

    // ------------------------------------------------------------------ csv

    [Fact]
    public void CsvCommaQuotesAndNewlines()
    {
        var rows = CsvTable.Parse("a,b,c\r\n1,\"x,y\",\"say \"\"hi\"\"\"\n,,\n\"multi\nline\",2\n");
        Assert.Equal(4, rows.Count);
        Assert.Equal(new string?[] { "a", "b", "c" }, rows[0]);
        Assert.Equal(new string?[] { "1", "x,y", "say \"hi\"" }, rows[1]);
        Assert.Equal(new string?[] { null, null, null }, rows[2]);
        Assert.Equal(new string?[] { "multi\nline", "2" }, rows[3]);
    }

    [Theory]
    [InlineData("a;b;c\n1;2;3", ';')]
    [InlineData("a\tb\tc\n1\t2\t3", '\t')]
    [InlineData("a,b;c,d\n", ',')]
    [InlineData("single\nnext", ',')]
    public void CsvDetectsDelimiter(string text, char delimiter)
    {
        var rows = CsvTable.Parse(text);
        Assert.Equal(CsvTable.Parse(text, delimiter).Select(r => string.Join("|", r.Select(x => x ?? "∅"))),
                     rows.Select(r => string.Join("|", r.Select(x => x ?? "∅"))));
        if (delimiter != ',' ) Assert.Equal(3, rows[0].Length);
    }

    [Fact]
    public void CsvDelimiterIgnoresQuotedAndLaterLines()
    {
        var rows = CsvTable.Parse("\"a,b,c,d\";x\n1,2,3,4,5");
        Assert.Equal(new string?[] { "a,b,c,d", "x" }, rows[0]);
        Assert.Single(rows[1]);
    }

    [Fact]
    public void CsvEdgeCases()
    {
        Assert.Empty(CsvTable.Parse(""));
        Assert.Equal(new string?[] { "a", "b" }, Assert.Single(CsvTable.Parse("\uFEFFa,b")));
        Assert.Equal(new string?[] { "a", null }, Assert.Single(CsvTable.Parse("a,")));
        Assert.Equal(new string?[] { " pad ", "x" }, Assert.Single(CsvTable.Parse(" pad ,x")));
        Assert.Equal(new string?[] { "a|b", "c" }, Assert.Single(CsvTable.Parse("a|b#c", '#')));
    }
}

    public class PdfInfoTests
    {
        [Xunit.Fact]
        public void CountsPagesFromTheTree()
        {
            var pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >> endobj\n3 0 obj << /Type /Page /Parent 2 0 R >> endobj\n");
            Xunit.Assert.Equal(3, global::CamelRoots.Core.Tables.PdfInfo.PageCount(pdf));
        }

        [Xunit.Fact]
        public void FallsBackToPageObjects()
        {
            var pdf = System.Text.Encoding.ASCII.GetBytes("%PDF-1.7\n<< /Type /Page >> << /Type /Page >> << /Type /Pages >>");
            Xunit.Assert.Equal(2, global::CamelRoots.Core.Tables.PdfInfo.PageCount(pdf));
        }

        [Xunit.Fact]
        public void UnreadableIsOnePage() => Xunit.Assert.Equal(1, global::CamelRoots.Core.Tables.PdfInfo.PageCount("/no/such/file.pdf"));
    }
