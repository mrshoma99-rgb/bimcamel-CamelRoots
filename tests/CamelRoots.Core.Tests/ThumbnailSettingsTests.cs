using CamelRoots.Core.Thumbs;
using Xunit;

namespace CamelRoots.Core.Tests;

public class ThumbnailSettingsTests
{
    [Fact]
    public void DefaultsAndOptionLists()
    {
        var s = new ThumbnailSettings();
        Assert.Equal("Realistic", s.Default3D.DisplayStyle);
        Assert.Equal("Fine", s.Default3D.DetailLevel);
        Assert.Equal("3D View: Top, Front, Right", s.Default3D.ViewType);
        Assert.Equal("Hidden Line", s.Default2D.DisplayStyle);
        Assert.Equal("", s.Default2D.ViewType);
        Assert.Equal("Preview", s.ViewName);
        Assert.Equal(6, ThumbOptions.DisplayStyles.Length);
        Assert.Equal(new[] { "Coarse", "Medium", "Fine" }, ThumbOptions.DetailLevels);
        Assert.Contains("Plan", ThumbOptions.ViewTypes);
    }

    [Fact]
    public void ForPicksFirstCaseInsensitiveOverride()
    {
        var s = new ThumbnailSettings();
        s.Overrides.Add(new ThumbOverride { Categories = { "Doors" }, Look = new ThumbAppearance { ViewType = "Front", DisplayStyle = "Shaded", DetailLevel = "Medium" } });
        s.Overrides.Add(new ThumbOverride { Categories = { "doors" }, Look = new ThumbAppearance { ViewType = "Top" } });
        Assert.Equal("Front", s.For("DOORS", true).ViewType);
        Assert.Same(s.Default3D, s.For("Walls", true));
        Assert.Same(s.Default2D, s.For(null, false));
    }

    [Fact]
    public void TextRoundTripsWithSeparators()
    {
        var s = new ThumbnailSettings { ViewName = "Pre;view\nx", SaveImages = true, KeepAspect = true, ImageFolder = @"C:\a;b\imgs", SaveInPlace = false, OutputFolder = "/out/dir" };
        s.Default3D.DisplayStyle = "Shaded";
        s.Overrides.Add(new ThumbOverride { Categories = { "A|B", "C;D" }, Look = new ThumbAppearance { ViewType = "Front", DisplayStyle = "Wireframe", DetailLevel = "Coarse" } });
        var back = ThumbnailSettings.Parse(s.ToText());
        Assert.Equal(s.ToText(), back.ToText());
        Assert.Equal("Pre;view\nx", back.ViewName);
        Assert.Equal(new[] { "A|B", "C;D" }, back.Overrides[0].Categories);
        Assert.Equal(@"C:\a;b\imgs", back.ImageFolder);
        Assert.False(back.SaveInPlace);
        Assert.Equal("Shaded", back.Default3D.DisplayStyle);
    }

    [Fact]
    public void ParseIsTolerant()
    {
        var s = ThumbnailSettings.Parse("junk\nfuture=1\nsaveimages=1\n# c=1\n");
        Assert.True(s.SaveImages);
        Assert.Equal("Realistic", s.Default3D.DisplayStyle);
        Assert.Equal("Preview", ThumbnailSettings.Parse(null).ViewName);
    }

    [Fact]
    public void OutputAndBackupPaths()
    {
        var s = new ThumbnailSettings { SaveInPlace = true };
        Assert.Equal("/lib/Door.rfa", ThumbnailSettings.OutputPath("/lib/Door.rfa", s));
        s.SaveInPlace = false; s.OutputFolder = "/out";
        Assert.Equal(Path.Combine("/out", "Door.rfa"), ThumbnailSettings.OutputPath("/lib/Door.rfa", s));
        Assert.Equal(Path.Combine("/lib", "Door.backup.rfa"), ThumbnailSettings.BackupPath("/lib/Door.rfa"));
    }
}
