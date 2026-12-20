using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Thumbs;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Family Previews: how a family's preview image is drawn (view, display style, detail level, per
    /// category if needed), then update the family being edited or many families at once.
    /// </summary>
    internal sealed class FamilyPreviewsWindow : ToolWindow
    {
        private static readonly string[] CommonCategories =
        {
            "Casework", "Doors", "Electrical Equipment", "Electrical Fixtures", "Furniture", "Furniture Systems", "Generic Models",
            "Lighting Fixtures", "Mechanical Equipment", "Plumbing Fixtures", "Specialty Equipment", "Structural Columns",
            "Structural Framing", "Windows", "Annotation Symbols", "Detail Items", "Title Blocks",
        };

        private readonly IModel _model;
        private readonly ThumbnailSettings _s = Load();
        private readonly ObservableCollection<OverrideRow> _overrides = new ObservableCollection<OverrideRow>();
        private readonly ObservableCollection<PickRow<string>> _files = new ObservableCollection<PickRow<string>>();
        private bool _openFamilies;
        private string _sourceFolder = "";

        private static string FilePath => Path.Combine(Path.GetDirectoryName(Core.Text.UserSettings.DefaultPath) ?? "", "family-previews.ini");

        public FamilyPreviewsWindow(IModel model, IntPtr owner, int tab = 0)
            : base("Family Previews", "The preview image of families, one or many at a time", "Fam.Model", Glyphs.Picture, owner, 980, 660)
        {
            _model = model;
            foreach (var o in _s.Overrides) _overrides.Add(new OverrideRow(o));
            AddTab("Appearance", AppearanceTab);
            AddTab("General", GeneralTab);
            AddTab("Batch", BatchTab);
            AddAction(Ui.Button("Save", () => { SaveSettings(); Status(Tr.T("Settings saved."), Tone.Good); }, glyph: Glyphs.Save, tip: "Keep these settings for next time"), 0, 1);
            var current = Ui.Button("Update Current", UpdateCurrent, Weight.Primary, Glyphs.Picture, "Set the preview of the family being edited and save it");
            current.IsEnabled = _model.CurrentFamilyCategory != null;
            AddAction(current, 0, 1);
            AddAction(Ui.Button("Update", UpdateBatch, Weight.Primary, Glyphs.Picture, "Open, set the preview of and save each ticked family"), 2);
            if (tab > 0) ShowTab(tab);
            Status(_model.CurrentFamilyCategory != null
                ? Tr.F("Editing a {0} family. Update Current sets its preview.", _model.CurrentFamilyCategory)
                : Tr.T("Open a family to update it, or use the Batch tab for many."));
        }

        internal void DemoTab(int i) => ShowTab(i);

        internal void DemoOverride(string view, string display, string detail, params string[] categories) =>
            _overrides.Add(new OverrideRow(new ThumbOverride { Categories = categories.ToList(), Look = new ThumbAppearance { ViewType = view, DisplayStyle = display, DetailLevel = detail } }));

        private static ThumbnailSettings Load()
        {
            try { return File.Exists(FilePath) ? ThumbnailSettings.Parse(File.ReadAllText(FilePath)) : new ThumbnailSettings(); }
            catch (IOException) { return new ThumbnailSettings(); }
            catch (UnauthorizedAccessException) { return new ThumbnailSettings(); }
        }

        private void SaveSettings()
        {
            _s.Overrides = _overrides.Select(o => o.ToOverride()).Where(o => o.Categories.Count > 0).ToList();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath) ?? ".");
                File.WriteAllText(FilePath, _s.ToText());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ── Appearance ───────────────────────────────────────────────────────

        private UIElement AppearanceTab()
        {
            var table = new Grid();
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 160 });
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 160 });
            void Cell(UIElement e, int row, int col)
            {
                while (table.RowDefinitions.Count <= row) table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(e, row); Grid.SetColumn(e, col);
                if (e is FrameworkElement fe) fe.Margin = new Thickness(0, 3, 0, 3);
                table.Children.Add(e);
            }
            Cell(Ui.Eyebrow("3D Families"), 0, 1);
            Cell(Ui.Eyebrow("2D Families"), 0, 3);
            Cell(Ui.Label("Display Style"), 1, 0);
            Cell(Ui.Combo(ThumbOptions.DisplayStyles, _s.Default3D.DisplayStyle, v => _s.Default3D.DisplayStyle = v), 1, 1);
            Cell(Ui.Combo(ThumbOptions.DisplayStyles, _s.Default2D.DisplayStyle, v => _s.Default2D.DisplayStyle = v), 1, 3);
            Cell(Ui.Label("Detail Level"), 2, 0);
            Cell(Ui.Combo(ThumbOptions.DetailLevels, _s.Default3D.DetailLevel, v => _s.Default3D.DetailLevel = v), 2, 1);
            Cell(Ui.Combo(ThumbOptions.DetailLevels, _s.Default2D.DetailLevel, v => _s.Default2D.DetailLevel = v), 2, 3);
            Cell(Ui.Label("View Type"), 3, 0);
            Cell(Ui.Combo(ThumbOptions.ViewTypes, _s.Default3D.ViewType, v => _s.Default3D.ViewType = v), 3, 1);
            Cell(Ui.Muted("2D families use their plan or front view."), 3, 3);
            foreach (UIElement c in table.Children) if (c is TextBlock t && Grid.GetColumn(t) == 0) t.VerticalAlignment = VerticalAlignment.Center;
            var defaults = Ui.Card(Widgets.Stack(Ui.Eyebrow("Default appearance"), table), new Thickness(14, 12, 14, 12));
            defaults.Margin = new Thickness(0, 0, 0, 12);

            var grid = Ui.Grid(readOnly: false);
            grid.ItemsSource = _overrides;
            var cats = Ui.Column("Categories", nameof(OverrideRow.CategoryText), star: true);
            cats.IsReadOnly = true;
            grid.Columns.Add(cats);
            grid.Columns.Add(GridCells.ComboColumn("View Type", nameof(OverrideRow.ViewTypes), nameof(OverrideRow.ViewType), 210, null));
            grid.Columns.Add(GridCells.ComboColumn("Display Style", nameof(OverrideRow.DisplayStyles), nameof(OverrideRow.DisplayStyle), 160, null));
            grid.Columns.Add(GridCells.ComboColumn("Detail Level", nameof(OverrideRow.DetailLevels), nameof(OverrideRow.DetailLevel), 120, null));
            grid.MouseDoubleClick += (s, e) => { if (grid.SelectedItem is OverrideRow r) PickCategories(r); };
            var bar = Widgets.Toolbar(null,
                Ui.Eyebrow("Override appearance by category"),
                Ui.Button("Add", () => { var r = new OverrideRow(new ThumbOverride()); _overrides.Add(r); PickCategories(r); }, glyph: Glyphs.Add, tip: "Add an override"),
                Ui.Button("Edit", () => { if (grid.SelectedItem is OverrideRow r) PickCategories(r); }, glyph: Glyphs.Pencil, tip: "Choose the categories of the selected override"),
                Ui.Button("Remove", () => { foreach (var r in grid.SelectedItems.OfType<OverrideRow>().ToList()) _overrides.Remove(r); }, glyph: Glyphs.Bin, tip: "Delete the selected overrides"));
            var note = Ui.Muted("The first override whose categories include the family's category is used; others use the defaults above.");
            note.Margin = new Thickness(0, 0, 0, 8);
            var overrides = Widgets.Fill(grid, bar, note);
            return Widgets.Fill(overrides, defaults);
        }

        private void PickCategories(OverrideRow row)
        {
            var names = CommonCategories.Concat(_model.Categories(Scope.WholeModel, false).Select(c => c.Name))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
            var rows = new ObservableCollection<PickRow<string>>(names.Select(n => new PickRow<string>(n, n) { On = row.Categories.Contains(n, StringComparer.OrdinalIgnoreCase) }));
            var w = SmallWindow(420);
            var list = Widgets.TickList("Categories", rows, null, out _, countHeader: "");
            if (list is FrameworkElement fe) fe.Height = 360;
            var ok = Ui.Button("OK", () => { row.Categories = rows.Where(r => r.On).Select(r => r.Item).ToList(); w.DialogResult = true; }, Weight.Primary, Glyphs.Tick);
            w.Title = Tr.T("Categories");
            w.Content = SmallBody(w, Ui.Text(Tr.T("Use this appearance for"), Ui.Body, "Text", FontWeights.SemiBold), list, ok);
            w.ShowDialog();
            if (row.Categories.Count == 0) _overrides.Remove(row);
        }

        // ── General ──────────────────────────────────────────────────────────

        private UIElement GeneralTab()
        {
            var name = Ui.Field(_s.ViewName, "Preview");
            name.TextChanged += (s, e) => _s.ViewName = name.Text.Trim().Length == 0 ? "Preview" : name.Text.Trim();
            var folder = Ui.Field(_s.ImageFolder, "Folder for the images");
            folder.TextChanged += (s, e) => _s.ImageFolder = folder.Text.Trim();
            var keep = Ui.Segments(new[] { "Fit the image", "Keep 1:1 aspect ratio" }, _s.KeepAspect ? 1 : 0, i => _s.KeepAspect = i == 1);
            var images = Ui.Check("Also save each preview as a PNG image", _s.SaveImages, v => { _s.SaveImages = v; folder.IsEnabled = v; keep.IsEnabled = v; });
            folder.IsEnabled = keep.IsEnabled = _s.SaveImages;
            var body = Widgets.Stack(
                Ui.Eyebrow("Preview view"),
                Ui.Labelled("View name", name, 160),
                Ui.Muted("The view the preview is taken from. It is created in each family if missing, and kept for next time."),
                Ui.Divider(),
                Ui.Eyebrow("Images"),
                images,
                Ui.Labelled("Image folder", FolderRow(folder, "Folder for the preview images"), 160),
                Ui.Labelled("Size", keep, 160));
            foreach (FrameworkElement c in body.Children) if (c.Margin == default) c.Margin = new Thickness(0, 3, 0, 5);
            var card = Ui.Card(body, new Thickness(14, 12, 14, 12));
            card.MaxWidth = 720;
            card.HorizontalAlignment = HorizontalAlignment.Left;
            card.VerticalAlignment = VerticalAlignment.Top;
            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = card };
        }

        private FrameworkElement FolderRow(TextBox field, string title)
        {
            var browse = Ui.Button("", () => { var f = PickFolder(title, field.Text); if (f != null) field.Text = f; }, glyph: Glyphs.Folder, tip: "Choose the folder");
            browse.Margin = new Thickness(6, 0, 0, 0);
            var row = new DockPanel();
            DockPanel.SetDock(browse, Dock.Right);
            row.Children.Add(browse);
            row.Children.Add(field);
            return row;
        }

        // ── Batch ────────────────────────────────────────────────────────────

        private UIElement BatchTab()
        {
            var source = Ui.Field(_sourceFolder, "Folder with .rfa files");
            source.TextChanged += (s, e) => { _sourceFolder = source.Text.Trim(); if (!_openFamilies) ListFiles(); };
            var sourceRow = FolderRow(source, "Folder with the families");
            var output = Ui.Field(_s.OutputFolder, "Folder for the updated families");
            output.TextChanged += (s, e) => _s.OutputFolder = output.Text.Trim();
            var outputRow = FolderRow(output, "Folder for the updated families");
            var inPlace = Ui.Check("Save in the source location (with a backup)", _s.SaveInPlace, v => { _s.SaveInPlace = v; outputRow.IsEnabled = !v; });
            outputRow.IsEnabled = !_s.SaveInPlace;
            var kind = Ui.Segments(new[] { "Load from folder", "Update opened families" }, _openFamilies ? 1 : 0, i =>
            {
                _openFamilies = i == 1;
                sourceRow.IsEnabled = !_openFamilies;
                if (_openFamilies) { _files.Clear(); foreach (var t in _model.OpenFamilies()) _files.Add(new PickRow<string>(t, t) { On = true }); }
                else ListFiles();
            });
            var options = Widgets.Stack(
                Ui.Eyebrow("Source families"), kind,
                Ui.Labelled("Source folder", sourceRow, 120),
                Ui.Divider(),
                Ui.Eyebrow("Output location"), inPlace,
                Ui.Labelled("Output folder", outputRow, 120));
            foreach (FrameworkElement c in options.Children) if (c.Margin == default) c.Margin = new Thickness(0, 3, 0, 5);
            var list = Widgets.TickList("Families", _files, null, out _, countHeader: "", showDetail: true, detailHeader: "Folder");
            return ToolWindow.DataWithOptions(list, options, 380);
        }

        private void ListFiles()
        {
            _files.Clear();
            if (!Directory.Exists(_sourceFolder)) return;
            try
            {
                foreach (var f in Directory.EnumerateFiles(_sourceFolder, "*.rfa", SearchOption.AllDirectories)
                    .Where(f => !System.Text.RegularExpressions.Regex.IsMatch(f, @"\.\d{4}\.rfa$|\.backup\.rfa$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Take(5000))
                    _files.Add(new PickRow<string>(f, Path.GetFileNameWithoutExtension(f), Path.GetFileName(Path.GetDirectoryName(f)) ?? "") { On = true });
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Status(Tr.F("{0} families found.", _files.Count));
        }

        internal void DemoFiles(params string[] paths)
        {
            _files.Clear();
            foreach (var p in paths) _files.Add(new PickRow<string>(p, Path.GetFileNameWithoutExtension(p), Path.GetFileName(Path.GetDirectoryName(p)) ?? "") { On = true });
        }

        // ── Run ──────────────────────────────────────────────────────────────

        private void UpdateCurrent()
        {
            SaveSettings();
            var r = _model.UpdateCurrentPreview(_s);
            Report(r);
        }

        private void UpdateBatch()
        {
            var picked = _files.Where(f => f.On).Select(f => f.Item).ToList();
            if (picked.Count == 0) { Status(Tr.T("Tick the families to update."), Tone.Warn); return; }
            if (!_s.SaveInPlace && !Directory.Exists(_s.OutputFolder)) { Status(Tr.T("Choose an output folder, or save in the source location."), Tone.Warn); return; }
            SaveSettings();
            Progress(0);
            var r = _model.UpdatePreviews(picked, _openFamilies, _s, Progress);
            Progress(-1);
            Report(r);
        }

        private void Report(WriteResult r)
        {
            if (r.Failures.Count > 0) Status(Tr.F("Updated {0}; {1} failed: {2}", r.Written, r.Failures.Count, r.Failures[0]), Tone.Warn);
            else Status(Tr.F("Updated the preview of {0} families.", r.Written), Tone.Good);
        }

        internal sealed class OverrideRow : Notify
        {
            private List<string> _categories;
            private string _view, _display, _detail;

            public OverrideRow(ThumbOverride o)
            {
                _categories = o.Categories.ToList();
                _view = o.Look.ViewType; _display = o.Look.DisplayStyle; _detail = o.Look.DetailLevel;
            }

            public List<string> Categories { get => _categories; set { _categories = value; Raise(nameof(CategoryText)); } }
            public string CategoryText => _categories.Count == 0 ? Tr.T("(choose categories)") : string.Join(", ", _categories);
            public IReadOnlyList<string> ViewTypes => ThumbOptions.ViewTypes;
            public IReadOnlyList<string> DisplayStyles => ThumbOptions.DisplayStyles;
            public IReadOnlyList<string> DetailLevels => ThumbOptions.DetailLevels;
            public string ViewType { get => _view; set => Set(ref _view, value); }
            public string DisplayStyle { get => _display; set => Set(ref _display, value); }
            public string DetailLevel { get => _detail; set => Set(ref _detail, value); }

            public ThumbOverride ToOverride() => new ThumbOverride
            {
                Categories = _categories.ToList(),
                Look = new ThumbAppearance { ViewType = _view, DisplayStyle = _display, DetailLevel = _detail },
            };
        }
    }
}
