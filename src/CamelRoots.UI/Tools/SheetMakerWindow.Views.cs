using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>View List (views on each sheet) and Revision List (revisions on each sheet).</summary>
    internal sealed partial class SheetMakerWindow
    {
        private readonly ObservableCollection<SheetRow> _viewRows = new ObservableCollection<SheetRow>();
        private readonly ObservableCollection<SheetRow> _revRows = new ObservableCollection<SheetRow>();
        private bool _showExisting;

        private UIElement ViewsTab()
        {
            var search = Ui.Search(q => { _search[1] = SearchQuery.Parse(q); Refilter(); }, "Search");
            var existing = Ui.Check("Show existing sheets", _showExisting, v => { _showExisting = v; Refilter(); });
            existing.VerticalAlignment = VerticalAlignment.Center;
            var clear = Ui.Button("Clear staging", () => { foreach (var r in _all) { r.Sheet.Views.Clear(); r.Sheet.Views.AddRange(r.Sheet.OriginalViews); r.Changed(); } Counts(); }, Weight.Secondary, Glyphs.Undo, "Put back the views every sheet has in the model");
            var take = Ui.Button("Remove views from ticked", () => { foreach (var r in _viewRows.Where(r => r.On)) { r.Sheet.Views.Clear(); r.Changed(); } Counts(); }, Weight.Secondary, Glyphs.Close);
            var bar = Widgets.Toolbar(search, SetFilter(s => { _set[1] = s; Refilter(); }), existing, take, clear);

            var grid = Ui.Grid(readOnly: false);
            grid.ItemsSource = _viewRows;
            grid.Columns.Add(Ui.CheckColumn("On"));
            grid.Columns.Add(Widgets.StateColumn());
            grid.Columns.Add(ReadOnly("Sheet Number", nameof(SheetRow.Number), 120));
            grid.Columns.Add(ReadOnly("Sheet Name", nameof(SheetRow.Name), 220));
            grid.Columns.Add(ReadOnly("Template", nameof(SheetRow.Template), 120));
            grid.Columns.Add(ButtonColumn("Choose the views for this sheet", r => PickViews(r)));
            var viewsCol = ReadOnly("Views", nameof(SheetRow.ViewsText), star: true);
            viewsCol.MinWidth = 200;
            grid.Columns.Add(viewsCol);
            grid.MouseDoubleClick += (s, e) => { if (grid.SelectedItem is SheetRow r) PickViews(r); };
            var note = Ui.Muted("New sheets are listed; tick Show existing sheets to place views on the ones already in the model. Double-click a sheet, or use its … button, to choose its views. Schedules and legends can go on many sheets; other views on one.");
            note.Margin = new Thickness(0, 0, 0, 8);
            Refilter();
            return Widgets.Fill(grid, bar, note);
        }

        /// <summary>A narrow column with a … button per row.</summary>
        private static DataGridTemplateColumn ButtonColumn(string tip, Action<SheetRow> run)
        {
            var col = new DataGridTemplateColumn { Header = "", Width = new DataGridLength(44), CanUserResize = false };
            var f = new FrameworkElementFactory(typeof(Button));
            f.SetValue(ContentControl.ContentProperty, "…");
            f.SetValue(FrameworkElement.ToolTipProperty, Tr.T(tip));
            f.SetValue(Control.PaddingProperty, new Thickness(6, 0, 6, 0));
            f.SetValue(FrameworkElement.MarginProperty, new Thickness(2));
            f.SetResourceReference(Control.BackgroundProperty, "BtnBg");
            f.SetResourceReference(Control.BorderBrushProperty, "BtnBd");
            f.SetResourceReference(Control.ForegroundProperty, "Text");
            f.SetValue(Control.CursorProperty, System.Windows.Input.Cursors.Hand);
            f.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((s, e) =>
            {
                if (s is FrameworkElement b && b.DataContext is SheetRow r) run(r);
            }));
            col.CellTemplate = new DataTemplate { VisualTree = f };
            return col;
        }

        /// <summary>The views to have on a sheet, picked from every view that can go on one.</summary>
        private void PickViews(SheetRow sheet)
        {
            // Views other staged rows hold, so "Hide placed views" knows about them too.
            var onOthers = new Dictionary<long, string>();
            foreach (var r in _all.Where(r => r != sheet && !r.Sheet.IsPlaceholder && !r.Sheet.MarkedForDelete))
                foreach (var v in r.Sheet.Views) if (!_repeatable.Contains(v)) onOthers[v] = r.Number;

            var rows = new ObservableCollection<PickRow<ViewItem>>();
            var all = _views.Where(v => v.Kind != "Sheet").OrderBy(v => v.Kind).ThenBy(v => v.Name, NaturalComparer.Instance).ToList();
            string Where(ViewItem v) => onOthers.TryGetValue(v.Id, out var n) ? Tr.F("on {0}", n) : "";
            var kinds = new List<string> { Tr.T("All views") };
            kinds.AddRange(all.Select(v => v.Kind).Distinct());
            string kind = kinds[0];
            bool hidePlaced = true;
            var chosen = new HashSet<long>(sheet.Sheet.Views);
            void Fill()
            {
                foreach (var r in rows) if (r.On) chosen.Add(r.Item.Id); else chosen.Remove(r.Item.Id);
                rows.Clear();
                foreach (var v in all)
                {
                    if (kind != kinds[0] && v.Kind != kind) continue;
                    if (hidePlaced && onOthers.ContainsKey(v.Id) && !chosen.Contains(v.Id)) continue;
                    rows.Add(new PickRow<ViewItem>(v, v.Name, v.Kind + (Where(v).Length > 0 ? "  ·  " + Where(v) : "")) { On = chosen.Contains(v.Id) });
                }
            }
            Fill();
            var kindCombo = Ui.Combo(kinds, kinds[0], k => { kind = k; Fill(); }, 200);
            var hide = Ui.Check("Hide placed views", true, v => { hidePlaced = v; Fill(); });
            hide.VerticalAlignment = VerticalAlignment.Center;
            hide.Margin = new Thickness(12, 0, 0, 0);
            var list = Widgets.TickList("Views", rows, null, out _, "", showDetail: true, detailHeader: "Type");
            list.Height = 400;
            var w = SmallWindow(620);
            var ok = Ui.Button("Select", () => w.DialogResult = true, Weight.Primary);
            ok.IsDefault = true;
            var body = Widgets.Stack(Widgets.Row(kindCombo, hide), list);
            list.Margin = new Thickness(0, 8, 0, 0);
            w.Content = SmallBody(w, Ui.Text(Tr.F("Views on {0} - {1}", sheet.Number, sheet.Name), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true) return;
            foreach (var r in rows) if (r.On) chosen.Add(r.Item.Id); else chosen.Remove(r.Item.Id);
            // Keep the order views were placed in; new ones go after.
            var keep = sheet.Sheet.Views.Where(chosen.Contains).ToList();
            keep.AddRange(chosen.Where(id => !keep.Contains(id)));
            sheet.Sheet.Views.Clear();
            sheet.Sheet.Views.AddRange(keep);
            sheet.Changed();
            Counts();
        }

        // ── Revision List ────────────────────────────────────────────────────

        private UIElement RevisionsTab()
        {
            var search = Ui.Search(q => { _search[2] = SearchQuery.Parse(q); Refilter(); }, "Search");
            var add = Ui.Button("Add to ticked…", () => ReviseTicked(true), Weight.Secondary, Glyphs.Add, "Add revisions to the ticked sheets");
            var remove = Ui.Button("Remove from ticked…", () => ReviseTicked(false), Weight.Secondary, Glyphs.Close, "Take revisions off the ticked sheets. Revisions from clouds stay.");
            var clear = Ui.Button("Clear staging", () => { foreach (var r in _all) { r.Sheet.Revisions.Clear(); r.Sheet.Revisions.AddRange(r.Sheet.OriginalRevisions); r.Changed(); } Counts(); }, Weight.Secondary, Glyphs.Undo);
            var bar = Widgets.Toolbar(search, SetFilter(s => { _set[2] = s; Refilter(); }), add, remove, clear);

            var grid = Ui.Grid(readOnly: false);
            grid.ItemsSource = _revRows;
            grid.Columns.Add(Ui.CheckColumn("On"));
            grid.Columns.Add(Widgets.StateColumn());
            grid.Columns.Add(ReadOnly("Sheet Number", nameof(SheetRow.Number), 120));
            var revName = ReadOnly("Sheet Name", nameof(SheetRow.Name), 1, star: true);
            revName.MinWidth = 160;
            grid.Columns.Add(revName);
            grid.Columns.Add(ButtonColumn("Choose this sheet's revisions", r => PickRevisions(new[] { r }, null)));
            grid.Columns.Add(ReadOnly("Revisions on Sheet", nameof(SheetRow.RevisionsText), 180));
            grid.Columns.Add(ReadOnly("From clouds", nameof(SheetRow.CloudsText), 130));
            grid.Columns.Add(ReadOnly("Current Revision", "[Current Revision]", 120));
            grid.MouseDoubleClick += (s, e) => { if (grid.SelectedItem is SheetRow r) PickRevisions(new[] { r }, null); };
            var note = _revisionList.Count == 0
                ? Ui.Muted("The project has no revisions yet. Add them in Sheet Issues/Revisions, then open Sheet Maker again.")
                : Ui.Muted("Revisions a sheet shows because of a cloud on it can't be removed here: delete or change the cloud.");
            note.Margin = new Thickness(0, 0, 0, 8);
            Refilter();
            return Widgets.Fill(grid, bar, note);
        }

        private void ReviseTicked(bool add)
        {
            var sheets = _revRows.Where(r => r.On).ToList();
            if (sheets.Count == 0) { Status("Tick the sheets first.", Tone.Warn); return; }
            PickRevisions(sheets, add);
        }

        /// <summary>
        /// add null: set the sheet's revisions to the ticked ones. true or false: add or take the
        /// ticked revisions on every sheet given.
        /// </summary>
        private void PickRevisions(IReadOnlyList<SheetRow> sheets, bool? add)
        {
            var current = add == null ? new HashSet<long>(sheets[0].Sheet.Revisions) : new HashSet<long>();
            var rows = new ObservableCollection<PickRow<RevisionItem>>(_revisionList.Select(r => new PickRow<RevisionItem>(r,
                (r.Number.Length > 0 ? r.Number + " - " : "") + (r.Description.Length > 0 ? r.Description : Tr.F("Revision {0}", r.Sequence.ToString(CultureInfo.CurrentCulture))),
                r.Date + (r.Issued ? "  ·  " + Tr.T("issued") : "")) { On = current.Contains(r.Id) }));
            if (rows.Count == 0) { Status("The project has no revisions yet. Add them in Sheet Issues/Revisions first.", Tone.Warn); return; }
            var list = Widgets.TickList("Revisions", rows, null, out _, "", showDetail: true, detailHeader: "Date");
            list.Height = 300;
            var w = SmallWindow(560);
            var ok = Ui.Button(add == false ? "Remove" : add == true ? "Add" : "Select", () => w.DialogResult = true, add == false ? Weight.Danger : Weight.Primary);
            ok.IsDefault = true;
            var title = add == null ? Tr.F("Revisions on {0} - {1}", sheets[0].Number, sheets[0].Name) : Tr.F(add == true ? "Add revisions to {0} sheets" : "Remove revisions from {0} sheets", sheets.Count);
            w.Content = SmallBody(w, Ui.Text(title, Ui.Body, "Text", FontWeights.SemiBold), list, ok);
            if (w.ShowDialog() != true) return;
            var ticked = rows.Where(r => r.On).Select(r => r.Item.Id).ToList();
            var order = _revisionList.Select(r => r.Id).ToList();
            foreach (var s in sheets)
            {
                var next = new HashSet<long>(add == null ? ticked : s.Sheet.Revisions);
                if (add == true) next.UnionWith(ticked);
                if (add == false) next.ExceptWith(ticked);
                s.Sheet.Revisions.Clear();
                s.Sheet.Revisions.AddRange(order.Where(next.Contains));
                s.Changed();
            }
            Counts();
        }
    }
}
