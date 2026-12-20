using System.Collections.Generic;
using CamelRoots.Core.Tables;
using CamelRoots.Core.Xlsx;

namespace CamelRoots.Studio
{
    /// <summary>Formatted workbooks held in memory, for the Table Import screens.</summary>
    internal static class DemoBooks
    {
        public static StyledWorkbook DoorTypes()
        {
            var b = new StyledWorkbook();
            b.Sheets.Add(Sheet("Doors", new[]
            {
                new[] { "Door type", "Leaf width", "Leaf height", "Fire rating", "Ironmongery set", "Finish" },
                new[] { "D01 Single flush", "926", "2040", "FD30", "IS-01", "Painted white" },
                new[] { "D02 Single flush vision", "926", "2040", "FD30S", "IS-02", "Painted white" },
                new[] { "D03 Double glass", "2 x 826", "2340", "", "IS-05", "Anodised aluminium" },
                new[] { "D04 Riser door", "626", "2040", "FD60", "IS-09", "Primed" },
            }, "D9D9D9"));
            var fin = Sheet("Finishes", new[]
            {
                new[] { "Room", "Floor", "Base", "Walls", "Ceiling" },
                new[] { "Office", "Carpet tile", "Timber", "Paint, white", "Mineral fibre" },
                new[] { "Corridor", "Vinyl sheet", "Vinyl coved", "Paint, grey", "Plasterboard" },
                new[] { "Toilet", "Ceramic tile", "Ceramic coved", "Ceramic tile", "MR board" },
            }, "DDEBF7");
            b.Sheets.Add(fin);
            b.Names["FinishTable"] = ("Finishes", new CellRange(0, 0, 3, 4));
            b.Names["FinishHeader"] = ("Finishes", new CellRange(0, 0, 0, 4));
            return b;
        }

        public static StyledWorkbook Windows()
        {
            var b = new StyledWorkbook();
            var w = Sheet("Windows", new[]
            {
                new[] { "Mark", "Width", "Height", "Sill", "U-value", "Glazing" },
                new[] { "W01", "1200", "1500", "900", "1.2", "Double, low-e" },
                new[] { "W02", "600", "1500", "900", "1.2", "Double, low-e" },
                new[] { "W03", "2400", "2100", "150", "1.1", "Triple" },
            }, "E2EFDA");
            w.PrintArea = new CellRange(0, 0, 3, 5);
            b.Sheets.Add(w);
            b.Sheets.Add(Sheet("Glazing", new[]
            {
                new[] { "Type", "Build-up", "g-value" },
                new[] { "Double, low-e", "6-16Ar-6", "0.42" },
                new[] { "Triple", "4-12Ar-4-12Ar-4", "0.38" },
            }, "FFF2CC"));
            return b;
        }

        private static StyledSheet Sheet(string name, string[][] rows, string headFill)
        {
            var s = new StyledSheet(name);
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    var cell = new StyledCell { Text = rows[r][c].Length == 0 ? null : rows[r][c], FontName = "Arial", FontSize = r == 0 ? 10 : 9, Bold = r == 0, Fill = r == 0 ? headFill : null };
                    cell.Left.Line = cell.Right.Line = cell.Top.Line = cell.Bottom.Line = BorderLine.Thin;
                    if (r == 0) cell.Bottom.Line = BorderLine.Medium;
                    s.Cells[((long)r << 20) | (uint)c] = cell;
                    s.ColumnWidths[c] = c == 0 ? 24 : 14;
                }
            return s;
        }
    }
}
