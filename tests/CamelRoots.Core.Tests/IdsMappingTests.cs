using CamelRoots.Core.Ids;
using Xunit;

namespace CamelRoots.Core.Tests;

public class IdsMappingTests
{
    private static IdsFacet Prop(string set, string name, string? type = "IFCTEXT", IdsValue? v = null) =>
        new IdsFacet { Kind = FacetKind.Property, PropertySet = IdsValue.Of(set), Name = IdsValue.Of(name), DataType = type, Value = v };

    private static IdsSpecification Spec(string entity, params IdsFacet[] reqs)
    {
        var s = new IdsSpecification { Name = entity, MinOccurs = 1 };
        s.Applicability.Add(new IdsFacet { Kind = FacetKind.Entity, Name = IdsValue.Of(entity) });
        s.Requirements.AddRange(reqs);
        return s;
    }

    private static IdsDocument Doc()
    {
        var d = new IdsDocument { Title = "T" };
        d.Specifications.Add(Spec("IFCDOOR", Prop("Pset_DoorCommon", "FireRating"), Prop("CustomPset_Door", "Internal Face Color")));
        d.Specifications.Add(Spec("IFCWINDOW", Prop("CustomPset_Door", "Internal Face Color"), Prop("CustomPset_Win", "Tint", "IFCBOOLEAN")));
        return d;
    }

    [Fact]
    public void ExporterFilledPropertyIsDefaultAndNeedsNoParameter()
    {
        var m = IdsMapping.From(Doc());
        m.Rows[1].ExporterFills = true;
        Assert.Equal(MapState.Default, m.Rows[1].State);
        Assert.DoesNotContain(IdsParamPlan.For(m, _ => new string[0]), r => r.Id == m.Rows[1].Id);
    }

    [Fact]
    public void FromBuildsRowsAndSkipsDuplicates()
    {
        var m = IdsMapping.From(Doc());
        Assert.Equal(4, m.Rows.Count); // different entities -> different keys
        Assert.Equal("1.1", m.Rows[0].Id);
        Assert.Equal("IfcDoor", m.Rows[0].Entity);
        Assert.Equal(MapState.Default, m.Rows[0].State);
        Assert.Equal("<Default> - FireRating", m.Rows[0].Shown);
        Assert.Equal(MapState.NotMapped, m.Rows[1].State);
        Assert.Equal("Not mapped", m.Rows[1].Shown);
        Assert.Equal("pset_doorcommon|firerating|ifcdoor", m.Rows[0].Key);
        Assert.Equal(3, m.Count(MapState.NotMapped));
    }

    [Fact]
    public void FindSaveLoadRoundTrip()
    {
        var m = IdsMapping.From(Doc());
        var row = m.Find("customPset_door", "internal face color", "IFCDOOR");
        Assert.NotNull(row);
        Assert.Equal("1.2", row!.Id);
        Assert.Null(m.Find("CustomPset_Door", "Internal Face Color", "IFCWALL"));
        row.Parameter = "Comments";
        var text = m.Save();
        Assert.Equal("custompset_door|internal face color|ifcdoor\tComments\n", text);
        var m2 = IdsMapping.From(Doc());
        m2.Load(text + "garbage line\nunknown|x|y\tFoo\n");
        Assert.Equal("Comments", m2.Rows[1].Parameter);
        Assert.Equal(MapState.Mapped, m2.Rows[1].State);
        Assert.Equal("Comments", m2.Rows[1].Shown);
        Assert.Equal(1, m2.Count(MapState.Mapped));
    }

    [Fact]
    public void ApplyCopiesMappedValues()
    {
        var m = IdsMapping.From(Doc());
        m.Rows[1].Parameter = "Comments";
        var door = new IdsElement { Id = 1, Entity = "IFCDOOR" };
        door.Raw["Comments"] = "Red";
        var wall = new IdsElement { Id = 2, Entity = "IFCWALL" };
        wall.Raw["Comments"] = "Blue";
        m.Apply(door); m.Apply(wall);
        Assert.Equal("Red", door.Properties["CustomPset_Door"]["Internal Face Color"]);
        Assert.Empty(wall.Properties);
    }

    [Fact]
    public void PerRequirementResultsAndNotMapped()
    {
        var doc = new IdsDocument();
        doc.Specifications.Add(Spec("IFCDOOR", Prop("Pset_DoorCommon", "FireRating"), Prop("CustomPset_Door", "Color")));
        IdsElement Door(long id, string? fire, string? comments)
        {
            var e = new IdsElement { Id = id, Entity = "IFCDOOR" };
            if (fire != null) e.Property("Pset_DoorCommon", "FireRating", fire);
            if (comments != null) e.Raw["Comments"] = comments;
            return e;
        }
        var els = new[] { Door(1, "EI30", null), Door(2, null, null), Door(3, "EI60", null) };

        var plain = IdsChecker.Check(doc, els, null)[0];
        Assert.Equal(new long[] { 1, 3 }, plain.Requirements[0].PassedIds);
        Assert.Equal(new long[] { 2 }, plain.Requirements[0].FailedIds);
        Assert.Equal("2 passed \u00B7 1 failed", plain.Requirements[0].Result);
        Assert.Equal(IdsStatus.Fail, plain.Requirements[1].Status);

        var mapping = IdsMapping.From(doc);
        var r = IdsChecker.Check(doc, els, mapping)[0];
        Assert.Equal(IdsStatus.NotMapped, r.Requirements[1].Status);
        Assert.Equal("Parameter not mapped", r.Requirements[1].Result);
        Assert.Equal(IdsStatus.Fail, r.State); // door 2 lacks FireRating
        Assert.Equal(new long[] { 1, 3 }, r.PassedIds);
        Assert.Equal(new long[] { 2 }, r.FailedIds);
        Assert.Equal(new long[] { 1, 2, 3 }, r.ApplicableIds);
        Assert.Equal("2 passed \u00B7 1 failed", r.Result);

        var ok = IdsChecker.Check(doc, new[] { els[0], els[2] }, mapping)[0];
        Assert.Equal(IdsStatus.NotMapped, ok.State);

        mapping.Rows[1].Parameter = "Comments";
        var mapped = IdsChecker.Check(doc, new[] { Door(1, "EI30", "Red"), Door(2, "EI30", null) }, mapping)[0];
        Assert.Equal(IdsStatus.Fail, mapped.State);
        Assert.Equal(new long[] { 1 }, mapped.Requirements[1].PassedIds);
        Assert.Equal(new long[] { 2 }, mapped.Requirements[1].FailedIds);
    }

    [Fact]
    public void SpecStates()
    {
        var doc = new IdsDocument();
        var optional = Spec("IFCWALL", Prop("Pset_WallCommon", "IsExternal"));
        optional.MinOccurs = 0;
        doc.Specifications.Add(optional);
        doc.Specifications.Add(Spec("IFCWALL", Prop("Pset_WallCommon", "IsExternal")));
        var wall = new IdsElement { Id = 1, Entity = "IFCDOOR" };
        var res = IdsChecker.Check(doc, new[] { wall }, null);
        Assert.Equal(IdsStatus.NotApplicable, res[0].State);
        Assert.Equal(IdsStatus.Fail, res[1].State);
        var w = new IdsElement { Id = 2, Entity = "IFCWALL" };
        w.Property("Pset_WallCommon", "IsExternal", "True");
        Assert.Equal(IdsStatus.Pass, IdsChecker.Check(doc, new[] { w }, null)[1].State);
        Assert.Equal("Pass", IdsChecker.Check(doc, new[] { w }, null)[1].Status);
    }

    [Fact]
    public void PsetFileText()
    {
        var m = IdsMapping.From(Doc());
        m.Rows[1].Parameter = "Comments";   // CustomPset_Door / IfcDoor
        m.Rows[2].Parameter = "Mark";       // CustomPset_Door / IfcWindow
        m.Rows[3].Parameter = "Tint Yes";   // CustomPset_Win / IfcWindow, Boolean
        var expected =
            "# User Defined PropertySet Definition File\n" +
            "# Written by BIMCamel CamelRoots from an IDS mapping\n" +
            "#\n" +
            "PropertySet:\tCustomPset_Door\tI\tIfcDoor,IfcWindow\n" +
            "\tInternal Face Color\tText\tComments\n" +
            "PropertySet:\tCustomPset_Win\tI\tIfcWindow\n" +
            "\tTint\tBoolean\tTint Yes\n";
        Assert.Equal(expected, IdsPsetFile.Write(m));
    }

    [Theory]
    [InlineData("IFCLABEL", "Label", "Text")]
    [InlineData("IFCBOOLEAN", "Boolean", "YesNo")]
    [InlineData("IFCLOGICAL", "Logical", "YesNo")]
    [InlineData("IFCCOUNTMEASURE", "Integer", "Integer")]
    [InlineData("IFCNUMERICMEASURE", "Real", "Number")]
    [InlineData("IFCPOSITIVERATIOMEASURE", "PositiveRatio", "Number")]
    [InlineData("IFCLENGTHMEASURE", "Length", "Length")]
    [InlineData("IFCPOSITIVELENGTHMEASURE", "PositiveLength", "Length")]
    [InlineData("IFCAREAMEASURE", "Area", "Area")]
    [InlineData("IFCVOLUMEMEASURE", "Volume", "Volume")]
    [InlineData("IFCPLANEANGLEMEASURE", "PlaneAngle", "Angle")]
    [InlineData("IFCTHERMALTRANSMITTANCEMEASURE", "ThermalTransmittance", "Text")]
    [InlineData("", "Text", "Text")]
    public void TypeTables(string ids, string exporter, string revit)
    {
        Assert.Equal(exporter, IdsPsetFile.ExporterType(ids));
        Assert.Equal(revit, IdsParamPlan.RevitType(ids));
    }

    [Fact]
    public void ParamPlanListsUnmappedRows()
    {
        var m = IdsMapping.From(Doc());
        m.Rows[2].Parameter = "Mark";
        var plan = IdsParamPlan.For(m, e => e == "IFCDOOR" ? new[] { "Doors" } : new[] { "Windows" });
        Assert.Equal(new[] { "1.2", "2.2" }, plan.Select(p => p.Id));
        Assert.Equal("Internal Face Color", plan[0].Name);
        Assert.Equal(new[] { "Doors" }, plan[0].Categories);
        Assert.Equal("YesNo", plan[1].RevitType);
        Assert.Equal(new[] { "Windows" }, plan[1].Categories);
        Assert.True(plan[0].Create);
        Assert.Equal("Other", plan[0].Group);
    }
}
