using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CamelRoots.UI
{
    /// <summary>Composite pieces several tools use.</summary>
    internal static class Widgets
    {
        /// <summary>A searchable tick list: header with count and all/none, search box, grid.</summary>
        public static FrameworkElement TickList<T>(string title, System.Collections.ObjectModel.ObservableCollection<PickRow<T>> rows,
            Action? changed, out DataGrid grid, string countHeader = "Count", bool showDetail = false, string detailHeader = "",
            Func<T, string>? discipline = null, bool hideUnchecked = false)
        {
            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = rows;
            g.Columns.Add(Ui.CheckColumn("On"));
            // The kind dot (instance / type / read-only) only where some row has one; elsewhere
            // its column would be dead space taken from the names.
            var dot = DotColumn();
            g.Columns.Add(dot);
            void DotShown()
            {
                bool any = false;
                foreach (var r in rows) if (!(r.Dot is SolidColorBrush b && b.Color.A == 0)) { any = true; break; }
                dot.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            }
            DotShown();
            rows.CollectionChanged += (s, e) => DotShown();
            var nameCol = Ui.Column("Name", "Name", star: true);
            nameCol.IsReadOnly = true;
            g.Columns.Add(nameCol);
            if (showDetail)
            {
                var d = Ui.Column(detailHeader, "Detail", 120);
                d.IsReadOnly = true;
                g.Columns.Add(d);
            }
            if (countHeader.Length > 0)
            {
                var c = Ui.Column(countHeader, "Count", 72);
                c.IsReadOnly = true;
                g.Columns.Add(c);
            }

            var count = Ui.Text(string.Empty, Ui.Small, "Faint");
            void Recount()
            {
                int on = 0;
                foreach (var r in rows) if (r.On) on++;
                count.Text = Tr.F("{0} of {1}", on, rows.Count);
            }
            // All/None tick many rows at once; the tool hears about it once, not once per row, so a
            // tool that re-queries on every tick (Smart Filter re-runs its search) stays fast.
            bool bulk = false;
            // One filter over the list: the search, the discipline and "hide un-checked" together.
            string query = "", disc = Core.Frame.Disciplines.All;
            bool hideOff = false;
            void Refilter()
            {
                var q = CamelRoots.Core.Text.SearchQuery.Parse(query);
                var view = CollectionViewSource.GetDefaultView(rows);
                bool anyDisc = discipline == null || disc == Core.Frame.Disciplines.All;
                if (q.IsEmpty && anyDisc && !hideOff) { view.Filter = null; return; }
                view.Filter = o => o is PickRow<T> r
                    && (q.IsEmpty || q.Matches(r.Name) || q.Matches(r.Name + " " + r.Detail))
                    && (anyDisc || Core.Frame.Disciplines.Shows(disc, discipline!(r.Item)))
                    && (!hideOff || r.On);
            }
            void Changed()
            {
                if (bulk) return;
                Recount();
                if (hideOff) CollectionViewSource.GetDefaultView(rows).Refresh();
                changed?.Invoke();
            }
            foreach (var r in rows) r.PropertyChanged += (s, e) => Changed();
            rows.CollectionChanged += (s, e) =>
            {
                if (e.NewItems != null) foreach (PickRow<T> r in e.NewItems) r.PropertyChanged += (s2, e2) => Changed();
                Recount();
            };
            Recount();

            void SetAll(bool on)
            {
                var view = CollectionViewSource.GetDefaultView(rows);
                bulk = true;
                try { foreach (var o in view) if (o is PickRow<T> r) r.On = on; }
                finally { bulk = false; }
                Changed();
            }

            var all = Ui.Button("All", () => SetAll(true), Weight.Quiet, tip: "Tick every row shown");
            var none = Ui.Button("None", () => SetAll(false), Weight.Quiet, tip: "Untick every row shown");
            var header = ToolWindow.ListHeader(title, count, all, none);

            var search = Ui.Search(q => { query = q; Refilter(); }, Tr.F("Search {0}", System.Text.RegularExpressions.Regex.Replace(Tr.T(title), @"^\s*\d+\s+", "").ToLower(System.Globalization.CultureInfo.CurrentCulture)));
            search.Margin = new Thickness(0, 0, 0, 6);

            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(header, Dock.Top);
            dock.Children.Add(header);
            if (discipline != null)
            {
                // The discipline filter sits over the search, as in Revit's own category lists.
                var pick = Ui.Combo(Core.Frame.Disciplines.Choices.Select(Tr.T), Tr.T(Core.Frame.Disciplines.All), null);
                pick.SelectionChanged += (s, e) =>
                {
                    int i = pick.SelectedIndex;
                    disc = i >= 0 && i < Core.Frame.Disciplines.Choices.Length ? Core.Frame.Disciplines.Choices[i] : Core.Frame.Disciplines.All;
                    Refilter();
                };
                System.Windows.Automation.AutomationProperties.SetName(pick, "Discipline");
                pick.Margin = new Thickness(0, 0, 0, 6);
                DockPanel.SetDock(pick, Dock.Top);
                dock.Children.Add(pick);
            }
            DockPanel.SetDock(search, Dock.Top);
            dock.Children.Add(search);
            if (hideUnchecked)
            {
                var hide = Ui.Check(Tr.F("Hide un-checked {0}", Tr.T(title).ToLower(System.Globalization.CultureInfo.CurrentCulture)), false, v => { hideOff = v; Refilter(); });
                hide.Margin = new Thickness(0, 6, 0, 0);
                DockPanel.SetDock(hide, Dock.Bottom);
                dock.Children.Add(hide);
            }
            dock.Children.Add(g);
            grid = g;
            return dock;
        }

        /// <summary>A narrow column showing a row's Dot brush as a filled circle.</summary>
        public static DataGridTemplateColumn DotColumn()
        {
            var factory = new FrameworkElementFactory(typeof(Ellipse));
            factory.SetValue(FrameworkElement.WidthProperty, 8.0);
            factory.SetValue(FrameworkElement.HeightProperty, 8.0);
            factory.SetBinding(Shape.FillProperty, new Binding("Dot"));
            factory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            factory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            return new DataGridTemplateColumn
            {
                CellTemplate = new DataTemplate { VisualTree = factory },
                Width = new DataGridLength(18),
                IsReadOnly = true,
            };
        }

        /// <summary>A legend chip row explaining the kind colours.</summary>
        public static FrameworkElement KindLegend()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var (label, key) in new[] { ("Instance", "KindInstance"), ("Type", "KindType"), ("Read-only", "KindReadOnly") })
            {
                var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
                dot.SetResourceReference(Shape.FillProperty, key);
                row.Children.Add(dot);
                var t = Ui.Text(Tr.T(label), Ui.Caption, "Muted");
                t.Margin = new Thickness(0, 0, 14, 0);
                row.Children.Add(t);
            }
            return row;
        }

        /// <summary>Lay out children in equal-width columns with a gap.</summary>
        public static Grid Columns(double gap, params UIElement[] children) =>
            ColumnsSized(gap, Array.Empty<GridLength>(), children);

        /// <summary>
        /// Panels side by side. Each gap between two panels is a drag handle, so the user can
        /// widen a list; a thin line shows under the pointer.
        /// </summary>
        /// <summary>The smallest a star panel in <see cref="ColumnsSized"/> may get.</summary>
        public static double StarMin = 120;

        public static Grid ColumnsSized(double gap, IReadOnlyList<GridLength> widths, params UIElement[] children)
        {
            var g = new Grid();
            for (int i = 0; i < children.Length; i++)
            {
                if (i > 0)
                {
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
                    var split = Splitter();
                    Grid.SetColumn(split, i * 2 - 1);
                    g.Children.Add(split);
                }
                // Only panels that share the space (star) get a floor; Auto and fixed columns size
                // themselves, so a row of buttons is never pushed wider than its panel.
                var w = i < widths.Count ? widths[i] : new GridLength(1, GridUnitType.Star);
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = w, MinWidth = w.IsStar ? StarMin : 0 });
                Grid.SetColumn(children[i], i * 2);
                g.Children.Add(children[i]);
            }
            return g;
        }

        /// <summary>
        /// A filling part above a fixed block, in a column that scrolls when the window is too short
        /// for both: the top keeps at least <paramref name="topFloor"/> px instead of being squeezed
        /// to nothing. The content gets a real height (never infinite), so lists inside keep
        /// virtualising.
        /// </summary>
        public static FrameworkElement ScrollColumn(FrameworkElement top, FrameworkElement bottom, double topFloor)
        {
            var content = new Grid { Margin = new Thickness(0, 0, 6, 0) };
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = topFloor });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(top, 0);
            Grid.SetRow(bottom, 1);
            content.Children.Add(top);
            content.Children.Add(bottom);
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = content,
            };
            scroll.SizeChanged += (s, e) =>
            {
                bottom.Measure(new Size(Math.Max(1, scroll.ActualWidth - 6), double.PositiveInfinity));
                content.Height = Math.Max(topFloor + bottom.DesiredSize.Height, scroll.ActualHeight);
            };
            return scroll;
        }

        /// <summary>
        /// Buttons side by side sharing the width evenly, as narrow as their panel needs (no
        /// splitters and no panel floor, unlike <see cref="ColumnsSized"/>).
        /// </summary>
        public static Grid EvenButtons(params UIElement[] buttons)
        {
            var g = new Grid();
            for (int i = 0; i < buttons.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                if (buttons[i] is FrameworkElement fe) fe.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == buttons.Length - 1 ? 0 : 3, 0);
                Grid.SetColumn(buttons[i], i);
                g.Children.Add(buttons[i]);
            }
            return g;
        }

        /// <summary>A vertical drag handle filling a gap column: invisible until hovered or dragged.</summary>
        public static GridSplitter Splitter()
        {
            var line = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent };
            var split = new GridSplitter
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                ResizeDirection = GridResizeDirection.Columns,
                Background = Brushes.Transparent,
                Focusable = false,
                ShowsPreview = false,
                Cursor = System.Windows.Input.Cursors.SizeWE,
                ToolTip = "Drag to resize",
            };
            var t = new ControlTemplate(typeof(GridSplitter));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var bar = new FrameworkElementFactory(typeof(Border)) { Name = "Bar" };
            bar.SetValue(FrameworkElement.WidthProperty, 2.0);
            bar.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            bar.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bar.SetValue(Border.CornerRadiusProperty, new CornerRadius(1));
            root.AppendChild(bar);
            t.VisualTree = root;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("BdStrong"), "Bar"));
            t.Triggers.Add(hover);
            var drag = new Trigger { Property = Thumb.IsDraggingProperty, Value = true };
            drag.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Accent"), "Bar"));
            t.Triggers.Add(drag);
            split.Template = t;
            return split;
        }

        public static StackPanel Stack(params UIElement[] children)
        {
            var s = new StackPanel();
            foreach (var c in children) s.Children.Add(c);
            return s;
        }

        /// <summary>Controls in a line; in a narrow panel the line wraps instead of cutting the last ones off.</summary>
        public static WrapPanel Row(params UIElement[] children)
        {
            var s = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var c in children)
            {
                if (c is FrameworkElement fe)
                {
                    if (fe.Margin == default) fe.Margin = new Thickness(0, 0, 8, 0);
                    // Inside a line, a control's own space below it (a scope row, a section
                    // spacing) would lift it off the shared centre line, so it is dropped here.
                    else if (fe.Margin.Bottom != fe.Margin.Top) fe.Margin = new Thickness(fe.Margin.Left, 0, fe.Margin.Right > 0 ? fe.Margin.Right : 8, 0);
                    // Labels, choices and fields of different heights share one centre line.
                    if (fe.ReadLocalValue(FrameworkElement.VerticalAlignmentProperty) == DependencyProperty.UnsetValue) fe.VerticalAlignment = VerticalAlignment.Center;
                }
                s.Children.Add(c);
            }
            return s;
        }

        /// <summary>A grid fills the dock's remaining space; everything else stacks above it.</summary>
        public static DockPanel Fill(UIElement fill, params UIElement[] top)
        {
            var d = new DockPanel { LastChildFill = true };
            foreach (var t in top)
            {
                DockPanel.SetDock(t, Dock.Top);
                d.Children.Add(t);
            }
            if (fill is DataGrid grid && FindStateColumn(grid) is StateColumnTag tag)
            {
                var legend = StateLegend(tag.Files);
                DockPanel.SetDock(legend, Dock.Bottom);
                d.Children.Add(legend);
            }
            d.Children.Add(fill);
            return d;
        }

        private static StateColumnTag? FindStateColumn(DataGrid grid)
        {
            foreach (var c in grid.Columns)
                if (StateColumnTags.TryGetValue(c, out var tag)) return tag;
            return null;
        }

        /// <summary>
        /// Whole Model, Active View, Current Selection: the scope choice at the top left of every
        /// tool that reads elements, worded and placed the same everywhere.
        /// </summary>
        public static FrameworkElement ScopeRow(Model.Scope scope, Action<Model.Scope> changed)
        {
            var row = Ui.Segments(new[] { "Whole Model", "Active View", "Current Selection" }, (int)scope, i => changed((Model.Scope)i));
            System.Windows.Automation.AutomationProperties.SetName(row, "Scope");
            if (row is FrameworkElement fe) fe.Margin = new Thickness(0, 0, 0, 6);
            return row;
        }

        /// <summary>
        /// Top, up, down and bottom, under a list whose order matters (the columns of an export):
        /// they move the selected rows, keeping them selected.
        /// </summary>
        public static FrameworkElement OrderButtons<T>(DataGrid grid, System.Collections.ObjectModel.ObservableCollection<T> rows, Action? moved = null)
        {
            void Move(int how)
            {
                var picked = grid.SelectedItems.OfType<T>().ToList();
                if (picked.Count == 0) return;
                var order = picked.Select(r => rows.IndexOf(r)).Where(i => i >= 0).OrderBy(i => i).ToList();
                var plan = Core.Frame.Ordering.Move(rows.Count, order, how);
                var copy = rows.ToList();
                for (int to = 0; to < plan.Count; to++)
                {
                    var item = copy[plan[to]];
                    int from = rows.IndexOf(item);
                    if (from != to) rows.Move(from, to);
                }
                grid.SelectedItems.Clear();
                foreach (var r in picked) grid.SelectedItems.Add(r);
                if (picked.Count > 0) grid.ScrollIntoView(picked[0]);
                moved?.Invoke();
            }
            Button B(string glyph, string tip, int how)
            {
                var b = Ui.Button("", () => Move(how), Weight.Secondary, glyph, tip);
                b.Margin = new Thickness(0, 0, 4, 0);
                b.Padding = new Thickness(8, 4, 8, 4);
                return b;
            }
            var row = Row(B(Glyphs.ToTop, "Move to the top", Core.Frame.Ordering.Top), B(Glyphs.Up, "Move up", Core.Frame.Ordering.Up),
                B(Glyphs.Down, "Move down", Core.Frame.Ordering.Down), B(Glyphs.ToBottom, "Move to the bottom", Core.Frame.Ordering.Bottom));
            row.HorizontalAlignment = HorizontalAlignment.Center;
            row.Margin = new Thickness(0, 6, 0, 0);
            return row;
        }

        /// <summary>
        /// The state column of a staging grid: a tick for rows as they are in the model, a plus for
        /// rows Apply will create, a pencil for edited rows, a bin for rows Apply will delete.
        /// The rows carry a <c>State</c> property of <see cref="Core.Frame.StageState"/>.
        /// </summary>
        /// <summary>The marks a state column can show, in legend order, with what each one means.</summary>
        private static readonly (Core.Frame.StageState State, string Glyph, string Brush, string Short, string Tip)[] StateMarks =
        {
            (Core.Frame.StageState.Unchanged, Glyphs.Tick, "Ok", "As in the model", "As in the model"),
            (Core.Frame.StageState.Modified, Glyphs.Pencil, "AmberTx", "Edited", "Edited: Apply writes it"),
            (Core.Frame.StageState.ToCreate, Glyphs.Add, "Accent", "New", "New: Apply creates it"),
            (Core.Frame.StageState.ToDelete, Glyphs.Bin, "RedTx", "To delete", "Apply deletes it"),
            (Core.Frame.StageState.Outdated, Glyphs.Sync, "Ok", "File changed", "The file changed: Apply updates it"),
            (Core.Frame.StageState.Missing, Glyphs.Close, "RedTx", "File missing", "The file is missing"),
        };

        private sealed class StateColumnTag { public bool Files; }

        /// <summary>
        /// The narrow column of state marks on a staging grid. Its header is an info mark whose
        /// tooltip explains the marks, and <see cref="Fill"/> puts a one-line legend under any grid
        /// that has one, so the marks never need guessing. files adds the linked-file states.
        /// </summary>
        public static DataGridTemplateColumn StateColumn(bool files = false)
        {
            var tip = string.Join("\n", StateMarks.Where(m => files || (m.State != Core.Frame.StageState.Outdated && m.State != Core.Frame.StageState.Missing)).Select(m => Tr.T(m.Tip)));
            var head = Ui.Glyph(Glyphs.Info, 12, "Faint");
            head.ToolTip = tip;
            var col = new DataGridTemplateColumn { Header = head, Width = new DataGridLength(30), CanUserResize = false, IsReadOnly = true, SortMemberPath = "State" };
            var f = new FrameworkElementFactory(typeof(ContentControl));
            f.SetBinding(ContentControl.ContentProperty, new Binding("State") { Converter = StateGlyph.Instance });
            f.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            col.CellTemplate = new DataTemplate { VisualTree = f };
            StateColumnTags.Add(col, new StateColumnTag { Files = files });
            return col;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridColumn, StateColumnTag> StateColumnTags =
            new System.Runtime.CompilerServices.ConditionalWeakTable<DataGridColumn, StateColumnTag>();

        /// <summary>The one-line key to a state column's marks, in the style of the instance/type key.</summary>
        public static FrameworkElement StateLegend(bool files = false)
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var m in StateMarks)
            {
                if (!files && (m.State == Core.Frame.StageState.Outdated || m.State == Core.Frame.StageState.Missing)) continue;
                var g = Ui.Glyph(m.Glyph, 11, m.Brush);
                ((FrameworkElement)g).Margin = new Thickness(0, 0, 4, 0);
                row.Children.Add(g);
                var t = Ui.Text(Tr.T(m.Short), Ui.Caption, "Muted");
                t.Margin = new Thickness(0, 0, 14, 0);
                t.ToolTip = Tr.T(m.Tip);
                row.Children.Add(t);
            }
            return row;
        }

        private sealed class StateGlyph : IValueConverter
        {
            public static readonly StateGlyph Instance = new StateGlyph();
            public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
            {
                var m = StateMarks.FirstOrDefault(x => Equals(x.State, value));
                if (m.Glyph == null) m = StateMarks[0];
                var (glyph, brush, tip) = (m.Glyph, m.Brush, m.Tip);
                var g = Ui.Glyph(glyph, 13, brush);
                g.ToolTip = Tr.T(tip);
                return g;
            }
            public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => Binding.DoNothing;
        }

        /// <summary>A titled box of settings, as the export formats lay theirs out.</summary>
        public static Border Group(string title, params UIElement[] children)
        {
            var stack = new StackPanel();
            var head = Ui.Text(Tr.T(title), Ui.Small, "Text", FontWeights.SemiBold);
            head.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(head);
            foreach (var c in children)
            {
                if (c is FrameworkElement fe && fe.Margin == default(Thickness)) fe.Margin = new Thickness(0, 0, 0, 4);
                stack.Children.Add(c);
            }
            var b = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 8, 8), Child = stack };
            b.SetResourceReference(Border.BorderBrushProperty, "Bd");
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            return b;
        }

        /// <summary>Columns of groups that start at the top, side by side.</summary>
        public static Grid GroupColumns(params UIElement[][] columns)
        {
            var g = new Grid();
            for (int i = 0; i < columns.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 260 });
                var st = new StackPanel();
                foreach (var c in columns[i]) st.Children.Add(c);
                Grid.SetColumn(st, i);
                g.Children.Add(st);
            }
            return g;
        }

        /// <summary>The row of buttons above a grid: tools on the left, the search at the right.</summary>
        public static Grid Toolbar(FrameworkElement? search, params UIElement[] buttons)
        {
            // Buttons wrap onto a second line when they don't fit; the search gives up width first
            // (down to 140 px) so it never slides over them.
            var g = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var b in buttons)
            {
                if (b is FrameworkElement fe) fe.Margin = new Thickness(0, 2, 6, 2);
                wrap.Children.Add(b);
            }
            g.Children.Add(wrap);
            if (search != null)
            {
                double full = double.IsNaN(search.Width) ? 240 : search.Width;
                search.Width = double.NaN;
                search.VerticalAlignment = VerticalAlignment.Top;
                search.Margin = new Thickness(6, 2, 0, 2);
                var col = new ColumnDefinition { Width = new GridLength(full) };
                g.ColumnDefinitions.Add(col);
                Grid.SetColumn(search, 1);
                g.Children.Add(search);
                g.SizeChanged += (s, e) =>
                {
                    double room = Math.Max(140, Math.Min(full, g.ActualWidth * 0.4));
                    if (Math.Abs(col.Width.Value - room) > 0.5) col.Width = new GridLength(room);
                };
            }
            return g;
        }

        /// <summary>A button with a menu under it, such as Batch Actions or Import/Export.</summary>
        public static Button MenuButton(string caption, string? glyph, params (string Caption, Action Run)[] items)
        {
            var b = Ui.Button(caption, null, Weight.Secondary, glyph);
            if (b.Content is StackPanel sp) sp.Children.Add(Chevron());
            else b.Content = Row(new TextBlock { Text = Tr.T(caption), VerticalAlignment = VerticalAlignment.Center }, Chevron());
            b.Click += (s, e) => ToolWindow.Menu(b, items.Select(i => (i.Caption, i.Run, true)).ToArray());
            return b;
        }

        private static FrameworkElement Chevron()
        {
            var c = Ui.Glyph(Glyphs.Menu, 11, "Muted");
            c.Margin = new Thickness(6, 0, 0, 0);
            return c;
        }

        public static IList AsList(IEnumerable items)
        {
            var l = new List<object>();
            foreach (var i in items) l.Add(i);
            return l;
        }
    }
}
