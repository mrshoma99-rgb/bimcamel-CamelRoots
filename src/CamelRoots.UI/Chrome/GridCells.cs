using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CamelRoots.UI
{
    /// <summary>Cells for staging grids built in code: themed combos, centred ticks, colour swatches.</summary>
    internal static class GridCells
    {
        public static FrameworkElementFactory Combo(string items, string? selected, string? enabled)
        {
            var f = new FrameworkElementFactory(typeof(ComboBox));
            f.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(items));
            if (selected != null) f.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new Binding(selected) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            if (enabled != null) f.SetBinding(UIElement.IsEnabledProperty, new Binding(enabled));
            f.SetValue(Control.FontSizeProperty, Ui.Small);
            // Fits inside a standard grid row (Ui.RowHeight) with a pixel to spare above and
            // below, so the field never runs past the row line.
            f.SetValue(FrameworkElement.HeightProperty, Ui.RowHeight - 3);
            f.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 1, 2, 1));
            f.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            f.SetValue(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
            f.SetValue(Control.PaddingProperty, new Thickness(5, 0, 4, 0));
            f.SetValue(Control.TemplateProperty, Ui.PickTemplate());
            f.SetResourceReference(Control.BackgroundProperty, "Field");
            f.SetResourceReference(Control.BorderBrushProperty, "FieldBd");
            f.SetResourceReference(Control.ForegroundProperty, "Text");
            return f;
        }

        public static DataGridTemplateColumn ComboColumn(string header, string items, string selected, double width, string? enabled, string? visible = null)
        {
            var f = Combo(items, selected, enabled);
            if (visible != null) f.SetBinding(UIElement.VisibilityProperty, new Binding(visible));
            return new DataGridTemplateColumn { Header = Tr.T(header), Width = width, CellTemplate = new DataTemplate { VisualTree = f }, SortMemberPath = selected };
        }

        public static DataGridTemplateColumn CheckColumn(string header, string binding, string? enabled)
        {
            var f = new FrameworkElementFactory(typeof(CheckBox));
            f.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(binding) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            if (enabled != null) f.SetBinding(UIElement.IsEnabledProperty, new Binding(enabled));
            f.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            f.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            return new DataGridTemplateColumn { Header = Tr.T(header), Width = header.Length > 10 ? 136 : 96, CellTemplate = new DataTemplate { VisualTree = f }, SortMemberPath = binding };
        }

        /// <summary>A colour chip and its "RGB (r,g,b)" text, from a row's Swatch (brush) and SwatchText.</summary>
        public static DataGridTemplateColumn SwatchColumn(string header, string brush, string text, double width)
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var chip = new FrameworkElementFactory(typeof(Border));
            chip.SetValue(FrameworkElement.WidthProperty, 22.0);
            chip.SetValue(FrameworkElement.HeightProperty, 16.0);
            chip.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            chip.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            chip.SetResourceReference(Border.BorderBrushProperty, "Bd");
            chip.SetBinding(Border.BackgroundProperty, new Binding(brush));
            row.AppendChild(chip);
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty, new Binding(text));
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(6, 0, 0, 0));
            label.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            row.AppendChild(label);
            return new DataGridTemplateColumn { Header = Tr.T(header), Width = width, CellTemplate = new DataTemplate { VisualTree = row }, SortMemberPath = text, IsReadOnly = true };
        }

        /// <summary>A thin coloured bar at the row's left edge: rows with the same colour belong together.</summary>
        public static DataGridTemplateColumn BarColumn(string brush)
        {
            var bar = new FrameworkElementFactory(typeof(Rectangle));
            bar.SetValue(FrameworkElement.WidthProperty, 4.0);
            bar.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            bar.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 2));
            bar.SetBinding(Shape.FillProperty, new Binding(brush));
            return new DataGridTemplateColumn { Width = new DataGridLength(8), CellTemplate = new DataTemplate { VisualTree = bar }, IsReadOnly = true, CanUserResize = false };
        }
    }
}
