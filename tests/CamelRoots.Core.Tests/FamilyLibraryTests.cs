using System.Collections.Generic;
using System.IO;
using System.Linq;
using CamelRoots.Core.Families;
using CamelRoots.Core.Naming;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class FamilyLibraryTests
    {
        [Fact]
        public void PlansCategoryFoldersAndFlagsClashesAndLongPaths()
        {
            var rows = new List<ExportTarget>
            {
                new ExportTarget { Name = "Door: Single", Category = "Doors", Folder = "/lib" },
                new ExportTarget { Name = "Door: Single", Category = "Doors", Folder = "/lib" },
                new ExportTarget { Name = new string('x', 300), Category = "Windows", Folder = "/lib" },
                new ExportTarget { Name = "Chair", Category = "Furniture", Folder = "/lib", Link = "Arch.rvt" },
            };
            FamilyLibrary.Plan(rows, true);
            Assert.Equal(Path.Combine("/lib", "Doors", "Door_ Single.rfa"), rows[0].Path);
            Assert.True(rows[0].Clash && rows[1].Clash);
            Assert.True(rows[2].TooLong);
            Assert.Equal(Path.Combine("/lib", "Arch.rvt", "Furniture", "Chair.rfa"), rows[3].Path);
            FamilyLibrary.SplitClashes(rows);
            Assert.EndsWith("Door_ Single (2).rfa", rows[1].Path);
            Assert.False(rows[0].Clash);
        }

        [Fact]
        public void VersionedName() =>
            Assert.Equal(Path.Combine("/lib", "Door (Revit 2023).rfa"), FamilyLibrary.Versioned(Path.Combine("/lib", "Door.rfa"), 2023));

        [Fact]
        public void BackupsMoveAndKeepTheNewest()
        {
            var beside = new[] { "/l/Door.0003.rfa", "/l/Door.0004.rfa", "/l/Doorway.0001.rfa", "/l/Door.rfa" };
            var kept = new[] { "/l/zBackup/Door.0001.rfa", "/l/zBackup/Door.0002.rfa" };
            var (del, move) = FamilyLibrary.Backups("/l/Door.rfa", beside, kept, false, 3);
            Assert.Equal(new[] { "/l/zBackup/Door.0001.rfa" }, del);
            Assert.Equal(new[] { "/l/Door.0003.rfa", "/l/Door.0004.rfa" }, move);
            var (del2, move2) = FamilyLibrary.Backups("/l/Door.rfa", beside, kept, true, 3);
            Assert.Equal(4, del2.Count);
            Assert.Empty(move2);
        }

        [Fact]
        public void ScansToTheDepthAndSkipsBackups()
        {
            var root = Path.Combine(Path.GetTempPath(), "cr-lib-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "Doors", "Fire"));
            Directory.CreateDirectory(Path.Combine(root, "zBackup"));
            File.WriteAllText(Path.Combine(root, "Top.rfa"), "");
            File.WriteAllText(Path.Combine(root, "Doors", "Single.rfa"), "");
            File.WriteAllText(Path.Combine(root, "Doors", "Single.0001.rfa"), "");
            File.WriteAllText(Path.Combine(root, "Doors", "Fire", "Deep.rfa"), "");
            File.WriteAllText(Path.Combine(root, "zBackup", "Old.rfa"), "");
            try
            {
                var one = FamilyLibrary.Scan(new[] { root }, 1);
                Assert.Equal(new[] { "Top", "Single" }, one.Select(e => e.FileName));
                Assert.Equal("Doors", one[1].Folder);
                Assert.Equal(3, FamilyLibrary.Scan(new[] { root }, 2).Count);
                Assert.Single(FamilyLibrary.Scan(new[] { root }, 0));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void PrefsRoundTrip()
        {
            var p = new LibraryPrefs { DeleteBackups = true, MaxBackups = 5, GroupByCategory = false, SubfolderDepth = 3 };
            p.Repositories.Add(@"C:\Lib");
            var q = LibraryPrefs.Parse(p.Write());
            Assert.True(q.DeleteBackups);
            Assert.Equal(5, q.MaxBackups);
            Assert.False(q.GroupByCategory);
            Assert.Equal(3, q.SubfolderDepth);
            Assert.Equal(@"C:\Lib", Assert.Single(q.Repositories));
            Assert.Equal(999, LibraryPrefs.Parse("maxBackups=5000").MaxBackups);
        }

        [Fact]
        public void WorksetRulesPickTheFirstMatchAndRoundTrip()
        {
            var rules = new List<WorksetRule>
            {
                new WorksetRule { Category = "Doors", Field = "Family Name", Op = RuleOp.Contains, Value = "fire", Workset = "A-Doors-Fire" },
                new WorksetRule { Category = "Doors", Workset = "A-Doors" },
            };
            Assert.Equal("A-Doors-Fire", WorksetRules.Pick(rules, "Doors", new Dictionary<string, string> { ["Family Name"] = "Fire Door 60" }));
            Assert.Equal("A-Doors", WorksetRules.Pick(rules, "Doors", new Dictionary<string, string> { ["Family Name"] = "Single" }));
            Assert.Null(WorksetRules.Pick(rules, "Walls", new Dictionary<string, string>()));
            var back = WorksetRules.Read(WorksetRules.Write(rules));
            Assert.Equal(2, back.Count);
            Assert.Equal(RuleOp.Contains, back[0].Op);
        }

        [Fact]
        public void HealthStatus()
        {
            var r = new HealthResult();
            Assert.Equal(Families.HealthStatus.Valid, r.Status);
            FamilyHealth.Basics(r, true, true, 0, "Type 1");
            Assert.Equal(Families.HealthStatus.Warning, r.Status);
            FamilyHealth.Basics(r, false, true, 0, "Type 1");
            Assert.Equal(Families.HealthStatus.Invalid, r.Status);
            Assert.Equal(2, r.Messages.Count());
        }

        [Theory]
        [InlineData("M_Door", "M_", "D_", true, "D_Door")]
        [InlineData("m_door m_x", "M_", "D_", false, "D_door D_x")]
        [InlineData("m_door", "M_", "D_", true, "m_door")]
        public void Replace(string name, string find, string with, bool matchCase, string expected) =>
            Assert.Equal(expected, NameEdits.Replace(name, find, with, matchCase));

        [Fact]
        public void PrefixSuffixOnceAndCase()
        {
            Assert.Equal("BC_Door", NameEdits.PrefixOnce(NameEdits.PrefixOnce("Door", "BC_"), "BC_"));
            Assert.Equal("Door_v2", NameEdits.SuffixOnce(NameEdits.SuffixOnce("Door", "_v2"), "_v2"));
            Assert.Equal("Single Flush Door", NameEdits.ToCase("single FLUSH door", NameCase.Proper));
            Assert.Equal("DOOR", NameEdits.ToCase("Door", NameCase.Upper));
        }
    }
}
