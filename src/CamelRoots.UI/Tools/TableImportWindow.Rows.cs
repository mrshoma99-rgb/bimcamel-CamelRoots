using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Tables;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>One table in the grid: an imported view with its link, or a file staged for import.</summary>
    internal sealed class TableRow : Notify
    {
        private bool _on, _autoSync, _blackWhite;
        private StageState _state;
        private string _name = "", _dpi = "300", _sheet = "", _region = TableImportWindow.UsedRange, _pages = "", _scale = "1", _modified = "", _fullPath = "";
        private List<string> _sheets = new List<string>(), _regions = new List<string> { TableImportWindow.UsedRange };
        private int _pageCount = 1;
        private bool _loading;

        private TableRow(TableLink link) { Link = link; }

        public TableLink Link { get; }
        /// <summary>Set by an edit after import: Apply rewrites the view.</summary>
        public bool Edited { get; private set; }
        public Action? Changed { get; set; }
        public Func<string, List<string>>? RegionsFor { get; set; }

        public static TableRow New(string path, TableSource source, TableSettings settings, long ticks)
        {
            var link = new TableLink { Path = path, Source = source, FileTicks = ticks, View = TableViewKind.Legend, Scale = 1, Dpi = 300 };
            var r = new TableRow(link)
            {
                _state = StageState.ToCreate,
                _fullPath = path,
                _name = Path.GetFileNameWithoutExtension(path),
                _modified = Stamp(ticks),
            };
            r._dpi = link.Dpi.ToString(CultureInfo.InvariantCulture);
            return r;
        }

        public static TableRow Existing(ImportedTable t, string fullPath)
        {
            var l = t.Link;
            var r = new TableRow(l)
            {
                _state = StageState.Unchanged,
                _fullPath = fullPath,
                _name = t.ViewName.Length > 0 ? t.ViewName : l.ViewName,
                _autoSync = l.AutoSync,
                _blackWhite = l.BlackWhite,
                _dpi = l.Dpi.ToString(CultureInfo.InvariantCulture),
                _sheet = l.Sheet,
                _scale = l.Scale.ToString(CultureInfo.InvariantCulture),
                _modified = Stamp(l.FileTicks),
            };
            r._region = l.Region == RegionKind.PrintArea ? TableImportWindow.PrintArea : l.Region == RegionKind.Named ? l.RegionName : TableImportWindow.UsedRange;
            if (l.Source == TableSource.Pdf) r._pages = l.RegionName;
            return r;
        }

        public static string Stamp(long ticks) => ticks <= 0 ? "" : new DateTime(ticks, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture);

        // ── Shown columns ──

        public bool On { get => _on; set => Set(ref _on, value); }

        public StageState State
        {
            get => _state;
            set { Set(ref _state, value); Changed?.Invoke(); }
        }

        public string SourceText => Link.Source switch
        {
            TableSource.Excel => "Excel",
            TableSource.Csv => "CSV",
            TableSource.Pdf => "PDF",
            _ => Tr.T("Image"),
        };

        public string TypeText => Link.IsImage ? Tr.T("Image") : Tr.T("Table");
        public bool IsImage => Link.IsImage;
        public bool IsTable => !Link.IsImage;
        public bool IsExcel => Link.Source == TableSource.Excel;
        public Visibility ExcelVisible => IsExcel || Link.Source == TableSource.Csv ? Visibility.Visible : Visibility.Collapsed;
        public Visibility SheetVisible => IsExcel ? Visibility.Visible : Visibility.Hidden;
        public Visibility ImageVisible => IsImage ? Visibility.Visible : Visibility.Hidden;
        public Visibility PdfVisible => Link.Source == TableSource.Pdf ? Visibility.Visible : Visibility.Collapsed;

        public string Name { get => _name; set { if (_name == value) return; Set(ref _name, value ?? ""); Touch(); } }

        public List<string> DpiChoices { get; } = new List<string> { "72", "150", "300", "600" };

        public string Dpi
        {
            get => IsImage ? _dpi : "";
            set
            {
                if (!IsImage || value == null || value == _dpi) return;
                Set(ref _dpi, value);
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var d)) Link.Dpi = d;
                Touch();
            }
        }

        /// <summary>The DPI as a position in <see cref="DpiChoices"/>, which a combo cell binds most reliably.</summary>
        public int DpiIndex
        {
            get => IsImage ? DpiChoices.IndexOf(_dpi) : -1;
            set { if (value >= 0 && value < DpiChoices.Count) Dpi = DpiChoices[value]; Raise(nameof(DpiIndex)); }
        }

        public bool AutoSync { get => _autoSync; set { Set(ref _autoSync, value); Link.AutoSync = value; Touch(linkOnly: true); } }

        public bool BlackWhite { get => _blackWhite; set { Set(ref _blackWhite, value); Link.BlackWhite = value; Touch(); } }

        public string Modified { get => _modified; set => Set(ref _modified, value); }

        public List<string> Sheets { get => _sheets; private set => Set(ref _sheets, value); }

        public string Sheet
        {
            get => _sheet;
            set
            {
                if (value == null || value == _sheet) return;
                Set(ref _sheet, value);
                Link.Sheet = value;
                if (RegionsFor != null) Regions = RegionsFor(value);
                if (!_regions.Contains(_region)) Region = TableImportWindow.UsedRange;
                Touch();
            }
        }

        public List<string> Regions { get => _regions; private set => Set(ref _regions, value); }

        public string Region
        {
            get => _region;
            set
            {
                if (value == null || value == _region) return;
                Set(ref _region, value);
                if (value == TableImportWindow.UsedRange) { Link.Region = RegionKind.UsedRange; Link.RegionName = ""; }
                else if (value == TableImportWindow.PrintArea) { Link.Region = RegionKind.PrintArea; Link.RegionName = ""; }
                else { Link.Region = RegionKind.Named; Link.RegionName = value; }
                Touch();
            }
        }

        public string Pages
        {
            get => _pages;
            set
            {
                if (value == _pages) return;
                Set(ref _pages, value ?? "");
                Link.RegionName = _pages;
                Touch();
            }
        }

        public int PageCount { get => _pageCount; set { _pageCount = Math.Max(1, value); Raise(nameof(PageNote)); } }

        public string PageNote => _pageCount == 1 ? Tr.T("1 page") : Tr.F("{0} pages", _pageCount);

        public List<string> ViewChoices => IsImage
            ? new List<string> { Tr.T("Legend View"), Tr.T("Drafting View") }
            : new List<string> { Tr.T("Legend View"), Tr.T("Drafting View"), Tr.T("Schedule View") };

        /// <summary>The view type is fixed once the view exists; Recreate View in the settings changes it.</summary>
        public bool ViewTypeOpen => Link.ViewId < 0;

        public string ViewText
        {
            get => Tr.T(Link.View == TableViewKind.Drafting ? "Drafting View" : Link.View == TableViewKind.Schedule ? "Schedule View" : "Legend View");
            set
            {
                if (value == null) return;
                var kind = value == Tr.T("Drafting View") ? TableViewKind.Drafting : value == Tr.T("Schedule View") ? TableViewKind.Schedule : TableViewKind.Legend;
                if (kind == Link.View) return;
                Link.View = kind;
                Raise(nameof(ViewText));
                Raise(nameof(ScaleOpen));
                Touch();
            }
        }

        public bool ScaleOpen => Link.View != TableViewKind.Schedule;

        public string ScaleText
        {
            get => _scale;
            set
            {
                if (value == null || value == _scale) return;
                if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var s) || s < 1 || s > 24000) { Raise(nameof(ScaleText)); return; }
                Set(ref _scale, s.ToString(CultureInfo.InvariantCulture));
                Link.Scale = s;
                Touch();
            }
        }

        public string FullPath => _fullPath;

        public string PathText => Link.Relative ? Link.Path : _fullPath;

        // ── Changes ──

        public void SetSheets(List<string> sheets, List<string>? regions)
        {
            _loading = true;
            Sheets = sheets;
            if (_sheet.Length == 0 && sheets.Count > 0) _sheet = Link.Sheet.Length > 0 ? Link.Sheet : sheets[0];
            Raise(nameof(Sheet));
            Regions = regions ?? (RegionsFor != null ? RegionsFor(_sheet) : _regions);
            if (!_regions.Contains(_region)) _regions.Add(_region);
            Raise(nameof(Region));
            _loading = false;
        }

        public void SetRelative(bool relative, string folder)
        {
            Link.Relative = relative;
            Link.Path = relative ? TableLink.MakeRelative(_fullPath, folder) : _fullPath;
            Raise(nameof(PathText));
            Touch(linkOnly: true);
        }

        public void Relink(string path, TableSource source, string folder, long ticks)
        {
            _fullPath = path;
            Link.Source = source;
            Link.Path = Link.Relative && folder.Length > 0 ? TableLink.MakeRelative(path, folder) : path;
            Modified = Stamp(ticks);
            Raise(nameof(PathText));
            Raise(nameof(FullPath));
            Raise(nameof(SourceText));
            Touch();
            if (Link.ViewId >= 0) State = StageState.Outdated;
        }

        /// <summary>A link-only change (auto sync, path) on an imported table is still written on Apply.</summary>
        private void Touch(bool linkOnly = false)
        {
            if (_loading) return;
            if (Link.ViewId < 0) return;
            Edited = true;
            if (_state == StageState.Unchanged) State = StageState.Modified;
        }

        public void Applied()
        {
            Edited = false;
            State = StageState.Unchanged;
            Modified = Stamp(Link.FileTicks);
            Raise(nameof(ViewTypeOpen));
        }
    }
}
