using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Text;

namespace CamelRoots.Core.Filtering
{
    /// <summary>An sRGB colour.</summary>
    public readonly struct Rgb
    {
        public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
        public byte R { get; }
        public byte G { get; }
        public byte B { get; }
        public string Hex => "#" + R.ToString("X2") + G.ToString("X2") + B.ToString("X2");
        public override string ToString() => Hex;
    }

    /// <summary>
    /// Colour-by-value: one distinct colour per parameter value, assigned in natural value order
    /// so that the same set of values always gets the same colours.
    /// </summary>
    public static class ValueColors
    {
        /// <summary>Twelve hues that stay apart on a white or dark Revit background, then a lighter pass.</summary>
        public static readonly Rgb[] Palette =
        {
            new Rgb(0x25, 0x63, 0xEB), new Rgb(0xEA, 0x58, 0x0C), new Rgb(0x16, 0xA3, 0x4A), new Rgb(0xDC, 0x26, 0x26),
            new Rgb(0x93, 0x33, 0xEA), new Rgb(0x0D, 0x94, 0x88), new Rgb(0xCA, 0x8A, 0x04), new Rgb(0xDB, 0x27, 0x77),
            new Rgb(0x57, 0x53, 0x4E), new Rgb(0x02, 0x84, 0xC7), new Rgb(0x65, 0xA3, 0x0D), new Rgb(0x7C, 0x2D, 0x12),
            new Rgb(0x93, 0xC5, 0xFD), new Rgb(0xFD, 0xBA, 0x74), new Rgb(0x86, 0xEF, 0xAC), new Rgb(0xFC, 0xA5, 0xA5),
            new Rgb(0xD8, 0xB4, 0xFE), new Rgb(0x5E, 0xEA, 0xD4), new Rgb(0xFD, 0xE0, 0x47), new Rgb(0xF9, 0xA8, 0xD4),
        };

        /// <summary>The colour for "no value", kept out of the palette so it never collides.</summary>
        public static readonly Rgb Empty = new Rgb(0xB4, 0xBC, 0xC5);

        /// <summary>Distinct values, naturally sorted, each with its colour. Empty values map to <see cref="Empty"/>.</summary>
        public static List<KeyValuePair<string, Rgb>> Assign(IEnumerable<string?> values)
        {
            var distinct = new HashSet<string>(StringComparer.Ordinal);
            bool hasEmpty = false;
            foreach (var v in values)
            {
                if (string.IsNullOrWhiteSpace(v)) hasEmpty = true;
                else distinct.Add(v!.Trim());
            }

            var sorted = new List<string>(distinct);
            sorted.Sort(NaturalComparer.Instance);

            var result = new List<KeyValuePair<string, Rgb>>(sorted.Count + 1);
            for (int i = 0; i < sorted.Count; i++)
                result.Add(new KeyValuePair<string, Rgb>(sorted[i], At(i)));
            if (hasEmpty) result.Add(new KeyValuePair<string, Rgb>(string.Empty, Empty));
            return result;
        }

        /// <summary>The i-th colour; past the palette, hues are generated around the colour wheel.</summary>
        public static Rgb At(int i)
        {
            if (i < 0) i = 0;
            if (i < Palette.Length) return Palette[i];
            // Golden-angle hue steps give well-spread colours for any count.
            double hue = (i * 137.508) % 360.0;
            return FromHsl(hue, 0.65, (i / Palette.Length) % 2 == 0 ? 0.45 : 0.62);
        }

        public static Rgb FromHsl(double h, double s, double l)
        {
            double c = (1 - Math.Abs(2 * l - 1)) * s;
            double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
            double m = l - c / 2;
            double r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return new Rgb(ToByte(r + m), ToByte(g + m), ToByte(b + m));
        }

        private static byte ToByte(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v * 255)));
    }
}

namespace CamelRoots.Core.Filtering
{
    /// <summary>Two-colour ramps for the Visualize tab's gradient option, and random palettes.</summary>
    public sealed class ColorRamp
    {
        public ColorRamp(string name, Rgb from, Rgb to) { Name = name; From = from; To = to; }
        public string Name { get; }
        public Rgb From { get; }
        public Rgb To { get; }

        public static readonly ColorRamp[] Defaults =
        {
            new ColorRamp("Blue to Red", new Rgb(0x2B, 0x6C, 0xD8), new Rgb(0xD8, 0x3A, 0x2B)),
            new ColorRamp("Green to Red", new Rgb(0x2E, 0xA0, 0x4A), new Rgb(0xD8, 0x3A, 0x2B)),
            new ColorRamp("Light to Dark Blue", new Rgb(0xC6, 0xDB, 0xF5), new Rgb(0x0B, 0x2E, 0x6B)),
            new ColorRamp("Yellow to Purple", new Rgb(0xF5, 0xD0, 0x2B), new Rgb(0x6B, 0x2E, 0xA8)),
        };

        /// <summary>The colour at t in [0, 1], blended in RGB.</summary>
        public Rgb At(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            byte L(byte a, byte b) => (byte)Math.Round(a + (b - a) * t);
            return new Rgb(L(From.R, To.R), L(From.G, To.G), L(From.B, To.B));
        }

        /// <summary>
        /// Colours for the given values in order. Numbers are placed by their value between the
        /// smallest and largest; when any value is not a number they are spread evenly by position.
        /// </summary>
        public List<Rgb> Spread(IReadOnlyList<string> values)
        {
            var result = new List<Rgb>(values.Count);
            if (values.Count == 0) return result;
            var nums = new double[values.Count];
            bool allNumbers = true;
            for (int i = 0; i < values.Count; i++)
                if (!Numbers.TryParse(values[i], out nums[i])) { allNumbers = false; break; }
            if (allNumbers)
            {
                double min = nums.Min(), max = nums.Max();
                foreach (var n in nums) result.Add(At(max - min < 1e-12 ? 0 : (n - min) / (max - min)));
            }
            else
                for (int i = 0; i < values.Count; i++) result.Add(At(values.Count == 1 ? 0 : (double)i / (values.Count - 1)));
            return result;
        }

        /// <summary>Distinct random-looking colours, the same for the same seed.</summary>
        public static List<Rgb> Random(int count, int seed)
        {
            var rnd = new System.Random(seed);
            double offset = rnd.NextDouble() * 360;
            var list = new List<Rgb>(count);
            for (int i = 0; i < count; i++)
            {
                double h = (offset + i * 137.508) % 360;
                list.Add(ValueColors.FromHsl(h, 0.55 + rnd.NextDouble() * 0.3, 0.45 + rnd.NextDouble() * 0.15));
            }
            return list;
        }
    }
}
