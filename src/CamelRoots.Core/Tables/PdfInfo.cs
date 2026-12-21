using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CamelRoots.Core.Tables
{
    /// <summary>Just enough of a PDF to say how many pages it has, for the page list.</summary>
    public static class PdfInfo
    {
        private static readonly Regex Page = new Regex(@"/Type\s*/Page(?![a-zA-Z])", RegexOptions.Compiled);
        private static readonly Regex Count = new Regex(@"/Type\s*/Pages\b[^>]*?/Count\s+(\d+)|/Count\s+(\d+)[^>]*?/Type\s*/Pages\b", RegexOptions.Compiled);

        /// <summary>The page count, or 1 when the file cannot be read.</summary>
        public static int PageCount(string path)
        {
            try
            {
                var bytes = File.ReadAllBytes(path);
                return PageCount(bytes);
            }
            catch (IOException) { return 1; }
            catch (UnauthorizedAccessException) { return 1; }
        }

        public static int PageCount(byte[] bytes)
        {
            // Latin-1 keeps one char per byte, so the PDF's ASCII syntax reads as is.
            var text = Encoding.GetEncoding(28591).GetString(bytes);
            int best = 0;
            foreach (Match m in Count.Matches(text))
            {
                var g = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (int.TryParse(g, out var n) && n > best) best = n;
            }
            if (best > 0) return best;
            // Compressed object streams hide the tree; count page objects that are in plain sight.
            int pages = Page.Matches(text).Count;
            return Math.Max(1, pages);
        }
    }
}
