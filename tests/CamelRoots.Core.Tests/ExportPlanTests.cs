using System.Collections.Generic;
using System.IO;
using System.Linq;
using CamelRoots.Core.Export;
using Xunit;

namespace CamelRoots.Core.Tests
{
    public class ExportPlanTests
    {
        private static List<ExportSource> Sources() => new List<ExportSource>
        {
            new ExportSource { Id = 1, Number = "A101", Name = "First Floor", Kind = SourceKind.Sheet, Size = "A1", Orientation = "Landscape", FileName = "A101 - First Floor" },
            new ExportSource { Id = 2, Number = "A102", Name = "Second Floor", Kind = SourceKind.Sheet, Size = "", FileName = "A102 - Second Floor" },
            new ExportSource { Id = 3, Name = "{3D}", Kind = SourceKind.View3D, FileName = "3D" },
            new ExportSource { Id = 4, Name = "Door Schedule", Kind = SourceKind.Schedule, FileName = "Door Schedule" },
        };

        [Fact]
        public void EachFormatTakesWhatItCan()
        {
            var q = ExportPlan.Build(Sources(), new[] { ExportKind.Dwg, ExportKind.Ifc, ExportKind.Pdf }, new PlanOptions());
            Assert.Equal(12, q.Count);
            // Tile order, not tick order.
            Assert.Equal(ExportKind.Pdf, q[0].Format);
            Assert.Equal(4, q.Count(x => x.Format == ExportKind.Pdf && !x.IsExcluded));
            Assert.True(q.Single(x => x.Format == ExportKind.Dwg && x.Source.Id == 4).IsExcluded);
            Assert.Equal(new long[] { 3 }, q.Where(x => x.Format == ExportKind.Ifc && !x.IsExcluded).Select(x => x.Source.Id));
            Assert.Equal(8, ExportPlan.FileCount(q));
        }

        [Fact]
        public void PaperOnlyForPrintedFormats()
        {
            var q = ExportPlan.Build(Sources(), new[] { ExportKind.Pdf, ExportKind.Dwg }, new PlanOptions());
            var pdf1 = q.First(x => x.Format == ExportKind.Pdf);
            Assert.Equal("A1", pdf1.Size);
            Assert.Equal("Landscape", pdf1.Orientation);
            Assert.Equal(ExportPlan.DefaultSize, q.First(x => x.Format == ExportKind.Pdf && x.Source.Id == 2).Size);
            var dwg = q.First(x => x.Format == ExportKind.Dwg);
            Assert.Equal("DWG", dwg.Size);
            Assert.Equal("-", dwg.Orientation);
        }

        [Fact]
        public void CombinedPdfIsOneFile()
        {
            var q = ExportPlan.Build(Sources(), new[] { ExportKind.Pdf }, new PlanOptions { CombinePdf = true, CombinedPdfName = "Issue: 03" });
            Assert.All(q, x => Assert.Equal("Issue- 03.pdf", x.RelativePath));
            Assert.Equal(1, ExportPlan.FileCount(q));
        }

        [Fact]
        public void SplitByFormatUsesSubfolders()
        {
            var q = ExportPlan.Build(Sources().Take(1).ToList(), new[] { ExportKind.Pdf, ExportKind.Dwg }, new PlanOptions { SplitByFormat = true });
            Assert.Equal(Path.Combine("PDF", "A101 - First Floor.pdf"), q[0].RelativePath);
            Assert.Equal(Path.Combine("DWG", "A101 - First Floor.dwg"), q[1].RelativePath);
        }

        [Fact]
        public void SameNamesGetNumbers()
        {
            var s = new List<ExportSource>
            {
                new ExportSource { Id = 1, Kind = SourceKind.Sheet, FileName = "Plan" },
                new ExportSource { Id = 2, Kind = SourceKind.Sheet, FileName = "plan" },
                new ExportSource { Id = 3, Kind = SourceKind.Sheet, FileName = "Bad/Name?" },
            };
            var q = ExportPlan.Build(s, new[] { ExportKind.Pdf, ExportKind.Dwg }, new PlanOptions());
            Assert.Equal(new[] { "Plan.pdf", "plan (2).pdf", "Bad-Name-.pdf", "Plan.dwg", "plan (2).dwg", "Bad-Name-.dwg" }, q.Select(x => x.RelativePath));
        }

        [Fact]
        public void DwfxAndImageExtensions()
        {
            var o = new PlanOptions { Dwfx = true, ImageExtension = "jpg" };
            Assert.Equal(".dwfx", ExportPlan.Extension(ExportKind.Dwf, o));
            Assert.Equal(".jpg", ExportPlan.Extension(ExportKind.Img, o));
            Assert.Equal("Portrait", ExportPlan.OrientationOf(594, 841));
        }

        [Fact]
        public void ReportListsEveryRow()
        {
            var q = ExportPlan.Build(Sources(), new[] { ExportKind.Nwc }, new PlanOptions());
            var path = Path.Combine(Path.GetTempPath(), "camelroots-report-" + System.Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                ExportPlan.WriteReport(path, q, new Dictionary<QueueItem, string> { [q[2]] = "Done" }, @"C:\Out");
                var rows = Xlsx.XlsxReader.ReadAllFile(path)[0].Rows;
                Assert.Equal(5, rows.Count);
                Assert.StartsWith("Excluded", rows[1][7]);
                Assert.Equal("Done", rows[3][7]);
            }
            finally { File.Delete(path); }
        }
    }
}
