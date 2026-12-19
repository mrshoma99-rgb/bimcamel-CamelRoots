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
            // Tool family hues for ribbon icons and each window's accent underline.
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

        private static ResourceDictionary? _sheet;

        public static ResourceDictionary Sheet
        {
            get
            {
                if (_sheet != null) return _sheet;
                var d = new ResourceDictionary();
                foreach (var (key, hex) in Palette) d[key] = Brush(hex);
                var bar = new LinearGradientBrush(Color("#0070C0"), Color("#0D83DA"), new Point(0, 0), new Point(1, 0));
                bar.Freeze();
                d["BrandBar"] = bar;
                _sheet = d;
                return d;
            }
        }

        public static void Apply(FrameworkElement element)
        {
            if (!element.Resources.MergedDictionaries.Contains(Sheet))
                element.Resources.MergedDictionaries.Add(Sheet);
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
