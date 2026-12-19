using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Filtering;

using Condition = CamelRoots.Core.Filtering.Condition;

namespace CamelRoots.UI
{
    /// <summary>
    /// The shared rule editor: "Match all / any" and one row per condition (parameter, operator,
    /// value). Smart Filter uses it to find elements and Bulk Edit to limit which ones change, so
    /// both read the same way and a rule set saved in one loads in the other.
    /// </summary>
    internal sealed class RuleEditor
    {
        private static readonly Op[] Ops = (Op[])Enum.GetValues(typeof(Op));

        private readonly StackPanel _rows = new StackPanel();
        private readonly List<string> _parameters = new List<string>();
        private readonly List<RadioButton> _match = new List<RadioButton>();

        private readonly bool _compact;

        /// <param name="compact">Stack each condition on two lines, for a narrow options panel.</param>
        public RuleEditor(string addLabel = "Add condition", bool compact = false)
        {
            _compact = compact;
            var match = Ui.Segments(new[] { "All conditions", "Any condition" }, 0, i => { Rules.MatchAll = i == 0; Changed?.Invoke(); });
            _match.AddRange(((Panel)match).Children.OfType<RadioButton>());
            MatchRow = Widgets.Row(Ui.Text("Match", Ui.Small, "Muted"), match);

            var add = Ui.Button(addLabel, () => Add(new Condition("", Op.Equals, "")), Weight.Quiet, Glyphs.Add);
            add.HorizontalAlignment = HorizontalAlignment.Left;
            AddButton = add;
            Rows = _rows;
        }

        public RuleGroup Rules { get; } = new RuleGroup();

        /// <summary>Raised when a condition is added, removed or edited, or the match mode changes.</summary>
        public event Action? Changed;

        /// <summary>Raised when Enter is pressed in a value field.</summary>
        public event Action? Submitted;

        public FrameworkElement MatchRow { get; }
        public FrameworkElement Rows { get; }
        public Button AddButton { get; }

        public bool IsEmpty => Rules.Conditions.All(c => string.IsNullOrEmpty(c.Parameter));

        /// <summary>The parameter names the pickers offer. Picks that are still offered are kept.</summary>
        public void SetParameters(IEnumerable<string> names)
        {
            _parameters.Clear();
            foreach (var n in names) if (!_parameters.Contains(n)) _parameters.Add(n);
            foreach (var row in _rows.Children.OfType<FrameworkElement>())
                if (row.Tag is ComboBox combo)
                {
                    var text = combo.SelectedItem as string ?? combo.Text;
                    combo.ItemsSource = null;
                    combo.ItemsSource = _parameters;
                    combo.SelectedItem = _parameters.Contains(text) ? text : null;
                }
        }

        public IReadOnlyList<string> Parameters => _parameters;

        /// <summary>Replace every condition with those of <paramref name="group"/>.</summary>
        public void Load(RuleGroup group)
        {
            Rules.Conditions.Clear();
            _rows.Children.Clear();
            Rules.MatchAll = group.MatchAll;
            _match[group.MatchAll ? 0 : 1].IsChecked = true;
            foreach (var c in group.Conditions) AddRow(c);
            Changed?.Invoke();
        }

        public void Add(Condition c)
        {
            AddRow(c);
            Changed?.Invoke();
        }

        private void AddRow(Condition c)
        {
            Rules.Conditions.Add(c);

            var param = Ui.Dress(new ComboBox { IsEditable = false, IsTextSearchEnabled = true, Width = 200, ItemsSource = _parameters, SelectedItem = c.Parameter, Margin = new Thickness(0, 0, 8, 0) });
            param.SelectionChanged += (s, e) => { if (param.SelectedItem is string v) { c.Parameter = v; Changed?.Invoke(); } };

            var op = Ui.Dress(new ComboBox { Width = 150, Margin = new Thickness(0, 0, 8, 0) });
            foreach (var o in Ops) op.Items.Add(Tr.T(Condition.Describe(o)));
            op.SelectedIndex = Array.IndexOf(Ops, c.Op);

            var value = Ui.Field(c.Value, "value");
            value.IsEnabled = c.NeedsValue;
            value.TextChanged += (s, e) => { c.Value = value.Text; Changed?.Invoke(); };
            value.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) Submitted?.Invoke(); };
            op.SelectionChanged += (s, e) =>
            {
                c.Op = Ops[Math.Max(0, op.SelectedIndex)];
                value.IsEnabled = c.NeedsValue;
                Changed?.Invoke();
            };

            FrameworkElement? holder = null;
            var remove = Ui.Button("", () => { Rules.Conditions.Remove(c); _rows.Children.Remove(holder); Changed?.Invoke(); }, Weight.Quiet, Glyphs.Close, "Remove this condition");

            if (_compact)
            {
                // Parameter and remove on the first line, operator and value under them.
                param.Width = double.NaN;
                param.Margin = new Thickness(0, 0, 6, 4);
                op.Width = 130;
                var top = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(remove, Dock.Right);
                top.Children.Add(remove);
                top.Children.Add(param);
                var bottom = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(op, Dock.Left);
                bottom.Children.Add(op);
                bottom.Children.Add(value);
                var card = new StackPanel { Margin = new Thickness(0, 0, 0, 10), Tag = param };
                card.Children.Add(top);
                card.Children.Add(bottom);
                holder = card;
                _rows.Children.Add(card);
                return;
            }

            var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 6), Tag = param };
            holder = row;
            DockPanel.SetDock(param, Dock.Left);
            DockPanel.SetDock(op, Dock.Left);
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(param);
            row.Children.Add(op);
            row.Children.Add(remove);
            row.Children.Add(value);
            _rows.Children.Add(row);
        }

        /// <summary>The folder rule sets are saved to, shared by every tool that uses rules.</summary>
        public static string PresetFolder()
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIMCamel", "CamelRoots", "Filters");
            System.IO.Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
