using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Windows.Controls;

namespace CamelRoots.UI
{
    /// <summary>A read-only grid over plain rows of text, the first row as headers or as A, B, C….</summary>
    internal static class RowsGrid
    {
        public static DataGrid Make()
        {
            var g = Ui.Grid();
            g.AutoGenerateColumns = false;
            g.HeadersVisibility = DataGridHeadersVisibility.Column;
            return g;
        }

        public static void Fill(DataGrid g, IReadOnlyList<string?[]> rows, bool firstRowIsHeader, int maxRows = 500)
        {
            int cols = 0;
            foreach (var r in rows) cols = Math.Max(cols, r.Length);
            var data = new DataTable();
            g.Columns.Clear();
            for (int c = 0; c < cols; c++)
            {
                data.Columns.Add("c" + c.ToString(CultureInfo.InvariantCulture), typeof(string));
                var header = firstRowIsHeader && rows.Count > 0 && c < rows[0].Length && !string.IsNullOrEmpty(rows[0][c]) ? rows[0][c]! : Letter(c);
                g.Columns.Add(new DataGridTextColumn
                {
                    Header = header,
                    Binding = new System.Windows.Data.Binding("[c" + c.ToString(CultureInfo.InvariantCulture) + "]"),
                    Width = DataGridLength.Auto,
                    MinWidth = 50,
                    MaxWidth = 320,
                });
            }
            for (int r = firstRowIsHeader ? 1 : 0; r < rows.Count && data.Rows.Count < maxRows; r++)
            {
                var values = new object[cols];
                for (int c = 0; c < cols; c++) values[c] = c < rows[r].Length ? (object?)rows[r][c] ?? DBNull.Value : DBNull.Value;
                data.Rows.Add(values);
            }
            g.ItemsSource = data.DefaultView;
        }

        public static string Letter(int c)
        {
            var s = "";
            for (c++; c > 0; c = (c - 1) / 26) s = (char)('A' + (c - 1) % 26) + s;
            return s;
        }
    }
}
