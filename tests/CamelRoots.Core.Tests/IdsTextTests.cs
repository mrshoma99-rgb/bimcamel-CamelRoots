using CamelRoots.Core.Ids;
using Xunit;

namespace CamelRoots.Core.Tests;

public class IdsTextTests
{
    private static IdsFacet Prop(string name, IdsValue? value = null, Cardinality c = Cardinality.Required, string? type = null) =>
        new IdsFacet { Kind = FacetKind.Property, PropertySet = IdsValue.Of("Pset_X"), Name = IdsValue.Of(name), Value = value, Cardinality = c, DataType = type };

    [Theory]
    [InlineData("IFCDOOR", "IfcDoor")]
    [InlineData("IFCBUILDINGELEMENTPROXY", "IfcBuildingElementProxy")]
    [InlineData("IFCWALLSTANDARDCASE", "IfcWallStandardCase")]
    [InlineData("IFCFOOBAR", "IfcFoobar")]
    [InlineData("IfcDoor", "IfcDoor")]
    [InlineData("IfcFooBar", "IfcFooBar")]
    [InlineData("", "")]
    public void EntityNames(string input, string expected) => Assert.Equal(expected, IdsText.EntityName(input));

    private static IdsSpecification Spec(int min, int? max)
    {
        var s = new IdsSpecification { MinOccurs = min, MaxOccurs = max };
        s.Applicability.Add(new IdsFacet { Kind = FacetKind.Entity, Name = IdsValue.Of("IFCDOOR") });
        return s;
    }

    [Fact]
    public void ApplicabilityForRequiredOptionalAndProhibited()
    {
        Assert.Equal("At least 1 element must exist where Entity is IfcDoor", IdsText.Applicability(Spec(1, null)));
        Assert.Equal("Elements where Entity is IfcDoor", IdsText.Applicability(Spec(0, null)));
        Assert.Equal("No element may exist where Entity is IfcDoor", IdsText.Applicability(Spec(0, 0)));
        var s = Spec(0, null);
        s.Applicability.Add(Prop("FireRating"));
        s.Applicability.Add(new IdsFacet { Kind = FacetKind.PartOf, Name = IdsValue.Of("IFCBUILDINGSTOREY") });
        Assert.Equal("Elements where Entity is IfcDoor and the \"FireRating\" property in Pset_X has a value and it is part of IfcBuildingStorey", IdsText.Applicability(s));
    }

    [Fact]
    public void RequirementSentences()
    {
        Assert.Equal("The \"Fire Rating\" property must contain a value.", IdsText.Requirement(Prop("Fire Rating")));
        var pat = new IdsValue(); pat.Patterns.Add("R.*");
        Assert.Equal("The \"Internal Face Color\" property must match the pattern \"R.*\".", IdsText.Requirement(Prop("Internal Face Color", pat)));
        var en = new IdsValue(); en.Enumeration.AddRange(new[] { "Wood", "Metal", "Steel" });
        Assert.Equal("The \"M\" property must be one of \"Wood\", \"Metal\" or \"Steel\".", IdsText.Requirement(Prop("M", en)));
        Assert.Equal("The \"B\" property must be set to True or False.", IdsText.Requirement(Prop("B", null, type: "IFCBOOLEAN")));
        Assert.Equal("The \"X\" property must be \"x\".", IdsText.Requirement(Prop("X", IdsValue.Of("x"))));
        Assert.Equal("The \"W\" property must be at least 250.", IdsText.Requirement(Prop("W", new IdsValue { MinInclusive = 250 })));
        Assert.Equal("The \"W\" property must be between 2 and 5.", IdsText.Requirement(Prop("W", new IdsValue { MinInclusive = 2, MaxInclusive = 5 })));
        Assert.Equal("The \"W\" property must be more than 0.", IdsText.Requirement(Prop("W", new IdsValue { MinExclusive = 0 })));
        Assert.Equal("The \"W\" property must be 5 characters long.", IdsText.Requirement(Prop("W", new IdsValue { Length = 5 })));
    }

    [Fact]
    public void OptionalAndProhibitedRequirements()
    {
        Assert.Equal("The \"X\" property may have any value.", IdsText.Requirement(Prop("X", null, Cardinality.Optional)));
        Assert.Equal("If the \"X\" property has a value, it must be \"a\".", IdsText.Requirement(Prop("X", IdsValue.Of("a"), Cardinality.Optional)));
        Assert.Equal("The \"X\" property must not have a value.", IdsText.Requirement(Prop("X", null, Cardinality.Prohibited)));
        Assert.Equal("The \"X\" property must not be \"x\".", IdsText.Requirement(Prop("X", IdsValue.Of("x"), Cardinality.Prohibited)));
        var attr = new IdsFacet { Kind = FacetKind.Attribute, Name = IdsValue.Of("Name") };
        Assert.Equal("The Name attribute must contain a value.", IdsText.Requirement(attr));
    }

    [Fact]
    public void ClassificationMaterialEntityPartOf()
    {
        var pat = new IdsValue(); pat.Patterns.Add("Pr_.*");
        var c = new IdsFacet { Kind = FacetKind.Classification, System = IdsValue.Of("Uniclass 2015"), Value = pat };
        Assert.Equal("The element must be classified in \"Uniclass 2015\" with a code that matches \"Pr_.*\".", IdsText.Requirement(c));
        Assert.Equal("The element must have a classification.", IdsText.Requirement(new IdsFacet { Kind = FacetKind.Classification }));
        Assert.Equal("The material must contain a value.", IdsText.Requirement(new IdsFacet { Kind = FacetKind.Material }));
        var en = new IdsValue(); en.Enumeration.AddRange(new[] { "Wood", "Steel" });
        Assert.Equal("The material must be one of \"Wood\" or \"Steel\".", IdsText.Requirement(new IdsFacet { Kind = FacetKind.Material, Value = en }));
        Assert.Equal("The entity must be IfcWall.", IdsText.Requirement(new IdsFacet { Kind = FacetKind.Entity, Name = IdsValue.Of("IFCWALL") }));
        Assert.Equal("The element must be part of IfcBuildingStorey.", IdsText.Requirement(new IdsFacet { Kind = FacetKind.PartOf, Name = IdsValue.Of("IFCBUILDINGSTOREY") }));
    }
}
