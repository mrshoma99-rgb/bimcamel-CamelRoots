using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace CamelRoots.Studio
{
    /// <summary>
    /// Review aid: walks a rendered window and lists text that does not fit, controls cut by
    /// their container, and controls drawn over each other. Rects are in the root's coordinates.
    /// </summary>
    internal static class LayoutCheck
    {
        internal sealed class Issue
        {
            public string Kind { get; set; } = "";
            public string Element { get; set; } = "";
            public string Text { get; set; } = "";
            public string Detail { get; set; } = "";
            public double X { get; set; }
            public double Y { get; set; }
            public double W { get; set; }
            public double H { get; set; }
            public double X2 { get; set; }
            public double Y2 { get; set; }
            public double W2 { get; set; }
            public double H2 { get; set; }
        }

        private sealed class Item
        {
            public FrameworkElement El = null!;
            public Rect Visible;
            public List<DependencyObject> Chain = null!;
        }

        public static List<Issue> Run(FrameworkElement root)
        {
            var issues = new List<Issue>();
            var items = new List<Item>();
            var rootRect = new Rect(0, 0, root.ActualWidth, root.ActualHeight);
            Walk(root, root, rootRect, rootRect, new List<DependencyObject>(), false, issues, items);
            Overlaps(items, issues);
            return issues;
        }

        private static bool IsLeaf(FrameworkElement e) =>
            e is ButtonBase || e is ComboBox || e is TextBox || e is PasswordBox || e is Slider || e is Image
            || e is ProgressBar || (e is TextBlock && !(e.TemplatedParent is TextBox));

        private static void Walk(DependencyObject node, FrameworkElement root, Rect all, Rect hard,
                                 List<DependencyObject> chain, bool insideLeaf, List<Issue> issues, List<Item> items)
        {
            if (node is UIElement u && !u.IsVisible) return;
            if (node is FrameworkElement fe && fe != root)
            {
                if (fe.ActualWidth <= 0 || fe.ActualHeight <= 0) return;
                Rect bounds;
                try { bounds = fe.TransformToAncestor(root).TransformBounds(new Rect(fe.RenderSize)); }
                catch (InvalidOperationException) { return; }

                var vis = Rect.Intersect(bounds, all);
                if (vis.IsEmpty || vis.Width < 0.5 || vis.Height < 0.5) return;
                var cut = Rect.Intersect(bounds, hard);

                bool leaf = IsLeaf(fe);
                if (leaf && !cut.IsEmpty && (cut.Width < bounds.Width - 1.5 || cut.Height < bounds.Height - 1.5))
                    issues.Add(new Issue
                    {
                        Kind = "cut-by-container",
                        Element = Describe(fe),
                        Text = TextOf(fe),
                        Detail = "shown " + Size(cut) + " of " + Size(bounds),
                        X = bounds.X, Y = bounds.Y, W = bounds.Width, H = bounds.Height,
                    });

                if (fe is TextBlock tb) CheckText(tb, bounds, issues);

                if (leaf && !insideLeaf) items.Add(new Item { El = fe, Visible = vis, Chain = new List<DependencyObject>(chain) { fe } });
                insideLeaf |= leaf;

                // What this element clips, its children inherit.
                var layoutClip = LayoutInformation.GetLayoutClip(fe);
                if (layoutClip != null && !layoutClip.Bounds.IsEmpty)
                {
                    var lc = fe.TransformToAncestor(root).TransformBounds(layoutClip.Bounds);
                    all = Rect.Intersect(all, lc);
                    hard = Rect.Intersect(hard, lc);
                }
                if (fe is ScrollContentPresenter) all = Rect.Intersect(all, bounds);
                else if (fe.ClipToBounds) { all = Rect.Intersect(all, bounds); hard = Rect.Intersect(hard, bounds); }
                if (all.IsEmpty) return;
                chain = new List<DependencyObject>(chain) { fe };
            }
            int n = VisualTreeHelper.GetChildrenCount(node);
            for (int i = 0; i < n; i++)
                Walk(VisualTreeHelper.GetChild(node, i), root, all, hard, chain, insideLeaf, issues, items);
        }

        private static void CheckText(TextBlock tb, Rect bounds, List<Issue> issues)
        {
            var text = tb.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            double pad = tb.Padding.Left + tb.Padding.Right, vpad = tb.Padding.Top + tb.Padding.Bottom;
            double dip = 1;
            try { dip = VisualTreeHelper.GetDpi(tb).PixelsPerDip; } catch (Exception) { }
            var ft = new FormattedText(text, CultureInfo.CurrentUICulture, tb.FlowDirection,
                new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch), tb.FontSize,
                Brushes.Black, null, TextOptions.GetTextFormattingMode(tb), dip);
            if (tb.TextWrapping == TextWrapping.NoWrap)
            {
                double need = ft.Width + pad;
                if (need > tb.ActualWidth + 1)
                    issues.Add(new Issue
                    {
                        Kind = tb.TextTrimming != TextTrimming.None ? "text-truncated" : "text-clipped",
                        Element = Describe(tb), Text = text,
                        Detail = "needs " + need.ToString("0") + " px wide, has " + tb.ActualWidth.ToString("0"),
                        X = bounds.X, Y = bounds.Y, W = bounds.Width, H = bounds.Height,
                    });
            }
            else
            {
                ft.MaxTextWidth = Math.Max(1, tb.ActualWidth - pad);
                if (ft.Height + vpad > tb.ActualHeight + 1.5)
                    issues.Add(new Issue
                    {
                        Kind = "text-clipped",
                        Element = Describe(tb), Text = text,
                        Detail = "wrapped text needs " + (ft.Height + vpad).ToString("0") + " px tall, has " + tb.ActualHeight.ToString("0"),
                        X = bounds.X, Y = bounds.Y, W = bounds.Width, H = bounds.Height,
                    });
            }
            // A single line taller than its box (rows squeezed to a fixed height).
            if (tb.TextWrapping == TextWrapping.NoWrap && ft.Height + vpad > tb.ActualHeight + 2)
                issues.Add(new Issue
                {
                    Kind = "text-clipped",
                    Element = Describe(tb), Text = text,
                    Detail = "line needs " + (ft.Height + vpad).ToString("0") + " px tall, has " + tb.ActualHeight.ToString("0"),
                    X = bounds.X, Y = bounds.Y, W = bounds.Width, H = bounds.Height,
                });
        }

        private static void Overlaps(List<Item> items, List<Issue> issues)
        {
            for (int i = 0; i < items.Count; i++)
                for (int j = i + 1; j < items.Count; j++)
                {
                    var a = items[i]; var b = items[j];
                    var x = Rect.Intersect(a.Visible, b.Visible);
                    if (x.IsEmpty || x.Width < 2 || x.Height < 2) continue;
                    if (a.Chain.Contains(b.El) || b.Chain.Contains(a.El)) continue;
                    // A hint drawn over an empty text box, or a glyph laid over its own button, is meant.
                    if (IsHint(a.El, b.El) || IsHint(b.El, a.El)) continue;
                    issues.Add(new Issue
                    {
                        Kind = "overlap",
                        Element = Describe(a.El) + " / " + Describe(b.El),
                        Text = (TextOf(a.El) + " / " + TextOf(b.El)).Trim(' ', '/'),
                        Detail = "overlap " + Size(x),
                        X = a.Visible.X, Y = a.Visible.Y, W = a.Visible.Width, H = a.Visible.Height,
                        X2 = b.Visible.X, Y2 = b.Visible.Y, W2 = b.Visible.Width, H2 = b.Visible.Height,
                    });
                }
        }

        private static bool IsHint(FrameworkElement over, FrameworkElement under) =>
            !over.IsHitTestVisible && (under is TextBox || under is ComboBox || under is ButtonBase);

        private static string Size(Rect r) => r.Width.ToString("0") + "x" + r.Height.ToString("0");

        private static string Describe(FrameworkElement e)
        {
            var name = e.GetType().Name;
            if (!string.IsNullOrEmpty(e.Name)) name += "#" + e.Name;
            // Where it sits: the nearest named or typed container with a header-ish text.
            DependencyObject? p = VisualTreeHelper.GetParent(e);
            for (int depth = 0; p != null && depth < 40; depth++, p = VisualTreeHelper.GetParent(p))
                if (p is DataGridCell || p is DataGridColumnHeader || p is ListBoxItem || p is TabItem || p is GroupBox)
                    return name + " in " + p.GetType().Name;
            return name;
        }

        private static string TextOf(FrameworkElement e)
        {
            switch (e)
            {
                case TextBlock t: return Short(t.Text);
                case TextBox t: return Short(t.Text);
                case ContentControl c when c.Content is string s: return Short(s);
                case ContentControl c when c.Content is TextBlock t: return Short(t.Text);
                case ComboBox c: return Short(c.Text ?? "");
                default:
                    var tb = FindText(e);
                    return tb == null ? "" : Short(tb.Text);
            }
        }

        private static TextBlock? FindText(DependencyObject d)
        {
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is TextBlock t && !string.IsNullOrWhiteSpace(t.Text)) return t;
                var deeper = FindText(c);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private static string Short(string s) => s.Length > 60 ? s.Substring(0, 57) + "..." : s;
    }
}
