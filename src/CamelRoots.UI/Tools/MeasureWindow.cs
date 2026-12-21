using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;
using CamelRoots.Core.Measure;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>The measurements of this Revit session, so the window shows the last one each time it reopens.</summary>
    internal static class MeasureSession
    {
        public static readonly List<MeasureResult> Results = new List<MeasureResult>();
        public static RefPoint Origin = RefPoint.InternalOrigin;
        public static LengthUnit Unit = LengthUnit.Millimeters;
        public static int Decimals = 0;
    }

    /// <summary>
    /// Measure 3D: two points, one point's coordinates or an edge's length, in 2D and 3D views, from
    /// the internal origin, the project base point or the survey point. Picking closes the window;
    /// the command picks in Revit and opens it again with the result.
    /// </summary>
    internal sealed class MeasureWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly TextBox _length;
        private readonly ObservableCollection<CoordRow> _rows = new ObservableCollection<CoordRow>();

        /// <summary>The pick the user asked for, read by the command after the window closes.</summary>
        public MeasureMode? Requested { get; private set; }

        public MeasureWindow(IModel model, IntPtr owner)
            : base("Measure 3D", "Distances, coordinates and edge lengths", "Fam.Model", Glyphs.Measure, owner, 640, 470)
        {
            _model = model;
            MinWidth = 520;
            MinHeight = 420;
            _length = Ui.Field("", "Length");
            _length.IsReadOnly = true;
            _length.Width = 140;
            var pickRow = Widgets.Row(
                Ui.Button("Two Points", () => Pick(MeasureMode.TwoPoints), Weight.Secondary, Glyphs.Measure, "Measure between two points"),
                Ui.Button("Point", () => Pick(MeasureMode.Point), Weight.Secondary, Glyphs.Point, "Coordinates of one point"),
                Ui.Button("Edge", () => Pick(MeasureMode.Edge), Weight.Secondary, Glyphs.Edge, "Length of an edge"),
                _length,
                Ui.Button("Copy", Copy, Weight.Secondary, Glyphs.Copy, "Copy the result to the clipboard"),
                Ui.Button("Export", ExportExcel, Weight.Secondary, Glyphs.Table, "Export every measurement of this session to Excel"));
            pickRow.Margin = new Thickness(0, 0, 0, 10);

            var grid = Ui.Grid();
            grid.ItemsSource = _rows;
            grid.Columns.Add(Ui.Column("", nameof(CoordRow.Name), 60));
            grid.Columns.Add(Ui.Column("X", nameof(CoordRow.X), star: true));
            grid.Columns.Add(Ui.Column("Y", nameof(CoordRow.Y), star: true));
            grid.Columns.Add(Ui.Column("Z", nameof(CoordRow.Z), star: true));
            grid.Height = 26 * 4 + 4;
            grid.VerticalAlignment = VerticalAlignment.Top;

            var origin = Ui.Segments(new[] { "Internal Origin", "Project Base Point", "Survey Point" }, (int)MeasureSession.Origin,
                i => { MeasureSession.Origin = (RefPoint)i; Show(); });
            var units = Ui.Combo(Enum.GetValues(typeof(LengthUnit)).Cast<LengthUnit>().Select(MeasureCalc.UnitName), MeasureCalc.UnitName(MeasureSession.Unit),
                s => { MeasureSession.Unit = Enum.GetValues(typeof(LengthUnit)).Cast<LengthUnit>().First(u => MeasureCalc.UnitName(u) == s); Show(); }, 140);
            var decimals = Ui.Combo(new[] { "0", "1", "2", "3", "4" }, MeasureSession.Decimals.ToString(CultureInfo.InvariantCulture),
                s => { MeasureSession.Decimals = int.Parse(s, CultureInfo.InvariantCulture); Show(); }, 70);
            var unitsField = Ui.Labelled("Units", units, 56);
            if (unitsField is FrameworkElement uf) uf.Margin = new Thickness(0, 0, 24, 0);
            var unitRow = Widgets.Row(unitsField, Ui.Labelled("Decimals", decimals, 70));
            unitRow.Margin = new Thickness(0, 10, 0, 0);
            origin.Margin = new Thickness(0, 10, 0, 0);
            SetBody(Widgets.Stack(pickRow, grid, origin, unitRow));
            Show();
        }

        private void Pick(MeasureMode mode)
        {
            Requested = mode;
            DialogResult = true;
        }

        private MeasureResult? Last => MeasureSession.Results.Count == 0 ? null : MeasureSession.Results[MeasureSession.Results.Count - 1];

        /// <summary>A result seen from the chosen origin, in the chosen unit.</summary>
        private MeasureResult Shown(MeasureResult r) => Shown(r, true);

        private MeasureResult Shown(MeasureResult r, bool inUnit)
        {
            double k = inUnit ? MeasureCalc.MmPerUnit(MeasureSession.Unit) : 1;
            Point3 Conv(Point3 p)
            {
                var q = _model.FromOrigin(p, MeasureSession.Origin);
                return new Point3(q.X / k, q.Y / k, q.Z / k);
            }
            bool pointless = r.EdgeLength != null && r.Pt1.X == 0 && r.Pt1.Y == 0 && r.Pt1.Z == 0 && r.Pt2 == null;
            return new MeasureResult
            {
                Pt1 = pointless ? r.Pt1 : Conv(r.Pt1),
                Pt2 = r.Pt2 == null ? (Point3?)null : Conv(r.Pt2.Value),
                EdgeLength = r.EdgeLength == null ? (double?)null : r.EdgeLength.Value / k,
            };
        }

        private new void Show()
        {
            _rows.Clear();
            var last = Last;
            if (last == null)
            {
                _length.Text = "";
                foreach (var n in new[] { "Δ", "Pt1", "Pt2" }) _rows.Add(new CoordRow(n, "", "", ""));
                Status(Tr.T("Pick two points, one point or an edge in the view."));
                return;
            }
            var r = Shown(last);
            int d = MeasureSession.Decimals;
            string N(double v) => MeasureCalc.Num(v, d);
            var len = MeasureCalc.Length(r);
            _length.Text = len == null ? "" : N(len.Value) + " " + Abbrev(MeasureSession.Unit);
            var delta = MeasureCalc.Delta(r);
            _rows.Add(delta == null ? new CoordRow("Δ", "", "", "") : new CoordRow("Δ", N(delta.Value.X), N(delta.Value.Y), N(delta.Value.Z)));
            bool hasPoints = !(last.EdgeLength != null && last.Pt2 == null);
            _rows.Add(hasPoints ? new CoordRow("Pt1", N(r.Pt1.X), N(r.Pt1.Y), N(r.Pt1.Z)) : new CoordRow("Pt1", "", "", ""));
            _rows.Add(r.Pt2 == null ? new CoordRow("Pt2", "", "", "") : new CoordRow("Pt2", N(r.Pt2.Value.X), N(r.Pt2.Value.Y), N(r.Pt2.Value.Z)));
            Status(Tr.F("{0} measurements in this session.", MeasureSession.Results.Count));
        }

        private static string Abbrev(LengthUnit u) => u switch
        {
            LengthUnit.Millimeters => "mm",
            LengthUnit.Centimeters => "cm",
            LengthUnit.Meters => "m",
            LengthUnit.Feet => "ft",
            _ => "in",
        };

        private void Copy()
        {
            var last = Last;
            if (last == null) return;
            try
            {
                Clipboard.SetText(MeasureCalc.ClipboardText(Shown(last, false), MeasureCalc.UnitName(MeasureSession.Unit), MeasureSession.Decimals));
                Status(Tr.T("Copied to the clipboard."), Tone.Good);
            }
            catch (System.Runtime.InteropServices.ExternalException) { Status(Tr.T("The clipboard is busy. Try again."), Tone.Warn); }
        }

        private void ExportExcel()
        {
            if (MeasureSession.Results.Count == 0) { Status(Tr.T("Measure something first."), Tone.Warn); return; }
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = "Measurements.xlsx", OverwritePrompt = true };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                var rows = MeasureCalc.Rows(MeasureSession.Results.Select(Shown));
                MeasureCalc.SaveXlsx(dlg.FileName, rows, "Lengths (" + MeasureCalc.UnitName(MeasureSession.Unit) + ")");
                Status(Tr.F("Saved {0} measurements to {1}.", MeasureSession.Results.Count, System.IO.Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (System.IO.IOException ex) { Status(Tr.F("Could not save: {0}", ex.Message), Tone.Bad); }
        }

        internal sealed class CoordRow
        {
            public CoordRow(string name, string x, string y, string z) { Name = name; X = x; Y = y; Z = z; }
            public string Name { get; }
            public string X { get; }
            public string Y { get; }
            public string Z { get; }
        }
    }
}
