using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CamelRoots.Core.Frame;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class FrameTests
    {
        private static string TempFolder() => Path.Combine(Path.GetTempPath(), "cr-profiles-" + Guid.NewGuid().ToString("N"));

        [Fact]
        public void ProfilesSaveLoadAndRemember()
        {
            var dir = TempFolder();
            var s = new ProfileStore("Batch Export", dir);
            Assert.Empty(s.Names);
            Assert.True(s.Save("Issue set", new Dictionary<string, string> { ["format.pdf"] = "1", ["folder"] = @"C:\Out\%UserName%", ["a=b"] = "x" }));
            Assert.True(s.Save("Coordination", new Dictionary<string, string> { ["format.nwc"] = "1" }));
            s.Use("Issue set");

            var back = new ProfileStore("Batch Export", dir);
            Assert.Equal(new[] { "Coordination", "Issue set" }, back.Names);
            Assert.Equal("Issue set", back.Last);
            Assert.Equal(@"C:\Out\%UserName%", back.Get("issue SET")!["folder"]);
            Assert.Equal("x", back.Get("Issue set")!["a=b"]);
        }

        [Fact]
        public void ProfilesReplaceDeleteAndKeepOneLine()
        {
            var s = new ProfileStore("Data Link", TempFolder());
            s.Save("A", new Dictionary<string, string> { ["k"] = "1" });
            s.Save("a", new Dictionary<string, string> { ["k"] = "two\r\nlines" });
            Assert.Single(s.Names);
            Assert.Equal("two  lines", s.Get("A")!["k"]);
            s.Use("A");
            s.Delete("A");
            Assert.Empty(s.Names);
            Assert.Equal("", s.Last);
        }

        [Fact]
        public void ProfilesExportAndImport()
        {
            var a = new ProfileStore("Sheet Maker", TempFolder());
            a.Save("Office", new Dictionary<string, string> { ["titleblock"] = "A1 Landscape" });
            var file = Path.Combine(TempFolder() + "-x.ini");
            a.Export("Office", file);

            var b = new ProfileStore("Sheet Maker", TempFolder());
            Assert.Equal(new[] { "Office" }, b.Import(file));
            Assert.Equal("A1 Landscape", b.Get("Office")!["titleblock"]);

            var other = new ProfileStore("Data Link", TempFolder());
            Assert.Throws<InvalidDataException>(() => other.Import(file));
        }

        [Fact]
        public void ProfilesSurviveAMissingOrBadFile()
        {
            var dir = TempFolder();
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "renumber.ini"), "junk\n[]\n= nothing\n[Ok]\nk = v\n");
            var s = new ProfileStore("Renumber", dir);
            Assert.Equal(new[] { "Ok" }, s.Names);
            Assert.Throws<ArgumentException>(() => s.Save("  ", new Dictionary<string, string>()));
        }

        [Theory]
        [InlineData("OST_Walls", Disciplines.Architecture)]
        [InlineData("OST_DoorTags", Disciplines.Architecture)]
        [InlineData("OST_StructuralFraming", Disciplines.Structure)]
        [InlineData("OST_StructuralFramingTags", Disciplines.Structure)]
        [InlineData("OST_DuctCurves", Disciplines.Mechanical)]
        [InlineData("OST_PipeFitting", Disciplines.Piping)]
        [InlineData("OST_LightingFixtures", Disciplines.Electrical)]
        [InlineData("OST_CableTrayRun", Disciplines.Electrical)]
        [InlineData("OST_BridgeDecks", Disciplines.Infrastructure)]
        [InlineData("OST_Levels", Disciplines.General)]
        [InlineData("", Disciplines.General)]
        public void NamesTheDiscipline(string builtIn, string discipline) => Assert.Equal(discipline, Disciplines.Of(builtIn));

        [Fact]
        public void DisciplineFilter()
        {
            Assert.True(Disciplines.Shows(Disciplines.All, Disciplines.Piping));
            Assert.True(Disciplines.Shows("", Disciplines.Piping));
            Assert.False(Disciplines.Shows(Disciplines.Structure, Disciplines.Piping));
            Assert.Equal(Disciplines.All, Disciplines.Choices[0]);
        }

        [Fact]
        public void StagedValuesTrackState()
        {
            var v = new StagedValues(new Dictionary<string, string> { ["Number"] = "A101", ["Name"] = "Plan" });
            Assert.Equal(StageState.Unchanged, v.State);
            v["Name"] = "Ground Floor";
            Assert.Equal(StageState.Modified, v.State);
            Assert.Equal(new[] { "Name" }, v.ChangedKeys().ToArray());
            v["Name"] = "Plan";
            Assert.Equal(StageState.Unchanged, v.State);
            v["Name"] = "X";
            v.Accept();
            Assert.Equal(StageState.Unchanged, v.State);
            Assert.Equal("X", v.Original("Name"));
            v.MarkedForDelete = true;
            Assert.Equal(StageState.ToDelete, v.State);
            v.Revert();
            Assert.Equal(StageState.Unchanged, v.State);
            Assert.Equal(StageState.ToCreate, new StagedValues(isNew: true).State);
        }

        [Fact]
        public void CountsStages()
        {
            var c = StageCounts.Of(new[]
            {
                (StageState.Unchanged, false), (StageState.Unchanged, true), (StageState.Modified, true),
                (StageState.ToCreate, false), (StageState.ToDelete, false),
            });
            Assert.Equal(5, c.Total);
            Assert.Equal(2, c.Selected);
            Assert.Equal(2, c.Unchanged);
            Assert.Equal(1, c.Modified);
            Assert.Equal(1, c.ToCreate);
            Assert.Equal(1, c.ToDelete);
            Assert.True(c.HasChanges);
            Assert.False(StageCounts.Of(new[] { (StageState.Unchanged, true) }).HasChanges);
        }

        [Fact]
        public void WindowPlaceRoundTripsAndFits()
        {
            var p = new WindowPlace(100.4, 50, 1200, 800, true);
            var back = WindowPlace.Parse(p.Write())!.Value;
            Assert.Equal(100, back.Left);
            Assert.True(back.Maximized);
            Assert.Null(WindowPlace.Parse("1,2,3"));
            Assert.Null(WindowPlace.Parse("1,2,30,40"));
            Assert.Null(WindowPlace.Parse("a,b,c,d"));

            // Saved on a second screen that is gone: brought back inside the remaining one.
            var gone = new WindowPlace(2500, 300, 1200, 800, false).Fit(0, 0, 1920, 1040, 760, 480);
            Assert.Equal(720, gone.Left);
            Assert.Equal(240, gone.Top); // 300 + 800 would run past the bottom
            // Larger than the screen: shrunk to fit.
            var big = new WindowPlace(-50, -50, 3000, 2000, false).Fit(0, 0, 1366, 728, 760, 480);
            Assert.Equal(0, big.Left);
            Assert.Equal(1366, big.Width);
            Assert.Equal(728, big.Height);
        }
    }
}

namespace CamelRoots.Core.Tests
{
    public class OrderingTests
    {
        [Theory]
        [InlineData(Ordering.Top, new[] { 2, 4 }, new[] { 2, 4, 0, 1, 3 })]
        [InlineData(Ordering.Bottom, new[] { 0, 2 }, new[] { 1, 3, 4, 0, 2 })]
        [InlineData(Ordering.Up, new[] { 2, 4 }, new[] { 0, 2, 1, 4, 3 })]
        [InlineData(Ordering.Up, new[] { 0, 1, 3 }, new[] { 0, 1, 3, 2, 4 })]
        [InlineData(Ordering.Down, new[] { 0, 2 }, new[] { 1, 0, 3, 2, 4 })]
        [InlineData(Ordering.Down, new[] { 3, 4 }, new[] { 0, 1, 2, 3, 4 })]
        [InlineData(Ordering.Up, new int[0], new[] { 0, 1, 2, 3, 4 })]
        public void MovesPickedRows(int how, int[] picked, int[] expected) =>
            Assert.Equal(expected, Ordering.Move(5, picked, how));
    }
}
