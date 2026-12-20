using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using CamelRoots.Core.Tables;
using CamelRoots.Core.Xlsx;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>
    /// Table Import on Revit: legend, drafting and schedule views drawn from laid-out tables, PDF
    /// pages and images placed as image instances, and the link to the file kept on the view in
    /// extensible storage so a later session can sync it.
    /// </summary>
    internal sealed partial class RevitModel
    {
        internal static readonly Guid TableLinkSchema = new Guid("5b0f6c1e-3f7a-4c52-9a51-0c2f3d7e8a14");
        private static Guid LinkSchemaId => TableLinkSchema;
        private const string LinkField = "Link";
        private const string Prefix = "CamelRoots ";

        private static Schema LinkSchema()
        {
            var s = Schema.Lookup(LinkSchemaId);
            if (s != null) return s;
            var b = new SchemaBuilder(LinkSchemaId);
            b.SetSchemaName("CamelRootsTableLink");
            b.SetReadAccessLevel(AccessLevel.Public);
            b.SetWriteAccessLevel(AccessLevel.Public);
            b.SetVendorId("BIMC");
            b.SetDocumentation("The file a CamelRoots Table Import view was made from.");
            b.AddSimpleField(LinkField, typeof(string));
            return b.Finish();
        }

        private static TableLink? LinkOf(Element e)
        {
            var s = Schema.Lookup(LinkSchemaId);
            if (s == null) return null;
            var entity = e.GetEntity(s);
            if (!entity.IsValid()) return null;
            var link = TableLink.Parse(entity.Get<string>(LinkField));
            if (link != null) link.ViewId = e.Id.Value();
            return link;
        }

        private static void StoreLink(Element e, TableLink link)
        {
            var entity = new Entity(LinkSchema());
            entity.Set(LinkField, link.ToText());
            e.SetEntity(entity);
        }

        public List<ImportedTable> ImportedTables()
        {
            var list = new List<ImportedTable>();
            if (Schema.Lookup(LinkSchemaId) == null) return list;
            var placed = new HashSet<long>(new FilteredElementCollector(_doc).OfClass(typeof(Viewport)).Cast<Viewport>().Select(v => v.ViewId.Value()));
            foreach (var sheet in new FilteredElementCollector(_doc).OfClass(typeof(ScheduleSheetInstance)).Cast<ScheduleSheetInstance>())
                placed.Add(sheet.ScheduleId.Value());
            foreach (var v in new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>())
            {
                if (v.IsTemplate) continue;
                var link = LinkOf(v);
                if (link == null) continue;
                list.Add(new ImportedTable { Link = link, ViewName = v.Name, OnSheet = placed.Contains(v.Id.Value()) || v.ViewType == ViewType.Legend });
            }
            return list.OrderBy(t => t.ViewName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public string ModelFolder() => string.IsNullOrEmpty(_doc.PathName) ? "" : Path.GetDirectoryName(_doc.PathName) ?? "";

        public List<string> LineStyleNames()
        {
            var lines = _doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
            return lines == null ? new List<string>() : lines.SubCategories.Cast<Category>().Select(c => c.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public bool HasLegendView() => AnyLegend() != null;

        private View? AnyLegend() =>
            new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>().FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.Legend);

        public WriteResult ApplyTables(IReadOnlyList<TableJob> jobs, TableSettings settings, Action<double>? progress = null)
        {
            var r = new WriteResult();
            using var t = Quiet("CamelRoots import tables");
            var styles = new StyleCache(_doc, settings);
            for (int i = 0; i < jobs.Count; i++)
            {
                var job = jobs[i];
                progress?.Invoke((double)i / jobs.Count);
                try
                {
                    WriteJob(job, settings, styles);
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(job.Link.ViewName + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        /// <summary>Sync the auto-sync tables whose files changed; called when a project opens.</summary>
        public int AutoSyncTables(TableSettings settings)
        {
            var due = new List<TableJob>();
            var folder = ModelFolder();
            var books = new Dictionary<string, StyledWorkbook?>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in ImportedTables())
            {
                var link = t.Link;
                if (!link.AutoSync) continue;
                var full = folder.Length > 0 ? TableLink.Resolve(link.Path, folder) : link.Path;
                if (!File.Exists(full)) continue;
                if (File.GetLastWriteTimeUtc(full).Ticks == link.FileTicks) continue;
                var job = Tools.TableImportWindow.BuildJob(link, full, PdfInfo.PageCount(full), settings, p =>
                {
                    if (books.TryGetValue(p, out var hit)) return hit;
                    try { hit = XlsxStyledReader.ReadFile(p); } catch (Exception) { hit = null; }
                    books[p] = hit;
                    return hit;
                }, out _);
                if (job == null) continue;
                link.FileTicks = File.GetLastWriteTimeUtc(full).Ticks;
                due.Add(job);
            }
            if (due.Count == 0) return 0;
            return ApplyTables(due, settings).Written;
        }

        private void WriteJob(TableJob job, TableSettings settings, StyleCache styles)
        {
            var link = job.Link;
            var view = link.ViewId >= 0 ? _doc.GetElement(Compat.Id(link.ViewId)) as View : null;
            bool want = WantKind(view, link.View);
            if (view != null && (settings.Update == UpdateBehavior.RecreateView || !want))
            {
                var name = view.Name;
                _doc.Delete(view.Id);
                view = null;
                link.ViewName = name;
            }
            bool fresh = view == null;
            if (view == null) view = MakeView(link);
            else if (view.Name != link.ViewName && link.ViewName.Length > 0) TryName(view, link.ViewName);

            if (view is ViewSchedule schedule)
            {
                if (job.Table != null) FillSchedule(schedule, job.Table, settings, styles, !fresh && settings.Update == UpdateBehavior.DataOnly);
            }
            else
            {
                if (link.Scale > 0 && view.Scale != link.Scale) view.Scale = link.Scale;
                if (link.IsImage) PlaceImages(view, job, link);
                else if (job.Table != null) DrawTable(view, job.Table, settings, styles, !fresh && settings.Update == UpdateBehavior.DataOnly);
            }
            link.ViewId = view.Id.Value();
            link.ViewName = view.Name;
            StoreLink(view, link);
        }

        private static bool WantKind(View? v, TableViewKind kind) => v == null || kind switch
        {
            TableViewKind.Legend => v.ViewType == ViewType.Legend,
            TableViewKind.Schedule => v is ViewSchedule,
            _ => v.ViewType == ViewType.DraftingView,
        };

        private View MakeView(TableLink link)
        {
            View view;
            switch (link.View)
            {
                case TableViewKind.Legend:
                    view = NewDetailView(legend: true);
                    break;
                case TableViewKind.Schedule:
                    view = ViewSchedule.CreateKeySchedule(_doc, new ElementId(BuiltInCategory.OST_Rooms));
                    break;
                default:
                    view = NewDetailView(legend: false);
                    break;
            }
            TryName(view, link.ViewName.Length > 0 ? link.ViewName : "Imported Table");
            return view;
        }

        /// <summary>An empty legend (Revit makes one only as a copy of another) or a new drafting view.</summary>
        private View NewDetailView(bool legend)
        {
            if (legend)
            {
                var source = AnyLegend() ?? throw new InvalidOperationException("Revit makes a legend only as a copy of another; the project has none.");
                var view = (View)_doc.GetElement(source.Duplicate(ViewDuplicateOption.Duplicate));
                // A plain duplicate of a legend keeps its components; the new view starts empty.
                var inside = new FilteredElementCollector(_doc, view.Id).WhereElementIsNotElementType().ToElementIds();
                if (inside.Count > 0) _doc.Delete(inside);
                return view;
            }
            var type = new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .FirstOrDefault(x => x.ViewFamily == ViewFamily.Drafting) ?? throw new InvalidOperationException("The project has no drafting view type.");
            return ViewDrafting.Create(_doc, type.Id);
        }

        private void TryName(View view, string name)
        {
            var taken = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(view.GetType()).Cast<View>().Where(v => v.Id != view.Id).Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
            view.Name = Core.Text.NamePattern.Unique(CleanName(name), taken);
        }

        /// <summary>Revit refuses these characters in view names.</summary>
        private static string CleanName(string name)
        {
            var chars = name.Where(ch => "{}[]|;<>?`~\\:".IndexOf(ch) < 0).ToArray();
            var s = new string(chars).Trim();
            return s.Length == 0 ? "Imported Table" : s;
        }

        // ── Legend and drafting tables ──

        private void DrawTable(View view, StyledTable table, TableSettings settings, StyleCache styles, bool textOnly)
        {
            var existing = new FilteredElementCollector(_doc, view.Id).WhereElementIsNotElementType()
                .Where(e => e is TextNote || (!textOnly && (e is CurveElement || e is FilledRegion))).Select(e => e.Id).ToList();
            if (existing.Count > 0) _doc.Delete(existing);

            double scale = view.Scale;
            double F(double mm) => mm / MmPerFoot * scale;
            XYZ P(double x, double y) => new XYZ(F(x), -F(y), 0);

            if (!textOnly)
            {
                if (settings.AdvancedMapping)
                    foreach (var f in table.Fills)
                    {
                        var type = styles.Fill(f.Color);
                        if (type == ElementId.InvalidElementId) continue;
                        var loop = CurveLoop.Create(new List<Curve>
                        {
                            Line.CreateBound(P(f.Left, f.Top), P(f.Left + f.Width, f.Top)),
                            Line.CreateBound(P(f.Left + f.Width, f.Top), P(f.Left + f.Width, f.Top + f.Height)),
                            Line.CreateBound(P(f.Left + f.Width, f.Top + f.Height), P(f.Left, f.Top + f.Height)),
                            Line.CreateBound(P(f.Left, f.Top + f.Height), P(f.Left, f.Top)),
                        });
                        var region = FilledRegion.Create(_doc, type, view.Id, new List<CurveLoop> { loop });
                        var invisible = styles.Invisible;
                        if (invisible != null) region.SetLineStyleId(invisible.Id);
                    }
                double tol = _doc.Application.ShortCurveTolerance;
                foreach (var l in table.Lines)
                {
                    var a = P(l.X1, l.Y1);
                    var b = P(l.X2, l.Y2);
                    if (a.DistanceTo(b) < tol) continue;
                    var curve = _doc.Create.NewDetailCurve(view, Line.CreateBound(a, b));
                    var style = settings.AdvancedMapping ? styles.Line(l.StyleKey, l.Line, l.Color) : styles.Thin;
                    if (style != null) curve.LineStyle = style;
                }
            }

            const double pad = 0.8;
            foreach (var c in table.Texts)
            {
                var typeId = settings.AdvancedMapping ? styles.Text(c.StyleKey, c) : Compat.Id(settings.PlainTextType);
                if (typeId == ElementId.InvalidElementId) typeId = _doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
                var options = new TextNoteOptions(typeId)
                {
                    HorizontalAlignment = c.HAlign == HAlign.Center ? HorizontalTextAlignment.Center : c.HAlign == HAlign.Right ? HorizontalTextAlignment.Right : HorizontalTextAlignment.Left,
                    VerticalAlignment = c.VAlign == VAlign.Top ? VerticalTextAlignment.Top : c.VAlign == VAlign.Center ? VerticalTextAlignment.Middle : VerticalTextAlignment.Bottom,
                };
                double x = c.HAlign == HAlign.Center ? c.Left + c.Width / 2 : c.HAlign == HAlign.Right ? c.Left + c.Width - pad : c.Left + pad;
                double y = c.VAlign == VAlign.Top ? c.Top + pad : c.VAlign == VAlign.Center ? c.Top + c.Height / 2 : c.Top + c.Height - pad;
                double width = Math.Max(c.Width - 2 * pad, 1);
                var text = c.Text.Replace("\r\n", "\r").Replace('\n', '\r');
                if (c.Wrap) TextNote.Create(_doc, view.Id, P(x, y), F(width) / scale, text, options);
                else TextNote.Create(_doc, view.Id, P(x, y), text, options);
            }
        }

        // ── Schedules: the table goes in the header section ──

        private void FillSchedule(ViewSchedule s, StyledTable table, TableSettings settings, StyleCache styles, bool textOnly)
        {
            var def = s.Definition;
            def.ShowHeaders = false;
            for (int i = 0; i < def.GetFieldCount(); i++) def.GetField(i).IsHidden = true;
            var head = s.GetTableData().GetSectionData(SectionType.Header);
            int rows = table.RowHeights.Count, cols = table.ColumnWidths.Count;
            if (rows == 0 || cols == 0) return;

            if (!textOnly)
            {
                // Start from one cell, then grow to the table's shape.
                while (head.NumberOfRows > 1) head.RemoveRow(head.LastRowNumber);
                while (head.NumberOfColumns > 1) head.RemoveColumn(head.LastColumnNumber);
                for (int c = 1; c < cols; c++) head.InsertColumn(head.LastColumnNumber + 1);
                for (int r = 1; r < rows; r++) head.InsertRow(head.LastRowNumber + 1);
                for (int c = 0; c < cols; c++) head.SetColumnWidth(head.FirstColumnNumber + c, table.ColumnWidths[c] / MmPerFoot);
                for (int r = 0; r < rows; r++) head.SetRowHeight(head.FirstRowNumber + r, table.RowHeights[r] / MmPerFoot);
            }

            // Each laid text, line and fill sits on the visible grid; find its row and column by position.
            int Index(List<double> sizes, double at)
            {
                double x = 0;
                for (int i = 0; i < sizes.Count; i++) { if (at < x + sizes[i] - 1e-6) return i; x += sizes[i]; }
                return sizes.Count - 1;
            }
            int Span(List<double> sizes, int first, double length)
            {
                double sum = 0;
                int i = first;
                while (i < sizes.Count && sum + 1e-6 < length) { sum += sizes[i]; i++; }
                return Math.Max(first, i - 1);
            }

            var cells = new Dictionary<(int, int), TableCellStyle>();
            TableCellStyle StyleAt(int r, int c)
            {
                if (cells.TryGetValue((r, c), out var st)) return st;
                st = head.GetTableCellStyle(head.FirstRowNumber + r, head.FirstColumnNumber + c);
                cells[(r, c)] = st;
                return st;
            }

            foreach (var t in table.Texts)
            {
                int r0 = Index(table.RowHeights, t.Top), c0 = Index(table.ColumnWidths, t.Left);
                int r1 = Span(table.RowHeights, r0, t.Height), c1 = Span(table.ColumnWidths, c0, t.Width);
                if (!textOnly && (r1 > r0 || c1 > c0))
                    head.MergeCells(new TableMergedCell(head.FirstRowNumber + r0, head.FirstColumnNumber + c0, head.FirstRowNumber + r1, head.FirstColumnNumber + c1));
                head.SetCellText(head.FirstRowNumber + r0, head.FirstColumnNumber + c0, t.Text);
                if (textOnly || !settings.AdvancedMapping) continue;
                var st = StyleAt(r0, c0);
                st.FontName = t.FontName;
                st.TextSize = t.SizeMm * 72 / 25.4;
                st.IsFontBold = t.Bold;
                st.IsFontItalic = t.Italic;
                st.IsFontUnderline = t.Underline;
                st.TextColor = StyleCache.Color(t.Color);
                st.FontHorizontalAlignment = t.HAlign == HAlign.Center ? HorizontalAlignmentStyle.Center : t.HAlign == HAlign.Right ? HorizontalAlignmentStyle.Right : HorizontalAlignmentStyle.Left;
                st.FontVerticalAlignment = t.VAlign == VAlign.Top ? VerticalAlignmentStyle.Top : t.VAlign == VAlign.Center ? VerticalAlignmentStyle.Middle : VerticalAlignmentStyle.Bottom;
            }

            if (!textOnly && settings.AdvancedMapping)
            {
                foreach (var f in table.Fills)
                {
                    int r0 = Index(table.RowHeights, f.Top), c0 = Index(table.ColumnWidths, f.Left);
                    int r1 = Span(table.RowHeights, r0, f.Height), c1 = Span(table.ColumnWidths, c0, f.Width);
                    for (int r = r0; r <= r1; r++)
                        for (int c = c0; c <= c1; c++) StyleAt(r, c).BackgroundColor = StyleCache.Color(f.Color);
                }
                foreach (var l in table.Lines)
                {
                    var gs = styles.Line(l.StyleKey, l.Line, l.Color);
                    if (gs == null) continue;
                    bool horizontal = Math.Abs(l.Y1 - l.Y2) < 1e-6;
                    if (horizontal)
                    {
                        int row = Index(table.RowHeights, l.Y1 - 1e-3), below = l.Y1 < 1e-6 ? 0 : row;
                        bool top = l.Y1 < 1e-6;
                        int c0 = Index(table.ColumnWidths, l.X1), c1 = Span(table.ColumnWidths, c0, l.X2 - l.X1);
                        for (int c = c0; c <= c1; c++)
                        {
                            var st = StyleAt(below, c);
                            if (top) st.BorderTopLineStyle = gs.Id; else st.BorderBottomLineStyle = gs.Id;
                        }
                    }
                    else
                    {
                        int col = Index(table.ColumnWidths, l.X1 - 1e-3);
                        bool left = l.X1 < 1e-6;
                        int r0 = Index(table.RowHeights, l.Y1), r1 = Span(table.RowHeights, r0, l.Y2 - l.Y1);
                        for (int r = r0; r <= r1; r++)
                        {
                            var st = StyleAt(r, left ? 0 : col);
                            if (left) st.BorderLeftLineStyle = gs.Id; else st.BorderRightLineStyle = gs.Id;
                        }
                    }
                }
                foreach (var kv in cells)
                {
                    var o = kv.Value.GetCellStyleOverrideOptions();
                    o.BackgroundColor = o.FontColor = o.Bold = o.Italics = o.Underline = o.Font = o.FontSize = true;
                    o.HorizontalAlignment = o.VerticalAlignment = true;
                    o.BorderTopLineStyle = o.BorderBottomLineStyle = o.BorderLeftLineStyle = o.BorderRightLineStyle = true;
                    kv.Value.SetCellStyleOverrideOptions(o);
                    head.SetCellStyle(head.FirstRowNumber + kv.Key.Item1, head.FirstColumnNumber + kv.Key.Item2, kv.Value);
                }
            }
        }

        // ── PDF pages and images ──

        private void PlaceImages(View view, TableJob job, TableLink link)
        {
            var old = new FilteredElementCollector(_doc, view.Id).OfClass(typeof(ImageInstance)).ToElementIds();
            if (old.Count > 0) _doc.Delete(old);
            double top = 0;
            foreach (int page in job.Pages)
            {
                var options = Compat.ImageOptions(job.FullPath);
                if (link.Source == TableSource.Pdf)
                {
                    options.PageNumber = page;
                    options.Resolution = link.Dpi;
                }
                var type = ImageType.Create(_doc, options);
                var place = new ImagePlacementOptions(new XYZ(0, top, 0), BoxPlacement.TopLeft);
                var image = ImageInstance.Create(_doc, view, type.Id, place);
                _doc.Regenerate();
                var box = image.get_BoundingBox(view);
                if (box != null) top = box.Min.Y - 10 / MmPerFoot * view.Scale;
            }
        }

        // ── Batch actions ──

        public WriteResult DuplicateTableViews(IReadOnlyList<long> views)
        {
            var r = new WriteResult();
            using var t = Quiet("CamelRoots duplicate tables");
            foreach (var id in views)
            {
                try
                {
                    if (!(_doc.GetElement(Compat.Id(id)) is View v)) continue;
                    var copy = (View)_doc.GetElement(v.Duplicate(v is ViewSchedule ? ViewDuplicateOption.Duplicate : ViewDuplicateOption.WithDetailing));
                    var link = LinkOf(v);
                    if (link != null) { link.ViewId = copy.Id.Value(); link.ViewName = copy.Name; StoreLink(copy, link); }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult DeleteTableViews(IReadOnlyList<long> views)
        {
            var r = new WriteResult();
            using var t = Quiet("CamelRoots delete tables");
            foreach (var id in views)
            {
                try { _doc.Delete(Compat.Id(id)); r.Written++; }
                catch (Exception ex) { r.Failures.Add(ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        public WriteResult UnlinkTables(IReadOnlyList<long> views)
        {
            var r = new WriteResult();
            var schema = Schema.Lookup(LinkSchemaId);
            if (schema == null) return r;
            using var t = Quiet("CamelRoots unlink tables");
            foreach (var id in views)
            {
                var e = _doc.GetElement(Compat.Id(id));
                if (e == null) continue;
                e.DeleteEntity(schema);
                r.Written++;
            }
            Finish(t, r);
            return r;
        }

        public WriteResult SaveLinks(IReadOnlyList<TableLink> links)
        {
            var r = new WriteResult();
            using var t = Quiet("CamelRoots table links");
            foreach (var l in links)
            {
                var e = _doc.GetElement(Compat.Id(l.ViewId));
                if (e == null) continue;
                StoreLink(e, l);
                r.Written++;
            }
            Finish(t, r);
            return r;
        }

        /// <summary>The line styles, fill types and text types the tables draw with, found or made once per Apply.</summary>
        private sealed class StyleCache
        {
            private readonly Document _doc;
            private readonly TableSettings _settings;
            private readonly Dictionary<string, GraphicsStyle?> _lines = new Dictionary<string, GraphicsStyle?>(StringComparer.Ordinal);
            private readonly Dictionary<string, ElementId> _fills = new Dictionary<string, ElementId>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, ElementId> _texts = new Dictionary<string, ElementId>(StringComparer.Ordinal);
            private readonly Category? _linesCat;

            public StyleCache(Document doc, TableSettings settings)
            {
                _doc = doc;
                _settings = settings;
                _linesCat = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
                Thin = Named("Thin Lines");
                var inv = _linesCat?.SubCategories.Cast<Category>().FirstOrDefault(c => c.Id.Value() == (long)BuiltInCategory.OST_InvisibleLines);
                Invisible = inv?.GetGraphicsStyle(GraphicsStyleType.Projection);
            }

            public GraphicsStyle? Thin { get; }
            public GraphicsStyle? Invisible { get; }

            public static Color Color(string hex)
            {
                if (hex == null || hex.Length != 6) return new Color(0, 0, 0);
                byte B(int i) => byte.Parse(hex.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                return new Color(B(0), B(2), B(4));
            }

            private GraphicsStyle? Named(string name) =>
                _linesCat?.SubCategories.Cast<Category>().FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))?.GetGraphicsStyle(GraphicsStyleType.Projection);

            public GraphicsStyle? Line(string key, BorderLine line, string color)
            {
                if (_lines.TryGetValue(key, out var hit)) return hit;
                GraphicsStyle? gs = null;
                if (_settings.LineMap.TryGetValue(key, out var mapped) && mapped.Length > 0) gs = Named(mapped);
                if (gs == null && _linesCat != null)
                {
                    var name = Prefix + key.Replace("#", "");
                    gs = Named(name);
                    if (gs == null)
                    {
                        var sub = _doc.Settings.Categories.NewSubcategory(_linesCat, name);
                        sub.LineColor = Color(color);
                        sub.SetLineWeight(line == BorderLine.Thick ? 5 : line == BorderLine.Medium ? 3 : line == BorderLine.Double ? 2 : 1, GraphicsStyleType.Projection);
                        var pattern = line == BorderLine.Dashed ? "Dash" : line == BorderLine.Dotted || line == BorderLine.Hair ? "Dot" : null;
                        if (pattern != null)
                        {
                            var lp = LinePatternElement.GetLinePatternElementByName(_doc, pattern);
                            if (lp != null) sub.SetLinePatternId(lp.Id, GraphicsStyleType.Projection);
                        }
                        gs = sub.GetGraphicsStyle(GraphicsStyleType.Projection);
                    }
                }
                _lines[key] = gs ?? Thin;
                return _lines[key];
            }

            public ElementId Fill(string color)
            {
                if (_fills.TryGetValue(color, out var hit)) return hit;
                var name = Prefix + "Fill #" + color.ToUpperInvariant();
                var types = new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().ToList();
                var found = types.FirstOrDefault(t => t.Name == name);
                if (found == null && types.Count > 0)
                {
                    var solid = new FilteredElementCollector(_doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>()
                        .FirstOrDefault(p => p.GetFillPattern().IsSolidFill);
                    found = (FilledRegionType)types[0].Duplicate(name);
                    if (solid != null) found.ForegroundPatternId = solid.Id;
                    found.ForegroundPatternColor = Color(color);
                    found.BackgroundPatternId = ElementId.InvalidElementId;
                    found.IsMasking = false;
                }
                var id = found?.Id ?? ElementId.InvalidElementId;
                _fills[color] = id;
                return id;
            }

            public ElementId Text(string key, LaidText t)
            {
                if (_texts.TryGetValue(key, out var hit)) return hit;
                if (_settings.TextMap.TryGetValue(key, out var mapped) && mapped >= 0) { _texts[key] = Compat.Id(mapped); return _texts[key]; }
                var name = Prefix + key.Replace("#", "");
                var types = new FilteredElementCollector(_doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().ToList();
                var found = types.FirstOrDefault(x => x.Name == name);
                if (found == null && types.Count > 0)
                {
                    var basis = _doc.GetElement(_doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as TextNoteType ?? types[0];
                    found = (TextNoteType)basis.Duplicate(name);
                    found.get_Parameter(BuiltInParameter.TEXT_SIZE)?.Set(t.SizeMm / MmPerFoot);
                    found.get_Parameter(BuiltInParameter.TEXT_FONT)?.Set(t.FontName);
                    found.get_Parameter(BuiltInParameter.TEXT_STYLE_BOLD)?.Set(t.Bold ? 1 : 0);
                    found.get_Parameter(BuiltInParameter.TEXT_STYLE_ITALIC)?.Set(t.Italic ? 1 : 0);
                    found.get_Parameter(BuiltInParameter.TEXT_STYLE_UNDERLINE)?.Set(t.Underline ? 1 : 0);
                    found.get_Parameter(BuiltInParameter.TEXT_BACKGROUND)?.Set(1);
                    found.get_Parameter(BuiltInParameter.TEXT_BOX_VISIBILITY)?.Set(0);
                    found.get_Parameter(BuiltInParameter.LEADER_OFFSET_SHEET)?.Set(0.6 / MmPerFoot);
                    var c = Color(t.Color);
                    found.get_Parameter(BuiltInParameter.LINE_COLOR)?.Set(c.Red | (c.Green << 8) | (c.Blue << 16));
                }
                var id = found?.Id ?? ElementId.InvalidElementId;
                _texts[key] = id;
                return id;
            }
        }
    }
}
