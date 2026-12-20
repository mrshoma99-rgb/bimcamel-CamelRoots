using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CamelRoots.Core.Frame;
using Microsoft.Win32;

namespace CamelRoots.UI
{
    /// <summary>
    /// The parts of the frame every tool shares and users of the reference suite look for in
    /// the same place: profiles in the title strip, the progress box at the right of the tab
    /// row, Back and Next for tools whose tabs are steps, and a remembered window size.
    /// </summary>
    internal partial class ToolWindow
    {
        public const string DefaultProfile = "<Default>";

        private ProfileStore? _profiles;
        private ComboBox? _profilePick;
        private bool _applyingProfile;
        private Dictionary<string, string>? _pending;
        private readonly Dictionary<int, Dictionary<string, string>> _defaults = new Dictionary<int, Dictionary<string, string>>();
        private readonly TextBlock _completedText = Ui.Text("", Ui.Caption, "Muted");
        private Button? _back, _next;

        /// <summary>The English tool name: the key for its profiles and its window place.</summary>
        protected string ToolKey { get; private set; } = "";

        /// <summary>Where the tool's profiles are kept; the Studio points it at a scratch folder.</summary>
        public static string? ProfileFolder { get; set; }

        /// <summary>Whether to restore the last window size and position (off in the Studio).</summary>
        public static bool RememberPlace { get; set; } = true;

        // ── Profiles ─────────────────────────────────────────────────────────

        /// <summary>Profile, a dropdown and Add, Save and Delete, in white on the title strip.</summary>
        private FrameworkElement ProfileBar()
        {
            _profiles = new ProfileStore(ToolKey, ProfileFolder);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 4, 0) };
            var label = Ui.Text(Tr.T("Profile"), Ui.Small, "OnFamMuted");
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(label);

            _profilePick = Ui.Combo(ProfileNames(), DefaultProfile, null, 180);
            _profilePick.Height = 26;
            _profilePick.MinHeight = 26;
            _profilePick.FontSize = Ui.Small;
            AutomationProperties.SetName(_profilePick, "Profile");
            _profilePick.Tag = "nosave";
            _profilePick.SelectionChanged += (s, e) =>
            {
                if (_applyingProfile || !(_profilePick.SelectedItem is string name)) return;
                UseProfile(name);
            };
            row.Children.Add(_profilePick);

            var add = StripButton(Glyphs.Add, "New profile, or import one from a file", null);
            add.Click += (s, e) => Menu(add, ("New profile…", (Action)NewProfile, true), ("Import from file…", ImportProfile, true),
                ("Export this profile…", ExportProfile, SelectedProfile != null));
            row.Children.Add(add);
            row.Children.Add(StripButton(Glyphs.Save, "Save the current settings in this profile", SaveProfileNow));
            row.Children.Add(StripButton(Glyphs.Bin, "Delete this profile", DeleteProfile));
            return row;
        }

        private List<string> ProfileNames()
        {
            var list = new List<string> { DefaultProfile };
            if (_profiles != null) list.AddRange(_profiles.Names);
            return list;
        }

        private string? SelectedProfile => _profilePick?.SelectedItem is string s && s != DefaultProfile ? s : null;

        private void RefreshProfiles(string select)
        {
            if (_profilePick == null) return;
            _applyingProfile = true;
            try
            {
                _profilePick.ItemsSource = ProfileNames();
                _profilePick.SelectedItem = select;
                if (_profilePick.SelectedIndex < 0) _profilePick.SelectedIndex = 0;
            }
            finally { _applyingProfile = false; }
        }

        private void UseProfile(string name)
        {
            if (_profiles == null) return;
            if (name == DefaultProfile)
            {
                ApplyValues(_defaults.SelectMany(kv => kv.Value).GroupBy(kv => kv.Key).ToDictionary(g => g.Key, g => g.First().Value));
                _profiles.Use("");
                Status("Back to the default settings.");
                return;
            }
            var values = _profiles.Get(name);
            if (values == null) return;
            ApplyValues(values.ToDictionary(kv => kv.Key, kv => kv.Value));
            _profiles.Use(name);
            Status(Tr.F("Using the profile '{0}'.", name));
        }

        private void NewProfile()
        {
            var name = Ask("Name the new profile", SelectedProfile ?? Tr.T("My profile"), "Create");
            if (string.IsNullOrWhiteSpace(name) || _profiles == null) return;
            name = name!.Trim();
            if (name == DefaultProfile) { Status("That name is reserved for the default settings.", Tone.Warn); return; }
            if (!_profiles.Save(name, Capture())) { Status("Could not save the profile file.", Tone.Bad); return; }
            RefreshProfiles(name);
            Status(Tr.F("Saved the profile '{0}'.", name), Tone.Good);
        }

        private void SaveProfileNow()
        {
            if (SelectedProfile == null) { NewProfile(); return; }
            if (_profiles == null) return;
            if (!_profiles.Save(SelectedProfile, Capture())) { Status("Could not save the profile file.", Tone.Bad); return; }
            Status(Tr.F("Saved the profile '{0}'.", SelectedProfile), Tone.Good);
        }

        private void DeleteProfile()
        {
            var name = SelectedProfile;
            if (name == null || _profiles == null) { Status("Pick a profile to delete.", Tone.Warn); return; }
            if (!Confirm(Tr.F("Delete the profile '{0}'?", name), "Delete")) return;
            _profiles.Delete(name);
            RefreshProfiles(DefaultProfile);
            Status(Tr.F("Deleted the profile '{0}'.", name));
        }

        private void ImportProfile()
        {
            if (_profiles == null) return;
            var dlg = new OpenFileDialog { Filter = Tr.T("CamelRoots profiles") + " (*.ini)|*.ini", Title = Tr.T("Import profiles"), Multiselect = true };
            if (dlg.ShowDialog(this) != true) return;
            var names = new List<string>();
            var failed = new List<string>();
            foreach (var f in dlg.FileNames)
            {
                try { names.AddRange(_profiles.Import(f)); }
                catch (Exception ex) { failed.Add(System.IO.Path.GetFileName(f) + ": " + ex.Message); }
            }
            RefreshProfiles(names.LastOrDefault() ?? DefaultProfile);
            if (names.Count > 0) UseProfile(names.Last());
            if (failed.Count > 0) Status(Tr.F("Imported {0} profiles; {1} files could not be read: {2}", names.Count, failed.Count, string.Join("; ", failed)), Tone.Warn);
            else Status(Tr.F("Imported {0} profiles.", names.Count), Tone.Good);
        }

        private void ExportProfile()
        {
            var name = SelectedProfile;
            if (name == null || _profiles == null) return;
            var dlg = new SaveFileDialog { Filter = Tr.T("CamelRoots profiles") + " (*.ini)|*.ini", FileName = name, Title = Tr.T("Export profile") };
            if (dlg.ShowDialog(this) != true) return;
            try { _profiles.Export(name, dlg.FileName); Status(Tr.F("Exported the profile '{0}'.", name), Tone.Good); }
            catch (Exception ex) { Status(Tr.F("Could not export the profile: {0}", ex.Message), Tone.Bad); }
        }

        /// <summary>Extra values a tool keeps in its profiles: ticked rows, grid columns.</summary>
        protected virtual void SaveProfile(IDictionary<string, string> values) { }

        /// <summary>Apply a tool's own profile values; missing keys keep the current choice.</summary>
        protected virtual void LoadProfile(IReadOnlyDictionary<string, string> values) { }

        /// <summary>The window's choices: every option control in the tabs built so far, plus the tool's own.</summary>
        internal Dictionary<string, string> Capture()
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (_built.Count == 0 && _body.Content is DependencyObject only) Walk(only, "t0", d, null);
            foreach (var kv in _built.OrderBy(k => k.Key)) Walk(kv.Value, "t" + kv.Key, d, null);
            SaveProfile(d);
            return d;
        }

        private void ApplyValues(Dictionary<string, string> values)
        {
            _applyingProfile = true;
            try
            {
                if (_built.Count == 0 && _body.Content is DependencyObject only) Walk(only, "t0", null, values);
                foreach (var kv in _built.OrderBy(k => k.Key)) Walk(kv.Value, "t" + kv.Key, null, values);
                // Tabs not opened yet take their values when they are first built.
                _pending = values;
                LoadProfile(values);
            }
            finally { _applyingProfile = false; }
        }

        /// <summary>Read (into <paramref name="read"/>) or set (from <paramref name="write"/>) every option control under a root.</summary>
        private static void Walk(DependencyObject root, string prefix, Dictionary<string, string>? read, Dictionary<string, string>? write)
        {
            var counts = new Dictionary<string, int>();
            void Visit(DependencyObject o)
            {
                if (o is FrameworkElement fe && (fe.Tag as string) == "nosave") return;
                string Key(string kind)
                {
                    var name = AutomationProperties.GetName(o);
                    counts.TryGetValue(kind, out var n);
                    counts[kind] = n + 1;
                    var key = prefix + ":" + (string.IsNullOrEmpty(name) ? kind + "#" + n : name + (kind == "Radio" ? "#" + n : ""));
                    // The same caption in two groups (two "Create separate files") keeps two keys.
                    counts.TryGetValue("@" + key, out var dup);
                    counts["@" + key] = dup + 1;
                    return dup == 0 ? key : key + "~" + dup;
                }
                switch (o)
                {
                    case TokenBuilder t:
                        {
                            var k = Key("Pattern");
                            if (read != null) read[k] = t.Pattern;
                            else if (write != null && write.TryGetValue(k, out var v)) t.SetPattern(v, raise: true);
                            return;
                        }
                    case RadioButton rb:
                        {
                            var k = Key("Radio");
                            if (read != null) read[k] = rb.IsChecked == true ? "1" : "0";
                            else if (write != null && write.TryGetValue(k, out var v) && v == "1" && rb.IsEnabled) rb.IsChecked = true;
                            return;
                        }
                    case CheckBox cb:
                        {
                            var k = Key("Check");
                            if (read != null) read[k] = cb.IsChecked == true ? "1" : "0";
                            else if (write != null && write.TryGetValue(k, out var v) && cb.IsEnabled) cb.IsChecked = v == "1";
                            return;
                        }
                    case ComboBox c:
                        {
                            var k = Key("Combo");
                            if (read != null) read[k] = c.IsEditable ? c.Text : c.SelectedItem as string ?? "";
                            else if (write != null && write.TryGetValue(k, out var v))
                            {
                                if (c.IsEditable) c.Text = v;
                                else if (c.Items.Cast<object>().OfType<string>().Contains(v)) c.SelectedItem = v;
                            }
                            return;
                        }
                    case TextBox tb:
                        {
                            if (tb.IsReadOnly || (tb.Tag as string) == "search") return;
                            var k = Key("Field");
                            if (read != null) read[k] = tb.Text;
                            else if (write != null && write.TryGetValue(k, out var v)) tb.Text = v;
                            return;
                        }
                    case DataGrid _:
                        return;
                }
                foreach (var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) Visit(child);
            }
            Visit(root);
        }

        /// <summary>Called by ShowTab the first time a tab is built.</summary>
        private void TabBuilt(int index, UIElement content)
        {
            var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
            Walk(content, "t" + index, defaults, null);
            _defaults[index] = defaults;
            if (_pending != null)
            {
                _applyingProfile = true;
                try { Walk(content, "t" + index, null, _pending); }
                finally { _applyingProfile = false; }
            }
        }

        /// <summary>Open with the profile used last, once the window has its content.</summary>
        private void OpenLastProfile()
        {
            if (_profiles == null || _profiles.Last.Length == 0 || _profilePick == null) return;
            var last = _profiles.Last;
            RefreshProfiles(last);
            UseProfile(last);
        }

        // ── Progress box ─────────────────────────────────────────────────────

        /// <summary>"Completed n%" next to the footer bar; both show only while a job runs.</summary>
        private void FooterProgress(Grid left)
        {
            _completedText.TextTrimming = TextTrimming.CharacterEllipsis;
            _completedText.VerticalAlignment = VerticalAlignment.Center;
            _completedText.Margin = new Thickness(10, 0, 0, 0);
            _completedText.Visibility = Visibility.Collapsed;
            AutomationProperties.SetName(_completedText, "Progress");
            Grid.SetColumn(_completedText, 1);
            left.Children.Add(_completedText);
        }

        private void ShowCompleted(double fraction)
        {
            int pct = (int)Math.Round(Math.Max(0, Math.Min(1, fraction)) * 100);
            _completedText.Text = Tr.F("Completed {0}%", pct);
        }

        // ── Steps ────────────────────────────────────────────────────────────

        /// <summary>
        /// Back and Next in the footer, for a tool whose tabs are steps in order. Actions added
        /// for the last tab only (AddAction with its index) appear there in place of Next.
        /// </summary>
        protected void UseSteps()
        {
            _back = Ui.Button("Back", () => { if (_shown > 0) ShowTab(_shown - 1); });
            _next = Ui.Button("Next", () => { if (_shown < _tabList.Count - 1) ShowTab(_shown + 1); }, Weight.Primary);
            _back.Margin = new Thickness(8, 0, 0, 0);
            _next.Margin = new Thickness(8, 0, 0, 0);
            _footerActions.Children.Insert(0, _next);
            _footerActions.Children.Insert(0, _back);
            UpdateSteps();
        }

        private void UpdateSteps()
        {
            if (_back == null || _next == null) return;
            _back.IsEnabled = _shown > 0;
            _next.Visibility = _shown < _tabList.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        // ── Footer counts ────────────────────────────────────────────────────

        /// <summary>The counts every staging grid shows in the footer.</summary>
        public static string StageText(StageCounts c)
        {
            var s = Tr.F("Selected {0} of {1} · Unmodified {2} · Modified {3} · To create {4}", c.Selected, c.Total, c.Unchanged, c.Modified, c.ToCreate);
            if (c.ToDelete > 0) s += " · " + Tr.F("To delete {0}", c.ToDelete);
            return s;
        }

        // ── Window place ─────────────────────────────────────────────────────

        private void RestorePlace()
        {
            if (!RememberPlace) return;
            var saved = WindowPlace.Parse(Core.Text.UserSettings.Load().Get("window." + ToolKey));
            if (saved == null) return;
            var p = saved.Value.Fit(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight, MinWidth, MinHeight);
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = p.Left;
            Top = p.Top;
            Width = p.Width;
            Height = p.Height;
            if (p.Maximized) WindowState = WindowState.Maximized;
        }

        private void SavePlace()
        {
            if (!RememberPlace) return;
            var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            if (r.IsEmpty || r.Width < 100) return;
            var s = Core.Text.UserSettings.Load();
            s.Set("window." + ToolKey, new WindowPlace(r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized).Write());
            s.Save();
        }

        // ── Small shared pieces ──────────────────────────────────────────────

        /// <summary>An icon button in white on the title strip.</summary>
        private static Button StripButton(string glyph, string tip, Action? click, string? text = null)
        {
            var b = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(2, 0, 0, 0),
                Cursor = Cursors.Hand,
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = Tr.T(tip),
                Content = text != null ? (object)Ui.Text(text, 14, "OnFam", FontWeights.SemiBold) : Ui.Glyph(glyph, 15, "OnFam"),
            };
            AutomationProperties.SetName(b, Tr.T(tip));
            var t = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "b");
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.PaddingProperty, new Thickness(6, 4, 6, 4));
            bd.SetValue(Border.MinWidthProperty, 28.0);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            t.VisualTree = bd;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), "b"));
            t.Triggers.Add(hover);
            b.Template = t;
            if (click != null) b.Click += (s, e) => click();
            return b;
        }

        /// <summary>A small menu under a button, drawn in the window's own theme.</summary>
        public static void Menu(FrameworkElement anchor, params (string Caption, Action Run, bool Enabled)[] items)
        {
            var list = new StackPanel { MinWidth = 180 };
            var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true };
            foreach (var (caption, run, enabled) in items)
            {
                var b = Ui.Button(caption, () => { popup.IsOpen = false; run(); }, Weight.Quiet);
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.HorizontalAlignment = HorizontalAlignment.Stretch;
                b.SetResourceReference(Control.ForegroundProperty, "Text");
                b.IsEnabled = enabled;
                list.Children.Add(b);
            }
            var card = Ui.Card(list, new Thickness(4));
            card.Margin = new Thickness(0, 4, 8, 8);
            card.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.25 };
            popup.Child = card;
            popup.IsOpen = true;
        }

        /// <summary>A one-line question in a small window of the same design. Null when cancelled.</summary>
        protected string? Ask(string question, string value, string ok = "Save")
        {
            var field = Ui.Field(value);
            var w = SmallWindow();
            var okButton = Ui.Button(ok, () => w.DialogResult = true, Weight.Primary);
            okButton.IsDefault = true;
            w.Content = SmallBody(w, Ui.Text(Tr.T(question), Ui.Body, "Text", FontWeights.SemiBold), field, okButton);
            field.Margin = new Thickness(0, 8, 0, 0);
            w.Loaded += (s, e) => { field.Focus(); field.SelectAll(); };
            return w.ShowDialog() == true ? field.Text : null;
        }

        /// <summary>A yes or no question in a small window of the same design.</summary>
        protected bool Confirm(string question, string ok)
        {
            var w = SmallWindow();
            var okButton = Ui.Button(ok, () => w.DialogResult = true, Weight.Danger);
            okButton.IsDefault = true;
            var text = Ui.Text(Tr.T(question), Ui.Body, "Text", FontWeights.SemiBold, wrap: true);
            w.Content = SmallBody(w, text, null, okButton);
            return w.ShowDialog() == true;
        }

        /// <summary>Ask for a folder with the standard file dialog (WPF has no folder picker on .NET Framework).</summary>
        protected string? PickFolder(string title, string? start = null)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { FileName = Tr.T("Use this folder"), Filter = Tr.T("Folder") + "|*.", Title = Tr.T(title), CheckPathExists = true, OverwritePrompt = false };
            if (!string.IsNullOrEmpty(start) && System.IO.Directory.Exists(start)) dlg.InitialDirectory = start;
            if (dlg.ShowDialog(this) != true) return null;
            return System.IO.Path.GetDirectoryName(dlg.FileName);
        }

        /// <summary>Swatches offered by the colour picker: greys, then the hue wheel.</summary>
        protected static readonly string[] ColourPalette =
        {
            "#000000", "#404040", "#808080", "#C0C0C0", "#FFFFFF", "#FF0000", "#FF7F00", "#FFFF00",
            "#7FFF00", "#00FF00", "#00FFFF", "#007FFF", "#0000FF", "#7F00FF", "#FF00FF", "#7F3F00",
            "#B3261E", "#C2410C", "#B8860B", "#4D7C0F", "#1A8F4C", "#0369A1", "#2563EB", "#6D46C8",
        };

        /// <summary>
        /// The shared colour picker: a palette and a #RRGGBB field. Returns the chosen colour as
        /// upper-case #RRGGBB, or null when cancelled or not a colour.
        /// </summary>
        protected string? PickColour(string question, string start)
        {
            var w = SmallWindow(360);
            var hex = Ui.Field(start, "#RRGGBB");
            var preview = new Border { Width = 30, Height = 24, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1), Margin = new Thickness(8, 8, 0, 0) };
            preview.SetResourceReference(Border.BorderBrushProperty, "Bd");
            void Show() { var t = hex.Text.Trim(); preview.Background = ParseHex(t) != null ? Skin.Brush(t.StartsWith("#") ? t : "#" + t) : Brushes.Transparent; }
            hex.TextChanged += (_, __) => Show();
            Show();
            var grid = new WrapPanel { MaxWidth = 8 * 34, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var c in ColourPalette)
            {
                var b = new Border { Width = 30, Height = 24, Margin = new Thickness(2), CornerRadius = new CornerRadius(3), Background = Skin.Brush(c), BorderThickness = new Thickness(1), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = c };
                b.SetResourceReference(Border.BorderBrushProperty, "Bd");
                var colour = c;
                b.MouseLeftButtonUp += (_, __) => hex.Text = colour;
                grid.Children.Add(b);
            }
            hex.Margin = new Thickness(0, 8, 0, 0);
            hex.Width = 140;
            var field = Widgets.Row(hex, preview);
            var ok = Ui.Button("Apply", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            w.Content = SmallBody(w, Widgets.Stack(Ui.Text(Tr.T(question), Ui.Body, "Text", FontWeights.SemiBold), grid), field, ok);
            if (w.ShowDialog() != true) return null;
            var n = ParseHex(hex.Text.Trim());
            if (n == null) { Status(Tr.T("Type the colour as #RRGGBB."), Tone.Warn); return null; }
            return "#" + n.Value.ToString("X6", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static int? ParseHex(string text)
        {
            text = text.TrimStart('#');
            if (text.Length != 6) return null;
            return int.TryParse(text, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
        }

        protected Window SmallWindow(double width = 400)
        {
            var w = new Window
            {
                Title = Title,
                Owner = this,
                Width = width,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                FontFamily = FontFamily,
                FontSize = Ui.Body,
            };
            Skin.Apply(w);
            w.SetResourceReference(BackgroundProperty, "Bg");
            return w;
        }

        protected static UIElement SmallBody(Window w, UIElement question, UIElement? field, Button ok)
        {
            var cancel = Ui.Button("Cancel", () => w.DialogResult = false);
            cancel.IsCancel = true;
            cancel.Margin = new Thickness(0, 0, 8, 0);
            var buttons = Widgets.Row(cancel, ok);
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 14, 0, 0);
            var stack = field == null ? Widgets.Stack(question, buttons) : Widgets.Stack(question, field, buttons);
            return new Border { Padding = new Thickness(16), Child = stack };
        }
    }
}
