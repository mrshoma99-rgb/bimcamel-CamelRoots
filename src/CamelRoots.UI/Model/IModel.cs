using System;
using System.Collections.Generic;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Core.Numbering;
using CamelRoots.Core.Sheets;
using CamelRoots.UI;

namespace CamelRoots.Model
{
    /// <summary>Which elements a tool works on.</summary>
    internal sealed class SheetsMade
    {
        public int Made;
        public int Placed;
        public List<string> Failures = new List<string>();
    }

    internal enum Scope
    {
        WholeModel = 0,
        ActiveView = 1,
        Selection = 2,
    }

    /// <summary>A category and the ids of its elements in the current scope.</summary>
    internal sealed class CategoryInfo
    {
        public CategoryInfo(long id, string name, bool isAnnotation)
        {
            Id = id;
            Name = name;
            IsAnnotation = isAnnotation;
        }

        public long Id { get; }
        public string Name { get; }
        public bool IsAnnotation { get; }
        /// <summary>Architecture, Structure, Mechanical… as Revit's Filters dialog groups categories.</summary>
        public string Discipline { get; set; } = Core.Frame.Disciplines.General;
        public List<long> Elements { get; } = new List<long>();
        public int Count => Elements.Count;
    }

    /// <summary>A parameter a category's elements carry, as a column candidate.</summary>
    internal sealed class ParamInfo
    {
        public ParamInfo(string key, string name, ColumnKind kind, ValueKind valueKind, string group, bool onType)
        {
            Key = key;
            Name = name;
            Kind = kind;
            ValueKind = valueKind;
            Group = group;
            OnType = onType;
        }

        public string Key { get; }
        public string Name { get; }
        public ColumnKind Kind { get; set; }
        public ValueKind ValueKind { get; set; }
        public string Group { get; }
        public bool OnType { get; }

        public string KindLabel => Kind switch
        {
            ColumnKind.Instance => Tr.T("Instance"),
            ColumnKind.Type => Tr.T("Type"),
            ColumnKind.ReadOnly => Tr.T(OnType ? "Type, read-only" : "Read-only"),
            _ => Tr.T("Identity"),
        };

        public ParamColumn ToColumn() => new ParamColumn(Key, Name, Kind, ValueKind);
    }

    /// <summary>The outcome of a write.</summary>
    internal sealed class WriteResult
    {
        public int Written;
        public List<string> Failures { get; } = new List<string>();
        /// <summary>Things worth telling that are not failures, such as a file saved under another name.</summary>
        public List<string> Notes { get; } = new List<string>();
    }

    /// <summary>A loaded Revit link whose elements can be read (never written).</summary>
    internal sealed class LinkSource
    {
        public LinkSource(long id, string name, int instances) { Id = id; Name = name; Instances = instances; }
        /// <summary>The link type's id in the host model.</summary>
        public long Id { get; }
        public string Name { get; }
        public int Instances { get; }
        public override string ToString() => Name;
    }

    /// <summary>Something Rename can rename: a family, type, view or sheet.</summary>
    internal sealed class NamedItem
    {
        public NamedItem(long id, string name, string scope, string category)
        {
            Id = id; Name = name; Scope = scope; Category = category;
        }

        public long Id { get; }
        public string Name { get; }
        /// <summary>Names must be unique within a scope (a family's types, all views, …).</summary>
        public string Scope { get; }
        public string Category { get; }
    }

    internal enum NameKind
    {
        Families = 0,
        Types = 1,
        Views = 2,
        Sheets = 3,
    }

    /// <summary>Where an element sits on plan, for numbering. At is null when it has no location.</summary>
    internal readonly struct Located
    {
        public Located(long id, Point2? at, string level) { Id = id; At = at; Level = level; }
        public long Id { get; }
        public Point2? At { get; }
        public string Level { get; }
    }

    /// <summary>An element's values by parameter name, for the rule engine.</summary>
    internal interface IElementReader : IValueSource
    {
        IElementReader For(long id);
        string Family(long id);
        string Type(long id);
    }

    /// <summary>Pseudo-parameters every element answers, listed first in parameter pickers.</summary>
    internal static class Pseudo
    {
        public const string Category = "Category";
        public const string Family = "Family";
        public const string Type = "Type";
        public const string FamilyAndType = "Family and Type";
        public const string Level = "Level";
        public const string Id = "Element Id";

        public static readonly string[] All = { Category, Family, Type, FamilyAndType, Level, Id };
    }

    /// <summary>
    /// Everything the tool windows ask of a Revit document. The add-in implements it over the
    /// Revit API (Host/RevitModel); the Studio app implements it over sample data, so every
    /// window can be opened, clicked through and photographed without Revit.
    ///
    /// Calls happen on the UI thread while a tool window is modal over Revit, which is Revit's
    /// API thread, so the Revit implementation can read and write directly.
    /// </summary>
    internal interface IModel : IParameterModel, IViewModel, IAlignModel, IExportModel, ITableModel, IPointModel, IScheduleModel, IFamilyModel, ISheetModel, IAuditModel, IIdsModel, ISectionBoxModel, IFamilyLibraryModel, IStandardsModel, ISmartFilterModel, IRenumberLineModel, ICloudModel, IPurgeModel, IRevisionCloudModel, IStyleModel, ICadModel, IFillModel, IGltfModel, IMeasureModel, IPreviewModel
    {
        /// <summary>The document's title, without extension.</summary>
        string Title { get; }

        /// <summary>True for a linked model: everything can be read, nothing can be written.</summary>
        bool IsReadOnly { get; }

        /// <summary>The loaded links of this model, one per link type.</summary>
        List<LinkSource> Links();

        /// <summary>A read-only model over a loaded link, or null when it is no longer loaded.</summary>
        IModel? OpenLink(long linkId);

        /// <summary>The ids in the user's selection, in the order Revit reports them.</summary>
        IReadOnlyList<long> Selection { get; }

        // ── Elements and parameters ──
        List<CategoryInfo> Categories(Scope scope, bool includeAnnotation);
        List<ParamInfo> Parameters(CategoryInfo category, int sample = 400);
        /// <summary>A short label per element: "Family: Type" when <paramref name="byType"/>, otherwise its name (a room's number and name).</summary>
        Dictionary<long, string> Labels(IReadOnlyList<long> ids, bool byType);
        ParamTable Read(string tableName, IReadOnlyList<long> ids, IReadOnlyList<ParamColumn> columns, Action<double>? progress = null);

        /// <summary>The model's current values for exactly the rows and columns of an edited sheet.</summary>
        ParamTable CurrentFor(ParamTable edited);

        /// <summary>Write every change in one transaction, so it is one undo step.</summary>
        WriteResult Apply(IReadOnlyList<CellChange> changes, string undoName, Action<double>? progress = null);

        /// <summary>Show a message that needs reading, such as a list of failures.</summary>
        void Report(string title, string text);

        // ── Smart Filter ──
        IElementReader Reader();
        void Select(IReadOnlyCollection<long> ids);
        /// <summary>Temporarily isolate the ids in the active view; returns the view's name.</summary>
        string Isolate(IReadOnlyCollection<long> ids);
        /// <summary>Override colours in the active view, one colour per group.</summary>
        void Colour(IReadOnlyList<KeyValuePair<Rgb, List<long>>> groups);
        void ResetColours(IReadOnlyCollection<long> ids);

        // ── Renumber ──
        List<Located> Locate(CategoryInfo category);
        Dictionary<long, string?> Values(IReadOnlyList<long> ids, string key);
        /// <summary>Values the parameter already holds on elements of the category outside the run.</summary>
        HashSet<string> TakenValues(CategoryInfo category, string key, ICollection<long> run);
        /// <summary>Parameter keys tried first when Renumber picks a default (room number, mark).</summary>
        IReadOnlyList<string> NumberKeys { get; }

        // ── Rename ──
        List<NamedItem> Nameables(NameKind kind);
        WriteResult Rename(IReadOnlyList<KeyValuePair<long, string>> order, string undoName);

        // ── Sheet Maker ──
        List<KeyValuePair<string, long>> TitleBlocks();
        HashSet<string> SheetNumbers();
        /// <summary>Create the sheets; with <paramref name="placeholders"/> they are placeholder sheets, with no title block.</summary>
        /// <summary>Create the sheets in one transaction, placing each entry's view (ViewId) at the sheet's centre.</summary>
        SheetsMade CreateSheets(IReadOnlyList<SheetEntry> entries, long titleBlockId, bool placeholders = false, Action<double>? progress = null);
    }
}
