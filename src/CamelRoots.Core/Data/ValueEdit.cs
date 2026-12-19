using System;
using System.Globalization;
using System.Text.RegularExpressions;
using CamelRoots.Core.Filtering;

namespace CamelRoots.Core.Data
{
    /// <summary>What Bulk Edit does to each value.</summary>
    public enum EditOp
    {
        /// <summary>Replace the value with the text.</summary>
        Set,
        /// <summary>Find and replace inside the value.</summary>
        Replace,
        /// <summary>Add text before and after the value.</summary>
        Affix,
        /// <summary>Add a number to a numeric value (keeps its unit text).</summary>
        Add,
        /// <summary>Multiply a numeric value (keeps its unit text).</summary>
        Multiply,
        /// <summary>Take the value of another parameter of the same element.</summary>
        CopyFrom,
        /// <summary>Change case.</summary>
        Upper,
        Lower,
        /// <summary>Empty the value.</summary>
        Clear,
        /// <summary>Build the value from other parameters: "{Level} - {Mark}". Applied by <see cref="BulkEdit"/>.</summary>
        Formula,
    }

    /// <summary>
    /// One Bulk Edit rule, applied to display text. Numbers are edited in the units the value is
    /// shown in ("3200 mm" + 100 = "3300 mm"), so the result reads back through Revit's own
    /// unit parsing exactly as a user would type it.
    /// </summary>
    public sealed class ValueEdit
    {
        public EditOp Op { get; set; }
        public string Text { get; set; } = string.Empty;
        public string With { get; set; } = string.Empty;
        public string Prefix { get; set; } = string.Empty;
        public string Suffix { get; set; } = string.Empty;
        public bool Regex { get; set; }
        public double Number { get; set; }

        /// <summary>The new value, or null when the rule cannot apply (the reason in <paramref name="why"/>).</summary>
        public string? Apply(string? current, string? source, out string? why)
        {
            why = null;
            var v = current ?? string.Empty;
            switch (Op)
            {
                case EditOp.Set: return Text;
                case EditOp.Clear: return string.Empty;
                case EditOp.Upper: return v.ToUpper(CultureInfo.CurrentCulture);
                case EditOp.Lower: return v.ToLower(CultureInfo.CurrentCulture);
                case EditOp.Affix: return Prefix + v + Suffix;
                case EditOp.CopyFrom:
                    if (source == null) { why = "The element has no such source parameter."; return null; }
                    return Prefix + source + Suffix;
                case EditOp.Replace:
                    if (Text.Length == 0) return v;
                    if (!Regex) return v.Replace(Text, With);
                    try { return System.Text.RegularExpressions.Regex.Replace(v, Text, With, RegexOptions.None, TimeSpan.FromMilliseconds(200)); }
                    catch (ArgumentException ex) { why = "The pattern is not valid: " + ex.Message; return null; }
                    catch (RegexMatchTimeoutException) { why = "The pattern took too long."; return null; }
                case EditOp.Add:
                case EditOp.Multiply:
                    if (!SplitNumber(v, out var lead, out var number, out var tail, out var decimals)) { why = "'" + v + "' is not a number."; return null; }
                    var result = Op == EditOp.Add ? number + Number : number * Number;
                    int max = Op == EditOp.Add ? Math.Max(decimals, Decimals(Number)) : Math.Min(6, decimals + Decimals(Number));
                    return lead + Show(result, decimals, max) + tail;
            }
            return v;
        }

        /// <summary>At least <paramref name="min"/> decimals (as the value had), at most <paramref name="max"/>, no trailing zeros beyond min.</summary>
        private static string Show(double value, int min, int max)
        {
            var s = Math.Round(value, max).ToString("F" + max.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            int dot = s.IndexOf('.');
            if (dot < 0) return s;
            int keep = s.Length;
            while (keep > dot + 1 + min && s[keep - 1] == '0') keep--;
            if (keep == dot + 1) keep = dot;
            return s.Substring(0, keep);
        }

        private static int Decimals(double d)
        {
            var s = d.ToString("R", CultureInfo.InvariantCulture);
            int dot = s.IndexOf('.');
            return dot < 0 ? 0 : Math.Min(6, s.Length - dot - 1);
        }

        private static readonly Regex NumberPart = new Regex(@"^(?<lead>[^\d\-+.]*)(?<num>[-+]?\d+(?:[.,]\d+)?)(?<tail>.*)$", RegexOptions.Compiled);

        /// <summary>Split "3200.5 mm" into "", 3200.5, " mm". False when there is no number.</summary>
        public static bool SplitNumber(string text, out string lead, out double number, out string tail, out int decimals)
        {
            lead = tail = string.Empty;
            number = 0;
            decimals = 0;
            var m = NumberPart.Match(text.Trim());
            if (!m.Success) return false;
            var num = m.Groups["num"].Value.Replace(',', '.');
            if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return false;
            int dot = num.IndexOf('.');
            decimals = dot < 0 ? 0 : num.Length - dot - 1;
            lead = m.Groups["lead"].Value;
            tail = m.Groups["tail"].Value;
            // "3 1/2"" and feet-inches are left alone: arithmetic on them is a trap.
            if (tail.IndexOf('\'') >= 0 || tail.IndexOf('/') >= 0) return false;
            return true;
        }

        public static bool LooksNumeric(string? text) => text != null && Numbers.TryParse(text, out _);
    }
}
