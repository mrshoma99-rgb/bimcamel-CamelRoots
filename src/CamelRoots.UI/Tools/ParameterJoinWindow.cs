using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Data;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Parameter Join: a list of links, each filling one target parameter from other parameters, custom text and
    /// separators ("{Level} - {Mark}"). Links are kept between sessions; Apply runs the ticked ones over the scope.
    /// </summary>
    internal sealed class ParameterJoinWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly ObservableCollection<LinkRow> _rows = new ObservableCollection<LinkRow>();
        private readonly DataGrid _grid;
        private readonly bool _demo;
        private Scope _scope = Scope.WholeModel;
        private string _search = "";
        private List<JoinLink> _links;

        private static string LinksPath => Path.Combine(Path.GetDirectoryName(UserSettings.DefaultPath)!, "parameter-links.txt");

        public ParameterJoinWindow(IModel model, IntPtr owner, List<JoinLink>? demo = null)
            : base("Parameter Join", "Fill a parameter from other parameters, text and separators", "Fam.Data", Glyphs.Parameters, owner, 1100, 640)
        {
            _model = model;
            _demo = demo != null;
            _links = demo ?? Load();
            _grid = Ui.Grid(readOnly: false);
            _grid.Columns.Add(Ui.CheckColumn(nameof(LinkRow.On)));
            AddText("Id", nameof(LinkRow.Id), 50);
            AddText("Link Name", nameof(LinkRow.Name), 160);
            AddText("Categories", nameof(LinkRow.Categories), 200);
            AddText("Parameter Type", nameof(LinkRow.Kind), 124);
            AddText("Target Parameter", nameof(LinkRow.Target), 170);
            AddText("Value", nameof(LinkRow.Formula), 1, star: true);
            _grid.ItemsSource = _rows;
            _grid.MouseDoubleClick += (s, e) => Edit();
            var menu = new ContextMenu();
            foreach (var (caption, run) in new (string, Action)[] { ("Edit Link", Edit), ("Duplicate Link", Duplicate), ("Delete Link", Delete) })
            {
                var i = new MenuItem { Header = Tr.T(caption) };
                i.Click += (s, e) => run();
                menu.Items.Add(i);
            }
            _grid.ContextMenu = menu;

            var search = Ui.Search(t => { _search = t; Fill(); }, "Search links");
            var bar = Widgets.Toolbar(search,
                Ui.Button("Add", Add, glyph: Glyphs.Add, tip: "Add link"),
                Ui.Button("Delete", Delete, glyph: Glyphs.Bin, tip: "Delete link"),
                Ui.Button("Duplicate", Duplicate, glyph: Glyphs.Copy, tip: "Duplicate link"),
                Ui.Button("Edit", Edit, glyph: Glyphs.Pencil, tip: "Edit link"));
            SetBody(Widgets.Fill(_grid, Widgets.ScopeRow(_scope, s => _scope = s), bar));
            AddAction(Ui.Button("Apply", Apply, Weight.Primary, Glyphs.Tick, "Write the ticked links over the scope"));
            Fill();
        }

        private void AddText(string header, string binding, double width, bool star = false)
        {
            var c = Ui.Column(header, binding, width, star: star);
            if (star) c.MinWidth = 180;
            c.IsReadOnly = true;
            _grid.Columns.Add(c);
        }

        private static List<JoinLink> Load()
        {
            try { return File.Exists(LinksPath) ? ParamJoin.Parse(File.ReadAllText(LinksPath)) : new List<JoinLink>(); }
            catch (IOException) { return new List<JoinLink>(); }
        }

        /// <summary>Links are saved on every change, so closing the window never loses them.</summary>
        private void Save()
        {
            if (_demo) return;
            try { Directory.CreateDirectory(Path.GetDirectoryName(LinksPath)!); File.WriteAllText(LinksPath, ParamJoin.ToText(_links)); }
            catch (IOException ex) { Status(ex.Message, Tone.Bad); }
        }

        private void Fill()
        {
            var on = new HashSet<int>(_rows.Where(r => r.On).Select(r => r.Link.Id));
            _rows.Clear();
            foreach (var l in _links)
            {
                var row = new LinkRow(l) { On = on.Contains(l.Id) || l.Enabled };
                var text = l.Name + " " + row.Categories + " " + l.Target + " " + row.Formula;
                if (_search.Length > 0 && text.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _rows.Add(row);
            }
            Status(Tr.F("{0} links. Double-click a link to edit it.", _links.Count));
        }

        private LinkRow? Selected => _grid.SelectedItem as LinkRow;

        private void Add()
        {
            var link = new JoinLink { Id = ParamJoin.NextId(_links), Name = ParamJoin.NextName(_links.Select(l => l.Name)), Separator = " - " };
            if (Settings(link)) { _links.Add(link); Save(); Fill(); }
        }

        private void Edit()
        {
            if (Selected is not LinkRow r) { Status(Tr.T("Select a link first."), Tone.Warn); return; }
            var copy = r.Link.Copy(r.Link.Id, r.Link.Name);
            if (!Settings(copy)) return;
            _links[_links.IndexOf(r.Link)] = copy;
            Save();
            Fill();
        }

        private void Duplicate()
        {
            if (Selected is not LinkRow r) { Status(Tr.T("Select a link first."), Tone.Warn); return; }
            _links.Add(r.Link.Copy(ParamJoin.NextId(_links), ParamJoin.NextName(_links.Select(l => l.Name))));
            Save();
            Fill();
        }

        private void Delete()
        {
            var gone = _grid.SelectedItems.OfType<LinkRow>().Select(r => r.Link).ToList();
            if (gone.Count == 0) { Status(Tr.T("Select the links to delete."), Tone.Warn); return; }
            if (!Confirm(Tr.F("Delete {0} links?", gone.Count), "Delete")) return;
            _links.RemoveAll(gone.Contains);
            Save();
            Fill();
        }

        private bool Settings(JoinLink link)
        {
            var w = new LinkSettingsWindow(_model, link) { Owner = this };
            return w.ShowDialog() == true;
        }

        /// <summary>The settings window, for the Studio's screenshot.</summary>
        internal Window SettingsPreview(JoinLink link) => new LinkSettingsWindow(_model, link);

        private void Apply()
        {
            var links = _rows.Where(r => r.On).Select(r => r.Link).ToList();
            if (links.Count == 0) { Status(Tr.T("Tick the links to apply."), Tone.Warn); return; }
            foreach (var l in _links) l.Enabled = links.Contains(l);
            Save();
            var cats = _model.Categories(_scope, includeAnnotation: false);
            var all = new List<CellChange>();
            var notes = new List<string>();
            Progress(0);
            int done = 0;
            foreach (var link in links)
            {
                Progress(0.8 * done++ / links.Count);
                foreach (var cat in cats.Where(c => link.Categories.Contains(c.Name, StringComparer.OrdinalIgnoreCase)))
                {
                    var ps = _model.Parameters(cat);
                    var target = ps.Where(p => string.Equals(p.Name, link.Target, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.OnType != link.OnType).FirstOrDefault();
                    if (target == null || !target.ToColumn().IsEditable) { notes.Add(Tr.F("{0}: {1} has no writable {2}.", link.Name, cat.Name, link.Target)); continue; }
                    var cols = new List<ParamColumn> { target.ToColumn() };
                    foreach (var name in link.Sources())
                    {
                        var p = ps.Where(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.OnType).FirstOrDefault();
                        if (p != null && cols.All(c => c.Key != p.Key)) cols.Add(p.ToColumn());
                    }
                    var table = _model.Read(cat.Name, cat.Elements, cols);
                    var set = BulkEdit.Changes(table, target.Key, null, new ValueEdit { Op = EditOp.Formula, Text = link.Formula() });
                    all.AddRange(set.Changes);
                }
            }
            if (all.Count == 0) { Progress(-1); Status(notes.Count > 0 ? notes[0] : Tr.T("Every value is already up to date."), notes.Count > 0 ? Tone.Warn : Tone.Good); return; }
            var r = _model.Apply(all, "CamelRoots Parameter Join", f => Progress(0.8 + 0.2 * f));
            Progress(-1);
            if (r.Failures.Count > 0) { Status(Tr.F("Wrote {0} values; {1} could not be written.", r.Written, r.Failures.Count), Tone.Warn); _model.Report("CamelRoots Parameter Join", string.Join("\n", r.Failures.Take(40))); }
            else Status(Tr.F("Wrote {0} values from {1} links.", r.Written, links.Count), Tone.Good);
        }

        internal sealed class LinkRow : Notify
        {
            private bool _on;
            public LinkRow(JoinLink link) { Link = link; }
            public JoinLink Link { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public int Id => Link.Id;
            public string Name => Link.Name;
            public string Categories => Link.Categories.Count == 0 ? "" : string.Join(", ", Link.Categories);
            public string Kind => Tr.T(Link.OnType ? "Type" : "Instance");
            public string Target => Link.Target;
            public string Formula => Link.Formula();
        }
    }

    /// <summary>
    /// Link Settings: source fields on the left, the value being built in the middle, the target on the right.
    /// The preview shows the result on the first element of the category.
    /// </summary>
    internal sealed class LinkSettingsWindow : Window
    {
        private readonly IModel _model;
        private readonly JoinLink _link;
        private readonly ObservableCollection<PickRow<ParamInfo>> _sources = new ObservableCollection<PickRow<ParamInfo>>();
        private readonly ObservableCollection<PickRow<ParamInfo>> _targets = new ObservableCollection<PickRow<ParamInfo>>();
        private readonly ObservableCollection<PartRow> _parts = new ObservableCollection<PartRow>();
        private readonly TextBlock _preview = Ui.Text("", Ui.Body, "Text", FontWeights.SemiBold);
        private readonly TextBlock _problem = Ui.Text("", Ui.Small, "RedTx");
        private readonly DataGrid _targetGrid, _sourceGrid, _partGrid;
        private readonly TextBox _name, _custom, _separator, _fieldSep;
        private readonly ComboBox _kind, _category;
        private List<CategoryInfo> _cats;
        private List<ParamInfo> _params = new List<ParamInfo>();
        private Dictionary<string, string> _sample = new Dictionary<string, string>();

        public LinkSettingsWindow(IModel model, JoinLink link)
        {
            _model = model;
            _link = link;
            Title = Tr.T("Link Settings");
            Width = 1060; Height = 600;
            MinWidth = 900; MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
            FontSize = Ui.Body;
            Skin.Apply(this);
            SetResourceReference(BackgroundProperty, "Bg");

            _cats = model.Categories(Scope.WholeModel, includeAnnotation: false);
            _name = Ui.Field(link.Name);
            _kind = Ui.Combo(new[] { Tr.T("Instance"), Tr.T("Type") }, Tr.T(link.OnType ? "Type" : "Instance"), v => FillTargets());
            _category = Ui.Combo(_cats.Select(c => c.Name), link.Categories.FirstOrDefault() ?? _cats.FirstOrDefault()?.Name, v => ReadCategory());
            var top = Widgets.ColumnsSized(12, new[] { new GridLength(1, GridUnitType.Star), new GridLength(160), new GridLength(1, GridUnitType.Star) },
                Ui.Labelled("Link Name", _name, 80), Ui.Labelled("Parameter Type", _kind, 110), Ui.Labelled("Category", _category, 70));
            top.Margin = new Thickness(0, 0, 0, 12);

            _sourceGrid = ParamGrid(_sources);
            _sourceGrid.MouseDoubleClick += (s, e) => AddSource();
            _custom = Ui.Field("", "Custom text");
            _separator = Ui.Field("", "Custom separator");
            var left = Widgets.Fill(_sourceGrid, Ui.Eyebrow("Source Field"), Ui.Search(t => Lists.Filter(_sources, t), "Search parameters"))
                .WithBottom(Widgets.Stack(
                    Line(_custom, () => AddPart(JoinPartKind.Text, _custom.Text)),
                    Line(_separator, () => AddPart(JoinPartKind.Separator, _separator.Text))));

            _partGrid = Ui.Grid(readOnly: true);
            var kindCol = Ui.Column("Kind", nameof(PartRow.Kind), 90); kindCol.IsReadOnly = true;
            var valCol = Ui.Column("Selected Parameters", nameof(PartRow.Text), 1, star: true); valCol.IsReadOnly = true;
            _partGrid.Columns.Add(kindCol);
            _partGrid.Columns.Add(valCol);
            _partGrid.ItemsSource = _parts;
            _partGrid.MouseDoubleClick += (s, e) => RemovePart();
            _fieldSep = Ui.Field(link.Separator, "None");
            _fieldSep.TextChanged += (s, e) => Preview();
            var arrows = Widgets.Stack(
                Ui.Button("", AddSource, glyph: Glyphs.Right, tip: "Add the source parameter"),
                Ui.Button("", RemovePart, glyph: Glyphs.Left, tip: "Remove the selected part"));
            foreach (var b in arrows.Children.OfType<FrameworkElement>()) b.Margin = new Thickness(0, 0, 0, 6);
            arrows.VerticalAlignment = VerticalAlignment.Center;
            _preview.TextWrapping = TextWrapping.Wrap;
            var middle = Widgets.Fill(_partGrid, Ui.Eyebrow("Value"))
                .WithBottom(Widgets.Stack(
                    Widgets.OrderButtons(_partGrid, _parts, Preview),
                    Ui.Labelled("Field separator", _fieldSep, 110),
                    Ui.Eyebrow("Field Preview"), _preview, _problem));

            _targetGrid = ParamGrid(_targets);
            _targetGrid.SelectionChanged += (s, e) => Preview();
            var right = Widgets.Fill(_targetGrid, Ui.Eyebrow("Target Parameter"), Ui.Search(t => Lists.Filter(_targets, t), "Search parameters"));

            var body = Widgets.ColumnsSized(10, new[] { new GridLength(1, GridUnitType.Star), new GridLength(44), new GridLength(1, GridUnitType.Star), new GridLength(1, GridUnitType.Star) },
                left, arrows, middle, right);
            var ok = Ui.Button("OK", Ok, Weight.Primary, Glyphs.Tick);
            var cancel = Ui.Button("Cancel", () => DialogResult = false);
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var buttons = Widgets.Row(cancel, ok);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 12, 0, 0);
            Content = new Border { Padding = new Thickness(16), Child = Widgets.Fill(body, top).WithBottom(buttons) };

            foreach (var p in link.Parts) _parts.Add(new PartRow(p.Kind, p.Value));
            ReadCategory();
        }

        private static DataGrid ParamGrid(ObservableCollection<PickRow<ParamInfo>> rows)
        {
            var g = Ui.Grid(readOnly: true);
            var n = Ui.Column("Name", nameof(PickRow<ParamInfo>.Name), 1, star: true); n.IsReadOnly = true;
            var d = Ui.Column("Data Type", nameof(PickRow<ParamInfo>.Detail), 96); d.IsReadOnly = true;
            g.Columns.Add(n);
            g.Columns.Add(d);
            g.ItemsSource = rows;
            g.SelectionMode = DataGridSelectionMode.Single;
            return g;
        }

        private static UIElement Line(TextBox field, Action add)
        {
            var plus = Ui.Button("Add", add, glyph: Glyphs.Add, tip: "Add to the value");
            plus.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(plus, Dock.Right);
            var d = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            d.Children.Add(plus);
            d.Children.Add(field);
            return d;
        }

        private void ReadCategory()
        {
            var cat = _cats.FirstOrDefault(c => c.Name == _category.SelectedItem as string);
            _params = cat == null ? new List<ParamInfo>() : _model.Parameters(cat);
            _sources.Clear();
            foreach (var p in _params) _sources.Add(new PickRow<ParamInfo>(p, p.Name, Kind(p)));
            _sample = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (cat != null && cat.Elements.Count > 0)
            {
                var t = _model.Read(cat.Name, new[] { cat.Elements[0] }, _params.Select(p => p.ToColumn()).ToList());
                if (t.Rows.Count > 0)
                    for (int i = 0; i < t.Columns.Count; i++) if (!_sample.ContainsKey(t.Columns[i].Name)) _sample[t.Columns[i].Name] = t.Rows[0][i] ?? "";
            }
            FillTargets();
        }

        private static string Kind(ParamInfo p) => p.ValueKind switch
        {
            ValueKind.Number => "Number",
            ValueKind.Integer => "Integer",
            ValueKind.YesNo => "Yes/No",
            ValueKind.ElementId => "Element",
            _ => "Text",
        };

        private void FillTargets()
        {
            bool type = _kind.SelectedIndex == 1;
            _targets.Clear();
            foreach (var p in _params.Where(p => p.OnType == type && p.ToColumn().IsEditable && p.ValueKind != ValueKind.ElementId))
                _targets.Add(new PickRow<ParamInfo>(p, p.Name, Kind(p)));
            _targetGrid.SelectedItem = _targets.FirstOrDefault(t => string.Equals(t.Name, _link.Target, StringComparison.OrdinalIgnoreCase));
            Preview();
        }

        private void AddSource()
        {
            if (_sourceGrid.SelectedItem is PickRow<ParamInfo> r) AddPart(JoinPartKind.Parameter, r.Name);
        }

        private void AddPart(JoinPartKind kind, string value)
        {
            if (kind != JoinPartKind.Parameter && value.Length == 0) return;
            _parts.Add(new PartRow(kind, value));
            Preview();
        }

        private void RemovePart()
        {
            if (_partGrid.SelectedItem is PartRow p) { _parts.Remove(p); Preview(); }
        }

        private JoinLink Built()
        {
            var cat = _category.SelectedItem as string;
            return new JoinLink
            {
                Id = _link.Id, Name = _name.Text.Trim(), OnType = _kind.SelectedIndex == 1,
                Categories = cat == null ? new List<string>() : new List<string> { cat },
                Target = (_targetGrid.SelectedItem as PickRow<ParamInfo>)?.Name ?? "",
                Parts = _parts.Select(p => new JoinPart { Kind = p.PartKind, Value = p.Value }).ToList(),
                Separator = _fieldSep.Text, Enabled = _link.Enabled,
            };
        }

        private void Preview()
        {
            if (_problem == null || _fieldSep == null) return;
            var b = Built();
            _preview.Text = b.Parts.Count == 0 ? Tr.T("Add source parameters, text or separators.") : b.Preview(_sample);
            var problems = ParamJoin.Problems(b, _params.Select(p => p.Name).ToList());
            _problem.Text = problems.FirstOrDefault() ?? "";
        }

        private void Ok()
        {
            var b = Built();
            var problems = ParamJoin.Problems(b, _params.Select(p => p.Name).ToList());
            if (problems.Count > 0) { _problem.Text = problems[0]; return; }
            _link.Name = b.Name.Length > 0 ? b.Name : _link.Name;
            _link.OnType = b.OnType; _link.Categories = b.Categories; _link.Target = b.Target; _link.Parts = b.Parts; _link.Separator = b.Separator;
            DialogResult = true;
        }

        internal sealed class PartRow : Notify
        {
            public PartRow(JoinPartKind kind, string value) { PartKind = kind; Value = value; }
            public JoinPartKind PartKind { get; }
            public string Value { get; }
            public string Kind => Tr.T(PartKind == JoinPartKind.Parameter ? "Parameter" : PartKind == JoinPartKind.Text ? "Text" : "Separator");
            public string Text => PartKind == JoinPartKind.Parameter ? Value : "\"" + Value + "\"";
        }
    }
}
