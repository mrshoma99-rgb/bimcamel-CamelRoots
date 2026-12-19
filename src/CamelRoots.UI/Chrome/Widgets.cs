using System;
using System.Collections;
using System.Collections.Generic;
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
            Action? changed, out DataGrid grid, string countHeader = "Count", bool showDetail = false, string detailHeader = "")
        {
            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = rows;
            g.Columns.Add(Ui.CheckColumn("On"));
            g.Columns.Add(DotColumn());
            var nameCol = Ui.Column("Name", "Name", star: true);
            nameCol.IsReadOnly = true;
            g.Columns.Add(nameCol);
            if (showDetail)
            {
                var d = Ui.Column(detailHeader, "Detail", 130);
                d.IsReadOnly = true;
                g.Columns.Add(d);
            }
            if (countHeader.Length > 0)
            {
                var c = Ui.Column(countHeader, "Count", 70);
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
            void Changed()
            {
                if (bulk) return;
                Recount();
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

            var search = Ui.Search(q => Lists.Filter(rows, q), Tr.F("Search {0}", Tr.T(title).ToLower(System.Globalization.CultureInfo.CurrentCulture)));
            search.Margin = new Thickness(0, 0, 0, 6);

            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(header, Dock.Top);
            DockPanel.SetDock(search, Dock.Top);
            dock.Children.Add(header);
            dock.Children.Add(search);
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
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = i < widths.Count ? widths[i] : new GridLength(1, GridUnitType.Star), MinWidth = 120 });
                Grid.SetColumn(children[i], i * 2);
                g.Children.Add(children[i]);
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

        public static StackPanel Row(params UIElement[] children)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var c in children)
            {
                if (c is FrameworkElement fe && fe.Margin == default) fe.Margin = new Thickness(0, 0, 8, 0);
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
            d.Children.Add(fill);
            return d;
        }

        public static IList AsList(IEnumerable items)
        {
            var l = new List<object>();
            foreach (var i in items) l.Add(i);
            return l;
        }
    }
}
