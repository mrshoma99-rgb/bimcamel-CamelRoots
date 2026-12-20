using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CamelRoots.UI
{
    internal enum Weight
    {
        /// <summary>The one action of a screen: brand gradient, white text.</summary>
        Primary,
        /// <summary>Ordinary buttons.</summary>
        Secondary,
        /// <summary>Text-only, accent coloured, for verbs beside a list.</summary>
        Quiet,
        /// <summary>Destructive.</summary>
        Danger,
    }

    internal enum Tone { Neutral, Good, Warn, Bad, Info }

    /// <summary>
    /// The control vocabulary every CamelRoots window is built from, in code. Values follow the
    /// BIMCamel design system: Segoe UI 13, 12 px button radius, 6 px field radius, 10 px cards,
    /// brand gradient on the primary action only.
    /// </summary>
    internal static class Ui
    {
        public const double Body = 13;
        public const double Small = 12;
        public const double Caption = 11;

        // ── Text ─────────────────────────────────────────────────────────────

        public static TextBlock Text(string text, double size = Body, string brush = "Text", FontWeight? weight = null, bool wrap = false)
        {
            var t = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = weight ?? FontWeights.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        public static TextBlock Muted(string text, bool wrap = true) => Text(Tr.T(text), Small, "Muted", wrap: wrap);

        /// <summary>The small upper-case label over a group of options.</summary>
        public static TextBlock Eyebrow(string text)
        {
            text = Tr.T(text);
            var t = Text(text.ToUpperInvariant(), Caption, "Muted", FontWeights.SemiBold);
            t.Margin = new Thickness(0, 0, 0, 6);
            t.Tag = EyebrowTag;
            return t;
        }

        // ── Glyphs: the CamelWorks 24-unit stroked set ───────────────────────

        public static FrameworkElement Glyph(string geometry, double size = 14, string brush = "Text")
        {
            var path = new Path
            {
                Data = Geometry.Parse(geometry),
                StrokeThickness = 2.2,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            path.SetResourceReference(Shape.StrokeProperty, brush);
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        // ── Buttons ──────────────────────────────────────────────────────────

        /// <summary>Height of a grid row; cell controls are sized to fit inside it.</summary>
        public const double RowHeight = 23;

        public static Button Button(string caption, Action? onClick = null, Weight weight = Weight.Secondary, string? glyph = null, string? tip = null)
        {
            caption = Tr.T(caption);
            if (tip != null) tip = Tr.T(tip);
            var b = new Button
            {
                Cursor = Cursors.Hand,
                FontSize = weight == Weight.Primary ? Body : Small,
                FontWeight = weight == Weight.Primary || weight == Weight.Danger ? FontWeights.SemiBold : FontWeights.Normal,
                Padding = weight == Weight.Primary ? new Thickness(14, 4, 14, 4) : weight == Weight.Quiet ? new Thickness(6, 3, 6, 3) : new Thickness(10, 3, 10, 3),
                MinHeight = 28,
                Margin = new Thickness(0),
                ToolTip = tip,
                Template = ButtonTemplate(weight),
            };

            string ink = weight switch { Weight.Primary => "", Weight.Quiet => "Accent", Weight.Danger => "RedTx", _ => "Text" };
            if (weight == Weight.Primary) b.Foreground = Brushes.White;
            else b.SetResourceReference(Control.ForegroundProperty, ink);

            if (glyph == null) b.Content = caption;
            else
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                // Adding is green and removing is red wherever they appear, so the two are told
                // apart at a glance; the caption keeps the button's own ink.
                string mark = weight == Weight.Primary ? "OnFam"
                    : glyph == Glyphs.Add ? "Ok"
                    : glyph == Glyphs.Bin ? "RedTx"
                    : ink;
                var g = Glyph(glyph, 14, mark);
                g.Margin = new Thickness(0, 0, caption.Length > 0 ? 6 : 0, 0);
                row.Children.Add(g);
                if (caption.Length > 0) row.Children.Add(new TextBlock { Text = caption, VerticalAlignment = VerticalAlignment.Center });
                b.Content = row;
            }

            if (onClick != null) b.Click += (s, e) => onClick();
            return b;
        }

        /// <summary>
        /// A mark-only button that sits inside a list row (show/hide eye, remove bin): no frame,
        /// a hover tint only, and small enough to fit the row so neighbouring rows never overlap.
        /// </summary>
        public static Button RowIcon(string glyph, Action onClick, string tip, string ink = "Muted")
        {
            var b = Button("", onClick, Weight.Quiet, glyph, tip);
            b.MinHeight = 0;
            b.Height = RowHeight - 3;
            b.Width = RowHeight;
            b.Padding = new Thickness(0);
            b.VerticalAlignment = VerticalAlignment.Center;
            if (b.Content is StackPanel row && row.Children.Count > 0 && row.Children[0] is FrameworkElement g)
            {
                if (g is Viewbox vb && vb.Child is Canvas c && c.Children.Count > 0 && c.Children[0] is Path p)
                    p.SetResourceReference(Shape.StrokeProperty, glyph == Glyphs.Bin ? "RedTx" : ink);
                row.HorizontalAlignment = HorizontalAlignment.Center;
            }
            return b;
        }

        /// <summary>Change a button's caption, keeping its glyph and look.</summary>
        public static void SetCaption(Button b, string caption)
        {
            caption = Tr.T(caption);
            // A glyph button's caption is the text after its glyph.
            if (b.Content is StackPanel row)
            {
                if (row.Children.Count > 1 && row.Children[row.Children.Count - 1] is TextBlock t) t.Text = caption;
            }
            else b.Content = caption;
        }

        private static readonly Dictionary<Weight, ControlTemplate> Templates = new Dictionary<Weight, ControlTemplate>();

        private static ControlTemplate ButtonTemplate(Weight weight)
        {
            if (Templates.TryGetValue(weight, out var cached)) return cached;

            var t = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border), "b");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(weight == Weight.Quiet ? 7 : 12));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

            switch (weight)
            {
                case Weight.Primary:
                    border.SetResourceReference(Border.BackgroundProperty, "BrandBar");
                    border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
                    break;
                case Weight.Quiet:
                    border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
                    border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
                    break;
                case Weight.Danger:
                    border.SetResourceReference(Border.BackgroundProperty, "Card");
                    border.SetResourceReference(Border.BorderBrushProperty, "RedBd");
                    break;
                default:
                    border.SetResourceReference(Border.BackgroundProperty, "BtnBg");
                    border.SetResourceReference(Border.BorderBrushProperty, "BtnBd");
                    break;
            }

            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            t.VisualTree = border;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            switch (weight)
            {
                case Weight.Primary:
                    hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("PlateHover"), "b"));
                    press.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("PlatePress"), "b"));
                    off.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("BdStrong"), "b"));
                    break;
                case Weight.Quiet:
                    hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("AccentWash"), "b"));
                    off.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Faint")));
                    break;
                case Weight.Danger:
                    hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("RedBg"), "b"));
                    off.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Faint")));
                    break;
                default:
                    hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("BtnHover"), "b"));
                    hover.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("BdStrong"), "b"));
                    press.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("AccentWash"), "b"));
                    press.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Accent"), "b"));
                    off.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.Transparent, "b"));
                    off.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Faint")));
                    break;
            }
            // The button's own Foreground and its glyph's brush are set directly, which a template
            // trigger can't override, so a disabled button also fades as a whole.
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "b"));
            t.Triggers.Add(hover);
            t.Triggers.Add(press);
            t.Triggers.Add(off);

            Templates[weight] = t;
            return t;
        }

        // ── Fields ───────────────────────────────────────────────────────────

        public static TextBox Field(string text = "", string? placeholder = null, double width = double.NaN)
        {
            var tb = new TextBox
            {
                Text = text,
                FontSize = Body,
                Padding = new Thickness(6, 2, 6, 2),
                MinHeight = ControlHeight,
                BorderThickness = new Thickness(1),
                Width = width,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            tb.SetResourceReference(Control.BackgroundProperty, "Field");
            tb.SetResourceReference(Control.BorderBrushProperty, "FieldBd");
            tb.SetResourceReference(Control.ForegroundProperty, "Text");
            tb.Template = FieldTemplate(placeholder);
            return tb;
        }

        private static ControlTemplate FieldTemplate(string? placeholder)
        {
            var t = new ControlTemplate(typeof(TextBox));
            var border = new FrameworkElementFactory(typeof(Border), "b");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));

            var grid = new FrameworkElementFactory(typeof(Grid));
            if (!string.IsNullOrEmpty(placeholder))
            {
                var hint = new FrameworkElementFactory(typeof(TextBlock), "hint");
                hint.SetValue(TextBlock.TextProperty, placeholder);
                hint.SetResourceReference(TextBlock.ForegroundProperty, "Faint");
                // Follows the field's padding, so a search box's hint starts after its magnifier.
                hint.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
                hint.SetValue(TextBlock.PaddingProperty, new Thickness(2, 0, 0, 0));
                hint.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                hint.SetValue(UIElement.IsHitTestVisibleProperty, false);
                hint.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
                grid.AppendChild(hint);
            }
            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            host.SetValue(Control.BackgroundProperty, Brushes.Transparent);
            host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
            grid.AppendChild(host);
            border.AppendChild(grid);
            t.VisualTree = border;

            var focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Focus"), "b"));
            t.Triggers.Add(focus);

            if (!string.IsNullOrEmpty(placeholder))
            {
                var empty = new Trigger { Property = TextBox.TextProperty, Value = "" };
                empty.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "hint"));
                t.Triggers.Add(empty);
            }
            return t;
        }

        /// <summary>A search box: a field with a magnifier, raising <paramref name="changed"/> as the user types.</summary>
        public static FrameworkElement Search(Action<string> changed, string placeholder = "Search", double width = double.NaN)
        {
            placeholder = Tr.T(placeholder);
            var tb = Field(string.Empty, placeholder);
            tb.Tag = "search";
            tb.Padding = new Thickness(26, 2, 6, 2);
            tb.TextChanged += (s, e) => changed(tb.Text);
            var g = Glyph(Glyphs.Find, 13, "Faint");
            g.HorizontalAlignment = HorizontalAlignment.Left;
            g.Margin = new Thickness(8, 0, 0, 0);
            g.IsHitTestVisible = false;
            var grid = new Grid { Width = width };
            grid.Children.Add(tb);
            grid.Children.Add(g);
            return grid;
        }

        /// <summary>
        /// The tick box drawn from the palette, so it follows the theme (the system box stays
        /// white on a dark pane). A filled accent square with a tick when checked.
        /// </summary>
        public static ControlTemplate CheckTemplate()
        {
            if (_checkTemplate != null) return _checkTemplate;
            var t = new ControlTemplate(typeof(CheckBox));
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            row.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            var box = new FrameworkElementFactory(typeof(Border), "box");
            box.SetValue(FrameworkElement.WidthProperty, 16.0);
            box.SetValue(FrameworkElement.HeightProperty, 16.0);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1.2));
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.SetResourceReference(Border.BackgroundProperty, "Field");
            box.SetResourceReference(Border.BorderBrushProperty, "FieldBd");
            var tick = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), "tick");
            tick.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M3.2,8.2 L6.4,11.2 L12.8,4.6"));
            tick.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 2.0);
            tick.SetValue(System.Windows.Shapes.Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            tick.SetValue(System.Windows.Shapes.Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            tick.SetValue(System.Windows.Shapes.Shape.StrokeLineJoinProperty, PenLineJoin.Round);
            tick.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            tick.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Card");
            // A short bar for "some of the rows under this one", as the sheet rows of a tree show.
            var dash = new FrameworkElementFactory(typeof(Border), "dash");
            dash.SetValue(FrameworkElement.WidthProperty, 8.0);
            dash.SetValue(FrameworkElement.HeightProperty, 2.0);
            dash.SetValue(Border.CornerRadiusProperty, new CornerRadius(1));
            dash.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            dash.SetResourceReference(Border.BackgroundProperty, "Card");
            var marks = new FrameworkElementFactory(typeof(Grid));
            marks.AppendChild(tick);
            marks.AppendChild(dash);
            box.AppendChild(marks);
            row.AppendChild(box);
            var content = new FrameworkElementFactory(typeof(ContentPresenter), "content");
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(7, 0, 0, 0));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            row.AppendChild(content);
            t.VisualTree = row;

            var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "tick"));
            on.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Accent"), "box"));
            on.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Accent"), "box"));
            t.Triggers.Add(on);
            var some = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = null };
            some.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "dash"));
            some.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Accent"), "box"));
            some.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Accent"), "box"));
            t.Triggers.Add(some);
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Accent"), "box"));
            t.Triggers.Add(hover);
            var empty = new Trigger { Property = ContentControl.HasContentProperty, Value = false };
            empty.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0), "content"));
            t.Triggers.Add(empty);
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            t.Triggers.Add(off);
            _checkTemplate = t;
            return t;
        }

        private static ControlTemplate? _checkTemplate;

        public static CheckBox Check(string caption, bool value = false, Action<bool>? changed = null, string? tip = null)
        {
            caption = Tr.T(caption);
            if (tip != null) tip = Tr.T(tip);
            var c = new CheckBox
            {
                Content = caption,
                IsChecked = value,
                FontSize = Small,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 3, 14, 3),
                ToolTip = tip,
            };
            c.SetResourceReference(Control.ForegroundProperty, "Text");
            if (changed != null)
            {
                c.Checked += (s, e) => changed(true);
                c.Unchecked += (s, e) => changed(false);
            }
            return c;
        }

        public static ComboBox Combo(IEnumerable<string> items, string? selected = null, Action<string>? changed = null, double width = double.NaN)
        {
            var c = new ComboBox { Width = width, IsEditable = false };
            // A combo with its own width sits at the left of its column, like a field label would.
            if (!double.IsNaN(width)) c.HorizontalAlignment = HorizontalAlignment.Left;
            Dress(c);
            // ItemsSource, not Items.Add: a tool that later swaps the list (Rename's category
            // filter, Renumber's parameters) sets ItemsSource, which WPF refuses over filled Items.
            var list = new List<string>(items);
            c.ItemsSource = list;
            if (selected != null) c.SelectedItem = selected;
            if (c.SelectedIndex < 0 && list.Count > 0) c.SelectedIndex = 0;
            if (changed != null) c.SelectionChanged += (s, e) => { if (c.SelectedItem is string v) changed(v); };
            return c;
        }

        /// <summary>Fields and combos share one height, so a row of them lines up.</summary>
        public const double ControlHeight = 26;

        /// <summary>Give any combo box (including editable ones built by a tool) the field look.</summary>
        public static ComboBox Dress(ComboBox c)
        {
            c.FontSize = Small;
            c.Height = ControlHeight;
            c.VerticalContentAlignment = VerticalAlignment.Center;
            c.Padding = new Thickness(6, 2, 6, 2);
            c.SetResourceReference(Control.BackgroundProperty, "Field");
            c.SetResourceReference(Control.BorderBrushProperty, "FieldBd");
            c.SetResourceReference(Control.ForegroundProperty, "Text");
            // The system template draws a grey gradient button. A pick-list combo gets the same
            // white, rounded, hairline look as a text field; editable ones already look like one.
            if (!c.IsEditable) c.Template = PickTemplate();
            return c;
        }

        private static ControlTemplate? _pick;

        internal static ControlTemplate PickTemplate()
        {
            if (_pick != null) return _pick;
            var t = new ControlTemplate(typeof(ComboBox));

            var root = new FrameworkElementFactory(typeof(Grid));

            // The whole face is one toggle, so a click anywhere opens the list.
            var toggle = new FrameworkElementFactory(typeof(ToggleButton), "toggle");
            toggle.SetValue(UIElement.FocusableProperty, false);
            toggle.SetValue(ButtonBase.ClickModeProperty, ClickMode.Press);
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding("IsDropDownOpen") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent, Mode = System.Windows.Data.BindingMode.TwoWay });
            var face = new ControlTemplate(typeof(ToggleButton));
            var faceBorder = new FrameworkElementFactory(typeof(Border), "face");
            faceBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            faceBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            faceBorder.SetResourceReference(Border.BackgroundProperty, "Field");
            faceBorder.SetResourceReference(Border.BorderBrushProperty, "FieldBd");
            var chevron = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            chevron.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse(Glyphs.Down));
            chevron.SetValue(System.Windows.Shapes.Shape.StretchProperty, Stretch.Uniform);
            chevron.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.6);
            chevron.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Muted");
            chevron.SetValue(FrameworkElement.WidthProperty, 9.0);
            chevron.SetValue(FrameworkElement.HeightProperty, 5.0);
            chevron.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            chevron.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chevron.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            faceBorder.AppendChild(chevron);
            face.VisualTree = faceBorder;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Focus"), "face"));
            face.Triggers.Add(hover);
            toggle.SetValue(Control.TemplateProperty, face);
            root.AppendChild(toggle);

            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(UIElement.IsHitTestVisibleProperty, false);
            content.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemProperty));
            content.SetValue(ContentPresenter.ContentTemplateProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemTemplateProperty));
            content.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 26, 0));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            root.AppendChild(content);

            var popup = new FrameworkElementFactory(typeof(Popup), "PART_Popup");
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.FocusableProperty, false);
            popup.SetValue(Popup.PopupAnimationProperty, PopupAnimation.None);
            popup.SetBinding(Popup.IsOpenProperty, new System.Windows.Data.Binding("IsDropDownOpen") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var drop = new FrameworkElementFactory(typeof(Border));
            drop.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            drop.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            drop.SetValue(Border.MarginProperty, new Thickness(0, 2, 0, 0));
            drop.SetValue(Border.PaddingProperty, new Thickness(2));
            drop.SetResourceReference(Border.BackgroundProperty, "Card");
            drop.SetResourceReference(Border.BorderBrushProperty, "Bd");
            drop.SetBinding(FrameworkElement.MinWidthProperty, new System.Windows.Data.Binding("ActualWidth") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            drop.SetBinding(FrameworkElement.MaxHeightProperty, new System.Windows.Data.Binding("MaxDropDownHeight") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            scroll.AppendChild(items);
            drop.AppendChild(scroll);
            popup.AppendChild(drop);
            root.AppendChild(popup);

            t.VisualTree = root;
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            t.Triggers.Add(disabled);
            _pick = t;
            return t;
        }

        /// <summary>A row of mutually exclusive choices drawn as one segmented control.</summary>
        /// <summary>A field label: small, muted and translated.</summary>
        public static TextBlock Label(string text) => Text(Tr.T(text), Small, "Muted");

        public static FrameworkElement Segments(IReadOnlyList<string> options, int selected, Action<int> changed, bool vertical = false)
        {
            // Horizontal choices wrap onto a second line in a narrow panel instead of being cut.
            Panel row = vertical ? new StackPanel { Orientation = Orientation.Vertical } : (Panel)new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var group = "seg" + Guid.NewGuid().ToString("N");
            for (int i = 0; i < options.Count; i++)
            {
                int at = i;
                var rb = new RadioButton
                {
                    Content = Tr.T(options[i]),
                    GroupName = group,
                    IsChecked = i == selected,
                    FontSize = Small,
                    Margin = vertical ? new Thickness(0, 2, 0, 4) : new Thickness(0, 1, 14, 1),
                    VerticalContentAlignment = VerticalAlignment.Center,
                };
                System.Windows.Automation.AutomationProperties.SetName(rb, options[i]);
                rb.SetResourceReference(Control.ForegroundProperty, "Text");
                rb.Checked += (s, e) => changed(at);
                row.Children.Add(rb);
            }
            return row;
        }

        // ── Surfaces ─────────────────────────────────────────────────────────

        public static Border Card(UIElement child, Thickness? padding = null)
        {
            var b = new Border
            {
                Child = child,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = padding ?? new Thickness(12),
            };
            b.SetResourceReference(Border.BackgroundProperty, "Card");
            b.SetResourceReference(Border.BorderBrushProperty, "Bd");
            return b;
        }

        public static Border Chip(string text, Tone tone)
        {
            string bg = tone switch { Tone.Good => "OkBg", Tone.Warn => "AmberBg", Tone.Bad => "RedBg", Tone.Info => "BlueBg", _ => "Nav" };
            string bd = tone switch { Tone.Good => "OkBd", Tone.Warn => "AmberBd", Tone.Bad => "RedBd", Tone.Info => "BlueBd", _ => "Bd" };
            string tx = tone switch { Tone.Good => "Ok", Tone.Warn => "AmberTx", Tone.Bad => "RedTx", Tone.Info => "BlueTx", _ => "Muted" };
            var b = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 1, 7, 1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = Text(text, 10.5, tx, FontWeights.SemiBold),
            };
            b.SetResourceReference(Border.BackgroundProperty, bg);
            b.SetResourceReference(Border.BorderBrushProperty, bd);
            return b;
        }

        /// <summary>
        /// A banner line for results and problems. It carries a close button by default, so a
        /// note that has been read can be put away; pass dismissable false only where the banner is
        /// the whole content of a view.
        /// </summary>
        public static Border Banner(string text, Tone tone, bool dismissable = true)
        {
            text = Tr.T(text);
            string bg = tone switch { Tone.Good => "OkBg", Tone.Warn => "AmberBg", Tone.Bad => "RedBg", _ => "BlueBg" };
            string bd = tone switch { Tone.Good => "OkBd", Tone.Warn => "AmberBd", Tone.Bad => "RedBd", _ => "BlueBd" };
            string tx = tone switch { Tone.Good => "Ok", Tone.Warn => "AmberTx", Tone.Bad => "RedTx", _ => "BlueTx" };
            var b = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(10, 6, dismissable ? 4 : 10, 6) };
            var body = Text(text, Small, tx, wrap: true);
            if (dismissable)
            {
                var row = new System.Windows.Controls.Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                body.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(body);
                var close = new Button
                {
                    Content = Glyph(Glyphs.Close, 10, tx),
                    Width = 20, Height = 20, Padding = new Thickness(0), Margin = new Thickness(6, -2, 0, -2),
                    VerticalAlignment = VerticalAlignment.Top,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Focusable = false,
                    ToolTip = Tr.T("Dismiss"),
                };
                close.Template = DismissTemplate();
                close.Click += (_, __) => b.Visibility = Visibility.Collapsed;
                System.Windows.Controls.Grid.SetColumn(close, 1);
                row.Children.Add(close);
                b.Child = row;
            }
            else b.Child = body;
            b.SetResourceReference(Border.BackgroundProperty, bg);
            b.SetResourceReference(Border.BorderBrushProperty, bd);
            return b;
        }

        private static ControlTemplate? _dismissTemplate;

        /// <summary>A bare round hit area for the banner close button: faint on hover, no chrome.</summary>
        private static ControlTemplate DismissTemplate()
        {
            if (_dismissTemplate != null) return _dismissTemplate;
            var t = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border)) { Name = "bd" };
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            t.VisualTree = bd;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)), "bd"));
            t.Triggers.Add(hover);
            t.Seal();
            return _dismissTemplate = t;
        }

        internal static readonly object EyebrowTag = new object();

        /// <summary>
        /// Even spacing between sections of an options column: a section title gets room above
        /// it unless it opens the column or follows a divider, which already gives that room.
        /// </summary>
        public static void SpaceSections(Panel panel)
        {
            for (int i = 0; i < panel.Children.Count; i++)
            {
                if (!(panel.Children[i] is FrameworkElement fe) || !ReferenceEquals(fe.Tag, EyebrowTag)) continue;
                bool afterDivider = i > 0 && panel.Children[i - 1] is Border b && ReferenceEquals(b.Tag, DividerTag);
                double top = i == 0 || afterDivider ? 0 : 12;
                fe.Margin = new Thickness(fe.Margin.Left, top, fe.Margin.Right, fe.Margin.Bottom);
            }
        }

        internal static readonly object DividerTag = new object();

        public static Border Divider(bool vertical = false)
        {
            var b = vertical ? new Border { Width = 1, Margin = new Thickness(8, 0, 8, 0) } : new Border { Height = 1, Margin = new Thickness(0, 8, 0, 8) };
            b.SetResourceReference(Border.BackgroundProperty, "Bd");
            b.Tag = DividerTag;
            return b;
        }

        public static FrameworkElement Labelled(string label, UIElement control, double labelWidth = 96)
        {
            label = Tr.T(label);
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 8), LastChildFill = true };
            var l = Text(label, Small, "Muted");
            l.Width = labelWidth;
            // Screen readers announce the field by its label; the Studio finds fields the same way.
            System.Windows.Automation.AutomationProperties.SetName(control, label);
            DockPanel.SetDock(l, Dock.Left);
            dp.Children.Add(l);
            dp.Children.Add(control);
            return dp;
        }

        // ── Tables ───────────────────────────────────────────────────────────

        public static DataGrid Grid(bool readOnly = true)
        {
            var g = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                CanUserResizeRows = false,
                IsReadOnly = readOnly,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                SelectionMode = DataGridSelectionMode.Extended,
                SelectionUnit = DataGridSelectionUnit.FullRow,
                // No column is squeezed to a sliver; a grid that is too narrow scrolls sideways instead.
                MinColumnWidth = 44,
                BorderThickness = new Thickness(1),
                RowHeight = RowHeight,
                FontSize = Small,
                EnableRowVirtualization = true,
                EnableColumnVirtualization = true,
            };
            VirtualizingPanel.SetIsVirtualizing(g, true);
            VirtualizingPanel.SetVirtualizationMode(g, VirtualizationMode.Recycling);
            g.SetResourceReference(Control.BackgroundProperty, "Card");
            g.SetResourceReference(DataGrid.RowBackgroundProperty, "Card");
            g.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty, "Card2");
            g.SetResourceReference(Control.BorderBrushProperty, "Bd");
            g.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "Bd");
            g.SetResourceReference(Control.ForegroundProperty, "Text");

            var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
            header.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("Nav")));
            header.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Muted")));
            header.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            header.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 3, 6, 3)));
            header.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("Bd")));
            header.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 1, 1)));
            // Headers trim with an ellipsis in a narrow column and show the whole caption on hover.
            var headerText = new FrameworkElementFactory(typeof(TextBlock));
            headerText.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding());
            headerText.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            // Only text headers get the trimming template; a header that is a control (a button
            // that opens a token builder, say) is shown as itself, not as its type name.
            header.Setters.Add(new Setter(System.Windows.Controls.Primitives.DataGridColumnHeader.ContentTemplateSelectorProperty, new TextHeaderSelector(new DataTemplate { VisualTree = headerText })));
            var tipTrigger = new DataTrigger { Binding = new System.Windows.Data.Binding("Content") { RelativeSource = System.Windows.Data.RelativeSource.Self, Converter = new IsTextConverter() }, Value = true };
            tipTrigger.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Content") { RelativeSource = System.Windows.Data.RelativeSource.Self }));
            header.Triggers.Add(tipTrigger);
            g.ColumnHeaderStyle = header;

            var cell = new Style(typeof(DataGridCell));
            cell.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 0, 6, 0)));
            cell.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            cell.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));
            var selected = new Trigger { Property = DataGridCell.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("Select")));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("Text")));
            cell.Triggers.Add(selected);
            g.CellStyle = cell;
            return g;
        }

        public static DataGridTextColumn Column(string header, string binding, double width = double.NaN, bool star = false)
        {
            header = Tr.T(header);
            var c = new DataGridTextColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(binding),
                Width = star ? new DataGridLength(1, DataGridLengthUnitType.Star) : double.IsNaN(width) ? DataGridLength.Auto : new DataGridLength(width),
            };
            var tb = new Style(typeof(TextBlock));
            tb.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            tb.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
            tb.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(6, 0, 8, 0)));
            if (star)
            {
                // A name column never collapses to a few pixels next to fixed columns, and a trimmed
                // name shows whole on hover.
                c.MinWidth = 100;
                tb.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding("Text") { RelativeSource = System.Windows.Data.RelativeSource.Self }));
                var empty = new Trigger { Property = TextBlock.TextProperty, Value = "" };
                empty.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, null));
                tb.Triggers.Add(empty);
            }
            c.ElementStyle = tb;
            return c;
        }

        /// <summary>The read-only face of a combo cell, centred like the text cells beside it.</summary>
        public static Style CenteredCombo()
        {
            var st = new Style(typeof(ComboBox));
            st.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            st.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            st.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4, 0, 4, 0)));
            return st;
        }

        public static DataGridCheckBoxColumn CheckColumn(string binding, string header = "")
        {
            // Centred in the row, in both the shown and the editing state, so the box never rides
            // up to the top of a tall row.
            var centred = new Style(typeof(CheckBox));
            centred.Setters.Add(new Setter(Control.TemplateProperty, CheckTemplate()));
            centred.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center));
            centred.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center));
            centred.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0)));
            return new DataGridCheckBoxColumn
            {
                Header = header,
                Binding = new System.Windows.Data.Binding(binding) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = new DataGridLength(36),
                IsReadOnly = false,
                ElementStyle = centred,
                EditingElementStyle = centred,
            };
        }
    }

    /// <summary>Picks the trimming text template for string headers only.</summary>
    internal sealed class TextHeaderSelector : DataTemplateSelector
    {
        private readonly DataTemplate _text;
        public TextHeaderSelector(DataTemplate text) { _text = text; }
        public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item is string ? _text : null;
    }

    internal sealed class IsTextConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, System.Type t, object p, System.Globalization.CultureInfo c) => value is string;
        public object ConvertBack(object value, System.Type t, object p, System.Globalization.CultureInfo c) => System.Windows.Data.Binding.DoNothing;
    }
}
