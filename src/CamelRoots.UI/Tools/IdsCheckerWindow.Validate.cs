using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

using System.Windows.Media;
using CamelRoots.Core.Ids;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    internal sealed partial class IdsCheckerWindow
    {
        /// <summary>A specification row, or one of its requirement rows under it.</summary>
        internal sealed class CheckRow : Notify
        {
            private bool _expanded = true;

            public CheckRow(int spec, int requirement) { Spec = spec; Requirement = requirement; }
            public int Spec { get; }
            /// <summary>-1 on a specification row.</summary>
            public int Requirement { get; }
            public bool IsSpec => Requirement < 0;
            public bool HasRequirements { get; set; }
            public bool Expanded { get => _expanded; set { Set(ref _expanded, value); Raise(nameof(IdText)); } }
            public string IdText => !IsSpec ? "" : (HasRequirements ? (Expanded ? "\u2304  " : "\u203A  ") : "    ") + (Spec + 1).ToString(CultureInfo.InvariantCulture);
            public string Name { get; set; } = "";
            public string Applicability { get; set; } = "";
            public string RequirementText { get; set; } = "";
            public string Categories { get; set; } = "";
            public string Description { get; set; } = "";
            public string Instructions { get; set; } = "";
            public string Facet { get; set; } = "";
            public string Result { get; set; } = "";
            public IdsStatus State { get; set; } = IdsStatus.NotRun;
            public string StatusText => State switch
            {
                IdsStatus.Pass => "\u2713  " + Tr.T("Passed"),
                IdsStatus.Fail => "\u2715  " + Tr.T("Failed"),
                IdsStatus.NotMapped => "\u26A0  " + Tr.T("Not mapped"),
                IdsStatus.NotApplicable => Tr.T("No elements"),
                _ => "",
            };
            /// <summary>Key for the status cell's colour: ok, bad, warn or none.</summary>
            public string Tone => State switch { IdsStatus.Pass => "ok", IdsStatus.Fail => "bad", IdsStatus.NotMapped => "warn", _ => "none" };
            public List<long> Passed { get; set; } = new List<long>();
            public List<long> Failed { get; set; } = new List<long>();
            public void Refresh() { Raise(nameof(Result)); Raise(nameof(StatusText)); Raise(nameof(Tone)); }
        }

        private static readonly string[] StatusFilters = { "Status: All", "Passed", "Failed", "Not mapped", "No elements", "Not run" };
        private static readonly string[] FacetFilters = { "Requirement: All", "Entity", "Attribute", "Property", "Classification", "Material", "Part of" };
        private static readonly string[] OptionalColumns = { "Applicability Details", "Requirement Details", "Description", "Instructions" };

        private readonly List<CheckRow> _allChecks = new List<CheckRow>();
        private readonly ObservableCollection<CheckRow> _checks = new ObservableCollection<CheckRow>();
        private readonly HashSet<string> _shownColumns = new HashSet<string> { "Applicability Details", "Requirement Details" };
        private readonly Dictionary<string, DataGridColumn> _optional = new Dictionary<string, DataGridColumn>();
        private readonly TextBlock _lastChecked = Ui.Text("", Ui.Small, "Muted");
        private readonly WrapPanel _chips = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        private readonly StackPanel _details = new StackPanel();
        private Border? _detailsPane;
        private ColumnDefinition? _detailsColumn;
        private DataGrid? _checkGrid;
        private SearchQuery _checkSearch = SearchQuery.Empty;
        private int _statusFilter, _facetFilter;

        private UIElement BuildValidation()
        {
            var search = Ui.Search(q => { _checkSearch = SearchQuery.Parse(q); Refilter(); }, "Search");
            var status = Ui.Combo(StatusFilters.Select(Tr.T), Tr.T(StatusFilters[0]), v => { _statusFilter = Array.IndexOf(StatusFilters.Select(Tr.T).ToArray(), v); Refilter(); }, 130);
            var facet = Ui.Combo(FacetFilters.Select(Tr.T), Tr.T(FacetFilters[0]), v => { _facetFilter = Array.IndexOf(FacetFilters.Select(Tr.T).ToArray(), v); Refilter(); }, 160);
            var columns = Ui.Button("Columns", ChooseColumns, glyph: Glyphs.Table, tip: "Choose which IDS columns the table shows");
            _lastChecked.VerticalAlignment = VerticalAlignment.Center;
            _lastChecked.Margin = new Thickness(8, 0, 4, 0);
            var run = Ui.Button("Run Pre-validation", RunCheck, Weight.Primary, Glyphs.Tick, "Read the elements in scope and check every specification");
            var bar = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
            var right = Widgets.Row(_lastChecked, run);
            DockPanel.SetDock(right, Dock.Right);
            bar.Children.Add(right);
            var left = Widgets.Row(status, facet, columns);
            DockPanel.SetDock(left, Dock.Left);
            bar.Children.Add(left);
            search.Margin = new Thickness(0, 0, 8, 0);
            search.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(search);

            var grid = Ui.Grid();
            grid.RowHeight = 24;
            grid.ItemsSource = _checks;
            grid.SelectionMode = DataGridSelectionMode.Extended;
            grid.CanUserSortColumns = false;
            var id = Ui.Column("Id", "IdText", 50);
            grid.Columns.Add(id);
            var name = Ui.Column("Specification", "Name", 1, star: true);
            name.MinWidth = 110;
            grid.Columns.Add(name);
            AddOptional(grid, "Applicability Details", "Applicability", 2);
            AddOptional(grid, "Requirement Details", "RequirementText", 2);
            AddOptional(grid, "Description", "Description", 1);
            AddOptional(grid, "Instructions", "Instructions", 1);
            var cats = Ui.Column("Mapped Categories", "Categories", 125);
            grid.Columns.Add(cats);
            grid.Columns.Add(Ui.Column("Results", "Result", 125));
            grid.Columns.Add(StatusColumn());
            grid.PreviewMouseLeftButtonUp += (s, e) =>
            {
                // A click on the Id cell of a specification opens or closes its requirements.
                if (!(e.OriginalSource is DependencyObject d)) return;
                var cell = Parent<DataGridCell>(d);
                if (cell?.Column == id && cell.DataContext is CheckRow r && r.IsSpec && r.HasRequirements) Toggle(new[] { r }, !r.Expanded);
            };
            grid.SelectionChanged += (s, e) => ShowDetails();
            grid.ContextMenuOpening += (s, e) => { grid.ContextMenu = RowMenu(); };
            grid.ContextMenu = new ContextMenu();
            _checkGrid = grid;

            var data = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(_chips, Dock.Bottom);
            data.Children.Add(_chips);
            data.Children.Add(grid);

            // Specification Details: a side panel for the highlighted specification, in plain words.
            var close = Ui.Button("\u2715", () => SetDetails(false), Weight.Quiet, tip: "Close the details");
            var head = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6) };
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            var title = Ui.Eyebrow("Specification Details");
            title.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(title);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _details };
            var paneBody = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(head, Dock.Top);
            paneBody.Children.Add(head);
            paneBody.Children.Add(scroll);
            _detailsPane = Ui.Card(paneBody, new Thickness(10, 8, 6, 8));
            _detailsPane.Margin = new Thickness(8, 0, 0, 0);

            var split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 420 });
            _detailsColumn = new ColumnDefinition { Width = new GridLength(250) };
            split.ColumnDefinitions.Add(_detailsColumn);
            split.Children.Add(data);
            Grid.SetColumn(_detailsPane, 1);
            split.Children.Add(_detailsPane);
            SetDetails(false);

            var body = new DockPanel { LastChildFill = true };
            var header = Header();
            DockPanel.SetDock(header, Dock.Top);
            body.Children.Add(header);
            DockPanel.SetDock(bar, Dock.Top);
            body.Children.Add(bar);
            body.Children.Add(split);
            RebuildValidation();
            return body;
        }

        private void AddOptional(DataGrid grid, string header, string binding, double star)
        {
            var c = Ui.Column(header, binding, star, star: true);
            c.MinWidth = 110;
            if (c is DataGridTextColumn t)
            {
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
                style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(binding)));
                style.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
                t.ElementStyle = style;
            }
            c.Visibility = _shownColumns.Contains(header) ? Visibility.Visible : Visibility.Collapsed;
            _optional[header] = c;
            grid.Columns.Add(c);
        }

        /// <summary>Status with its colour: green passed, red failed, amber not mapped.</summary>
        private static DataGridTemplateColumn StatusColumn()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.PaddingProperty, new Thickness(6, 0, 6, 0));
            var style = new Style(typeof(Border));
            foreach (var (key, bg, fg) in new[] { ("ok", "OkBg", "Ok"), ("bad", "RedBg", "RedTx"), ("warn", "AmberBg", "AmberTx") })
            {
                var t = new DataTrigger { Binding = new Binding("Tone"), Value = key };
                t.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(bg)));
                t.Setters.Add(new Setter(System.Windows.Documents.TextElement.ForegroundProperty, new DynamicResourceExtension(fg)));
                style.Triggers.Add(t);
            }
            border.SetValue(FrameworkElement.StyleProperty, style);
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("StatusText"));
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            border.AppendChild(text);
            return new DataGridTemplateColumn { Header = Tr.T("Status"), Width = 120, CellTemplate = new DataTemplate { VisualTree = border } };
        }

        private static T? Parent<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null && !(d is T)) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            return d as T;
        }

        /// <summary>Rows for the loaded IDS, with the last results on them.</summary>
        private void RebuildValidation()
        {
            _allChecks.Clear();
            if (_doc != null)
            {
                for (int i = 0; i < _doc.Specifications.Count; i++)
                {
                    var s = _doc.Specifications[i];
                    var r = i < _results.Count ? _results[i] : null;
                    var cats = CategoriesFor(EntityOf(s));
                    var spec = new CheckRow(i, -1)
                    {
                        HasRequirements = s.Requirements.Count > 0,
                        Name = s.Name.Length > 0 ? s.Name : Tr.T("(no name)"),
                        Applicability = IdsText.Applicability(s),
                        Categories = cats,
                        Description = s.Description,
                        Instructions = s.Instructions,
                        Facet = string.Join(" ", s.Requirements.Select(f => f.Kind.ToString())),
                    };
                    if (r != null)
                    {
                        spec.State = r.State;
                        spec.Result = r.Problem ?? (r.Applicable == 0 ? Tr.T("No elements") : Tr.F("{0} passed · {1} failed", r.PassedIds.Count, r.FailedIds.Count));
                        spec.Passed = r.PassedIds;
                        spec.Failed = r.FailedIds;
                    }
                    _allChecks.Add(spec);
                    for (int k = 0; k < s.Requirements.Count; k++)
                    {
                        var f = s.Requirements[k];
                        var q = r != null && k < r.Requirements.Count ? r.Requirements[k] : null;
                        var row = new CheckRow(i, k)
                        {
                            RequirementText = IdsText.Requirement(f),
                            Categories = cats,
                            Instructions = f.Instructions ?? "",
                            Facet = f.Kind.ToString(),
                        };
                        if (q != null)
                        {
                            row.State = q.Status;
                            row.Result = q.Status == IdsStatus.NotMapped ? Tr.T("Parameter not mapped") : q.Status == IdsStatus.NotApplicable ? Tr.T("No elements") : Tr.F("{0} passed · {1} failed", q.Passed, q.Failed);
                            row.Passed = q.PassedIds;
                            row.Failed = q.FailedIds;
                        }
                        else if (f.Kind == FacetKind.Property && Unmapped(i, f))
                        {
                            row.State = IdsStatus.NotMapped;
                            row.Result = Tr.T("Parameter not mapped");
                        }
                        _allChecks.Add(row);
                    }
                }
            }
            Refilter();
            ShowChips();
            _lastChecked.Text = _checked == null ? Tr.T("Last checked: not run yet") : Tr.F("Last checked: {0}", _checked.Value.ToString("t", CultureInfo.CurrentCulture));
        }

        private bool Unmapped(int spec, IdsFacet f)
        {
            if (f.PropertySet?.Simple == null || f.Name?.Simple == null || _doc == null) return false;
            var row = _mapping.Find(f.PropertySet.Simple, f.Name.Simple, EntityOf(_doc.Specifications[spec]));
            return row != null && row.State == MapState.NotMapped;
        }

        private bool Passes(CheckRow r)
        {
            if (_statusFilter > 0)
            {
                var want = _statusFilter switch { 1 => IdsStatus.Pass, 2 => IdsStatus.Fail, 3 => IdsStatus.NotMapped, 4 => IdsStatus.NotApplicable, _ => IdsStatus.NotRun };
                if (r.State != want) return false;
            }
            if (_facetFilter > 0)
            {
                var kind = ((FacetKind)(_facetFilter - 1)).ToString();
                if (!r.Facet.Split(' ').Contains(kind)) return false;
            }
            if (!_checkSearch.IsEmpty)
            {
                var fields = new List<string?> { r.Name, r.Categories, r.Result, r.StatusText };
                foreach (var kv in _optional) if (_shownColumns.Contains(kv.Key)) fields.Add(kv.Key switch { "Applicability Details" => r.Applicability, "Requirement Details" => r.RequirementText, "Description" => r.Description, _ => r.Instructions });
                if (!_checkSearch.Matches(fields)) return false;
            }
            return true;
        }

        /// <summary>
        /// Show the rows that pass the filters. A specification stays when it or any of its
        /// requirements passes; requirements show under an open specification only.
        /// </summary>
        private void Refilter()
        {
            var keep = _checkGrid?.SelectedItem as CheckRow;
            _checks.Clear();
            bool filtering = _statusFilter > 0 || _facetFilter > 0 || !_checkSearch.IsEmpty;
            for (int i = 0; i < _allChecks.Count; i++)
            {
                var spec = _allChecks[i];
                if (!spec.IsSpec) continue;
                var reqs = new List<CheckRow>();
                for (int k = i + 1; k < _allChecks.Count && !_allChecks[k].IsSpec; k++) reqs.Add(_allChecks[k]);
                var shownReqs = filtering ? reqs.Where(Passes).ToList() : reqs;
                if (filtering && !Passes(spec) && shownReqs.Count == 0) continue;
                _checks.Add(spec);
                if (spec.Expanded) foreach (var r in shownReqs) _checks.Add(r);
            }
            if (_checkGrid != null && keep != null && _checks.Contains(keep)) _checkGrid.SelectedItem = keep;
        }

        private void Toggle(IEnumerable<CheckRow> specs, bool open)
        {
            foreach (var s in specs.Where(x => x.IsSpec)) s.Expanded = open;
            Refilter();
        }

        private void ChooseColumns()
        {
            var w = SmallWindow(300);
            w.Title = Tr.T("Columns");
            var list = new StackPanel();
            var picks = new Dictionary<string, CheckBox>();
            foreach (var c in OptionalColumns)
            {
                var box = Ui.Check(c, _shownColumns.Contains(c));
                box.Margin = new Thickness(0, 3, 0, 3);
                picks[c] = box;
                list.Children.Add(box);
            }
            var ok = Ui.Button("Apply", () =>
            {
                _shownColumns.Clear();
                foreach (var kv in picks) if (kv.Value.IsChecked == true) _shownColumns.Add(kv.Key);
                foreach (var kv in _optional) kv.Value.Visibility = _shownColumns.Contains(kv.Key) ? Visibility.Visible : Visibility.Collapsed;
                w.DialogResult = true;
            }, Weight.Primary);
            w.Content = SmallBody(w, Ui.Muted("Show these IDS columns in the table:"), list, ok);
            w.ShowDialog();
        }

        private List<CheckRow> SelectedChecks() => _checkGrid?.SelectedItems.OfType<CheckRow>().ToList() ?? new List<CheckRow>();

        private ContextMenu RowMenu()
        {
            var rows = SelectedChecks();
            var menu = new ContextMenu();
            void Item(string caption, Action run, bool enabled = true)
            {
                var mi = new MenuItem { Header = Tr.T(caption), IsEnabled = enabled };
                mi.Click += (s, e) => run();
                menu.Items.Add(mi);
            }
            var passed = rows.SelectMany(r => r.Passed).Distinct().ToList();
            var failed = rows.SelectMany(r => r.Failed).Distinct().ToList();
            var all = passed.Concat(failed).Distinct().ToList();
            Item("Select Passing Elements", () => SelectIds(passed), passed.Count > 0);
            Item("Select Failing Elements", () => SelectIds(failed), failed.Count > 0);
            Item("Isolate Elements", () => { var v = _model.Isolate(all); Status(Tr.F("Isolated {0} elements in {1}.", all.Count, v), Tone.Good); }, all.Count > 0);
            Item("Create Section Box", () => BoxAround(all), all.Count > 0);
            menu.Items.Add(new Separator());
            Item("Open Spec. Details", () => SetDetails(true), rows.Count > 0);
            Item("Expand requirements", () => Toggle(rows, true), rows.Any(r => r.IsSpec));
            Item("Collapse requirements", () => Toggle(rows, false), rows.Any(r => r.IsSpec));
            return menu;
        }

        private void SelectIds(List<long> ids)
        {
            _model.Select(ids);
            Status(Tr.F("Selected {0} elements in Revit.", ids.Count), Tone.Good);
        }

        private void BoxAround(List<long> ids)
        {
            var r = _model.BoxAround(ids);
            if (r.Failures.Count > 0) Status(r.Failures[0], Tone.Bad);
            else Status(Tr.F("Section box around {0} elements.", ids.Count), Tone.Good);
        }

        private void SetDetails(bool open)
        {
            if (_detailsPane == null || _detailsColumn == null) return;
            _detailsPane.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            _detailsColumn.Width = open ? new GridLength(250) : new GridLength(0);
            if (open) ShowDetails();
        }

        /// <summary>The highlighted specification in plain words, with each requirement and its status.</summary>
        private void ShowDetails()
        {
            if (_detailsPane == null || _detailsPane.Visibility != Visibility.Visible) return;
            _details.Children.Clear();
            var row = _checkGrid?.SelectedItem as CheckRow;
            if (row == null || _doc == null) { _details.Children.Add(Ui.Muted("Highlight a specification to see it in plain words.")); return; }
            var s = _doc.Specifications[row.Spec];
            var spec = _allChecks.First(r => r.IsSpec && r.Spec == row.Spec);
            _details.Children.Add(Ui.Text(Tr.F("Specification {0}", row.Spec + 1), Ui.Body, "Text", FontWeights.SemiBold));
            _details.Children.Add(Card(IdsText.Applicability(s) + (s.Requirements.Count > 0 ? " " + Tr.T("and satisfy the following requirements:") : ""), spec));
            foreach (var q in _allChecks.Where(r => !r.IsSpec && r.Spec == row.Spec))
            {
                _details.Children.Add(Ui.Text(Tr.F("Requirement {0}", q.Requirement + 1), Ui.Small, "Text", FontWeights.SemiBold));
                _details.Children.Add(Card(q.RequirementText, q));
            }
            if (s.Instructions.Length > 0)
            {
                _details.Children.Add(Ui.Eyebrow("Instructions"));
                _details.Children.Add(Ui.Muted(s.Instructions));
            }
        }

        private static UIElement Card(string text, CheckRow r)
        {
            var stack = new StackPanel();
            var t = Ui.Text(text, Ui.Small, "Text", wrap: true);
            stack.Children.Add(t);
            if (r.State != IdsStatus.NotRun)
            {
                var chip = Ui.Chip(r.StatusText, r.State == IdsStatus.Pass ? Tone.Good : r.State == IdsStatus.Fail ? Tone.Bad : r.State == IdsStatus.NotMapped ? Tone.Warn : Tone.Neutral);
                chip.HorizontalAlignment = HorizontalAlignment.Left;
                chip.Margin = new Thickness(0, 4, 0, 0);
                stack.Children.Add(chip);
                if (r.Result.Length > 0) stack.Children.Add(Ui.Muted(r.Result));
            }
            var b = Ui.Card(stack, new Thickness(8, 6, 8, 6));
            b.Margin = new Thickness(0, 4, 0, 8);
            return b;
        }

        private void ShowChips()
        {
            _chips.Children.Clear();
            var specs = _allChecks.Where(r => r.IsSpec).ToList();
            if (specs.All(r => r.State == IdsStatus.NotRun)) { _chips.Children.Add(Ui.Chip(Tr.F("{0} specifications", specs.Count), Tone.Neutral)); return; }
            // Specifications by result; "not mapped" counts the requirements that wait for a mapping.
            int Count(IdsStatus st) => st == IdsStatus.NotMapped ? _allChecks.Count(r => !r.IsSpec && r.State == st) : specs.Count(r => r.State == st);
            foreach (var (state, label, tone) in new[] { (IdsStatus.Fail, "\u2715 {0} Failed", Tone.Bad), (IdsStatus.NotMapped, "\u26A0 {0} Not mapped", Tone.Warn), (IdsStatus.Pass, "\u2713 {0} Passed", Tone.Good), (IdsStatus.NotApplicable, "{0} No elements", Tone.Neutral) })
            {
                var chip = Ui.Chip(Tr.F(label, Count(state)), tone);
                chip.Margin = new Thickness(0, 0, 6, 0);
                _chips.Children.Add(chip);
            }
        }

        private void RunCheck()
        {
            if (_doc == null) { Status("Select an IDS file first.", Tone.Warn); return; }
            Status("Reading the model…");
            var elements = _model.IdsElements(_scope, Progress);
            Run(elements);
        }

        internal void Run(IReadOnlyList<IdsElement> elements)
        {
            if (_doc == null) return;
            _elements = elements.Count;
            _results = IdsChecker.Check(_doc, elements, _mapping);
            _checked = DateTime.Now;
            RebuildValidation();
            int fail = _results.Count(r => r.State == IdsStatus.Fail), unmapped = _results.Sum(r => r.Requirements.Count(q => q.Status == IdsStatus.NotMapped));
            Status(fail == 0 && unmapped == 0 ? Tr.F("Every specification passes on {0} elements.", _elements)
                : Tr.F("{0} of {1} specifications fail and {2} requirements need a mapping. Right-click a row to select or isolate its elements.", fail, _results.Count, unmapped),
                fail == 0 && unmapped == 0 ? Tone.Good : Tone.Warn);
        }

        /// <summary>For screenshots: highlight a specification and open its details.</summary>
        internal void Highlight(int spec)
        {
            var row = _checks.FirstOrDefault(r => r.IsSpec && r.Spec == spec);
            if (_checkGrid == null || row == null) return;
            _checkGrid.SelectedItem = row;
            SetDetails(true);
        }
    }
}
