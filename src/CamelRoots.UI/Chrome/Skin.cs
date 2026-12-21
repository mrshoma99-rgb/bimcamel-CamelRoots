using System.Windows;
using System.Windows.Media;

namespace CamelRoots.UI
{
    /// <summary>
    /// The BIMCamel palette, as CamelWorks and the IFC Exporter ship it.
    ///
    /// Brushes are put into a window's resources by key and every control looks them up with
    /// SetResourceReference, so the palette lives in one place and a dark set can be swapped in
    /// without touching a screen. Built in code rather than from a XAML dictionary: one fewer
    /// thing that can fail to load across eight Revit releases and three runtimes.
    /// </summary>
    internal static class Skin
    {
        // (key, light). Values are the CamelWorks light palette.
        private static readonly (string Key, string Hex)[] Palette =
        {
            ("Accent", "#0070C0"),
            ("AccentHover", "#005A9C"),
            ("AccentPress", "#004A82"),
            // The primary button plate carries white text, so it darkens on hover in both themes.
            ("PlateHover", "#005A9C"),
            ("PlatePress", "#004A82"),
            ("AccentWash", "#E6F0FA"),
            ("Bg", "#EEF1F5"),
            ("Pane", "#F7F8FA"),
            ("Card", "#FFFFFF"),
            ("Card2", "#FBFCFD"),
            ("Text", "#1F2329"),
            ("Muted", "#5C646F"),
            ("Faint", "#767E89"),
            ("Bd", "#E1E5EA"),
            ("BdStrong", "#CDD3DA"),
            ("BtnBg", "#EDF0F4"),
            ("BtnBd", "#C6CDD6"),
            ("BtnHover", "#E2E7ED"),
            ("Field", "#FFFFFF"),
            ("FieldBd", "#B4BCC7"),
            ("Focus", "#2563EB"),
            ("Nav", "#EAEDF1"),
            ("NavActive", "#E6F0FA"),
            ("Hover", "#0F000000"),
            ("Select", "#DCEAF8"),
            ("OkBg", "#E4F6EC"), ("OkBd", "#B7E3C9"), ("Ok", "#1A8F4C"),
            ("AmberBg", "#FFF7E6"), ("AmberBd", "#FFE1A8"), ("AmberTx", "#8A5A00"),
            ("RedBg", "#FDECEC"), ("RedBd", "#F3C6C6"), ("RedTx", "#B3261E"),
            ("BlueBg", "#E0F2FE"), ("BlueBd", "#B6E1F8"), ("BlueTx", "#0B6C97"),
            // Parameter kinds, the same meaning as the colours in the exported workbook.
            ("KindInstance", "#1A8F4C"),
            ("KindType", "#B8860B"),
            ("KindReadOnly", "#B3261E"),
            // Tool family hues for ribbon icons and title strips: one hue per ribbon panel
            // (Data, Model, Views and Sheets, Site and Point Clouds, CamelRoots).
            ("Fam.Data", "#0369A1"),
            ("Fam.Views", "#4D7C0F"),
            ("Fam.Inspect", "#C2410C"),
            ("Fam.Model", "#6D46C8"),
            ("Fam.Home", "#57616C"),
            // Text and marks on a tool-coloured title strip. Every family hue keeps
            // white above 4.5:1; the softer tones are white at reduced alpha.
            ("OnFam", "#FFFFFF"),
            ("OnFamMuted", "#E0FFFFFF"),
            ("OnFamFaint", "#B8FFFFFF"),
        };

        // Dark overrides: the IFC Exporter's dark set. Keys not listed keep the light value
        // (family hues, which carry white text in both themes).
        private static readonly (string Key, string Hex)[] DarkPalette =
        {
            ("Accent", "#3AA0F0"), ("AccentHover", "#5BB3F5"), ("AccentPress", "#2A8AD6"), ("AccentWash", "#1F2D3D"),
            ("PlateHover", "#174F7C"), ("PlatePress", "#123F63"),
            ("Bg", "#15171B"), ("Pane", "#1C1F24"), ("Card", "#23272E"), ("Card2", "#262B32"),
            ("Text", "#E7EAEE"), ("Muted", "#9AA3AD"), ("Faint", "#8C95A0"),
            ("Bd", "#333941"), ("BdStrong", "#3D444D"),
            ("BtnBg", "#2B3138"), ("BtnBd", "#3D444D"), ("BtnHover", "#343B43"),
            ("Field", "#2B3138"), ("FieldBd", "#3D444D"), ("Focus", "#5BB3F5"),
            ("Nav", "#282D34"), ("NavActive", "#1F2D3D"), ("Hover", "#14FFFFFF"), ("Select", "#1F3A55"),
            ("OkBg", "#12301F"), ("OkBd", "#245638"), ("Ok", "#46C97E"),
            ("AmberBg", "#3A2F12"), ("AmberBd", "#5C4A1E"), ("AmberTx", "#F0C66A"),
            ("RedBg", "#3A1D1D"), ("RedBd", "#5C2B2B"), ("RedTx", "#F08C84"),
            ("BlueBg", "#152836"), ("BlueBd", "#274966"), ("BlueTx", "#7CC0F5"),
            ("KindInstance", "#46C97E"), ("KindType", "#E0B54A"), ("KindReadOnly", "#F08C84"),
        };

        private static ResourceDictionary? _light, _dark;

        /// <summary>True while the windows draw in the dark theme.</summary>
        public static bool IsDark { get; private set; }

        /// <summary>The sheet for the current theme.</summary>
        public static ResourceDictionary Sheet => IsDark ? DarkSheet : LightSheet;

        private static ResourceDictionary LightSheet => _light ??= Build(false);
        private static ResourceDictionary DarkSheet => _dark ??= Build(true);

        private static ResourceDictionary Build(bool dark)
        {
            var d = new ResourceDictionary();
            foreach (var (key, hex) in Palette) d[key] = Brush(hex);
            if (dark) foreach (var (key, hex) in DarkPalette) d[key] = Brush(hex);
            var bar = dark
                ? new LinearGradientBrush(Color("#1B5E92"), Color("#2277B8"), new Point(0, 0), new Point(1, 0))
                : new LinearGradientBrush(Color("#0070C0"), Color("#0D83DA"), new Point(0, 0), new Point(1, 0));
            bar.Freeze();
            d["BrandBar"] = bar;
            // Every tick box in a window draws from the palette.
            var check = new Style(typeof(System.Windows.Controls.CheckBox));
            check.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty, Ui.CheckTemplate()));
            d[typeof(System.Windows.Controls.CheckBox)] = check;
            d[typeof(System.Windows.Controls.RadioButton)] = Themed.Radio();
            d[typeof(System.Windows.Controls.Primitives.ScrollBar)] = Themed.ScrollBar();
            return d;
        }

        /// <summary>Pick the theme for windows opened from now on.</summary>
        public static void UseDark(bool dark) => IsDark = dark;

        public static void Apply(FrameworkElement element)
        {
            var md = element.Resources.MergedDictionaries;
            md.Remove(LightSheet);
            md.Remove(DarkSheet);
            md.Add(Sheet);
        }

        public static Brush Of(string key) => Sheet[key] as Brush ?? Brushes.Gray;

        public static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush(Color(hex));
            b.Freeze();
            return b;
        }

        public static Color Color(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    }
}
