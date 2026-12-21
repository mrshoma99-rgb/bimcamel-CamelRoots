using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CamelRoots.Core.Points
{
    /// <summary>Reads .pts / .xyz / .txt style ASCII point clouds.</summary>
    public static class AsciiCloud
    {
        public static List<CloudPoint> ReadFile(string path, out int skipped)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
            using (var sr = new StreamReader(fs, System.Text.Encoding.UTF8, true, 1 << 16))
                return Read(sr, out skipped);
        }

        public static List<CloudPoint> Read(TextReader reader, out int skipped)
        {
            var list = new List<CloudPoint>();
            skipped = 0;
            var v = new double[7];
            var ok = new bool[7];
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                int len = line.Length;
                int i = 0;
                while (i < len && (line[i] == ' ' || line[i] == '\t')) i++;
                if (i >= len) continue;
                char c0 = line[i];
                if (c0 == '#') continue;
                if (c0 == '/' && i + 1 < len && line[i + 1] == '/') continue;

                int n = 0;
                int pos = i;
                while (pos < len)
                {
                    char c = line[pos];
                    if (c == ' ' || c == '\t' || c == ',') { pos++; continue; }
                    int start = pos;
                    while (pos < len)
                    {
                        c = line[pos];
                        if (c == ' ' || c == '\t' || c == ',') break;
                        pos++;
                    }
                    if (n < 7) ok[n] = ParseNumber(line, start, pos, out v[n]);
                    n++;
                }
                if (n == 0) continue;
                if (n == 1 && ok[0] && IsInteger(line, i)) continue; // .pts count header
                if (n < 3 || !ok[0] || !ok[1] || !ok[2]) { skipped++; continue; }

                int color = -1;
                double intensity = -1;
                if (n == 4 || n == 5)
                {
                    if (ok[3]) intensity = v[3];
                }
                else if (n == 6)
                {
                    if (ok[3] && ok[4] && ok[5]) color = Pack(v[3], v[4], v[5]);
                }
                else if (n >= 7)
                {
                    if (ok[3]) intensity = v[3];
                    if (ok[4] && ok[5] && ok[6]) color = Pack(v[4], v[5], v[6]);
                }
                list.Add(new CloudPoint(v[0], v[1], v[2], color, intensity));
            }
            return list;
        }

        private static bool IsInteger(string s, int start)
        {
            int end = s.Length;
            while (end > start && (s[end - 1] == ' ' || s[end - 1] == '\t' || s[end - 1] == ',')) end--;
            int p = start;
            if (p < end && (s[p] == '+' || s[p] == '-')) p++;
            if (p >= end) return false;
            for (; p < end; p++) if (s[p] < '0' || s[p] > '9') return false;
            return true;
        }

        private static int Pack(double r, double g, double b) => (Byte(r) << 16) | (Byte(g) << 8) | Byte(b);

        private static int Byte(double d)
        {
            double r = Math.Round(d);
            return r < 0 ? 0 : r > 255 ? 255 : (int)r;
        }

        private static readonly double[] Pow10 =
        {
            1, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11, 1e12, 1e13, 1e14, 1e15,
        };

        /// <summary>Fast path for plain decimals; falls back to double.TryParse for anything else.</summary>
        private static bool ParseNumber(string s, int start, int end, out double value)
        {
            value = 0;
            int p = start;
            bool neg = false;
            if (p < end && (s[p] == '-' || s[p] == '+')) { neg = s[p] == '-'; p++; }
            long mant = 0;
            int digits = 0, frac = 0;
            bool dot = false, any = false;
            for (; p < end; p++)
            {
                char c = s[p];
                if (c >= '0' && c <= '9')
                {
                    any = true;
                    if (digits >= 15) goto slow;
                    if (mant != 0 || c != '0') digits++;
                    mant = mant * 10 + (c - '0');
                    if (dot) frac++;
                }
                else if (c == '.' && !dot) dot = true;
                else goto slow;
            }
            if (!any) return false;
            if (frac >= Pow10.Length) goto slow;
            double d = mant / Pow10[frac];
            value = neg ? -d : d;
            return true;
        slow:
            return double.TryParse(s.Substring(start, end - start),
                NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
