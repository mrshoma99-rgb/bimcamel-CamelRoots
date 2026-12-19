using System.Reflection;

namespace CamelRoots.UI
{
    /// <summary>Version and resource paths, read from whichever assembly the UI is compiled into.</summary>
    internal static class Brand
    {
        private static Assembly Self => typeof(Brand).Assembly;

        public static string Version
        {
            get
            {
                var v = Self.GetName().Version;
                return v == null ? "0.0.0" : v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        /// <summary>A pack URI for a file under Resources/, in this assembly.</summary>
        public static string Resource(string file) =>
            "pack://application:,,,/" + Self.GetName().Name + ";component/Resources/" + file;
    }
}
