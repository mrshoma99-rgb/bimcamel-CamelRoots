using System;
using System.Collections.Generic;
using CamelRoots.Core.Data;
using CamelRoots.Core.Params;
using CamelRoots.Core.Points;
using CamelRoots.Core.Sheets;
using CamelRoots.Core.Tables;

namespace CamelRoots.Model
{
    // ── Parameter Manager ──

    /// <summary>A parameter bound to categories in the project.</summary>
    internal sealed class ProjectParam
    {
        public ProjectParam(string name, bool instance, bool shared, string dataType, string group, IReadOnlyList<string> categories, Guid? guid)
        {
            Name = name; Instance = instance; Shared = shared; DataType = dataType; Group = group; Categories = categories; Guid = guid;
        }
        public string Name { get; }
        public bool Instance { get; }
        public bool Shared { get; }
        public string DataType { get; }
        public string Group { get; }
        public IReadOnlyList<string> Categories { get; }
        public Guid? Guid { get; }
    }

    /// <summary>A definition read from a shared parameter file, through Revit.</summary>
    internal sealed class SharedDef
    {
        public SharedDef(Guid guid, string name, string group, string dataType) { Guid = guid; Name = name; Group = group; DataType = dataType; }
        public Guid Guid { get; }
        public string Name { get; }
        public string Group { get; }
        public string DataType { get; }
    }

    internal interface IParameterModel
    {
        List<ProjectParam> ProjectParameters();
        /// <summary>The shared parameter file Revit is set to use, or null.</summary>
        string? SharedParameterFile { get; }
        List<SharedDef> ReadSharedFile(string path);
        /// <summary>Categories that can take a bound parameter: name to id.</summary>
        List<KeyValuePair<string, long>> BindableCategories();
        /// <summary>The "group parameter under" choices, as labels.</summary>
        List<string> ParameterGroups();
        WriteResult Bind(string sharedFile, IReadOnlyList<Guid> guids, IReadOnlyList<long> categories, bool instance, string groupLabel);
        /// <summary>Create shared parameters in the file through Revit (so the data types are right), optionally binding them.</summary>
        WriteResult CreateShared(string sharedFile, IReadOnlyList<NewParameter> items);
        WriteResult RemoveParameters(IReadOnlyList<string> names);
        /// <summary>
        /// Write the staged changes in one go: deletes, re-binds, and new parameters. New ones without
        /// a GUID are first written to <paramref name="sharedFile"/> under <paramref name="sharedGroup"/>.
        /// </summary>
        WriteResult ApplyParameters(string sharedFile, string sharedGroup, IReadOnlyList<ParamChange> changes);
    }

    // ── Views (View Maker, View Manager, Hide in Views, Batch Export) ──

    internal sealed class ViewItem
    {
        public long Id;
        public string Name = "";
        /// <summary>FloorPlan, CeilingPlan, Section, Elevation, ThreeD, Schedule, Legend, DraftingView, Sheet…</summary>
        public string Kind = "";
        public bool IsTemplate;
        public string Template = "";
        public string Level = "";
        /// <summary>Sheet number the view is placed on, empty when unplaced. For a sheet, its own number.</summary>
        public string Sheet = "";
        public bool IsSheet;
        public bool CanHaveDependents;
        public bool CanHide;
        public bool CanPrint;
        /// <summary>For a sheet, its paper from the title block ("A1", "ANSI D"), empty when unknown.</summary>
        public string Paper = "";
        /// <summary>For a sheet, "Landscape" or "Portrait" from its title block.</summary>
        public string Orientation = "";
        /// <summary>For a sheet, its current revision.</summary>
        public string Revision = "";
    }

    internal enum DuplicateMode { Plain = 0, WithDetailing = 1, AsDependent = 2 }

    internal sealed class PlanRequest
    {
        public PlanRequest(long level, long viewType, string name) { Level = level; ViewType = viewType; Name = name; }
        public long Level { get; }
        public long ViewType { get; }
        public string Name { get; }
    }

    /// <summary>A view or view template as the View Manager grids load it.</summary>
    internal sealed class ViewRecord
    {
        public long Id;
        public string Name = "";
        public string Kind = "";
        public bool IsTemplate;
        public string Template = "";
        public string Discipline = "";
        public string Sheet = "";
        /// <summary>For a template: how many views use it.</summary>
        public int Associated;
        public Dictionary<string, string> Values = new Dictionary<string, string>();
    }

    /// <summary>A property a view template can carry, as Template Transfer lists it.</summary>
    internal sealed class TemplateProperty
    {
        public long Id;
        public string Name = "";
        /// <summary>For V/G overrides: what the row stands for (categories, filters, links); empty for a plain value.</summary>
        public string Overrides = "";
        /// <summary>Whether the template controls this property ("Include" ticked in Revit).</summary>
        public bool Included;
        /// <summary>The value as text, or for overrides a count such as "12 filters".</summary>
        public string Value = "";
    }

    /// <summary>What Template Transfer does with filters the destination already has.</summary>
    internal enum FilterMerge { AddOnlyNew = 0, AddAndOverwrite = 1, ReplaceAll = 2 }

    /// <summary>A plan's view range, as the View Range grid edits it.</summary>
    internal sealed class ViewRangeRecord
    {
        public long Id;
        public string Name = "";
        public string Kind = "";
        /// <summary>The view's own level, for "Associated Level".</summary>
        public long Level;
        /// <summary>A template controls the range: it can't be changed on the view.</summary>
        public bool FromTemplate;
        public Core.Views.RangePlane Top, Cut, Bottom, Depth;
    }

    internal interface IViewModel
    {
        /// <summary>The parameters views carry that can be shown as columns.</summary>
        List<string> ViewParameters();
        /// <summary>Every view and view template except sheets, with the given parameters.</summary>
        List<ViewRecord> ViewRecords(IReadOnlyCollection<string> parameters);
        /// <summary>Delete, rename, set values and duplicate, in one transaction.</summary>
        WriteResult ApplyViews(IReadOnlyList<Core.Views.ViewChange> changes, Action<double>? progress = null);
        List<TemplateProperty> TemplateProperties(long template);
        /// <summary>Copy the given properties of one template onto others, and make the destinations control them.</summary>
        WriteResult TransferTemplate(long origin, IReadOnlyList<long> properties, IReadOnlyList<long> destinations, FilterMerge merge);
        List<ViewRangeRecord> ViewRanges();
        /// <summary>Level id to its elevation, mm.</summary>
        Dictionary<long, double> LevelElevations();
        WriteResult SetViewRanges(IReadOnlyList<ViewRangeRecord> ranges);
        /// <summary>The categories of the given elements.</summary>
        List<KeyValuePair<string, long>> CategoriesOf(IReadOnlyList<long> elements);
        WriteResult HideCategoriesInViews(IReadOnlyList<long> categories, IReadOnlyList<long> views, bool hide);
        /// <summary>The active view's id.</summary>
        long ActiveView { get; }

        List<ViewItem> Views();
        List<KeyValuePair<string, long>> Levels();
        /// <summary>Plan view types: "Floor Plan", "Ceiling Plan", "Structural Plan"… to id.</summary>
        List<KeyValuePair<string, long>> PlanTypes();
        List<KeyValuePair<string, long>> Templates();
        WriteResult CreatePlans(IReadOnlyList<PlanRequest> plans, long templateId);
        WriteResult Duplicate(IReadOnlyList<KeyValuePair<long, string>> views, DuplicateMode mode);
        WriteResult ApplyTemplate(IReadOnlyList<long> views, long templateId);
        WriteResult DeleteViews(IReadOnlyList<long> views);
        /// <summary>Open the view once the tool window closes.</summary>
        void OpenLater(long view);
        WriteResult HideElementsInViews(IReadOnlyList<long> elements, IReadOnlyList<long> views, bool hide);
        List<KeyValuePair<string, long>> ScopeBoxes();
        /// <summary>A dependent of each view, cropped to a scope box and named.</summary>
        WriteResult DependentsByScopeBox(IReadOnlyList<(long View, long ScopeBox, string Name)> items);
        /// <summary>Placed rooms: number, name, level.</summary>
        List<Core.Views.RoomRef> Rooms();
        /// <summary>Interior elevations, plan callouts and 3D views around rooms, offset from the room's extents.</summary>
        WriteResult ViewsPerRoom(IReadOnlyList<Core.Views.RoomViewName> views, double offsetMm, long templateId);
    }

    // ── Align Views ──

    internal sealed class ViewportItem
    {
        public long Id;
        public string View = "";
        public string Kind = "";
        public Box2 Box;
        /// <summary>Where the model origin falls on the sheet, mm, for plans and sections with a crop; null when unknown.</summary>
        public double? OriginX, OriginY;
        /// <summary>The view scale (100 for 1:100), 0 when unknown.</summary>
        public int Scale;
        /// <summary>The view's scope box name, empty when none.</summary>
        public string ScopeBox = "";
    }

    internal sealed class SheetItem
    {
        public long Id;
        public string Number = "";
        public string Name = "";
        public List<ViewportItem> Viewports { get; } = new List<ViewportItem>();
    }

    internal interface IAlignModel
    {
        List<SheetItem> Sheets();
        WriteResult MoveViewports(IReadOnlyList<(long Viewport, double DX, double DY)> moves);
        /// <summary>
        /// Give each target viewport's view the reference view's scope box, and/or the reference
        /// viewport's type and title offset and line length (titles need Revit 2022 or later).
        /// </summary>
        WriteResult MatchReference(long reference, IReadOnlyList<long> viewports, bool scopeBox, bool titles);
        /// <summary>True when this Revit can place view titles (2022 or later).</summary>
        bool CanAlignTitles { get; }
    }

    // ── Section Box ──

    internal interface ISectionBoxModel
    {
        /// <summary>The project's 3D views (not templates), name to id.</summary>
        List<KeyValuePair<string, long>> ThreeDViews();
        /// <summary>The project's length unit: "mm", "cm", "m", "ft" or "in".</summary>
        string LengthUnit { get; }
        /// <summary>True when every selected element is inside a linked model.</summary>
        bool SelectionIsOnlyLinks { get; }
        /// <summary>
        /// Box the selection's combined extent, grown by the offset, in the 3D view, or in a
        /// copy of it when a name is given; optionally isolate the selection there. The view
        /// opens when the window closes.
        /// </summary>
        WriteResult SectionBox(long view, double offsetMm, string duplicateName, bool isolate);
    }

    // ── Batch Export ──

    [Flags]
    internal enum ExportFormat { None = 0, Pdf = 1, Dwg = 2, Ifc = 4, Image = 8, Nwc = 16, Dwf = 32, Dgn = 64 }

    // PDF settings follow Revit's own PDF export (2022 and later).
    internal sealed class PdfSettings
    {
        public bool Center = true;
        /// <summary>Offset from the lower-left corner, in millimetres, when not centred.</summary>
        public double OffsetX, OffsetY;
        public bool FitToPage = true;
        public int ZoomPercent = 100;
        public bool Vector = true;
        /// <summary>0 Low, 1 Medium, 2 High, 3 Presentation.</summary>
        public int RasterQuality = 2;
        /// <summary>0 Color, 1 Black lines, 2 Grayscale.</summary>
        public int Colors;
        public bool LinksInBlue, HideRefPlanes = true, HideUnreferencedTags = true, HideScopeBoxes = true, HideCropBoundaries = true, ReplaceHalftone, MaskCoincident = true;
        /// <summary>Keep each sheet's own paper size and orientation (from its title block).</summary>
        public bool KeepPaper = true;
    }

    internal sealed class CadSettings
    {
        public string Setup = "";
        /// <summary>Views on sheets and links as external references (otherwise merged into one file).</summary>
        public bool AsXrefs = true;
    }

    internal sealed class DwfSettings
    {
        public bool CropBoxVisible;
        /// <summary>0 Lossless, 1 JPEG.</summary>
        public int ImageFormat;
        /// <summary>0 Default, 1 Low, 2 Medium, 3 High.</summary>
        public int ImageQuality;
        public bool ElementProperties = true, RoomsAndAreas, Textures = true;
    }

    internal sealed class NwcSettings
    {
        public bool Parts, ElementIds = true, ElementProperties, Links, RoomAsAttribute = true, Urls = true, Shared = true, DivideIntoLevels = true, RoomGeometry = true, FindMaterials = true, LinkedCad = true, Lights;
        /// <summary>0 None, 1 Elements, 2 All.</summary>
        public int Parameters = 2;
        public double Faceting = 1;
    }

    internal sealed class IfcSettings
    {
        /// <summary>Index into <see cref="Versions"/>.</summary>
        public int Version;
        public static readonly string[] Versions = { "IFC 2x3 CV 2.0", "IFC 4 Reference View", "IFC 4 Design Transfer", "IFC 2x3 Basic FM", "IFC 2x3 COBie 2.4" };
        /// <summary>0 None, 1 1st level, 2 2nd level.</summary>
        public int SpaceBoundaries;
        public bool SplitByLevel, VisibleOnly = true, Plan2D, LinkedAsSeparate, RevitPsets, CommonPsets = true, BaseQuantities, PartsAsElements, BoundingBox, FamilyAndTypeName, Room2D, SiteElevation, StoreGuid;
    }

    internal sealed class ImageSettings
    {
        public bool FitTo = true;
        public int Pixels = 2048;
        public bool Horizontal = true;
        public int ZoomPercent = 50;
        public static readonly string[] Types = { "PNG", "JPEG", "BMP", "TIFF", "TARGA" };
        public int Shaded, NonShaded;
        public static readonly int[] Dpis = { 72, 150, 300, 600 };
        public int Dpi = 2;
    }

    /// <summary>One file Revit writes. A combined PDF or DWF lists all its sheets.</summary>
    internal sealed class ExportFile
    {
        public Core.Export.ExportKind Format;
        public string Path = "";
        public List<long> Ids = new List<long>();
        /// <summary>Paper name ("ISO A1"), or Default for the title block's own.</summary>
        public string Size = Core.Export.ExportPlan.DefaultSize;
        public string Orientation = "";
        /// <summary>Set by the export: empty on success, otherwise the reason it failed.</summary>
        public string Error = "";
    }

    internal sealed class ExportJob
    {
        public List<ExportFile> Files = new List<ExportFile>();
        public PdfSettings Pdf = new PdfSettings();
        public CadSettings Dwg = new CadSettings();
        public CadSettings Dgn = new CadSettings();
        public DwfSettings Dwf = new DwfSettings();
        public PdfSettings DwfPaper = new PdfSettings();
        public bool Dwfx;
        public NwcSettings Nwc = new NwcSettings();
        public IfcSettings Ifc = new IfcSettings();
        public ImageSettings Image = new ImageSettings();
    }

    internal interface IExportModel
    {
        ExportFormat Available { get; }
        List<string> DwgSetups();
        List<string> DgnSetups();
        /// <summary>The paper sizes PDF export can use, by name.</summary>
        List<string> PaperSizes();
        /// <summary>The view's or sheet's own parameters by name, as text, for file names.</summary>
        Dictionary<string, string> ParameterValues(long id);
        /// <summary>Write every file in the job. <paramref name="progress"/> gets the index of the file starting.</summary>
        WriteResult Export(ExportJob job, Action<int, double>? progress = null);
        /// <summary>Revit's saved print sets ("View/Sheet Sets"), each with the ids of its views and sheets.</summary>
        List<KeyValuePair<string, List<long>>> PrintSets();
        /// <summary>Save the sheets and views as a print set, replacing one of the same name.</summary>
        WriteResult SavePrintSet(string name, List<long> ids);
    }

    // ── Model Audit ──

    internal interface IIdsModel
    {
        /// <summary>
        /// The elements in scope as the IFC exporter would write them: IFC class, attributes,
        /// property sets, classifications, materials and containers. One read, then checked in memory.
        /// </summary>
        List<Core.Ids.IdsElement> IdsElements(Scope scope, Action<double>? progress = null);

        /// <summary>IFC class (upper case) to the Revit categories the exporter writes as it, for the Mapped Categories column.</summary>
        Dictionary<string, List<string>> IfcCategories();

        /// <summary>Parameter names elements of these categories carry (instance and type), sorted, to map IDS properties to.</summary>
        List<string> MappableParameters(IReadOnlyCollection<string> categories);

        /// <summary>Create and bind a project parameter per row (shared, in CamelRoots' own file), in one transaction.</summary>
        WriteResult CreateIdsParameters(IReadOnlyList<Core.Ids.IdsParamRow> rows);

        /// <summary>
        /// Export IFC with Revit's exporter from the setup, adding the user-defined property sets
        /// in <paramref name="psetFile"/>. The active view only, or the whole model.
        /// </summary>
        WriteResult ExportIdsIfc(IfcSettings settings, bool activeView, string psetFile, string path);

        /// <summary>A section box around the elements in the active 3D view (or the default 3D view).</summary>
        WriteResult BoxAround(IReadOnlyCollection<long> ids);
    }

    internal interface IAuditModel
    {
        /// <summary>Every loadable family type with how many instances are placed.</summary>
        List<Core.Audit.TypeUse> FamilyTypeUse();
        /// <summary>Every warning the model reports.</summary>
        List<Core.Audit.WarningRecord> Warnings();
        /// <summary>Delete families or types in one transaction; each one that can't go is a failure.</summary>
        WriteResult DeleteElements(IReadOnlyList<long> ids, string undoName);
    }

    // ── Model Purge and Revision Cleanup ──

    internal interface IPurgeModel
    {
        /// <summary>Everything of the given kinds, each marked used or unused. One collector pass per kind.</summary>
        List<Core.Cleanup.PurgeItem> PurgeItems(IReadOnlyCollection<Core.Cleanup.PurgeKind> kinds);
        /// <summary>
        /// Delete the ids in one undo step, in a safe order. With deepClean, families that stay are opened and their
        /// unused content purged. With quiet, Revit's warnings during the delete are dismissed.
        /// </summary>
        WriteResult PurgeElements(IReadOnlyList<long> ids, bool deepClean, bool quiet, Action<double>? progress = null);
    }

    internal sealed class RevisionCloudItem
    {
        public long Id { get; set; }
        public long Revision { get; set; }
        /// <summary>"Seq. 2 - Issued for tender".</summary>
        public string RevisionText { get; set; } = "";
        /// <summary>Where the cloud is drawn: a sheet ("A101 - Plans") or a view ("Level 1").</summary>
        public string Owner { get; set; } = "";
        /// <summary>The sheet the cloud shows on, directly or through a viewport; empty when on none.</summary>
        public string Sheet { get; set; } = "";
        public string Comments { get; set; } = "";
        public string Mark { get; set; } = "";
    }

    internal interface IRevisionCloudModel
    {
        List<RevisionCloudItem> RevisionClouds();
        /// <summary>
        /// Delete clouds. With keepOnSheets, each sheet that showed a revision only through these clouds gets the
        /// revision added by hand, so its revision schedule does not change.
        /// </summary>
        WriteResult RemoveClouds(IReadOnlyList<long> ids, bool keepOnSheets);
    }

    // ── Style Merge ──

    internal interface IStyleModel
    {
        /// <summary>Every style of a kind with its instance count. One pass per kind over the users of that style.</summary>
        List<Core.Styles.StyleEntry> Styles(Core.Styles.StyleKind kind);
        /// <summary>Move every user of each From style to its To style, in one undo step.</summary>
        WriteResult MergeStyles(Core.Styles.StyleKind kind, IReadOnlyList<(long From, long To)> pairs, Action<double>? progress = null);
        /// <summary>Delete styles; one still in use is a failure, not a delete.</summary>
        WriteResult DeleteStyles(Core.Styles.StyleKind kind, IReadOnlyList<long> ids);
        /// <summary>The elements that use a style, to select them in Revit.</summary>
        List<long> StyleUsers(Core.Styles.StyleKind kind, long id);
    }

    // ── CAD Layers ──

    internal sealed class CadLayerInfo
    {
        /// <summary>The layer's sub-category of the import's category.</summary>
        public long Id;
        public string Name = "";
        public string Color = "";
        /// <summary>Shown in the active view.</summary>
        public bool Visible = true;
        /// <summary>How many of each shape the layer holds, for the tracing list.</summary>
        public Dictionary<Core.Cad.CadShape, int> Shapes = new Dictionary<Core.Cad.CadShape, int>();
    }

    internal sealed class CadLinkInfo
    {
        /// <summary>The import instance.</summary>
        public long Id;
        public string Name = "";
        public bool IsLinked;
        public List<CadLayerInfo> Layers = new List<CadLayerInfo>();
    }

    internal interface ICadModel
    {
        /// <summary>Every CAD import and link, with its layers. Shape counts are read only with shapes on (it walks geometry).</summary>
        List<CadLinkInfo> CadLinks(bool shapes);
        /// <summary>Show or hide layers in the active view.</summary>
        WriteResult SetLayersVisible(IReadOnlyList<long> layers, bool visible);
        /// <summary>A layer's colour for the whole project ("#RRGGBB").</summary>
        WriteResult SetLayerColor(long layer, string color);
        /// <summary>Legends (or drafting views) to draw into instead of a new view.</summary>
        List<(long Id, string Name)> TraceTargets(bool legend);
        /// <summary>
        /// Draw the CAD's ticked layers as detail lines in a legend or drafting view: a new one named newName,
        /// or the existing target. byShape maps by shape instead of by layer.
        /// </summary>
        WriteResult TraceCad(long cad, IReadOnlyCollection<string> layers, Core.Cad.TracingMap map, bool byShape, bool legend, long target, string newName);
    }

    // ── Parameter Fill ──

    internal interface IFillModel
    {
        /// <summary>
        /// The properties of each element, by key of <see cref="Core.Data.ElementProps"/>: lengths in millimetres,
        /// yes/no as 1 or 0, ids as text. An element without a property (no location point) leaves it out.
        /// </summary>
        Dictionary<long, Dictionary<string, (double? Number, string? Text)>> ElementProperties(IReadOnlyList<long> ids, IReadOnlyCollection<string> keys, Action<double>? progress = null);
    }

    // ── Sheet Maker: revisions ──

    internal sealed class RevisionItem
    {
        public long Id;
        public int Sequence;
        public string Number = "";
        public string Date = "";
        public string Description = "";
        public bool Issued;
    }

    internal sealed class SheetRevisions
    {
        public long Id;
        public string Number = "";
        public string Name = "";
        public bool IsPlaceholder;
        /// <summary>Revisions added to the sheet by hand ("Revisions on Sheet").</summary>
        public List<long> Additional = new List<long>();
        /// <summary>Revisions the sheet shows because a cloud on it carries them; these can't be removed here.</summary>
        public List<long> FromClouds = new List<long>();
    }

    /// <summary>A sheet or placeholder as the Sheet Maker grid loads it.</summary>
    internal sealed class SheetRecord
    {
        public long Id;
        public string Number = "";
        public string Name = "";
        public bool IsPlaceholder;
        /// <summary>The asked-for parameter values, as display text.</summary>
        public Dictionary<string, string> Values = new Dictionary<string, string>();
        /// <summary>The views placed on the sheet: viewports, then schedules.</summary>
        public List<long> Views = new List<long>();
        public List<long> Additional = new List<long>();
        public List<long> FromClouds = new List<long>();
    }

    internal interface ISheetModel
    {
        /// <summary>The names of the parameters sheets carry that can be shown as columns.</summary>
        List<string> SheetParameters();
        /// <summary>Every sheet and placeholder, with the given parameters.</summary>
        List<SheetRecord> Sheets(IReadOnlyCollection<string> parameters);
        /// <summary>
        /// Make every staged change in one transaction: deletes, edits, new sheets (copied from
        /// their template sheet as each row asks), view placement and revisions.
        /// </summary>
        WriteResult ApplySheets(IReadOnlyList<Core.Sheets.SheetChange> changes, long titleBlock, Action<double>? progress = null);

        /// <summary>Every revision, in sequence order.</summary>
        List<RevisionItem> Revisions();
        List<SheetRevisions> SheetRevisions();
        /// <summary>Set each sheet's additional revisions, in one transaction.</summary>
        WriteResult SetSheetRevisions(IReadOnlyDictionary<long, List<long>> additional);
    }

    // ── Table Import ──

    internal interface ITableModel
    {
        List<KeyValuePair<string, long>> TextTypes();
        /// <summary>The text type's size on paper, mm.</summary>
        double TextSize(long textType);
        /// <summary>Tables imported earlier: views that carry a table link.</summary>
        List<ImportedTable> ImportedTables();
        /// <summary>The folder the project is saved in, for relative paths ("" when unsaved).</summary>
        string ModelFolder();
        /// <summary>Line style names (Lines subcategories).</summary>
        List<string> LineStyleNames();
        /// <summary>Whether the project has a legend view to copy; legends cannot be made from nothing.</summary>
        bool HasLegendView();
        /// <summary>Create or update each job's view in one transaction; sets each link's ViewId and FileTicks.</summary>
        WriteResult ApplyTables(IReadOnlyList<TableJob> jobs, TableSettings settings, Action<double>? progress = null);
        /// <summary>Copies of the views with their tables and links.</summary>
        WriteResult DuplicateTableViews(IReadOnlyList<long> views);
        WriteResult DeleteTableViews(IReadOnlyList<long> views);
        /// <summary>Remove the link and keep the view as it is.</summary>
        WriteResult UnlinkTables(IReadOnlyList<long> views);
        /// <summary>Store changed links (path, auto sync…) on their views.</summary>
        WriteResult SaveLinks(IReadOnlyList<TableLink> links);
        /// <summary>The project's key schedules, with their fields and current keys.</summary>
        List<KeyScheduleInfo> KeySchedules();
        /// <summary>Add and update key schedule rows in one transaction.</summary>
        WriteResult FillKeySchedule(long schedule, IReadOnlyList<KeyRow> rows, Action<double>? progress = null);
    }

    internal sealed class ImportedTable
    {
        public TableLink Link = new TableLink();
        public string ViewName = "";
        public bool OnSheet;
    }

    /// <summary>One row of Apply: the link, and the laid table or the image pages.</summary>
    internal sealed class TableJob
    {
        public TableLink Link = new TableLink();
        public StyledTable? Table;
        public string FullPath = "";
        public List<int> Pages = new List<int>();
    }

    /// <summary>The settings dialog: formatting, black and white, style mapping.</summary>
    internal sealed class TableSettings
    {
        public bool AdvancedMapping = true;
        public UpdateBehavior Update = UpdateBehavior.DataOnly;
        public TextLineMode TextLines = TextLineMode.Keep;
        public BackgroundMode Backgrounds = BackgroundMode.KeepGrays;
        public bool SystemDecimal;
        /// <summary>Excel border key to a Revit line style; missing or "" makes "CamelRoots &lt;key&gt;".</summary>
        public Dictionary<string, string> LineMap = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Excel font key to a text type id; missing or -1 makes "CamelRoots &lt;key&gt;".</summary>
        public Dictionary<string, long> TextMap = new Dictionary<string, long>(StringComparer.Ordinal);
        /// <summary>Without advanced mapping every text uses this type and every line Thin Lines.</summary>
        public long PlainTextType = -1;
    }

    internal sealed class KeyScheduleInfo
    {
        public long Id;
        public string Name = "";
        public string Category = "";
        /// <summary>The key field's name as the schedule shows it ("Key Name").</summary>
        public string KeyField = "Key Name";
        public List<string> Fields = new List<string>();
        public List<string> Keys = new List<string>();
    }

    // ── Points and point clouds ──

    internal sealed class PlacedPoint
    {
        public long Id;
        public string Name = "";
        public string Category = "";
        /// <summary>Shared (survey) coordinates, feet.</summary>
        public double X, Y, Z;
    }

    internal sealed class CloudItem
    {
        public long Id;
        public string Name = "";
        public bool Visible;
        public string Status = "";
        public string Path = "";
    }

    internal interface IPointModel
    {
        /// <summary>Locations of elements of the category, in shared coordinates.</summary>
        List<PlacedPoint> Points(CategoryInfo category);
        /// <summary>Point-based family types that can mark a point: name to id.</summary>
        List<KeyValuePair<string, long>> MarkerTypes();
        WriteResult PlacePoints(IReadOnlyList<SurveyPoint> points, LengthUnit unit, long markerType, string nameParameter);
        List<CloudItem> PointClouds();
        /// <summary>Show or hide the clouds in the given views, or in the active view when none are given.</summary>
        WriteResult SetCloudVisibility(IReadOnlyList<long> clouds, bool visible, IReadOnlyList<long>? views = null);
        /// <summary>Link ReCap files (.rcp/.rcs) as point clouds, placed origin to origin or by shared coordinates.</summary>
        WriteResult LinkClouds(IReadOnlyList<string> paths, Core.Points.CloudPlacement placement);
        /// <summary>Point a cloud whose file moved at its new location.</summary>
        WriteResult RelinkCloud(long cloud, string path);
        /// <summary>Remove the point clouds and their types from the project.</summary>
        WriteResult RemoveClouds(IReadOnlyList<long> clouds);
    }

    // ── Point cloud tools ──

    internal sealed class ScopeBoxInfo
    {
        public string Name = "";
        /// <summary>Model coordinates, mm.</summary>
        public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
    }

    internal sealed class CloudDisplay
    {
        public Core.Points.CloudColorMode Color;
        public bool Halftone;
        /// <summary>Why the colour cannot change here (a view template controls it), or "".</summary>
        public string Locked = "";
    }

    /// <summary>
    /// The point cloud tools on the model. Lengths are mm in model (internal) coordinates.
    /// The filter applies to every point cloud in the project, as Revit's own selection filter does.
    /// </summary>
    internal interface ICloudModel : IPointModel
    {
        string ActiveViewName();
        /// <summary>Plans, sections, elevations and orthographic 3D views take a drawn box.</summary>
        bool ViewTakesBox();
        /// <summary>Levels marked Building Story, mm.</summary>
        List<Core.Points.LevelInfo> StoryLevels();
        List<ScopeBoxInfo> ScopeBoxBounds();
        /// <summary>Boundaries and presets kept in the model.</summary>
        Core.Points.CloudStore LoadCloudStore();
        WriteResult SaveCloudStore(Core.Points.CloudStore store);
        /// <summary>Keep only the points inside every plane on every cloud; no planes clears the filter.</summary>
        WriteResult FilterClouds(IReadOnlyList<Core.Points.Plane3> planes);
        /// <summary>Whether any point lies inside the planes (sampled), for greying out empty spaces and boundaries.</summary>
        bool AnyPointInside(IReadOnlyList<Core.Points.Plane3> planes);
        CloudDisplay ReadCloudDisplay();
        WriteResult SetCloudDisplay(CloudDisplay display, IReadOnlyList<Core.Points.LevelInfo> levels);
        void SelectElements(IReadOnlyList<long> ids);
        WriteResult IsolateInView(long cloud);
        void ZoomTo(long cloud);
        /// <summary>Points of the clouds (the visible ones when none are given), filtered, thinned to the density. Model coordinates, mm.</summary>
        List<Core.Points.CloudPoint> ReadCloudPoints(IReadOnlyList<long>? clouds, Core.Points.CloudDensity density);
        /// <summary>A .pts or .xyz file (metres) as a new point cloud at the internal origin.</summary>
        WriteResult ImportAsciiCloud(string path);
        /// <summary>A new family from the template with the DXF imported into it, opened for editing.</summary>
        WriteResult DxfToFamily(string template, string dxf, bool originToOrigin);
        /// <summary>Revit's family template folder from its options.</summary>
        string FamilyTemplateFolder();
    }

    /// <summary>Runs work where the model may be changed: at once in the Studio, through an external event in Revit.</summary>
    internal interface IModelRunner
    {
        void Run(Action work);
        /// <summary>A rectangle drawn by the user in the active view, in model mm (min, max), or null when cancelled. Revit only.</summary>
        void PickBox(Action<(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)?> done);
    }

    // ── Data Link extras ──

    internal sealed class ScheduleItem
    {
        public long Id;
        public string Name = "";
        public string Category = "";
    }

    internal interface IScheduleModel
    {
        List<ScheduleItem> Schedules();
        /// <summary>The schedule's body as text, header row first, as Revit shows it.</summary>
        List<string?[]> ReadSchedule(long id);
        /// <summary>The schedule's elements, one row each, with the schedule's fields as editable columns, so it can round-trip like any Data Link table.</summary>
        ParamTable ReadScheduleTable(long id);
        /// <summary>One row per type: identity, instance count, then the type parameters.</summary>
        ParamTable ReadTypes(string tableName, IReadOnlyList<long> ids, IReadOnlyList<ParamColumn> typeColumns);
    }

    // ── Family Editor ──

    internal sealed class FamilyItem
    {
        public long Id;
        public string Name = "";
        public string Category = "";
        public int Types;
    }

    internal interface IFamilyModel
    {
        /// <summary>Loadable families that can be opened for editing.</summary>
        List<FamilyItem> Families();
        /// <summary>The family parameters of the families, by name (opens each family once; slow).</summary>
        List<ParamInfo> FamilyParameters(IReadOnlyList<long> families, Action<double>? progress = null);
        /// <summary>One row per family type with the named family parameters.</summary>
        ParamTable ReadFamilies(IReadOnlyList<long> families, IReadOnlyList<ParamColumn> columns, Action<double>? progress = null);
        /// <summary>Write the changes into each family and load it back into the project.</summary>
        WriteResult ApplyFamilies(IReadOnlyList<CellChange> changes, Action<double>? progress = null);
        /// <summary>Rename family parameters (old to new) in every family that has them, then load each back.</summary>
        WriteResult RenameFamilyParameters(IReadOnlyList<long> families, IReadOnlyList<KeyValuePair<string, string>> renames, Action<double>? progress = null);
    }

    // ── Family library ──

    internal enum FamilyKind { Loadable, System, ModelGroup, Assembly }

    /// <summary>One family type, as the Export, Edit and Health tabs list them.</summary>
    internal sealed class FamilyTypeRow
    {
        public long FamilyId;
        public long TypeId;
        public string Family = "";
        public string Type = "";
        public string Category = "";
        public FamilyKind Kind;
        /// <summary>The linked model it comes from; empty for the open model.</summary>
        public string Link = "";
        /// <summary>The id of that link instance, or -1.</summary>
        public long LinkId = -1;
    }

    /// <summary>One element and its workset, for the Worksets tab.</summary>
    internal sealed class WorksetRow
    {
        public long Id;
        public string Category = "";
        public string Family = "";
        public string Type = "";
        public string Level = "";
        public long Workset;
        public bool ReadOnly;
    }

    internal interface IFamilyLibraryModel
    {
        /// <summary>The Revit year this add-in runs in.</summary>
        int RevitYear { get; }
        /// <summary>Family types in the scope; with links, the loadable families of loaded links too.</summary>
        List<FamilyTypeRow> FamilyTypes(Scope scope, bool includeLinks);
        /// <summary>Rename families and types: id to new name, in one transaction.</summary>
        WriteResult RenameFamilyNames(IReadOnlyList<KeyValuePair<long, string>> renames);
        /// <summary>
        /// Save each family to its planned path. A file there saved by a newer Revit is kept and
        /// the family is saved under <see cref="Core.Families.FamilyLibrary.Versioned"/> instead
        /// (listed in Notes). Revit's numbered backups are moved to zBackup or deleted.
        /// </summary>
        WriteResult ExportFamilies(IReadOnlyList<Core.Families.ExportTarget> rows, Core.Families.LibraryPrefs prefs, Action<double>? progress = null);
        /// <summary>The Revit year each family file was saved in, 0 when unknown.</summary>
        Dictionary<string, int> FileYears(IReadOnlyList<string> paths);
        /// <summary>Load the family files into the project, overwriting families of the same name.</summary>
        WriteResult LoadFamilies(IReadOnlyList<string> paths, Action<double>? progress = null);

        bool IsWorkshared { get; }
        List<KeyValuePair<string, long>> Worksets();
        WriteResult CreateWorkset(string name);
        WriteResult RenameWorkset(long id, string name);
        /// <summary>Elements of the categories in the scope with their workset.</summary>
        List<WorksetRow> ElementWorksets(Scope scope, IReadOnlyCollection<long> categories);
        WriteResult SetWorksets(IReadOnlyList<KeyValuePair<long, long>> elementToWorkset);

        /// <summary>Open each family once and check it; the result is per family type.</summary>
        Dictionary<long, Core.Families.HealthResult> CheckHealth(IReadOnlyList<FamilyTypeRow> types, Action<double>? progress, Func<bool> cancelled);
    }

    // ── Project Standards ──

    /// <summary>A project open in this Revit session.</summary>
    internal sealed class OpenProject
    {
        public string Key = "";
        public string Title = "";
        public bool IsActive;
    }

    /// <summary>Something Project Standards can copy: a view, a sheet, a template, a type, a family…</summary>
    internal sealed class StandardItem
    {
        public long Id;
        public string Group = "";
        public string Name = "";
        public bool CanRename = true;
    }

    internal enum ClashChoice { Skip, Overwrite }

    internal interface IStandardsModel
    {
        List<OpenProject> OpenProjects();
        List<StandardItem> StandardItems(string project);
        WriteResult RenameStandards(string project, IReadOnlyList<KeyValuePair<long, string>> renames);
        /// <summary>For each target, the items whose name is already used there by the same kind of element.</summary>
        Dictionary<string, List<long>> Clashes(string source, IReadOnlyList<long> items, IReadOnlyList<string> targets);
        /// <summary>Copy the items into each target. Clashing items are skipped or overwritten as chosen per target and item.</summary>
        WriteResult Transfer(string source, IReadOnlyList<long> items, IReadOnlyList<string> targets, Func<string, long, ClashChoice> onClash, Action<double>? progress = null);
    }
}

namespace CamelRoots.Model
{
    using CamelRoots.Core.Filtering;

    // ── Smart Filter ──

    /// <summary>A room, space, mass, zone, area or scope box elements can sit inside.</summary>
    internal sealed class ContainerItem
    {
        public long Id { get; set; }
        public string Number { get; set; } = "";
        public string Name { get; set; } = "";
        public string Level { get; set; } = "";
        /// <summary>Number and name as Set Parameter Value writes them.</summary>
        public string Label => Number.Length > 0 && Name.Length > 0 ? Number + " " + Name : Number + Name;
    }

    /// <summary>A rule-based filter defined in the project (View/Visibility filters).</summary>
    internal sealed class RuleFilterItem
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public List<long> Categories { get; } = new List<long>();
    }

    /// <summary>A saved selection (Manage > Selection > Save).</summary>
    internal sealed class SavedSelectionItem
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public List<long> Ids { get; } = new List<long>();
    }

    internal interface ISmartFilterModel
    {
        /// <summary>Category, family, type and in-place flag of each element, for the grouped grid.</summary>
        List<ElementKey> Describe(IReadOnlyCollection<long> ids);
        List<ContainerItem> Containers(ContainerKind kind, Scope scope);
        /// <summary>For each container asked for, the elements (of those given) inside it.</summary>
        Dictionary<long, List<long>> Contained(ContainerKind kind, IReadOnlyCollection<long> containers, IReadOnlyCollection<long> elements);
        /// <summary>Levels and horizontal reference planes, lowest first.</summary>
        List<LevelRef> LevelRefs();
        /// <summary>Bottom and top of each element's extent, in millimetres.</summary>
        Dictionary<long, KeyValuePair<double, double>> Heights(IReadOnlyCollection<long> ids);
        List<RuleFilterItem> RuleFilters();
        /// <summary>The elements (of those given) that pass the project filter.</summary>
        HashSet<long> Passing(long filterId, IReadOnlyCollection<long> elements);
        List<SavedSelectionItem> Selections();
        WriteResult SaveSelection(string name, IReadOnlyCollection<long> ids);
        /// <summary>Write text into an instance text parameter, one value per element, as one undo step.</summary>
        WriteResult SetText(string parameter, IReadOnlyDictionary<long, string> values);
        /// <summary>Views (not templates) whose elements can be coloured, name to id.</summary>
        List<KeyValuePair<string, long>> ColourableViews();
        long ActiveViewId { get; }
        /// <summary>Zoom the active view to the elements (Revit's Show).</summary>
        void Show(IReadOnlyCollection<long> ids);
        WriteResult ColourIn(IReadOnlyCollection<long> views, IReadOnlyList<KeyValuePair<Rgb, List<long>>> groups, bool edges);
        WriteResult ResetColoursIn(IReadOnlyCollection<long> views, IReadOnlyCollection<long> ids);
    }
}

namespace CamelRoots.Model
{
    using CamelRoots.Core.Numbering;

    // ── Renumber ──

    internal interface IRenumberLineModel
    {
        /// <summary>Each element's extent on plan, in the same units as a picked line's points.</summary>
        Dictionary<long, Rect2> PlanBoxes(IReadOnlyCollection<long> ids);
    }

    // ── glTF Export ──

    internal interface IGltfModel
    {
        /// <summary>Model categories, each with its families as leaves (id = a family key, Detail = element count), in the scope.</summary>
        List<Core.Frame.CheckNode> GltfTree(Scope scope);
        /// <summary>Triangulate the ticked families in the scope (and, with links, the same categories in loaded links) and write a .gltf or .glb file.</summary>
        WriteResult ExportGltf(IReadOnlyCollection<long> families, Scope scope, bool links, Core.Gltf.GltfOptions options, string path, Action<double>? progress = null);
    }

    // ── Measure 3D ──

    internal enum MeasureMode { TwoPoints, Point, Edge }

    internal interface IMeasureModel
    {
        /// <summary>A point in millimetres from the internal origin, seen from another origin.</summary>
        Core.Measure.Point3 FromOrigin(Core.Measure.Point3 internalMm, Core.Data.RefPoint origin);
    }

    // ── Family Previews ──

    internal interface IPreviewModel
    {
        /// <summary>The category of the family being edited, or null when the active document is a project.</summary>
        string? CurrentFamilyCategory { get; }
        /// <summary>Titles of the family documents open in this session.</summary>
        List<string> OpenFamilies();
        /// <summary>Set up the preview view of the family being edited and save it with that view as its preview.</summary>
        WriteResult UpdateCurrentPreview(Core.Thumbs.ThumbnailSettings settings);
        /// <summary>Open each .rfa (or each open family by title), set its preview view and save it.</summary>
        WriteResult UpdatePreviews(IReadOnlyList<string> filesOrTitles, bool openFamilies, Core.Thumbs.ThumbnailSettings settings, Action<double>? progress = null);
    }
}
