using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CamelRoots.UI
{
    /// <summary>
    /// The chrome every CamelRoots tool shares, following the CamelWorks app anatomy:
    ///
    ///   title strip  (filled with the tool's family colour: white camel mark, tool name, purpose)
    ///   flat tabs    (modes; never nested, never collapsible)
    ///   the data     (the grid the tool operates on fills the window)
    ///   footer       (status on the left, quiet actions, the one primary action bottom-right)
    ///
    /// Windows are modal over Revit. A tool reads and writes the model from its own handlers
    /// while it is open, which keeps every call on Revit's API thread with no external events.
    /// </summary>
    internal partial class ToolWindow : Window
    {
        private readonly WrapPanel _tabs = new WrapPanel { Orientation = Orientation.Horizontal };
        // A tool with one view or none has no tab row at all; it appears with the second tab.
        private Border? _tabRow;
        private readonly ContentControl _body = new ContentControl();
        private readonly DockPanel _footerRight = new DockPanel { LastChildFill = false };
        private readonly StackPanel _footerActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        private readonly TextBlock _status;
        private readonly ProgressBar _progress = new ProgressBar { Width = 140, Height = 6, Margin = new Thickness(10, 0, 0, 0), Visibility = System.Windows.Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
        private readonly List<(Button Tab, Border Mark, Func<UIElement> Build)> _tabList = new List<(Button, Border, Func<UIElement>)>();
        private readonly Dictionary<int, UIElement> _built = new Dictionary<int, UIElement>();
        private readonly string _family;

        public ToolWindow(string title, string purpose, string family, string glyph, IntPtr owner, double width = 1120, double height = 720)
        {
            _family = family;
            ToolKey = title;
            var settings = Core.Text.UserSettings.Load();
            if (LanguageOverride != null) settings.Language = LanguageOverride;
            Tr.UseSettings(settings);
            title = Tr.T(title);
            purpose = Tr.T(purpose);
            Title = title + " · CamelRoots";
            Width = width;
            Height = height;
            MinWidth = 860;
            MinHeight = 560;
            WindowStartupLocation = owner != IntPtr.Zero ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = Ui.Body;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            Skin.UseDark(Core.Text.UserSettings.IsDark(settings.Theme, HostIsDark?.Invoke()));
            Skin.Apply(this);
            SetResourceReference(BackgroundProperty, "Bg");
            if (owner != IntPtr.Zero) new WindowInteropHelper(this).Owner = owner;

            _status = Ui.Text(string.Empty, Ui.Small, "Muted");

            var root = new DockPanel { LastChildFill = true };
            // The content carries the page colour too, not only the window: a window's own
            // background can lag a theme switch, and screenshots render the content alone.
            root.SetResourceReference(Panel.BackgroundProperty, "Bg");

            // ── Title strip: filled with the tool's family colour, marks and text in white ──
            var strip = new DockPanel { Margin = new Thickness(14, 6, 10, 6), LastChildFill = true };
            // The camel mark in white: a white-on-clear copy of the badge, made from its luminance.
            var logo = new Image { Width = 20, Height = 20, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            try { logo.Source = new BitmapImage(new Uri(Brand.Resource("camel_white_32.png"))); }
            catch (Exception) { logo.Visibility = System.Windows.Visibility.Collapsed; }
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
            DockPanel.SetDock(logo, Dock.Left);
            strip.Children.Add(logo);

            var divider = new Border { Width = 1, Height = 18, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            divider.SetResourceReference(Border.BackgroundProperty, "OnFamFaint");
            DockPanel.SetDock(divider, Dock.Left);
            strip.Children.Add(divider);

            var mark = Ui.Glyph(glyph, 18, "OnFam");
            mark.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(mark, Dock.Left);
            strip.Children.Add(mark);

            var theme = ThemeToggle();
            DockPanel.SetDock(theme, Dock.Right);
            strip.Children.Add(theme);

            var help = StripButton("", "Help for this tool", OpenHelp, "?");
            DockPanel.SetDock(help, Dock.Right);
            strip.Children.Add(help);

            var brand = Ui.Text("BIMCamel · CamelRoots " + Brand.Version, Ui.Caption, "OnFamFaint");
            brand.VerticalAlignment = VerticalAlignment.Center;
            brand.Margin = new Thickness(12, 0, 4, 0);
            DockPanel.SetDock(brand, Dock.Right);
            strip.Children.Add(brand);

            var profiles = ProfileBar();
            DockPanel.SetDock(profiles, Dock.Right);
            strip.Children.Add(profiles);

            // The tool name never shortens; the purpose trims, and in a narrow window the purpose
            // and then the version give way so the name always reads whole.
            var titles = new DockPanel { LastChildFill = true, VerticalAlignment = VerticalAlignment.Center };
            var name = Ui.Text(title, 15, "OnFam", FontWeights.SemiBold);
            DockPanel.SetDock(name, Dock.Left);
            titles.Children.Add(name);
            var sub = Ui.Text(purpose, Ui.Small, "OnFamMuted");
            sub.Margin = new Thickness(12, 2, 0, 0);
            sub.TextTrimming = TextTrimming.CharacterEllipsis;
            sub.VerticalAlignment = VerticalAlignment.Center;
            sub.ToolTip = purpose;
            titles.Children.Add(sub);
            strip.Children.Add(titles);
            SizeChanged += (s, e) =>
            {
                brand.Visibility = ActualWidth < 1180 ? Visibility.Collapsed : Visibility.Visible;
                sub.Visibility = ActualWidth < 980 ? Visibility.Collapsed : Visibility.Visible;
                // In a small tool window the profiles give way, so the tool name always reads whole.
                profiles.Visibility = ActualWidth < 720 ? Visibility.Collapsed : Visibility.Visible;
            };

            var stripBg = new Border { Child = strip };
            stripBg.SetResourceReference(Border.BackgroundProperty, family);

            var head = new StackPanel();
            head.Children.Add(stripBg);

            // The tab row is only as tall as the tabs: progress shows in the footer, and only while a job runs.
            var tabBar = new DockPanel { LastChildFill = true };
            tabBar.Children.Add(_tabs);
            _tabs.VerticalAlignment = VerticalAlignment.Bottom;
            var tabRow = new Border { Padding = new Thickness(8, 0, 8, 0), BorderThickness = new Thickness(0, 0, 0, 1), Child = tabBar };
            tabRow.SetResourceReference(Border.BackgroundProperty, "Pane");
            tabRow.Visibility = Visibility.Collapsed;
            _tabRow = tabRow;
            tabRow.SetResourceReference(Border.BorderBrushProperty, "Bd");
            head.Children.Add(tabRow);

            var headBorder = new Border { Child = head };
            headBorder.SetResourceReference(Border.BackgroundProperty, "Pane");
            DockPanel.SetDock(headBorder, Dock.Top);
            root.Children.Add(headBorder);

            // ── Footer ──
            var footer = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(12, 6, 12, 6) };
            footer.SetResourceReference(Border.BackgroundProperty, "Pane");
            footer.SetResourceReference(Border.BorderBrushProperty, "Bd");
            var footerGrid = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(_footerActions, Dock.Right);
            footerGrid.Children.Add(_footerActions);
            _footerActions.Margin = new Thickness(12, 0, 0, 0);
            var left = new Grid { VerticalAlignment = VerticalAlignment.Center };
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _status.TextTrimming = TextTrimming.CharacterEllipsis;
            _status.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(_status);
            FooterProgress(left);
            Grid.SetColumn(_progress, 2);
            left.Children.Add(_progress);
            footerGrid.Children.Add(left);
            footer.Child = footerGrid;
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            _body.Margin = new Thickness(12, 8, 12, 8);
            root.Children.Add(_body);
            Content = root;

            RestorePlace();
            Loaded += (s, e) => OpenLastProfile();
            Closing += (s, e) => SavePlace();
        }

        /// <summary>The help page: the tool's section of the project's guide.</summary>
        private void OpenHelp()
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Brand.HelpUrl) { UseShellExecute = true }); }
            catch (Exception) { Status(Tr.F("Open {0} for help.", Brand.HelpUrl)); }
        }

        /// <summary>
        /// Whether Revit itself is in its dark theme: set by the add-in (Revit 2024 and later),
        /// null where Revit has no theme. Used when the user's choice is Match Revit.
        /// </summary>
        public static Func<bool?>? HostIsDark { get; set; }

        /// <summary>A language code that wins over the user's setting; the Studio uses it to photograph translations.</summary>
        public static string? LanguageOverride { get; set; }

        /// <summary>The sun / moon button on the title strip: switches theme and remembers it.</summary>
        private FrameworkElement ThemeToggle()
        {
            var holder = new ContentControl();
            var button = new Button
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4),
                Margin = new Thickness(14, 0, 0, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                Content = holder,
            };
            var t = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            bd.SetValue(Border.PaddingProperty, new Thickness(4));
            bd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            t.VisualTree = bd;
            button.Template = t;
            void Show()
            {
                // The icon shows the theme a click switches to.
                holder.Content = Ui.Glyph(Skin.IsDark ? Glyphs.Sun : Glyphs.Moon, 16, "OnFam");
                button.ToolTip = Skin.IsDark ? "Switch to the light theme" : "Switch to the dark theme";
            }
            button.Click += (s, e) =>
            {
                Skin.UseDark(!Skin.IsDark);
                Skin.Apply(this);
                var st = Core.Text.UserSettings.Load();
                st.Theme = Skin.IsDark ? Core.Text.ThemeChoice.Dark : Core.Text.ThemeChoice.Light;
                st.Save();
                Show();
            };
            System.Windows.Automation.AutomationProperties.SetName(button, "Theme");
            Show();
            return button;
        }

        /// <summary>Add a mode tab. Its content is built the first time it is shown and then kept.</summary>
        protected void AddTab(string caption, Func<UIElement> build)
        {
            caption = Tr.T(caption);
            int index = _tabList.Count;
            var markBar = new Border { Height = 2, Margin = new Thickness(0, 5, 0, 0), Background = Brushes.Transparent };
            var label = new StackPanel();
            var text = Ui.Text(caption, Ui.Body, "Muted", FontWeights.SemiBold);
            label.Children.Add(text);
            label.Children.Add(markBar);
            var tab = new Button
            {
                Content = label,
                Padding = new Thickness(8, 6, 8, 0),
                Margin = new Thickness(0, 0, 2, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                Template = FlatTemplate(),
            };
            tab.Click += (s, e) => ShowTab(index);
            _tabs.Children.Add(tab);
            _tabList.Add((tab, markBar, build));
            if (_tabRow != null && _tabList.Count > 1) _tabRow.Visibility = Visibility.Visible;
            if (index == 0) ShowTab(0);
        }

        protected void ShowTab(int index)
        {
            for (int i = 0; i < _tabList.Count; i++)
            {
                var (tab, bar, _) = _tabList[i];
                bool on = i == index;
                var label = (TextBlock)((StackPanel)tab.Content).Children[0];
                label.SetResourceReference(TextBlock.ForegroundProperty, on ? "Text" : "Muted");
                if (on) bar.SetResourceReference(Border.BackgroundProperty, _family);
                else bar.Background = Brushes.Transparent;
            }
            if (!_built.TryGetValue(index, out var content))
            {
                content = _tabList[index].Build();
                _built[index] = content;
                TabBuilt(index, content);
            }
            _body.Content = content;
            _shown = index;
            foreach (var (b, tabs) in _tabActions) b.Visibility = Array.IndexOf(tabs, index) >= 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            UpdateSteps();
            OnTabShown(index);
        }

        protected virtual void OnTabShown(int index) { }

        /// <summary>Use instead of tabs when a tool has a single mode.</summary>
        protected void SetBody(UIElement content)
        {
            _tabs.Visibility = _tabList.Count == 0 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
            _body.Content = content;
            // A single-mode tool: its body is "tab 0" for profiles.
            if (_tabList.Count == 0 && !_defaults.ContainsKey(0)) TabBuilt(0, content);
        }

        private readonly List<(Button Button, int[] Tabs)> _tabActions = new List<(Button, int[])>();
        private int _shown;

        /// <summary>A footer action that only shows while one of <paramref name="tabs"/> is open.</summary>
        protected Button AddAction(Button button, params int[] tabs)
        {
            if (tabs.Length == 0) return AddAction(button);
            _tabActions.Add((button, tabs));
            button.Visibility = Array.IndexOf(tabs, _shown) >= 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            return AddAction(button);
        }

        /// <summary>An option shown in the footer, left of the actions (such as "Include linked files").</summary>
        protected void AddFooterOption(FrameworkElement option)
        {
            option.VerticalAlignment = VerticalAlignment.Center;
            option.Margin = new Thickness(0, 0, 14, 0);
            _footerActions.Children.Add(option);
        }

        /// <summary>Footer actions, left to right; the last one added sits bottom-right.</summary>
        protected Button AddAction(Button button)
        {
            button.Margin = new Thickness(8, 0, 0, 0);
            _footerActions.Children.Add(button);
            return button;
        }

        public void Status(string text, Tone tone = Tone.Neutral)
        {
            _status.Text = Tr.T(text);
            _status.ToolTip = string.IsNullOrEmpty(_status.Text) ? null : _status.Text;
            _status.SetResourceReference(TextBlock.ForegroundProperty, tone switch { Tone.Good => "Ok", Tone.Warn => "AmberTx", Tone.Bad => "RedTx", _ => "Muted" });
        }

        /// <summary>Show progress (0..1), or hide it with a negative value. Pumps the UI so it repaints during a long run.</summary>
        public void Progress(double fraction)
        {
            if (fraction < 0)
            {
                _progress.Visibility = System.Windows.Visibility.Collapsed;
                _completedText.Visibility = System.Windows.Visibility.Collapsed;
                return;
            }
            ShowCompleted(fraction);
            _completedText.Visibility = System.Windows.Visibility.Visible;
            _progress.Visibility = System.Windows.Visibility.Visible;
            _progress.Value = Math.Max(0, Math.Min(1, fraction)) * 100;
            DoEvents();
        }

        /// <summary>Let WPF repaint while a long Revit call runs on this thread.</summary>
        public static void DoEvents()
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background,
                new System.Windows.Threading.DispatcherOperationCallback(f => { ((System.Windows.Threading.DispatcherFrame)f).Continue = false; return null; }),
                frame);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        private static ControlTemplate? _flat;

        private static ControlTemplate FlatTemplate()
        {
            if (_flat != null) return _flat;
            var t = new ControlTemplate(typeof(Button));
            var b = new FrameworkElementFactory(typeof(Border), "b");
            b.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            b.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(6, 6, 0, 0));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            b.AppendChild(cp);
            t.VisualTree = b;
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Hover"), "b"));
            t.Triggers.Add(hover);
            _flat = t;
            return t;
        }

        /// <summary>Two columns: the data on the left, a fixed-width options panel on the right.</summary>
        /// <summary>The options column's width: the same in every tool, so the layout does not jump between them.</summary>
        public const double OptionsWidth = 320;

        public static Grid DataWithOptions(UIElement data, UIElement options, double optionsWidth = OptionsWidth)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 340 });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(optionsWidth), MinWidth = 200 });
            System.Windows.Controls.Grid.SetColumn(data, 0);
            var split = Widgets.Splitter();
            System.Windows.Controls.Grid.SetColumn(split, 1);
            if (options is Panel sections) Ui.SpaceSections(sections);
            // A little air at the left, so the first letter of each label is never under the splitter.
            if (options is FrameworkElement lead && lead.Margin.Left < 4) lead.Margin = new Thickness(4, lead.Margin.Top, lead.Margin.Right, lead.Margin.Bottom);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = options };
            // When the options overflow, the scrollbar takes its own lane instead of covering
            // the right edge of the fields.
            if (options is FrameworkElement fe)
            {
                var baseMargin = fe.Margin;
                scroll.ScrollChanged += (s, e) =>
                {
                    double right = scroll.ComputedVerticalScrollBarVisibility == System.Windows.Visibility.Visible ? baseMargin.Right + 12 : baseMargin.Right;
                    if (fe.Margin.Right != right) fe.Margin = new Thickness(baseMargin.Left, baseMargin.Top, right, baseMargin.Bottom);
                };
            }
            System.Windows.Controls.Grid.SetColumn(scroll, 2);
            g.Children.Add(data);
            g.Children.Add(split);
            g.Children.Add(scroll);
            return g;
        }

        /// <summary>A header row over a list: title and count on the left, verbs on the right.</summary>
        public static DockPanel ListHeader(string title, TextBlock count, params UIElement[] verbs)
        {
            title = Tr.T(title);
            // Verbs first and docked right, so in a narrow list they keep their room and the
            // title and count give way (trimmed) instead of the verbs being clipped.
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 4), LastChildFill = true };
            for (int i = verbs.Length - 1; i >= 0; i--)
            {
                DockPanel.SetDock(verbs[i], Dock.Right);
                dp.Children.Add(verbs[i]);
            }
            // Title and count in one line of text, so in a narrow list they trim together with an
            // ellipsis (and a tooltip) instead of the title being cut to a few letters.
            var t = Ui.Text("", Ui.Caption, "Muted");
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.ToolTip = title;
            t.Inlines.Add(new System.Windows.Documents.Run(title.ToUpperInvariant()) { FontWeight = FontWeights.SemiBold });
            t.Inlines.Add(new System.Windows.Documents.Run("   "));
            var countRun = new System.Windows.Documents.Run();
            System.Windows.Data.BindingOperations.SetBinding(countRun, System.Windows.Documents.Run.TextProperty,
                new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = count, Mode = System.Windows.Data.BindingMode.OneWay });
            System.Windows.Data.BindingOperations.SetBinding(countRun, System.Windows.Documents.Run.ForegroundProperty,
                new System.Windows.Data.Binding(nameof(TextBlock.Foreground)) { Source = count, Mode = System.Windows.Data.BindingMode.OneWay });
            t.Inlines.Add(countRun);
            var titles = t;
            dp.Children.Add(titles);
            return dp;
        }
    }
}
