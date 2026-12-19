using System;
using System.Globalization;

namespace CamelRoots.Core.Frame
{
    /// <summary>
    /// A window's last size and position, kept per tool in the settings file, and moved back on
    /// screen when the screens have changed since (a laptop off its dock).
    /// </summary>
    public readonly struct WindowPlace
    {
        public WindowPlace(double left, double top, double width, double height, bool maximized)
        {
            Left = left; Top = top; Width = width; Height = height; Maximized = maximized;
        }

        public double Left { get; }
        public double Top { get; }
        public double Width { get; }
        public double Height { get; }
        public bool Maximized { get; }

        public string Write() => string.Join(",", F(Left), F(Top), F(Width), F(Height), Maximized ? "max" : "normal");

        public static WindowPlace? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var p = text!.Split(',');
            if (p.Length < 4) return null;
            if (!D(p[0], out var l) || !D(p[1], out var t) || !D(p[2], out var w) || !D(p[3], out var h)) return null;
            if (w < 100 || h < 100) return null;
            return new WindowPlace(l, t, w, h, p.Length > 4 && p[4].Trim() == "max");
        }

        /// <summary>
        /// The place fitted inside the screen area (left, top, width, height of all screens
        /// together): no larger than it, and with the window's top inside it so it can be dragged.
        /// </summary>
        public WindowPlace Fit(double areaLeft, double areaTop, double areaWidth, double areaHeight, double minWidth, double minHeight)
        {
            double w = Math.Max(minWidth, Math.Min(Width, areaWidth));
            double h = Math.Max(minHeight, Math.Min(Height, areaHeight));
            double l = Math.Min(Math.Max(Left, areaLeft), areaLeft + areaWidth - w);
            double t = Math.Min(Math.Max(Top, areaTop), areaTop + areaHeight - h);
            if (l < areaLeft) l = areaLeft;
            if (t < areaTop) t = areaTop;
            return new WindowPlace(l, t, w, h, Maximized);
        }

        private static string F(double v) => Math.Round(v).ToString(CultureInfo.InvariantCulture);
        private static bool D(string s, out double v) => double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }
}
