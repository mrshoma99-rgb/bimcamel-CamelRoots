using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using CamelRoots.Core.Frame;

namespace CamelRoots.UI
{
    /// <summary>
    /// A ticked tree drawn as a flat, virtualised list: only the rows on screen exist, so a model with
    /// tens of thousands of elements stays quick. Group rows show "(ticked/total)".
    /// </summary>
    internal sealed class CheckTreeView : ListBox
    {
        private List<CheckNode> _roots = new List<CheckNode>();
        private CheckTreeFilter _filter = new CheckTreeFilter();
        private readonly ObservableCollection<Row> _rows = new ObservableCollection<Row>();

        /// <summary>After any tick: the owner updates its counts and buttons.</summary>
        public event Action? Changed;

        public CheckTreeView()
        {
            ItemsSource = _rows;
            ItemTemplate = Template();
            BorderThickness = new Thickness(0);
            Background = Brushes.Transparent;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VirtualizingPanel.SetIsVirtualizing(this, true);
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
            ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
            KeyDown += (s, e) =>
            {
                if (SelectedItem is not Row r) return;
                if (e.Key == Key.Space) { r.Toggle(); e.Handled = true; }
                else if (e.Key == Key.Right && r.HasChildren && !r.Node.Expanded) { r.Expand(); e.Handled = true; }
                else if (e.Key == Key.Left && r.HasChildren && r.Node.Expanded) { r.Expand(); e.Handled = true; }
            };
            ContextMenu = new ContextMenu();
            ContextMenu.Items.Add(Item("Expand all", () => SetExpanded(true)));
            ContextMenu.Items.Add(Item("Collapse all", () => SetExpanded(false)));
            ContextMenu.Items.Add(Item("Tick all shown", () => TickShown(true)));
            ContextMenu.Items.Add(Item("Clear all shown", () => TickShown(false)));
        }

        public IReadOnlyList<CheckNode> Roots => _roots;
        public CheckTreeFilter Filter => _filter;

        public void Show(List<CheckNode> roots, CheckTreeFilter filter)
        {
            _roots = roots;
            _filter = filter;
            Refresh();
        }

        public void UseFilter(CheckTreeFilter filter) { _filter = filter; Refresh(); }

        public List<long> Ticked() => CheckTree.Ticked(_roots, _filter);

        public void Refresh()
        {
            var flat = CheckTree.Flatten(_roots, _filter);
            // Reuse row objects where the line is the same node, so a tick does not reset the scroll position.
            for (int i = 0; i < flat.Count; i++)
            {
                if (i < _rows.Count && ReferenceEquals(_rows[i].Node, flat[i].Node)) { _rows[i].Update(flat[i]); continue; }
                var row = new Row(this, flat[i]);
                if (i < _rows.Count) _rows[i] = row; else _rows.Add(row);
            }
            while (_rows.Count > flat.Count) _rows.RemoveAt(_rows.Count - 1);
        }

        private void Ticked(Row r)
        {
            Refresh();
            Changed?.Invoke();
        }

        private void SetExpanded(bool open)
        {
            void Walk(CheckNode n) { if (!n.IsLeaf) { n.Expanded = open; foreach (var c in n.Children) Walk(c); } }
            foreach (var r in _roots) Walk(r);
            Refresh();
        }

        private void TickShown(bool value)
        {
            foreach (var r in _roots) r.SetChecked(value, _filter.Shows);
            Refresh();
            Changed?.Invoke();
        }

        private static MenuItem Item(string caption, Action run)
        {
            var m = new MenuItem { Header = Tr.T(caption) };
            m.Click += (s, e) => run();
            return m;
        }

        private static DataTemplate Template()
        {
            const string xaml =
                "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>" +
                "<DockPanel Margin='{Binding Indent}' Background='Transparent' Height='24'>" +
                "<Border DockPanel.Dock='Left' Width='18' Background='Transparent' Cursor='Hand' Tag='expander'>" +
                "<Path Data='{Binding Arrow}' Width='10' Height='10' Stretch='Uniform' Stroke='{DynamicResource Muted}' StrokeThickness='1.6' " +
                "VerticalAlignment='Center' HorizontalAlignment='Center'/></Border>" +
                "<CheckBox DockPanel.Dock='Left' IsThreeState='False' IsChecked='{Binding IsChecked, Mode=OneWay}' IsEnabled='{Binding Enabled}' " +
                "VerticalAlignment='Center' Margin='0,0,6,0' Tag='tick'/>" +
                "<TextBlock DockPanel.Dock='Right' Text='{Binding CountText}' Foreground='{DynamicResource Muted}' VerticalAlignment='Center' Margin='8,0,6,0'/>" +
                "<StackPanel Orientation='Horizontal' VerticalAlignment='Center'>" +
                "<TextBlock Text='{Binding Label}' Foreground='{DynamicResource Text}' FontWeight='{Binding Weight}' TextTrimming='CharacterEllipsis'/>" +
                "<TextBlock Text='{Binding Detail}' Foreground='{DynamicResource Muted}' Margin='8,0,0,0' TextTrimming='CharacterEllipsis'/>" +
                "</StackPanel></DockPanel></DataTemplate>";
            return (DataTemplate)XamlReader.Parse(xaml);
        }

        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            // Clicks on the arrow open the group; clicks on the box tick it. Both are handled here so the
            // list's own selection never swallows them.
            for (var d = e.OriginalSource as DependencyObject; d != null && d != this; d = VisualTreeHelper.GetParent(d))
            {
                if (d is FrameworkElement fe && fe.DataContext is Row row)
                {
                    if (Equals(fe.Tag, "expander")) { if (row.HasChildren) row.Expand(); e.Handled = true; return; }
                    if (fe is CheckBox) { row.Toggle(); e.Handled = true; return; }
                }
            }
            base.OnPreviewMouseLeftButtonDown(e);
        }

        protected override void OnMouseDoubleClick(MouseButtonEventArgs e)
        {
            if (SelectedItem is Row r) { if (r.HasChildren) r.Expand(); else r.Toggle(); }
            base.OnMouseDoubleClick(e);
        }

        internal sealed class Row : Notify
        {
            private static readonly Geometry Closed = Geometry.Parse("M 3,1 L 8,6 L 3,11");
            private static readonly Geometry Open = Geometry.Parse("M 1,3 L 6,8 L 11,3");
            private readonly CheckTreeView _owner;
            private CheckRow _row;

            public Row(CheckTreeView owner, CheckRow row) { _owner = owner; _row = row; }

            public CheckNode Node => _row.Node;
            public bool HasChildren => _row.HasChildren;
            public Thickness Indent => new Thickness(_row.Depth * 18, 0, 0, 0);
            public Geometry? Arrow => !_row.HasChildren ? null : Node.Expanded || _owner._filter.Search.Length > 0 ? Open : Closed;
            public bool? IsChecked => Node.Checked;
            public bool Enabled => !Node.Locked;
            public string Label => Node.Label;
            public string Detail => Node.Detail;
            public FontWeight Weight => _row.Depth == 0 && _row.HasChildren ? FontWeights.SemiBold : FontWeights.Normal;
            public string CountText
            {
                get
                {
                    if (!_row.HasChildren) return "";
                    int t = 0, n = 0;
                    foreach (var l in Node.Leaves()) if (_owner._filter.Shows(l)) { n++; if (l.Checked == true) t++; }
                    return "(" + t + "/" + n + ")";
                }
            }

            public void Update(CheckRow row)
            {
                _row = row;
                foreach (var p in new[] { nameof(Indent), nameof(Arrow), nameof(IsChecked), nameof(Enabled), nameof(Label), nameof(Detail), nameof(CountText), nameof(Weight) }) Raise(p);
            }

            public void Toggle()
            {
                if (Node.Locked) return;
                bool value = Node.Checked != true;
                if (HasChildren) Node.SetChecked(value, _owner._filter.Shows); else Node.SetChecked(value);
                _owner.Ticked(this);
            }

            public void Expand()
            {
                Node.Expanded = !Node.Expanded;
                _owner.Refresh();
            }
        }
    }
}
