using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace CamelRoots.UI
{
    /// <summary>
    /// The CamelWorks 24-unit stroked glyph set (shared with the IFC Exporter), plus the CamelRoots
    /// tool marks. Ribbon icons are rendered from the same geometry, so a button and the window it
    /// opens carry the same mark, and there are no image files to keep in step.
    /// </summary>
    internal static class Glyphs
    {
        public const string Table = "M3,5 L21,5 L21,19 L3,19 Z M3,10 L21,10 M3,14.5 L21,14.5 M9,10 L9,19 M15,10 L15,19";
        public const string Find = "M11,4 A7,7 0 1 0 11.01,4 M16.2,16.2 L21,21";
        public const string Filter = "M3,5 L21,5 L14,13 L14,20 L10,18 L10,13 Z";
        public const string Add = "M12,5 L12,19 M5,12 L19,12";
        public const string Tick = "M5,13 L10,17.5 L19,6.5";
        public const string Bin = "M5,7 L19,7 M10,7 L10,4 L14,4 L14,7 M6.5,7 L7.7,20 L16.3,20 L17.5,7";
        public const string Save = "M4,4 L16,4 L20,8 L20,20 L4,20 Z M8,4 L8,10 L15,10 L15,4 M8,20 L8,14 L16,14 L16,20";
        public const string Folder = "M3,6.5 L9.5,6.5 L11.5,9 L21,9 L21,19 L3,19 Z";
        public const string Copy = "M9,9 L20,9 L20,20 L9,20 Z M5,15 L5,4 L16,4";
        public const string Info = "M12,3 A9,9 0 1 0 12.01,3 M12,11 L12,16.5 M12,7.5 L12,7.9";
        public const string Up = "M6,15 L12,9 L18,15";
        public const string Down = "M6,9 L12,15 L18,9";
        public const string Right = "M9,6 L15,12 L9,18";
        public const string Left = "M15,6 L9,12 L15,18";
        public const string Close = "M6,6 L18,18 M18,6 L6,18";
        public const string Onward = "M5,12 L18,12 M13,7 L18,12 L13,17";
        public const string Model = "M12,3 L21,7.5 L12,12 L3,7.5 Z M3,12 L12,16.5 L21,12 M3,16.5 L12,21 L21,16.5";

        // Tool marks.
        /// <summary>Data Link: a sheet with a two-way arrow.</summary>
        public const string DataLink = "M3,4 L15,4 L15,20 L3,20 Z M3,9 L15,9 M3,14.5 L15,14.5 M9,9 L9,20 M17,9 L21,9 M19.5,7 L21.5,9 L19.5,11 M21,15 L17,15 M18.5,13 L16.5,15 L18.5,17";
        /// <summary>Smart Filter: a funnel over a dot grid.</summary>
        public const string SmartFilter = "M3,4 L21,4 L14,12 L14,19 L10,17 L10,12 Z";
        /// <summary>Renumber: 1-2-3 along a path.</summary>
        public const string Renumber = "M3,19 C7,19 7,5 12,5 C17,5 17,19 21,19 M3,15.5 L3,19 M11.2,7 L12,5 L12,10 M19.5,16.5 C19.5,15 22,15 22,16.5 C22,18 19.5,19 19.5,21 L22,21";
        /// <summary>Rename: a text cursor in a field.</summary>
        public const string Rename = "M3,7 L21,7 L21,17 L3,17 Z M14,4 L14,20 M12,4 L16,4 M12,20 L16,20 M6,12 L10,12";
        /// <summary>Sheet Maker: stacked sheets with a plus.</summary>
        public const string SheetMaker = "M6,3 L18,3 L18,17 L6,17 Z M3,6 L3,21 L15,21 M12,7 L12,13 M9,10 L15,10";
        /// <summary>Section Box: a box with corner handles.</summary>
        public const string SectionBox = "M4,8 L12,4 L20,8 L20,16 L12,20 L4,16 Z M4,8 L12,12 L20,8 M12,12 L12,20";
        /// <summary>About: the info mark.</summary>
        public const string About = Info;

        /// <summary>Render a glyph to a bitmap for the ribbon, in the given colour.</summary>
        public static BitmapSource Bitmap(string geometry, int size, Color color)
        {
            var stroke = new SolidColorBrush(color);
            stroke.Freeze();
            var path = new Path
            {
                Data = Geometry.Parse(geometry),
                Stroke = stroke,
                StrokeThickness = size <= 16 ? 2.4 : 2.0,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Stretch = Stretch.None,
            };

            var scale = size / 24.0;
            path.RenderTransform = new ScaleTransform(scale, scale);
            path.Measure(new Size(size, size));
            path.Arrange(new Rect(0, 0, size, size));

            // Rendered at 2x and scaled back down by the bitmap's DPI, so the ribbon stays crisp
            // on high-DPI screens.
            const double dpi = 192;
            int px = (int)Math.Ceiling(size * dpi / 96.0);
            var bmp = new RenderTargetBitmap(px, px, dpi, dpi, PixelFormats.Pbgra32);
            bmp.Render(path);
            bmp.Freeze();
            return bmp;
        }
    }
}
