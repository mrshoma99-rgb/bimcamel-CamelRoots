using System.Collections.Generic;

namespace CamelRoots.Core.Styles
{
    /// <summary>
    /// The columns each Style Merge tab shows, besides Name, Instances and Replace With. The Revit side fills
    /// StyleEntry.Props with exactly these keys, in this order, so the grid and the model agree.
    /// </summary>
    public static class StyleColumns
    {
        public static IReadOnlyList<string> For(StyleKind kind) => kind switch
        {
            StyleKind.LineStyles => new[] { "Line Pattern", "Line Weight" },
            StyleKind.LinePatterns => new[] { "Pattern" },
            StyleKind.FilledRegions => new[] { "Foreground Pattern", "Background Pattern", "Line Weight" },
            StyleKind.FillPatterns => new[] { "Pattern Type", "Solid Fill", "Used In" },
            StyleKind.DimensionStyles => new[] { "Text Size", "Font" },
            StyleKind.TextStyles => new[] { "Font", "Text Size", "Width Factor", "Leader Arrowhead" },
            StyleKind.Materials => new[] { "Description", "Class", "Appearance Asset" },
            StyleKind.Families => new[] { "Types", "Placement" },
            _ => new string[0],
        };

        /// <summary>Kinds whose colour shows as a swatch column.</summary>
        public static bool HasColor(StyleKind kind) =>
            kind == StyleKind.LineStyles || kind == StyleKind.FilledRegions || kind == StyleKind.DimensionStyles || kind == StyleKind.TextStyles || kind == StyleKind.Materials;

        /// <summary>The Group column's header, where the kind has one.</summary>
        public static string? GroupHeader(StyleKind kind) => kind switch
        {
            StyleKind.Families => "Category",
            StyleKind.DimensionStyles => "Dimension Type",
            _ => null,
        };

        public static string Tab(StyleKind kind) => kind switch
        {
            StyleKind.LineStyles => "Line Styles",
            StyleKind.LinePatterns => "Line Patterns",
            StyleKind.FilledRegions => "Filled Regions",
            StyleKind.FillPatterns => "Fill Patterns",
            StyleKind.DimensionStyles => "Dimension Styles",
            StyleKind.TextStyles => "Text Styles",
            _ => kind.ToString(),
        };
    }
}
