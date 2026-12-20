using System.IO.Compression;
using CamelRoots.Core.Measure;
using CamelRoots.Core.Xlsx;
using Xunit;

namespace CamelRoots.Core.Tests;

public class MeasureTests
{
    private static MeasureResult TwoPoint() => new() { Pt1 = new Point3(100, 200, 3303), Pt2 = new Point3(100, 200, 0) };

    [Fact]
    public void LengthAndDelta()
    {
        var r = TwoPoint();
        Assert.Equal(3303, MeasureCalc.Length(r)!.Value, 6);
        var d = MeasureCalc.Delta(r)!.Value;
        Assert.Equal((0, 0, -3303), (d.X, d.Y, d.Z));
        Assert.Equal(12.5, MeasureCalc.Length(new MeasureResult { EdgeLength = 12.5 }));
        Assert.Null(MeasureCalc.Length(new MeasureResult()));
    }

    [Fact]
    public void ClipboardTwoPoints()
    {
        var t = MeasureCalc.ClipboardText(TwoPoint(), "millimeters", 0).Split("\r\n");
        Assert.Equal("Length = 3303 millimeters", t[0]);
        Assert.Equal("Δx = 0 Δy = 0 Δz = -3303", t[1]);
        Assert.Equal("Pt1x = 100 Pt1y = 200 Pt1z = 3303", t[2]);
        Assert.Equal("Pt2x = 100 Pt2y = 200 Pt2z = 0", t[3]);
    }

    [Fact]
    public void ClipboardSinglePointAndEdge()
    {
        var one = MeasureCalc.ClipboardText(new MeasureResult { Pt1 = new Point3(1.25, 2, 3) }, "millimeters", 2);
        Assert.Equal("Pt1x = 1.25 Pt1y = 2 Pt1z = 3", one);
        var edge = MeasureCalc.ClipboardText(new MeasureResult { EdgeLength = 1500 }, "meters", 3);
        Assert.Equal("Length = 1.5 meters", edge);
    }

    [Fact]
    public void UnitConversion()
    {
        Assert.Equal(1.0, MeasureCalc.FromMillimeters(304.8, LengthUnit.Feet), 9);
        Assert.Equal(1.0, MeasureCalc.FromMillimeters(25.4, LengthUnit.Inches), 9);
        Assert.Equal(2.0, MeasureCalc.FromMillimeters(2000, LengthUnit.Meters), 9);
        Assert.Equal(15.0, MeasureCalc.FromMillimeters(150, LengthUnit.Centimeters), 9);
        Assert.Equal("feet", MeasureCalc.UnitName(LengthUnit.Feet));
    }

    [Fact]
    public void RowsAndXlsx()
    {
        var rows = MeasureCalc.Rows(new[] { TwoPoint(), new MeasureResult { EdgeLength = 5 } });
        Assert.Equal(3, rows.Count);
        Assert.Equal(new[] { "Length", "DelX", "DelY", "DelZ", "Pt1X", "Pt1Y", "Pt1Z", "Pt2X", "Pt2Y", "Pt2Z" }, rows[0]);
        Assert.Equal("3303", rows[1][0]);
        Assert.Equal("-3303", rows[1][3]);
        Assert.Equal("5", rows[2][0]);
        Assert.Equal("", rows[2][4]);
        var path = Path.Combine(Path.GetTempPath(), "m" + Guid.NewGuid().ToString("N") + ".xlsx");
        try
        {
            MeasureCalc.SaveXlsx(path, rows);
            using var fs = File.OpenRead(path);
            var sheets = XlsxReader.ReadAll(fs);
            Assert.Equal("Lengths (millimeters)", sheets[0].Name);
            Assert.Equal("Length", sheets[0][0, 0]);
            Assert.Equal("3303", sheets[0][1, 0]);
        }
        finally { File.Delete(path); }
    }
}
