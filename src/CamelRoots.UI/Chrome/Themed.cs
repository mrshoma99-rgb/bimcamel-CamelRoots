using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CamelRoots.UI
{
    /// <summary>
    /// Templates for the stock controls that would otherwise draw with Windows' own light
    /// look (radio buttons, scroll bars), so every part of a window follows the palette in
    /// both themes. Skin puts them in each sheet as implicit styles.
    /// </summary>
    internal static class Themed
    {
        private static Style? _radio, _scroll;

        // ── Radio button: a ring, filled with the accent when chosen ──

        public static Style Radio()
        {
            if (_radio != null) return _radio;
            var t = new ControlTemplate(typeof(RadioButton));
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(Panel.BackgroundProperty, Brushes.Transparent);

            var ring = new FrameworkElementFactory(typeof(Grid));
            ring.SetValue(FrameworkElement.WidthProperty, 16.0);
            ring.SetValue(FrameworkElement.HeightProperty, 16.0);
            ring.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            var outer = new FrameworkElementFactory(typeof(Ellipse), "outer");
            outer.SetValue(Shape.StrokeThicknessProperty, 1.2);
            outer.SetResourceReference(Shape.FillProperty, "Field");
            outer.SetResourceReference(Shape.StrokeProperty, "FieldBd");
            ring.AppendChild(outer);
            var dot = new FrameworkElementFactory(typeof(Ellipse), "dot");
            dot.SetValue(FrameworkElement.WidthProperty, 8.0);
            dot.SetValue(FrameworkElement.HeightProperty, 8.0);
            dot.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            dot.SetResourceReference(Shape.FillProperty, "Accent");
            ring.AppendChild(dot);
            row.AppendChild(ring);

            var content = new FrameworkElementFactory(typeof(ContentPresenter), "content");
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(7, 0, 0, 0));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            row.AppendChild(content);
            t.VisualTree = row;

            var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "dot"));
            on.Setters.Add(new Setter(Shape.StrokeProperty, new DynamicResourceExtension("Accent"), "outer"));
            t.Triggers.Add(on);
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Shape.StrokeProperty, new DynamicResourceExtension("Accent"), "outer"));
            t.Triggers.Add(hover);
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            t.Triggers.Add(off);

            var s = new Style(typeof(RadioButton));
            s.Setters.Add(new Setter(Control.TemplateProperty, t));
            s.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            _radio = s;
            return s;
        }

        // ── Scroll bar: a slim rounded thumb on a clear track, no arrow buttons ──

        public static Style ScrollBar()
        {
            if (_scroll != null) return _scroll;
            var s = new Style(typeof(ScrollBar));
            s.Setters.Add(new Setter(FrameworkElement.WidthProperty, 10.0));
            s.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 10.0));
            s.Setters.Add(new Setter(Control.TemplateProperty, Bar(Orientation.Vertical)));
            var horizontal = new Trigger { Property = System.Windows.Controls.Primitives.ScrollBar.OrientationProperty, Value = Orientation.Horizontal };
            horizontal.Setters.Add(new Setter(FrameworkElement.WidthProperty, double.NaN));
            horizontal.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0.0));
            horizontal.Setters.Add(new Setter(FrameworkElement.HeightProperty, 10.0));
            horizontal.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 10.0));
            horizontal.Setters.Add(new Setter(Control.TemplateProperty, Bar(Orientation.Horizontal)));
            s.Triggers.Add(horizontal);
            _scroll = s;
            return s;
        }

        private static ControlTemplate Bar(Orientation o)
        {
            var t = new ControlTemplate(typeof(ScrollBar));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var track = new FrameworkElementFactory(o == Orientation.Vertical ? typeof(VerticalTrack) : typeof(HorizontalTrack), "PART_Track");
            root.AppendChild(track);
            t.VisualTree = root;
            return t;
        }

        /// <summary>
        /// A Track that builds its own page buttons and thumb: its slots are properties, which a
        /// template built in code cannot fill, so the parts come with the track.
        /// </summary>
        private class SlimTrack : Track
        {
            protected SlimTrack(Orientation o)
            {
                Orientation = o;
                IsDirectionReversed = o == Orientation.Vertical;
                DecreaseRepeatButton = Page(o == Orientation.Vertical ? System.Windows.Controls.Primitives.ScrollBar.PageUpCommand : System.Windows.Controls.Primitives.ScrollBar.PageLeftCommand);
                IncreaseRepeatButton = Page(o == Orientation.Vertical ? System.Windows.Controls.Primitives.ScrollBar.PageDownCommand : System.Windows.Controls.Primitives.ScrollBar.PageRightCommand);
                Thumb = new Thumb { Template = ThumbTemplate(o) };
            }

            private static RepeatButton Page(RoutedCommand command) =>
                new RepeatButton { Command = command, Focusable = false, IsTabStop = false, Template = Clear() };
        }

        private sealed class VerticalTrack : SlimTrack { public VerticalTrack() : base(Orientation.Vertical) { } }
        private sealed class HorizontalTrack : SlimTrack { public HorizontalTrack() : base(Orientation.Horizontal) { } }

        private static ControlTemplate? _clear;

        private static ControlTemplate Clear()
        {
            if (_clear != null) return _clear;
            var t = new ControlTemplate(typeof(RepeatButton));
            var b = new FrameworkElementFactory(typeof(Border));
            b.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            t.VisualTree = b;
            _clear = t;
            return t;
        }

        private static ControlTemplate ThumbTemplate(Orientation o)
        {
            var t = new ControlTemplate(typeof(Thumb));
            var b = new FrameworkElementFactory(typeof(Border), "b");
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            b.SetValue(FrameworkElement.MarginProperty, o == Orientation.Vertical ? new Thickness(2, 1, 2, 1) : new Thickness(1, 2, 1, 2));
            b.SetResourceReference(Border.BackgroundProperty, "BdStrong");
            t.VisualTree = b;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Faint"), "b"));
            t.Triggers.Add(hover);
            var drag = new Trigger { Property = Thumb.IsDraggingProperty, Value = true };
            drag.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Muted"), "b"));
            t.Triggers.Add(drag);
            return t;
        }
    }
}
