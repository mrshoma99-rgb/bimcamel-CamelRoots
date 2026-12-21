using System;
using System.Globalization;
using System.IO;
using CamelRoots.Core.Text;

namespace CamelRoots.UI
{
    /// <summary>
    /// The UI language. The chrome helpers (buttons, tabs, labels, headers, hints) pass their
    /// English text through <see cref="T"/>, so a tool is translated without touching its code.
    ///
    /// Catalogues are looked up in order, later ones winning:
    ///   1. shipped with the add-in: Resources/lang/&lt;code&gt;.txt
    ///   2. the user's own: %AppData%\BIMCamel\CamelRoots\lang\&lt;code&gt;.txt
    /// The language is settings.ini's "language", or Windows' display language when unset.
    /// </summary>
    internal static class Tr
    {
        private static Catalog _current = Catalog.Empty;
        private static string _code = "en";

        public static string Code => _code;

        public static string T(string english) => _current.Translate(english);

        /// <summary>Translate a text with {0}-style holes, then fill them: the holes move with the words.</summary>
        public static string F(string english, params object[] args) =>
            string.Format(CultureInfo.CurrentCulture, _current.Translate(english), args);

        /// <summary>Pick the language from settings or Windows. Called once per window.</summary>
        public static void UseSettings(UserSettings settings)
        {
            var code = settings.Language;
            if (code.Length == 0) code = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            Use(code);
        }

        public static void Use(string code)
        {
            code = (code ?? "en").Trim().ToLowerInvariant();
            if (code == _code) return;
            _code = code;
            _current = code == "en" ? Catalog.Empty : Shipped(code).Merge(User(code));
        }

        /// <summary>Whether the add-in ships a catalogue for this language.</summary>
        public static bool HasShipped(string code) => Shipped(code).Count > 0;

        private static Catalog Shipped(string code)
        {
            try
            {
                var uri = new Uri(Brand.Resource("lang/" + code + ".txt"));
                var info = System.Windows.Application.GetResourceStream(uri);
                if (info == null) return Catalog.Empty;
                using var reader = new StreamReader(info.Stream);
                return Catalog.Parse(reader.ReadToEnd());
            }
            catch (Exception) { return Catalog.Empty; }
        }

        private static Catalog User(string code)
        {
            try
            {
                var path = Path.Combine(Path.GetDirectoryName(UserSettings.DefaultPath)!, "lang", code + ".txt");
                return File.Exists(path) ? Catalog.Parse(File.ReadAllText(path)) : Catalog.Empty;
            }
            catch (Exception) { return Catalog.Empty; }
        }
    }
}
