using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CamelRoots.Core.Export;
using CamelRoots.Model;
using CamelRoots.UI;

using CheckBox = System.Windows.Controls.CheckBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>The Format tab: a tile per format to tick, and the settings of the one picked.</summary>
    internal sealed partial class BatchExportWindow
    {
        private readonly Dictionary<ExportKind, FrameworkElement> _panels = new Dictionary<ExportKind, FrameworkElement>();
        private readonly Dictionary<ExportKind, Border> _marks = new Dictionary<ExportKind, Border>();
        private ExportKind _shown = ExportKind.Pdf;

        private bool Allowed(ExportKind k) => (_model.Available & Flag(k)) != 0;

        private static ExportFormat Flag(ExportKind k) => k switch
        {
            ExportKind.Pdf => ExportFormat.Pdf,
            ExportKind.Dwg => ExportFormat.Dwg,
            ExportKind.Dgn => ExportFormat.Dgn,
            ExportKind.Dwf => ExportFormat.Dwf,
            ExportKind.Nwc => ExportFormat.Nwc,
            ExportKind.Ifc => ExportFormat.Ifc,
            _ => ExportFormat.Image,
        };

        private UIElement BuildFormat()
        {
            var tiles = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
            foreach (var k in ExportPlan.Order) tiles.Children.Add(Tile(k));

            var host = new Grid();
            _panels[ExportKind.Pdf] = PdfPanel();
            _panels[ExportKind.Dwg] = CadPanel(_job.Dwg, _model.DwgSetups(), "DWG");
            _panels[ExportKind.Dgn] = CadPanel(_job.Dgn, _model.DgnSetups(), "DGN");
            _panels[ExportKind.Dwf] = DwfPanel();
            _panels[ExportKind.Nwc] = NwcPanel();
            _panels[ExportKind.Ifc] = IfcPanel();
            _panels[ExportKind.Img] = ImagePanel();
            foreach (var p in _panels.Values) host.Children.Add(p);
            if (!Allowed(_shown)) _shown = ExportPlan.Order.FirstOrDefault(Allowed);
            ShowFormat(_shown);

            var scroll = new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0, 0, 4, 0) };
            return Widgets.Fill(scroll, tiles);
        }

        private UIElement Tile(ExportKind k)
        {
            bool allowed = Allowed(k);
            var label = ExportPlan.Label(k);
            var box = Ui.Check("", _formats.Contains(k) && allowed, v => { if (v) _formats.Add(k); else _formats.Remove(k); if (v) ShowFormat(k); Counts(); });
            System.Windows.Automation.AutomationProperties.SetName(box, "Export " + label);
            box.IsEnabled = allowed;
            box.VerticalAlignment = VerticalAlignment.Center;
            box.Margin = new Thickness(0, 0, 4, 10);

            // A sheet of paper with a folded corner and the format's name on it.
            var page = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0.5,0.5 L24,0.5 L33.5,10 L33.5,43.5 L0.5,43.5 Z"),
                StrokeThickness = 1,
                Width = 34,
                Height = 44,
            };
            page.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Card2");
            page.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Bd");
            var fold = new System.Windows.Shapes.Path { Data = Geometry.Parse("M24,0.5 L24,10 L33.5,10 Z"), StrokeThickness = 1, Width = 34, Height = 44 };
            fold.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Bd");
            fold.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Bd");
            var text = Ui.Text(label, Ui.Caption, "Accent", FontWeights.Bold);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.VerticalAlignment = VerticalAlignment.Bottom;
            text.Margin = new Thickness(0, 0, 0, 7);
            var icon = new Grid { Width = 34, Height = 44 };
            icon.Children.Add(page);
            icon.Children.Add(fold);
            icon.Children.Add(text);

            var mark = new Border { Height = 3, Width = 46, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 6, 0, 0), Background = Brushes.Transparent };
            _marks[k] = mark;
            var face = new StackPanel { Children = { icon, mark } };
            var button = new Border { Child = face, Padding = new Thickness(6, 2, 6, 0), Background = Brushes.Transparent, Cursor = allowed ? Cursors.Hand : Cursors.Arrow };
            button.ToolTip = allowed ? Tr.F("{0} settings", label) : Tr.F("{0} export isn't available in this Revit.", label) + (k == ExportKind.Pdf ? " " + Tr.T("It needs Revit 2022 or later.") : k == ExportKind.Nwc ? " " + Tr.T("It needs the Navisworks exporter.") : "");
            button.MouseLeftButtonUp += (s, e) => { if (allowed) ShowFormat(k); };
            if (!allowed) face.Opacity = 0.45;
            System.Windows.Automation.AutomationProperties.SetName(button, label + " settings");

            var tile = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
            tile.Children.Add(box);
            tile.Children.Add(button);
            return tile;
        }

        private void ShowFormat(ExportKind k)
        {
            _shown = k;
            foreach (var kv in _panels) kv.Value.Visibility = kv.Key == k ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kv in _marks)
            {
                if (kv.Key == k) kv.Value.SetResourceReference(Border.BackgroundProperty, "Fam.Views");
                else kv.Value.Background = Brushes.Transparent;
            }
        }

        // ── Small builders ───────────────────────────────────────────────────

        private static CheckBox Chk(string caption, bool value, Action<bool> set)
        {
            // A long (Italian) label wraps onto a second line instead of being cut at the card's edge.
            var c = Ui.Check(caption, value, set);
            c.Content = new TextBlock { Text = Tr.T(caption), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            return c;
        }

        private static FrameworkElement Radios(int selected, Action<int> changed, params string[] options) => Ui.Segments(options, selected, changed, vertical: true);

        private static FrameworkElement Number(string label, double value, string unit, Action<double> set, double labelWidth = 0)
        {
            var f = Ui.Field(value.ToString(CultureInfo.CurrentCulture), width: 70);
            System.Windows.Automation.AutomationProperties.SetName(f, label);
            f.TextChanged += (s, e) =>
            {
                if (double.TryParse(f.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var d) || double.TryParse(f.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) set(d);
            };
            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            if (label.Length > 0)
            {
                var l = Ui.Text(Tr.T(label), Ui.Small, "Text");
                l.VerticalAlignment = VerticalAlignment.Center;
                l.Margin = new Thickness(0, 0, 8, 0);
                if (labelWidth > 0) l.Width = labelWidth;
                row.Children.Add(l);
            }
            row.Children.Add(f);
            if (unit.Length > 0)
            {
                var u = Ui.Text(Tr.T(unit), Ui.Small, "Muted");
                u.VerticalAlignment = VerticalAlignment.Center;
                u.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(u);
            }
            return row;
        }

        private static FrameworkElement Pick(string label, IReadOnlyList<string> items, int selected, Action<int> set, double labelWidth = 130)
        {
            var c = Ui.Combo(items, items.Count > 0 ? items[Math.Max(0, Math.Min(items.Count - 1, selected))] : null, v => { var i = IndexOf(items, v); if (i >= 0) set(i); });
            System.Windows.Automation.AutomationProperties.SetName(c, label);
            return Ui.Labelled(label, c, labelWidth);
        }

        private static int IndexOf(IReadOnlyList<string> items, string v)
        {
            for (int i = 0; i < items.Count; i++) if (items[i] == v) return i;
            return -1;
        }

        private static TextBlock Note(string text)
        {
            var t = Ui.Muted(text);
            t.TextWrapping = TextWrapping.Wrap;
            return t;
        }

        // ── PDF ──────────────────────────────────────────────────────────────

        private FrameworkElement PdfPanel()
        {
            var s = _job.Pdf;
            var x = Number("X", s.OffsetX, "mm", v => s.OffsetX = v);
            var y = Number("Y", s.OffsetY, "mm", v => s.OffsetY = v);
            var offsets = Widgets.Row(x, y);
            ((FrameworkElement)offsets.Children[0]).Margin = new Thickness(22, 0, 14, 0);
            offsets.IsEnabled = !s.Center;
            var placement = Radios(s.Center ? 0 : 1, i => { s.Center = i == 0; offsets.IsEnabled = !s.Center; }, "Center", "Offset from corner");

            var zoomField = Number("", s.ZoomPercent, "%", v => s.ZoomPercent = (int)v);
            zoomField.Margin = new Thickness(22, 0, 0, 6);
            zoomField.IsEnabled = !s.FitToPage;
            var zoom = Radios(s.FitToPage ? 0 : 1, i => { s.FitToPage = i == 0; zoomField.IsEnabled = !s.FitToPage; }, "Fit to page", "Zoom");

            var combined = Ui.Field(_plan.CombinedPdfName);
            System.Windows.Automation.AutomationProperties.SetName(combined, "Combined PDF name");
            combined.TextChanged += (o, e) => _plan.CombinedPdfName = combined.Text.Trim();
            combined.IsEnabled = _plan.CombinePdf;
            var file = Radios(_plan.CombinePdf ? 1 : 0, i => { _plan.CombinePdf = i == 1; combined.IsEnabled = _plan.CombinePdf; }, "Create separate files", "Combine multiple views/sheets into a single file");
            var keep = Chk("Keep paper size & orientation", s.KeepPaper, v => s.KeepPaper = v);
            var names = Ui.Button("Custom File Name", () => { ShowTab(0); EditFileNames(); }, Weight.Secondary, Glyphs.Pencil);
            var order = Ui.Button("Order sheets and views", OrderSheets, Weight.Secondary, Glyphs.Up, "The order pages take in a combined file");
            names.HorizontalAlignment = order.HorizontalAlignment = HorizontalAlignment.Left;

            return Widgets.GroupColumns(
                new UIElement[]
                {
                    Widgets.Group("Paper Size", Note("Each sheet prints on the paper of its title block. To change one, select its row on the Create tab and use Set Paper Size.")),
                    Widgets.Group("Paper Placement", placement, offsets),
                    Widgets.Group("Zoom", zoom, zoomField),
                },
                new UIElement[]
                {
                    Widgets.Group("Orientation", Note("Set the orientation of single sheets on the Create tab.")),
                    Widgets.Group("Hidden Line Views", Ui.Label("Remove lines using"), Radios(s.Vector ? 0 : 1, i => s.Vector = i == 0, "Vector processing", "Raster processing")),
                    Widgets.Group("Appearance",
                        Pick("Raster quality", new[] { "Low", "Medium", "High", "Presentation" }, s.RasterQuality, i => s.RasterQuality = i),
                        Pick("Colors", new[] { "Color", "Black lines", "Grayscale" }, s.Colors, i => s.Colors = i)),
                },
                new UIElement[]
                {
                    Widgets.Group("Options",
                        Chk("View links in blue (color prints only)", s.LinksInBlue, v => s.LinksInBlue = v),
                        Chk("Hide ref/work planes", s.HideRefPlanes, v => s.HideRefPlanes = v),
                        Chk("Hide unreferenced view tags", s.HideUnreferencedTags, v => s.HideUnreferencedTags = v),
                        Chk("Hide scope boxes", s.HideScopeBoxes, v => s.HideScopeBoxes = v),
                        Chk("Hide crop boundaries", s.HideCropBoundaries, v => s.HideCropBoundaries = v),
                        Chk("Replace halftone with thin lines", s.ReplaceHalftone, v => s.ReplaceHalftone = v),
                        Chk("Region edges mask coincident lines", s.MaskCoincident, v => s.MaskCoincident = v)),
                    Widgets.Group("File", file, Ui.Labelled("File name", combined, 70), keep, names, order),
                });
        }

        private void OrderSheets()
        {
            var ticked = Ticked();
            if (ticked.Count < 2) { Status("Tick two or more sheets or views to order them.", Tone.Warn); return; }
            var rows = new System.Collections.ObjectModel.ObservableCollection<ExportRow>(ticked);
            var grid = Ui.Grid();
            grid.ItemsSource = rows;
            grid.SelectionMode = DataGridSelectionMode.Extended;
            grid.Columns.Add(Ui.Column("Number", nameof(ExportRow.First), 110));
            grid.Columns.Add(Ui.Column("Name", nameof(ExportRow.Name), 1, star: true));
            grid.Height = 360;
            var w = SmallWindow(560);
            var ok = Ui.Button("Use this order", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.T("Order sheets and views"), Ui.Body, "Text", FontWeights.SemiBold), Widgets.Stack(grid, Widgets.OrderButtons(grid, rows)), ok);
            grid.Margin = new Thickness(0, 8, 0, 0);
            if (w.ShowDialog() != true) return;
            _order = rows.Select(r => r.View.Id).ToList();
            Status(Tr.F("{0} sheets and views ordered.", _order.Count), Tone.Good);
        }

        // ── DWG and DGN ──────────────────────────────────────────────────────

        private FrameworkElement CadPanel(CadSettings s, List<string> setups, string label)
        {
            if (s.Setup.Length == 0) s.Setup = setups.FirstOrDefault() ?? "";
            var pick = Pick("Name", setups, Math.Max(0, setups.IndexOf(s.Setup)), i => s.Setup = setups[i], 60);
            return Widgets.GroupColumns(
                new UIElement[]
                {
                    Widgets.Group("Select Export Setup", pick),
                    Widgets.Group("Important Note", Note(Tr.F("To make a {0} export setup, open Revit's own {0} export (File > Export > CAD Formats) and choose Modify {0} Export Setup.", label))),
                    Chk("Export views on sheets and links as external references", s.AsXrefs, v => s.AsXrefs = v),
                },
                new UIElement[0]);
        }

        // ── DWF ──────────────────────────────────────────────────────────────

        private FrameworkElement DwfPanel()
        {
            var s = _job.Dwf;
            var combined = Ui.Field(_plan.CombinedDwfName);
            System.Windows.Automation.AutomationProperties.SetName(combined, "Combined DWF name");
            combined.TextChanged += (o, e) => _plan.CombinedDwfName = combined.Text.Trim();
            combined.IsEnabled = _plan.CombineDwf;
            var format = Ui.Segments(new[] { "DWF", "DWFx" }, _job.Dwfx ? 1 : 0, i => _job.Dwfx = i == 1);
            return Widgets.GroupColumns(
                new UIElement[]
                {
                    Widgets.Group("DWF Options",
                        Ui.Labelled("Format", format, 110),
                        Chk("Crop box visible", s.CropBoxVisible, v => s.CropBoxVisible = v),
                        Pick("Image format", new[] { "Lossless", "Lossy (JPEG)" }, s.ImageFormat, i => s.ImageFormat = i),
                        Pick("Image quality", new[] { "Default", "Low", "Medium", "High" }, s.ImageQuality, i => s.ImageQuality = i),
                        Chk("Export element properties", s.ElementProperties, v => s.ElementProperties = v),
                        Chk("Rooms, spaces and areas geometry", s.RoomsAndAreas, v => s.RoomsAndAreas = v),
                        Chk("Export textures", s.Textures, v => s.Textures = v)),
                },
                new UIElement[]
                {
                    Widgets.Group("File",
                        Radios(_plan.CombineDwf ? 1 : 0, i => { _plan.CombineDwf = i == 1; combined.IsEnabled = _plan.CombineDwf; }, "Create separate files", "Combine multiple views/sheets into a single file"),
                        Ui.Labelled("File name", combined, 70)),
                    Widgets.Group("Paper", Note("DWF uses each sheet's own paper size. Change single sheets on the Create tab.")),
                },
                new UIElement[0]);
        }

        // ── NWC ──────────────────────────────────────────────────────────────

        private FrameworkElement NwcPanel()
        {
            var s = _job.Nwc;
            var items = new List<UIElement>
            {
                Chk("Convert construction parts", s.Parts, v => s.Parts = v),
                Chk("Convert element Ids", s.ElementIds, v => s.ElementIds = v),
                Pick("Convert element parameters", new[] { "None", "Elements", "All" }, s.Parameters, i => s.Parameters = i, 170),
                Chk("Convert element properties", s.ElementProperties, v => s.ElementProperties = v),
                Chk("Convert linked files", s.Links, v => s.Links = v),
                Chk("Convert room as attribute", s.RoomAsAttribute, v => s.RoomAsAttribute = v),
                Chk("Convert URLs", s.Urls, v => s.Urls = v),
                Pick("Coordinates", new[] { "Shared", "Project internal" }, s.Shared ? 0 : 1, i => s.Shared = i == 0, 170),
                Chk("Divide file into levels", s.DivideIntoLevels, v => s.DivideIntoLevels = v),
                Chk("Export room geometry", s.RoomGeometry, v => s.RoomGeometry = v),
                Chk("Try and find missing materials", s.FindMaterials, v => s.FindMaterials = v),
            };
            var more = new List<UIElement>
            {
                Chk("Convert linked CAD formats", s.LinkedCad, v => s.LinkedCad = v),
                Chk("Convert lights", s.Lights, v => s.Lights = v),
                Number("Faceting factor", s.Faceting, "", v => s.Faceting = v),
            };
            var col2 = new List<UIElement> { Widgets.Group("More Options", more.ToArray()) };
            if (!Allowed(ExportKind.Nwc)) col2.Add(Ui.Banner(Tr.T("NWC needs the Navisworks exporter for this Revit version, free from Autodesk."), Tone.Warn));
            col2.Add(Note("NWC exports 3D views only. Sheets and 2D views show as excluded on the Create tab."));
            return Widgets.GroupColumns(new UIElement[] { Widgets.Group("Standard Options", items.ToArray()) }, col2.ToArray(), new UIElement[0]);
        }

        // ── IFC ──────────────────────────────────────────────────────────────

        private FrameworkElement IfcPanel()
        {
            var s = _job.Ifc;
            return Widgets.GroupColumns(
                new UIElement[]
                {
                    Widgets.Group("General",
                        Pick("IFC version", IfcSettings.Versions, s.Version, i => s.Version = i),
                        Pick("Space boundaries", new[] { "None", "1st level", "2nd level" }, s.SpaceBoundaries, i => s.SpaceBoundaries = i),
                        Chk("Split walls, columns and ducts by level", s.SplitByLevel, v => s.SplitByLevel = v)),
                    Widgets.Group("Additional Content",
                        Chk("Export 2D plan view elements", s.Plan2D, v => s.Plan2D = v),
                        Chk("Export linked files as separate IFCs", s.LinkedAsSeparate, v => s.LinkedAsSeparate = v),
                        Chk("Export only elements visible in view", s.VisibleOnly, v => s.VisibleOnly = v)),
                },
                new UIElement[]
                {
                    Widgets.Group("Property Sets",
                        Chk("Export Revit property sets", s.RevitPsets, v => s.RevitPsets = v),
                        Chk("Export IFC common property sets", s.CommonPsets, v => s.CommonPsets = v),
                        Chk("Export base quantities", s.BaseQuantities, v => s.BaseQuantities = v)),
                    Widgets.Group("BIMCamel IFC Exporter", Note("For mapping tables, classification and full property set control, use the BIMCamel IFC Exporter on the BIMCamel tab.")),
                },
                new UIElement[]
                {
                    Widgets.Group("Advanced",
                        Chk("Export parts as building elements", s.PartsAsElements, v => s.PartsAsElements = v),
                        Chk("Use family and type name for reference", s.FamilyAndTypeName, v => s.FamilyAndTypeName = v),
                        Chk("Use 2D room boundaries for room volume", s.Room2D, v => s.Room2D = v),
                        Chk("Include IfcSite elevation in the site placement", s.SiteElevation, v => s.SiteElevation = v),
                        Chk("Store the IFC GUID in a parameter after export", s.StoreGuid, v => s.StoreGuid = v),
                        Chk("Export bounding box", s.BoundingBox, v => s.BoundingBox = v)),
                });
        }

        // ── Images ───────────────────────────────────────────────────────────

        private FrameworkElement ImagePanel()
        {
            var s = _job.Image;
            var pixels = Number("", s.Pixels, "pixels", v => s.Pixels = (int)v);
            var direction = Ui.Labelled("Direction", Ui.Segments(new[] { "Vertical", "Horizontal" }, s.Horizontal ? 1 : 0, i => s.Horizontal = i == 1), 70);
            var fit = Widgets.Stack(pixels, direction);
            fit.Margin = new Thickness(22, 0, 0, 8);
            var zoom = Number("", s.ZoomPercent, "% of actual size", v => s.ZoomPercent = (int)v);
            zoom.Margin = new Thickness(22, 0, 0, 6);
            fit.IsEnabled = s.FitTo;
            zoom.IsEnabled = !s.FitTo;
            var fitRadio = Radios(s.FitTo ? 0 : 1, i => { s.FitTo = i == 0; fit.IsEnabled = s.FitTo; zoom.IsEnabled = !s.FitTo; }, "Fit to", "Zoom to");
            // The two radios sit above their own fields.
            var radios = (StackPanel)fitRadio;
            var first = radios.Children[0];
            var second = radios.Children[1];
            radios.Children.Clear();
            radios.Children.Add(first);
            radios.Children.Add(fit);
            radios.Children.Add(second);
            radios.Children.Add(zoom);
            return Widgets.GroupColumns(
                new UIElement[]
                {
                    Widgets.Group("Image Size", radios),
                    Widgets.Group("Format",
                        Pick("Shaded views", ImageSettings.Types, s.Shaded, i => s.Shaded = i),
                        Pick("Non-shaded views", ImageSettings.Types, s.NonShaded, i => s.NonShaded = i),
                        Pick("Raster quality", ImageSettings.Dpis.Select(d => "DPI " + d.ToString(CultureInfo.InvariantCulture)).ToList(), s.Dpi, i => s.Dpi = i)),
                },
                new UIElement[]
                {
                    Widgets.Group("File", Note("One image per sheet or view, named from its Custom File Name.")),
                },
                new UIElement[0]);
        }
    }
}
