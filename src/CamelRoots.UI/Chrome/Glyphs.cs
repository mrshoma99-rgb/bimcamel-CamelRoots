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
        public const string ToTop = "M6,5 L18,5 M6,16 L12,10 L18,16";
        public const string ToBottom = "M6,19 L18,19 M6,8 L12,14 L18,8";
        public const string Pencil = "M4,20 L4,16 L15,5 L19,9 L8,20 Z M13,7 L17,11";
        public const string Menu = "M7,10 L12,15 L17,10";
        public const string PointClouds = "M6.5,17.5 A3.8,3.8 0 0 1 6.8,10 A5.2,5.2 0 0 1 16.8,8.6 A4.5,4.5 0 0 1 17.5,17.5 Z M9,14 L9,14.4 M12,12.5 L12,12.9 M15,14.5 L15,14.9 M12,15.5 L12,15.9";
        public const string Eye = "M2.5,12 C5,7 9,5 12,5 C15,5 19,7 21.5,12 C19,17 15,19 12,19 C9,19 5,17 2.5,12 Z M12,9 A3,3 0 1 0 12.01,9";
        public const string Redo = "M15,7 L20,12 L15,17 M20,12 L9,12 A5,5 0 0 0 9,22";
        public const string Boundary = "M4,4 L20,4 L20,20 L4,20 Z M8,8 L16,8 L16,16 L8,16 Z";
        public const string Levels = "M4,8 L20,8 M4,13 L20,13 M4,18 L20,18 M7,4 L7,20";
        public const string Sync = "M19.5,10 A8,8 0 0 0 5.5,7.5 M4.5,3.5 L5,8 L9.5,7.5 M4.5,14 A8,8 0 0 0 18.5,16.5 M19.5,20.5 L19,16 L14.5,16.5";
        public const string Sliders = "M4,7 L20,7 M4,17 L20,17 M9,4.5 L9,9.5 M15,14.5 L15,19.5";
        public const string Undo = "M9,7 L4,12 L9,17 M4,12 L15,12 A5,5 0 0 1 15,22";
        public const string Close = "M6,6 L18,18 M18,6 L6,18";
        public const string Onward = "M5,12 L18,12 M13,7 L18,12 L13,17";
        public const string Model = "M12,3 L21,7.5 L12,12 L3,7.5 Z M3,12 L12,16.5 L21,12 M3,16.5 L12,21 L21,16.5";

        // Tool marks.
        /// <summary>Data Link: a sheet with a two-way arrow.</summary>
        public const string DataLink = "M3,4 L15,4 L15,20 L3,20 Z M3,9 L15,9 M3,14.5 L15,14.5 M9,9 L9,20 M17,9 L21,9 M19.5,7 L21.5,9 L19.5,11 M21,15 L17,15 M18.5,13 L16.5,15 L18.5,17";
        /// <summary>Smart Filter: a funnel over a dot grid.</summary>
        public const string SmartFilter = "M3,4 L21,4 L14,12 L14,19 L10,17 L10,12 Z";
        /// <summary>Renumber: 1-2-3 along a path.</summary>
        public const string Renumber = "M3.5,5 L6.5,3 L6.5,11 M3.5,11 L9,11 M12,7 L21,7 M3.5,15.5 C3.5,13 9,13 9,15.6 C9,17.8 3.5,18.4 3.5,21 L9.2,21 M12,18 L21,18";
        /// <summary>Rename: a text cursor in a field.</summary>
        public const string Rename = "M3,7 L21,7 L21,17 L3,17 Z M14,4 L14,20 M12,4 L16,4 M12,20 L16,20 M6,12 L10,12";
        /// <summary>Sheet Maker: stacked sheets with a plus.</summary>
        public const string SheetMaker = "M6,3 L18,3 L18,17 L6,17 Z M3,6 L3,21 L15,21 M12,7 L12,13 M9,10 L15,10";
        /// <summary>Section Box: a box with corner handles.</summary>
        public const string SectionBox = "M4,8 L12,4 L20,8 L20,16 L12,20 L4,16 Z M4,8 L12,12 L20,8 M12,12 L12,20";
        /// <summary>Parameter Manager: a tag with lines.</summary>
        public const string Parameters = "M4,4 L13,4 L20,11 L13,18 L4,18 Z M8,9 L13,9 M8,13 L11,13 M7,21 L20,21";
        /// <summary>Bulk Edit: a pencil over rows.</summary>
        public const string BulkEdit = "M3,6 L12,6 M3,11 L9,11 M3,16 L7,16 M11,20 L12,16 L19,9 L22,12 L15,19 Z M17,11 L20,14";
        /// <summary>View Maker: plan views stacked per level.</summary>
        public const string ViewMaker = "M3,15 L12,19 L21,15 M3,11 L12,15 L21,11 M12,3 L21,7 L12,11 L3,7 Z";
        /// <summary>View Manager: a list of views.</summary>
        public const string ViewManager = "M3,4 L21,4 L21,20 L3,20 Z M7,8.5 L8,8.5 M11,8.5 L18,8.5 M7,12 L8,12 M11,12 L18,12 M7,15.5 L8,15.5 M11,15.5 L18,15.5";
        /// <summary>Align Views: two frames on a guide.</summary>
        public const string Gltf = "M12,3 L20,7.5 L20,16.5 L12,21 L4,16.5 L4,7.5 Z M4,7.5 L12,12 L20,7.5 M12,12 L12,21";
        public const string Measure = "M3,15 L15,3 L21,9 L9,21 Z M7,11 L9,13 M10,8 L13,11 M13,5 L15,7 M5,13 L6,14 M16,8 L17,9";
        public const string Point = "M12,3 C8.1,3 5,6.1 5,10 C5,15 12,21 12,21 C12,21 19,15 19,10 C19,6.1 15.9,3 12,3 Z M12,7.5 A2.5,2.5 0 1 0 12.01,7.5";
        public const string Edge = "M5,19 L19,5 M5,19 L5,15 M5,19 L9,19 M19,5 L15,5 M19,5 L19,9";
        public const string Picture = "M3,5 L21,5 L21,19 L3,19 Z M3,16 L9,10 L14,15 L17,12 L21,16 M16,8.5 A1.5,1.5 0 1 0 16.01,8.5";
        public const string AlignViews = "M3,3 L3,21 M6,5 L15,5 L15,10 L6,10 Z M6,14 L20,14 L20,19 L6,19 Z";
        /// <summary>Batch Export: a sheet with an outward arrow.</summary>
        public const string BatchExport = "M13,3 L5,3 L5,21 L19,21 L19,12 M11,13 L21,3 M15,3 L21,3 L21,9";
        /// <summary>Table Import: a table with an inward arrow.</summary>
        public const string TableImport = "M9,5 L21,5 L21,19 L9,19 Z M9,10 L21,10 M9,14.5 L21,14.5 M15,10 L15,19 M2,12 L7,12 M5,9.5 L7.5,12 L5,14.5";
        /// <summary>Points: a survey cross with a target.</summary>
        public const string Points = "M12,7 A5,5 0 1 0 12.01,7 M12,2 L12,8 M12,16 L12,22 M2,12 L8,12 M16,12 L22,12";
        /// <summary>Hide in Views: an eye with a strike.</summary>
        public const string Lock = "M6,11 L18,11 L18,21 L6,21 Z M8.5,11 L8.5,7.5 C8.5,3.5 15.5,3.5 15.5,7.5 L15.5,11 M12,15 L12,17";
        public const string Hide = "M2,12 C6,5 18,5 22,12 C18,19 6,19 2,12 Z M12,9.5 A2.5,2.5 0 1 0 12.01,9.5 M4,20 L20,4";
        /// <summary>Family Editor: a family shape with a pencil.</summary>
        public const string ModelAudit = "M4,3 L16,3 L20,7 L20,13 M4,3 L4,21 L12,21 M8,8 L14,8 M8,12 L12,12 M17,15 A3,3 0 1 0 17.01,15 M19.2,19.2 L22,22";
        public const string FamilyEditor = "M7,3 L11,5 L11,9.5 L7,11.5 L3,9.5 L3,5 Z M3,5 L7,7 L11,5 M7,7 L7,11.5 M17,3 L21,5 L21,9.5 L17,11.5 L13,9.5 L13,5 Z M13,5 L17,7 L21,5 M17,7 L17,11.5 M12,12.5 L16,14.5 L16,19 L12,21 L8,19 L8,14.5 Z M8,14.5 L12,16.5 L16,14.5 M12,16.5 L12,21";
        /// <summary>A shield with a tick: checked against a standard.</summary>
        public const string IdsChecker = "M12,3 L20,6 L20,12 C20,16.5 16.5,19.8 12,21 C7.5,19.8 4,16.5 4,12 L4,6 Z M8.5,12 L11,14.5 L15.5,9.5";
        /// <summary>Open: a box with an arrow out of the corner.</summary>
        public const string Open = "M10,5 L5,5 L5,19 L19,19 L19,14 M13,5 L19,5 L19,11 M19,5 L11,13";
        /// <summary>About: the info mark.</summary>
        public const string About = Info;

        /// <summary>Render a glyph to a bitmap for the ribbon, in the given colour.</summary>
        public const string Moon = "M20,14.5 A8,8 0 1 1 9.5,4 A6.5,6.5 0 0 0 20,14.5 Z";
        public const string Sun = "M12,8 A4,4 0 1 0 12.01,8 Z M12,2 L12,4 M12,20 L12,22 M2,12 L4,12 M20,12 L22,12 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M4.9,19.1 L6.3,17.7 M17.7,6.3 L19.1,4.9";

        /// <summary>Point cloud ribbon marks: a selection frame round points, points sent out, a point file.</summary>
        public const string SelectPoints = "M3,8 L3,3 L8,3 M16,3 L21,3 L21,8 M21,16 L21,21 L16,21 M8,21 L3,21 L3,16 M9,9.5 L9,9.9 M14.5,8.5 L14.5,8.9 M11.5,13.5 L11.5,13.9 M15.5,15 L15.5,15.4 M8.5,16 L8.5,16.4";
        public const string ExportPoints = "M3.5,7 L3.5,7.4 M7.5,4.5 L7.5,4.9 M5.5,11.8 L5.5,12.2 M8.5,15.5 L8.5,15.9 M4,18.5 L4,18.9 M12,12 L21,12 M17,8 L21,12 L17,16";
        public const string PointFile = "M5,3 L14,3 L19,8 L19,21 L5,21 Z M14,3 L14,8 L19,8 M8.5,12 L8.5,12.4 M12,12 L15.5,12 M8.5,16 L8.5,16.4 M12,16 L15.5,16";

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
