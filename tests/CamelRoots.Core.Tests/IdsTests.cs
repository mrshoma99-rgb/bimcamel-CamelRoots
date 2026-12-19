using CamelRoots.Core.Ids;
using CamelRoots.Core.Xlsx;
using Xunit;

namespace CamelRoots.Core.Tests;

public class IdsTests
{
    private static IdsDocument Sample()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "sample.ids");
        return IdsReader.ReadFile(path);
    }

    private static IdsElement Door(long id, string? fire)
    {
        var e = new IdsElement { Id = id, Label = "Doors: Single " + id, Entity = "IFCDOOR" };
        if (fire != null) e.Property("Pset_DoorCommon", "FireRating", fire);
        return e;
    }

    private static IdsElement Wall(long id, bool external, double width, string? uniclass = null)
    {
        var e = new IdsElement { Id = id, Label = "Walls: Basic " + id, Entity = "IFCWALL" };
        e.Property("Pset_WallCommon", "IsExternal", external ? "True" : "False");
        e.Property("Dimensions", "Width", width.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (uniclass != null) e.Classifications.Add(("Uniclass", uniclass));
        return e;
    }

    [Fact]
    public void ReadsInfoSpecificationsAndFacets()
    {
        var doc = Sample();
        Assert.Equal("Riverside handover", doc.Title);
        Assert.Equal(4, doc.Specifications.Count);
        var doors = doc.Specifications[0];
        Assert.Equal(1, doors.MinOccurs);
        Assert.Null(doors.MaxOccurs);
        var fire = doors.Requirements.Single();
        Assert.Equal(FacetKind.Property, fire.Kind);
        Assert.Equal(new[] { "EI30", "EI60" }, fire.Value!.Enumeration);
        Assert.Equal(0, doc.Specifications[2].MaxOccurs);
        Assert.Equal(Cardinality.Prohibited, doc.Specifications[3].Requirements[1].Cardinality);
    }

    [Fact]
    public void EnumerationsPassAndFailWithAReason()
    {
        var r = IdsChecker.Check(Sample().Specifications[0], new[] { Door(1, "EI30"), Door(2, "REI 90"), Door(3, null) });
        Assert.Equal(3, r.Applicable);
        Assert.Equal(1, r.Passed);
        Assert.Equal(new long[] { 2, 3 }, r.Failures.Select(f => f.Element.Id));
        Assert.Contains("REI 90", r.Failures[0].Reason);
        Assert.Equal("Fail", r.Status);
    }

    [Fact]
    public void ApplicabilityUsesPropertiesAndBoolsIgnoreCase()
    {
        var spec = Sample().Specifications[1];
        var r = IdsChecker.Check(spec, new[] { Wall(1, true, 300), Wall(2, true, 200), Wall(3, false, 100) });
        Assert.Equal(2, r.Applicable);
        Assert.Equal(1, r.Passed);
        Assert.Equal(2, r.Failures.Single().Element.Id);
    }

    [Fact]
    public void OptionalFacetsFailOnlyOnAWrongValue()
    {
        var spec = Sample().Specifications[1];
        var r = IdsChecker.Check(spec, new[] { Wall(1, true, 300, "EF_25_10"), Wall(2, true, 300, "Pr_20"), Wall(3, true, 300) });
        Assert.Equal(new long[] { 2 }, r.Failures.Select(f => f.Element.Id));
    }

    [Fact]
    public void ProhibitedSpecificationsFailEveryMatch()
    {
        var proxy = new IdsElement { Id = 9, Entity = "IFCBUILDINGELEMENTPROXY" };
        var r = IdsChecker.Check(Sample().Specifications[2], new[] { proxy, Door(1, "EI30") });
        Assert.Single(r.Failures);
        Assert.Equal("Not applicable", IdsChecker.Check(Sample().Specifications[2], new[] { Door(1, "EI30") }).Status);
    }

    [Fact]
    public void RequiredSpecificationWithNothingApplicableIsAProblem()
    {
        var r = IdsChecker.Check(Sample().Specifications[3], new[] { Door(1, "EI30") });
        Assert.NotNull(r.Problem);
        Assert.Equal("Fail", r.Status);
    }

    [Fact]
    public void EmptyAttributesCountAsMissingAndProhibitedMaterialFails()
    {
        var spec = Sample().Specifications[3];
        var named = new IdsElement { Id = 1, Entity = "IFCSPACE" };
        named.Attributes["Name"] = "Office 1.01";
        var empty = new IdsElement { Id = 2, Entity = "IFCSPACE" };
        empty.Attributes["Name"] = "";
        var withMaterial = new IdsElement { Id = 3, Entity = "IFCSPACE" };
        withMaterial.Attributes["Name"] = "Store";
        withMaterial.Materials.Add("Concrete");
        var r = IdsChecker.Check(spec, new[] { named, empty, withMaterial });
        Assert.Equal(1, r.Passed);
        Assert.Equal(new long[] { 2, 3 }, r.Failures.Select(f => f.Element.Id));
    }

    [Theory]
    [InlineData("Walls", null, "IFCWALL", "")]
    [InlineData("Doors", "IfcDoorType.GATE", "IFCDOOR", "GATE")]
    [InlineData("Generic Models", "IfcFurniture", "IFCFURNITURE", "")]
    [InlineData("Walls", "DontExport", "", "")]
    [InlineData("OST_GenericModel", null, "IFCBUILDINGELEMENTPROXY", "")]
    [InlineData("OST_MEPSpaces", null, "IFCSPACE", "")]
    [InlineData("OST_DuctCurves", null, "IFCDUCTSEGMENT", "")]
    [InlineData("Unknown Things", null, "IFCBUILDINGELEMENTPROXY", "")]
    public void MapsCategoriesAndOverrides(string category, string? exportAs, string entity, string predefined)
    {
        Assert.Equal((entity, predefined), IfcMapping.For(category, exportAs));
    }

    [Fact]
    public void NumbersCompareAsNumbers()
    {
        Assert.True(IdsValue.Of("60").Matches("60.0"));
        Assert.False(IdsValue.Of("60").Matches("6"));
    }

    [Fact]
    public void RejectsFilesThatAreNotIds()
    {
        using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<root/>"));
        Assert.Throws<InvalidDataException>(() => IdsReader.Read(ms));
    }

    [Fact]
    public void ReportListsEveryFailure()
    {
        var doc = Sample();
        var results = IdsChecker.Check(doc, new[] { Door(1, "EI30"), Door(2, "x"), Wall(3, true, 100) });
        using var ms = new MemoryStream();
        IdsReport.Write(ms, doc, "Riverside", results);
        ms.Position = 0;
        var sheets = XlsxReader.ReadAll(ms);
        Assert.Equal(new[] { "Summary", "Failures" }, sheets.Select(s => s.Name));
        Assert.Equal(1 + results.Sum(r => r.Failures.Count), sheets[1].Rows.Count);
    }
}

public class IfcPropertiesTests
{
    [Fact]
    public void CommonPropertiesLandInTheClassCommonSet()
    {
        var e = new IdsElement { Entity = "IFCDOOR" };
        IfcProperties.Fill(e, new[]
        {
            new RevitValue("FireRating", "EI60", "Identity Data", onType: true),
            new RevitValue("HandicapAccessible", "Yes", "Other"),
            new RevitValue("Mark", "D12", "Identity Data"),
            new RevitValue("Pset_ManufacturerTypeInformation.Manufacturer", "Acme", "Other"),
        });
        Assert.Equal("EI60", e.Properties["Pset_DoorCommon"]["FireRating"]);
        Assert.Equal("TRUE", e.Properties["Pset_DoorCommon"]["HandicapAccessible"]);
        Assert.Equal("D12", e.Properties["Identity Data"]["Mark"]);
        Assert.Equal("Acme", e.Properties["Pset_ManufacturerTypeInformation"]["Manufacturer"]);
        Assert.False(e.Properties["Pset_DoorCommon"].ContainsKey("Mark"));
    }
}

public class ClassificationCodeTests
{
    [Theory]
    [InlineData("[Uniclass]EF_25_10:Walls", "Uniclass", "EF_25_10")]
    [InlineData("[Uniclass 2015] Pr_30_59 : Doors", "Uniclass 2015", "Pr_30_59")]
    [InlineData("23.30.10.00", "", "23.30.10.00")]
    public void ReadsSystemAndCode(string raw, string system, string code)
    {
        Assert.Equal((system, code), CamelRoots.Core.Ids.IfcProperties.ClassificationCode(raw));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("[Uniclass]")]
    public void EmptyIsNothing(string raw)
    {
        Assert.Null(CamelRoots.Core.Ids.IfcProperties.ClassificationCode(raw));
    }
}
