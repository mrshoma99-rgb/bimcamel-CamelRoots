using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CamelRoots.Core.Text;

namespace CamelRoots.UI
{
    /// <summary>
    /// Builds a name pattern from chips instead of typed {braces}.
    ///
    ///   [Level ×] [ - ] [View type ×]          ← the name: token chips and editable text
    ///   Preview: Level 01 - Floor Plan
    ///   Add  [Level] [View type] [Position] [+ Text]   ← click or drag a token in
    ///
    /// Chips drag to reorder; dragging a chip back onto the token list removes it. The pattern
    /// stays plain text underneath ("{level} - {type}"), so saved setups and the engine are
    /// unchanged. "Edit as text" swaps to a plain field for users who prefer typing.
    /// </summary>
    internal sealed class TokenBuilder : Border
    {
        private const string DragFormat = "CamelRoots.TokenPart";

        private readonly List<PatternPart> _parts = new List<PatternPart>();
        private readonly IReadOnlyList<(string Key, string Label)> _tokens;
        private readonly WrapPanel _lane = new WrapPanel { MinHeight = 28 };
        private readonly WrapPanel _palette = new WrapPanel();
        private readonly TextBlock _preview = Ui.Text("", Ui.Small, "Muted");
        private readonly TextBox _raw;
        private readonly Border _laneBox;
        private readonly Border _caret = new Border { Width = 2, Height = 20, Margin = new Thickness(0, 2, 2, 2), CornerRadius = new CornerRadius(1) };
        private Func<string, string>? _sample;
        private bool _rawMode;
        private readonly int _builtIn;

        /// <summary>Raised with the new pattern whenever the user changes it.</summary>
        public event Action<string>? Changed;

        /// <param name="tokens">Tokens to offer: the key used in braces and the label on the chip.</param>
        public TokenBuilder(string pattern, IEnumerable<(string Key, string Label)> tokens, string name)
        {
            _tokens = tokens.ToList();
            _builtIn = _tokens.Count;
            System.Windows.Automation.AutomationProperties.SetName(this, name);
            _caret.SetResourceReference(Border.BackgroundProperty, "Accent");

            var stack = new StackPanel();

            _laneBox = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(4, 3, 4, 3), Child = _lane, AllowDrop = true };
            _laneBox.SetResourceReference(Border.BackgroundProperty, "Field");
            _laneBox.SetResourceReference(Border.BorderBrushProperty, "FieldBd");
            _laneBox.DragOver += LaneDragOver;
            _laneBox.DragLeave += (s, e) => HideCaret();
            _laneBox.Drop += LaneDrop;
            stack.Children.Add(_laneBox);

            _raw = Ui.Field(pattern);
            _raw.Visibility = Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(_raw, name);
            _raw.TextChanged += (s, e) => { if (_rawMode) { Load(_raw.Text); Raise(); } };
            stack.Children.Add(_raw);

            _preview.Margin = new Thickness(2, 4, 0, 6);
            _preview.TextTrimming = TextTrimming.CharacterEllipsis;
            stack.Children.Add(_preview);

            var paletteBox = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 4, 6, 2), AllowDrop = true,
                Child = new StackPanel { Children =
                {
                    new Border { Margin = new Thickness(0, 0, 0, 4), Child = Ui.Text(Tr.T("Click or drag to add"), Ui.Caption, "Faint", FontWeights.SemiBold) },
                    new ScrollViewer { Content = _palette, MaxHeight = 132, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
                } } };
            paletteBox.SetResourceReference(Border.BackgroundProperty, "Card2");
            paletteBox.SetResourceReference(Border.BorderBrushProperty, "Bd");
            paletteBox.ToolTip = "Click a token to add it, or drag it into the name. Drag a chip here to remove it.";
            paletteBox.Drop += (s, e) =>
            {
                if (e.Data.GetData(DragFormat) is DragItem d && d.FromIndex >= 0) { _parts.RemoveAt(d.FromIndex); Commit(); }
                e.Handled = true;
            };
            stack.Children.Add(paletteBox);
            BuildPalette();

            var toggle = new TextBlock { Margin = new Thickness(2, 4, 0, 0), Cursor = Cursors.Hand, FontSize = Ui.Caption };
            toggle.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            toggle.Text = "Edit as text";
            toggle.MouseLeftButtonUp += (s, e) =>
            {
                _rawMode = !_rawMode;
                toggle.Text = _rawMode ? "Edit with tokens" : "Edit as text";
                _raw.Visibility = _rawMode ? Visibility.Visible : Visibility.Collapsed;
                _laneBox.Visibility = _rawMode ? Visibility.Collapsed : Visibility.Visible;
                if (_rawMode) _raw.Text = Pattern; else Render();
            };
            stack.Children.Add(toggle);

            Child = stack;
            Load(pattern);
            Render();
        }

        public string Pattern => PatternParts.Join(_parts);

        /// <summary>Replace the pattern, e.g. when a saved setup loads.</summary>
        public void SetPattern(string pattern, bool raise = false)
        {
            Load(pattern);
            if (_rawMode) _raw.Text = pattern;
            Render();
            if (raise) Raise();
        }

        /// <summary>A preview from example values for each token, such as "level" → "Level 01".</summary>
        public void SampleFrom(IReadOnlyDictionary<string, string> examples) =>
            Sample = p => NamePattern.Format(p, examples, 1);

        /// <summary>How to show the preview: a function from the pattern to an example name.</summary>
        public Func<string, string>? Sample
        {
            get => _sample;
            set { _sample = value; UpdatePreview(); }
        }

        /// <summary>
        /// Offer more tokens after the built-in ones, such as the parameters of the picked
        /// category. Replaces any earlier extras, so the list follows the current choice.
        /// </summary>
        public void AddTokens(IEnumerable<(string Key, string Label)> more)
        {
            var list = (List<(string Key, string Label)>)_tokens;
            if (list.Count > _builtIn) list.RemoveRange(_builtIn, list.Count - _builtIn);
            foreach (var t in more)
                if (!list.Any(x => string.Equals(x.Key, t.Key, StringComparison.OrdinalIgnoreCase))) list.Add(t);
            BuildPalette();
            Render();
        }

        private void Load(string pattern)
        {
            _parts.Clear();
            _parts.AddRange(PatternParts.Split(pattern ?? ""));
        }

        private void Commit()
        {
            Render();
            Raise();
        }

        private void Raise()
        {
            UpdatePreview();
            Changed?.Invoke(Pattern);
        }

        private void UpdatePreview()
        {
            var p = Pattern;
            _preview.Text = p.Length == 0 ? Tr.T("Add tokens below to build the name.") : Tr.T("Preview:") + "  " + (_sample?.Invoke(p) ?? p);
        }

        private string Label(string key)
        {
            foreach (var t in _tokens) if (string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase)) return t.Label;
            return key;
        }

        // ── The palette ──

        private void BuildPalette()
        {
            _palette.Children.Clear();

            foreach (var (key, label) in _tokens)
            {
                var chip = Chip(label, token: true, removable: false);
                chip.Margin = new Thickness(0, 0, 4, 4);
                chip.ToolTip = "{" + key + "}";
                string k = key;
                chip.MouseLeftButtonUp += (s, e) => { if (!_dragging) Append(PatternPart.Token(k)); };
                StartDragOn(chip, () => new DragItem(PatternPart.Token(k), -1));
                _palette.Children.Add(chip);
            }
            var text = Chip("+ Text", token: false, removable: false);
            text.Margin = new Thickness(0, 0, 4, 4);
            text.ToolTip = "Add your own text, such as a separator";
            text.MouseLeftButtonUp += (s, e) => { if (!_dragging) { _parts.Add(PatternPart.Literal(" ")); Commit(); FocusLast(); } };
            _palette.Children.Add(text);
        }

        private void Append(PatternPart token)
        {
            var sep = PatternParts.SeparatorBefore(_parts);
            if (sep.Length > 0) _parts.Add(PatternPart.Literal(sep));
            _parts.Add(token);
            Commit();
        }

        // ── The name lane ──

        private void Render()
        {
            _lane.Children.Clear();
            if (_parts.Count == 0)
            {
                var hint = Ui.Text(Tr.T("Click a token below, or drag one here"), Ui.Small, "Faint");
                hint.Margin = new Thickness(4, 4, 0, 4);
                _lane.Children.Add(hint);
            }
            for (int i = 0; i < _parts.Count; i++)
            {
                int index = i;
                var p = _parts[i];
                FrameworkElement el;
                if (p.IsToken)
                {
                    var chip = Chip(Label(p.Text), token: true, removable: true, onRemove: () => { _parts.RemoveAt(index); Commit(); });
                    chip.ToolTip = "{" + p.Text + "}  ·  " + Tr.T("drag to move");
                    el = chip;
                }
                else
                {
                    var box = new TextBox
                    {
                        Text = p.Text,
                        MinWidth = 12,
                        BorderThickness = new Thickness(0),
                        Background = Brushes.Transparent,
                        Padding = new Thickness(0),
                        VerticalAlignment = VerticalAlignment.Center,
                        FontSize = Ui.Small,
                        ToolTip = "Text between tokens. Drag the grip to move it.",
                    };
                    box.SetResourceReference(Control.ForegroundProperty, "Text");
                    box.TextChanged += (s, e) => { _parts[index] = PatternPart.Literal(box.Text); Raise(); };
                    box.LostFocus += (s, e) => { if (box.Text.Length == 0) { _parts.RemoveAt(index); Commit(); } };
                    var grip = Ui.Text("⋮", Ui.Small, "Faint");
                    grip.Cursor = Cursors.SizeAll;
                    grip.Margin = new Thickness(0, 0, 3, 0);
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { grip, box } };
                    // Spaces matter in a name, so show them: a soft chip sized to the text.
                    var wrap = new Border
                    {
                        Child = row,
                        Margin = new Thickness(0, 2, 3, 2),
                        Padding = new Thickness(4, 2, 6, 2),
                        CornerRadius = new CornerRadius(4),
                        BorderThickness = new Thickness(1),
                        VerticalAlignment = VerticalAlignment.Center,
                    };
                    // The page colour inside the field: reads as a separate piece in both themes.
                    wrap.SetResourceReference(Border.BackgroundProperty, "Bg");
                    wrap.SetResourceReference(Border.BorderBrushProperty, "BdStrong");
                    StartDragOn(grip, () => new DragItem(p, index), wrap);
                    el = wrap;
                }
                if (p.IsToken) StartDragOn(el, () => new DragItem(_parts[index], index));
                el.Tag = index;
                _lane.Children.Add(el);
            }
            UpdatePreview();
        }

        private void FocusLast()
        {
            if (_lane.Children.Count == 0) return;
            if (_lane.Children[_lane.Children.Count - 1] is Border b && b.Child is StackPanel sp && sp.Children.Count > 1 && sp.Children[1] is TextBox tb)
            {
                tb.Focus();
                tb.SelectAll();
            }
        }

        private Border Chip(string text, bool token, bool removable, Action? onRemove = null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Ui.Text(text, Ui.Small, token ? "BlueTx" : "Muted", FontWeights.SemiBold));
            if (removable)
            {
                var x = Ui.Text("×", Ui.Body, "BlueTx");
                x.Margin = new Thickness(6, -1, 0, 0);
                x.Cursor = Cursors.Hand;
                x.ToolTip = "Remove";
                x.MouseLeftButtonUp += (s, e) => { onRemove?.Invoke(); e.Handled = true; };
                row.Children.Add(x);
            }
            var b = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 2, removable ? 6 : 8, 2),
                Margin = new Thickness(0, 2, 3, 2),
                Child = row,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
            };
            b.SetResourceReference(Border.BackgroundProperty, token ? "BlueBg" : "Nav");
            b.SetResourceReference(Border.BorderBrushProperty, token ? "BlueBd" : "Bd");
            return b;
        }

        // ── Drag and drop ──

        private sealed class DragItem
        {
            public DragItem(PatternPart part, int fromIndex) { Part = part; FromIndex = fromIndex; }
            public PatternPart Part { get; }
            /// <summary>Index in the name, or -1 when dragged from the palette.</summary>
            public int FromIndex { get; }
        }

        private Point _down;
        private bool _dragging;

        private void StartDragOn(UIElement handle, Func<DragItem> item, UIElement? source = null)
        {
            handle.PreviewMouseLeftButtonDown += (s, e) => { _down = e.GetPosition(this); _dragging = false; };
            handle.PreviewMouseMove += (s, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || _dragging) return;
                var p = e.GetPosition(this);
                if (Math.Abs(p.X - _down.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(p.Y - _down.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _dragging = true;
                var el = source ?? handle;
                el.Opacity = 0.45;
                try { DragDrop.DoDragDrop(el, new DataObject(DragFormat, item()), DragDropEffects.Move | DragDropEffects.Copy); }
                finally
                {
                    el.Opacity = 1;
                    HideCaret();
                    // Let the click that ends a drag not count as a click.
                    Dispatcher.BeginInvoke(new Action(() => _dragging = false), System.Windows.Threading.DispatcherPriority.Input);
                }
            };
        }

        /// <summary>Where a drop at this point lands: the index of the part it goes before.</summary>
        private int InsertIndex(Point inLane)
        {
            int insert = _parts.Count;
            foreach (UIElement child in _lane.Children)
            {
                if (!(child is FrameworkElement fe) || !(fe.Tag is int index)) continue;
                var topLeft = fe.TranslatePoint(new Point(0, 0), _lane);
                double top = topLeft.Y, bottom = top + fe.ActualHeight;
                if (inLane.Y < top) return index;            // a row above the pointer's row
                if (inLane.Y > bottom) continue;              // a row below
                if (inLane.X < topLeft.X + fe.ActualWidth / 2) return index;
            }
            return insert;
        }

        private void LaneDragOver(object sender, DragEventArgs e)
        {
            if (!(e.Data.GetData(DragFormat) is DragItem d)) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
            e.Effects = d.FromIndex >= 0 ? DragDropEffects.Move : DragDropEffects.Copy;
            ShowCaret(InsertIndex(e.GetPosition(_lane)));
            e.Handled = true;
        }

        private void LaneDrop(object sender, DragEventArgs e)
        {
            HideCaret();
            if (!(e.Data.GetData(DragFormat) is DragItem d)) return;
            int to = InsertIndex(e.GetPosition(_lane));
            if (d.FromIndex >= 0) PatternParts.Move(_parts, d.FromIndex, to);
            else
            {
                _parts.Insert(to, d.Part);
                // Keep tokens apart: a token dropped next to another gets the usual separator.
                if (to + 1 < _parts.Count && _parts[to + 1].IsToken) _parts.Insert(to + 1, PatternPart.Literal(" - "));
                if (to > 0 && _parts[to - 1].IsToken) _parts.Insert(to, PatternPart.Literal(" - "));
            }
            e.Handled = true;
            Commit();
        }

        private void ShowCaret(int index)
        {
            _lane.Children.Remove(_caret);
            int pos = 0;
            for (; pos < _lane.Children.Count; pos++)
                if (_lane.Children[pos] is FrameworkElement fe && fe.Tag is int i && i >= index) break;
            _lane.Children.Insert(pos, _caret);
        }

        private void HideCaret() => _lane.Children.Remove(_caret);
    }
}
