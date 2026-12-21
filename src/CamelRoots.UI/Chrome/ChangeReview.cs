using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Data;

namespace CamelRoots.UI
{
    /// <summary>
    /// The two-step write: every change and every note, before anything touches the model.
    /// Returns true when the user chose to write.
    /// </summary>
    internal sealed partial class ChangeReview : ToolWindow
    {
        private sealed class ChangeLine
        {
            public string Sheet { get; set; } = "";
            public string Row { get; set; } = "";
            public string Target { get; set; } = "";
            public string Parameter { get; set; } = "";
            public string Old { get; set; } = "";
            public string New { get; set; } = "";
        }

        private sealed class NoteLine
        {
            public string Level { get; set; } = "";
            public string Where { get; set; } = "";
            public string Message { get; set; } = "";
        }

        private bool _accepted;

        private ChangeReview(ChangeSet set, IntPtr owner, IReadOnlyList<string> readNotes)
            : base("Review changes", "Nothing is written until you confirm", "Fam.Data", Glyphs.DataLink, owner, 1000, 640)
        {
            var changes = set.Changes.Select(c => new ChangeLine
            {
                Sheet = c.Table,
                Row = c.SourceRow > 0 ? c.SourceRow.ToString(CultureInfo.InvariantCulture) : "",
                Target = (c.IsType ? "Type " : "") + c.TargetId.ToString(CultureInfo.InvariantCulture) + (c.RowsAffected > 1 ? " (" + c.RowsAffected + " elements)" : ""),
                Parameter = c.Column.Name,
                Old = c.OldValue ?? "",
                New = c.NewValue,
            }).ToList();

            var notes = set.Notes
                .Where(n => n.Severity != Severity.Info)
                .Select(n => new NoteLine { Level = n.Severity.ToString(), Where = n.Table + (n.Row > 0 ? " row " + n.Row : "") + (n.Column != null ? " · " + n.Column : ""), Message = n.Message })
                .Concat(readNotes.Select(r => new NoteLine { Level = "Warning", Where = "Workbook", Message = r }))
                .ToList();
            int ignored = set.Notes.Count(n => n.Severity == Severity.Info);

            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("Sheet", "Sheet", 120));
            grid.Columns.Add(Ui.Column("Row", "Row", 50));
            grid.Columns.Add(Ui.Column("Element", "Target", 160));
            grid.Columns.Add(Ui.Column("Parameter", "Parameter", 170));
            grid.Columns.Add(Ui.Column("Now", "Old", 1, star: true));
            grid.Columns.Add(Ui.Column("Will be", "New", 1, star: true));
            grid.ItemsSource = changes;

            var summary = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            summary.Children.Add(Ui.Banner(
                changes.Count == 0 ? Tr.T("Nothing to write: every cell matches the model.") : changes.Count == 1 ? Tr.T("1 value will be written, as one undo step.") : Tr.F("{0} values will be written, as one undo step.", changes.Count),
                changes.Count == 0 ? Tone.Info : Tone.Good));
            if (set.Errors > 0) summary.Children.Add(Spaced(Ui.Banner(set.Errors == 1 ? Tr.T("1 cell cannot be written and will be skipped. See the list below.") : Tr.F("{0} cells cannot be written and will be skipped. See the list below.", set.Errors), Tone.Bad)));
            if (set.Warnings + readNotes.Count > 0) summary.Children.Add(Spaced(Ui.Banner(set.Warnings + readNotes.Count == 1 ? Tr.T("1 warning.") : Tr.F("{0} warnings.", set.Warnings + readNotes.Count), Tone.Warn)));
            if (ignored > 0) summary.Children.Add(Spaced(Ui.Banner(ignored == 1 ? Tr.T("1 edit to read-only columns was ignored.") : Tr.F("{0} edits to read-only columns were ignored.", ignored), Tone.Info)));

            UIElement body;
            var changesBlock = Widgets.Fill(grid, ToolWindow.ListHeader("Changes", Ui.Text(changes.Count.ToString(CultureInfo.InvariantCulture), Ui.Small, "Faint")));
            if (notes.Count > 0)
            {
                var noteGrid = Ui.Grid();
                noteGrid.Columns.Add(Ui.Column("", "Level", 70));
                noteGrid.Columns.Add(Ui.Column("Where", "Where", 220));
                noteGrid.Columns.Add(Ui.Column("What", "Message", 1, star: true));
                noteGrid.ItemsSource = notes;
                var split = new Grid();
                split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
                split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
                split.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                Grid.SetRow(changesBlock, 0);
                var notesBlock = Widgets.Fill(noteGrid, ToolWindow.ListHeader("Notes", Ui.Text(notes.Count.ToString(CultureInfo.InvariantCulture), Ui.Small, "Faint")));
                Grid.SetRow(notesBlock, 2);
                split.Children.Add(changesBlock);
                split.Children.Add(notesBlock);
                body = split;
            }
            else body = changesBlock;

            SetBody(Widgets.Fill(body, summary));

            AddAction(Ui.Button("Cancel", () => { _accepted = false; Close(); }));
            var write = AddAction(Ui.Button(changes.Count == 0 ? "Nothing to write" : changes.Count == 1 ? Tr.T("Write 1 change") : Tr.F("Write {0} changes", changes.Count), () => { _accepted = true; Close(); }, Weight.Primary, Glyphs.Tick));
            write.IsEnabled = changes.Count > 0;
        }

        private static UIElement Spaced(FrameworkElement e)
        {
            e.Margin = new Thickness(0, 6, 0, 0);
            return e;
        }

        public static bool Confirm(ChangeSet set, Window owner, IReadOnlyList<string>? readNotes = null)
        {
            var w = new ChangeReview(set, IntPtr.Zero, readNotes ?? Array.Empty<string>()) { Owner = owner };
            w.ShowDialog();
            return w._accepted;
        }
    }
}
