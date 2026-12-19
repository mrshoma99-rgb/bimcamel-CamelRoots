using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Text;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Settings and About: the theme, the UI language, and where CamelRoots comes from.
    /// Settings apply to windows opened after saving; the theme also applies here at once.
    /// </summary>
    internal sealed partial class SettingsWindow : ToolWindow
    {
        public const string RepoUrl = "https://github.com/mrshoma99-rgb/bimcamel-CamelRoots";
        private static readonly string[] Themes = { "Match Revit", "Light", "Dark" };
        private static readonly (string Code, string Name)[] KnownLanguages =
        {
            ("en", "English"), ("it", "Italiano"), ("de", "Deutsch"), ("fr", "Français"), ("es", "Español"),
            ("pt", "Português"), ("nl", "Nederlands"), ("pl", "Polski"), ("ar", "العربية"), ("tr", "Türkçe"),
        };

        private readonly UserSettings _settings = UserSettings.Load();
        private readonly string _builtFor;

        public SettingsWindow(string builtFor, IntPtr owner)
            : base("Settings", "Theme, language and about CamelRoots", "Fam.Home", Glyphs.About, owner, 820, 560)
        {
            _builtFor = builtFor;
            AddTab("Settings", SettingsTab);
            AddTab("About", AboutTab);
            AddAction(Ui.Button("Save", Save, Weight.Primary, Glyphs.Tick), 0);
        }

        /// <summary>Languages to offer: English, any shipped catalogue, and any the user added.</summary>
        internal static List<(string Code, string Name)> Languages()
        {
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "en" };
            try
            {
                var dir = Path.Combine(Path.GetDirectoryName(UserSettings.DefaultPath)!, "lang");
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "*.txt")) codes.Add(Path.GetFileNameWithoutExtension(f));
            }
            catch (Exception) { }
            foreach (var (code, _) in KnownLanguages)
                if (Tr.HasShipped(code)) codes.Add(code);
            return codes.Select(c => (c, KnownLanguages.FirstOrDefault(k => k.Code == c).Name ?? c)).OrderBy(x => x.c == "en" ? "" : x.Item2).ToList();
        }

        private UIElement SettingsTab()
        {
            var o = new StackPanel { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left };
            o.Children.Add(Ui.Eyebrow("Theme"));
            var theme = Ui.Segments(Themes, (int)_settings.Theme, i => _settings.Theme = (ThemeChoice)i);
            System.Windows.Automation.AutomationProperties.SetName(theme, "Theme");
            o.Children.Add(theme);
            o.Children.Add(Ui.Muted("Match Revit follows Revit's own light or dark theme (Revit 2024 and later). The sun and moon on each window switch it too."));
            o.Children.Add(Ui.Divider());

            o.Children.Add(Ui.Eyebrow("Language"));
            var langs = Languages();
            var names = new List<string> { "Windows language" };
            names.AddRange(langs.Select(l => l.Name));
            var current = _settings.Language.Length == 0 ? names[0] : langs.FirstOrDefault(l => string.Equals(l.Code, _settings.Language, StringComparison.OrdinalIgnoreCase)).Name ?? names[0];
            var lang = Ui.Combo(names, current, v =>
            {
                _settings.Language = v == names[0] ? "" : langs.First(l => l.Name == v).Code;
            }, 260);
            System.Windows.Automation.AutomationProperties.SetName(lang, "Language");
            o.Children.Add(lang);
            o.Children.Add(Ui.Muted("Text with no translation yet shows in English. Add or improve a language by putting a file in %AppData%\\BIMCamel\\CamelRoots\\lang; the template is in the source code."));
            Status("Changes apply to tools opened after saving.");
            return o;
        }

        private UIElement AboutTab()
        {
            var o = new StackPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
            o.Children.Add(Ui.Text("CamelRoots " + Brand.Version, 18, "Text", FontWeights.SemiBold));
            o.Children.Add(Ui.Muted("Free, open-source productivity tools for Autodesk Revit, from BIMCamel."));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Labelled("Built for", Ui.Text("Revit " + _builtFor), 110));
            o.Children.Add(Ui.Labelled("Licence", Ui.Text("MIT"), 110));
            o.Children.Add(Ui.Labelled("Language", Ui.Text(Tr.Code), 110));
            var links = Widgets.Row(
                Ui.Button("Source code and releases", () => Open(RepoUrl), Weight.Quiet, Glyphs.Open),
                Ui.Button("Report a problem", () => Open(RepoUrl + "/issues"), Weight.Quiet),
                Ui.Button("bimcamel.com", () => Open("https://bimcamel.com"), Weight.Quiet));
            links.Margin = new Thickness(0, 12, 0, 0);
            o.Children.Add(links);
            return o;
        }

        private static void Open(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { }
        }

        private void Save()
        {
            if (!_settings.Save()) { Status("Could not save the settings file.", Tone.Bad); return; }
            Skin.UseDark(UserSettings.IsDark(_settings.Theme, HostIsDark?.Invoke()));
            Skin.Apply(this);
            Status("Saved. Tools opened from now on use these settings.", Tone.Good);
        }
    }
}
