using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Cleanup;
using CamelRoots.Core.Frame;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Model Purge: tick the kinds on the left, review the elements in the tree on the right, and clean.
    /// Cleaning asks for DELETE to be typed, because it removes views, sheets and families in one go.
    /// </summary>
    internal sealed class ModelPurgeWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly Dictionary<PurgeKind, CheckBox> _kinds = new Dictionary<PurgeKind, CheckBox>();
        private readonly CheckBox _unusedOnly, _hideUnchecked, _quiet, _deep;
        private readonly CheckTreeView _tree = new CheckTreeView();
        private readonly TextBlock _title = Ui.Text("", Ui.Body, "Text", FontWeights.SemiBold);
        private readonly Button _clean, _cleanAll;
        private List<PurgeItem> _items = new List<PurgeItem>();
        private string _search = "";

        public ModelPurgeWindow(IModel model, IntPtr owner)
            : base("Model Purge", "Unused views, sheets, templates, filters, links, images, families and styles", "Fam.Model", Glyphs.Bin, owner, 1000, 720)
        {
            _model = model;
            var side = new StackPanel();
            side.Children.Add(Ui.Eyebrow("Clean up"));
            foreach (var k in Purge.SideBar)
            {
                bool on = k != PurgeKind.Rooms && k != PurgeKind.Spaces;
                var c = Ui.Check(Purge.Label(k), on, v => Reload());
                c.Name = "kind" + k;
                c.Margin = new Thickness(0, 1, 0, 1);
                _kinds[k] = c;
                side.Children.Add(c);
            }
            _unusedOnly = Ui.Check("Show unused only", true, v => Refilter(), "Used elements are not listed, so nothing in use is deleted by mistake.");
            _hideUnchecked = Ui.Check("Hide unchecked items", false, v => Refilter(), "List only what is ticked, to review it before cleaning.");
            _quiet = Ui.Check("Suppress non-critical warnings", true, null, "Revit's warnings during the clean are dismissed; errors still show.");
            _deep = Ui.Check("Deep clean inside families", false, null, "Ticked families are kept and opened instead: their unused types, nested families and styles are purged. Takes longer.");
            _unusedOnly.Name = "unusedOnly"; _hideUnchecked.Name = "hideUnchecked"; _quiet.Name = "quiet"; _deep.Name = "deep";
            side.Children.Add(Ui.Divider());
            side.Children.Add(Ui.Eyebrow("Filter"));
            foreach (var c in new[] { _unusedOnly, _hideUnchecked }) { c.Margin = new Thickness(0, 1, 0, 1); side.Children.Add(c); }
            side.Children.Add(Ui.Divider());
            side.Children.Add(Ui.Eyebrow("Options"));
            foreach (var c in new[] { _quiet, _deep }) { c.Margin = new Thickness(0, 1, 0, 1); side.Children.Add(c); }

            var search = Ui.Search(t => { _search = t; Refilter(); }, "Search elements");
            // The count sits where the reference tool has it: left of the search, over the tree.
            _title.VerticalAlignment = VerticalAlignment.Center;
            var treeCard = Ui.Card(_tree, new Thickness(4));
            var right = Widgets.Fill(treeCard, Widgets.Toolbar(search, _title));
            _tree.Changed += Counts;

            var sideCard = Ui.Card(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = side }, new Thickness(14, 12, 14, 12));
            var body = Widgets.ColumnsSized(12, new[] { new GridLength(250), new GridLength(1, GridUnitType.Star) }, sideCard, right);
            SetBody(body);

            _cleanAll = Ui.Button("Clean All", CleanAll, glyph: Glyphs.Bin, tip: "Delete every unused element of the ticked kinds");
            _clean = Ui.Button("Clean", Clean, Weight.Danger, Glyphs.Bin, "Delete the ticked elements");
            AddAction(_cleanAll);
            AddAction(_clean);
            Reload();
        }

        private HashSet<PurgeKind> Kinds() => new HashSet<PurgeKind>(_kinds.Where(k => k.Value.IsChecked == true).Select(k => k.Key));

        private void Reload()
        {
            if (_tree == null || _unusedOnly == null) return;
            var kinds = Kinds();
            _items = _model.PurgeItems(kinds.ToList());
            _tree.Show(Purge.Tree(_items, kinds), Filter());
            Counts();
        }

        private CheckTreeFilter Filter() => Purge.Filter(_search, _unusedOnly.IsChecked == true, _hideUnchecked.IsChecked == true);

        private void Refilter()
        {
            if (_tree == null || _unusedOnly == null) return;
            _tree.UseFilter(Filter());
            Counts();
        }

        private void Counts()
        {
            int ticked = 0, total = 0;
            foreach (var r in _tree.Roots)
                foreach (var l in r.Leaves())
                    if (_tree.Filter.Shows(l)) { total++; if (l.Checked == true) ticked++; }
            _title.Text = Tr.F("Elements ({0}/{1})", ticked, total);
            _clean.IsEnabled = ticked > 0;
            _cleanAll.IsEnabled = _unusedOnly.IsChecked == true && _items.Any(i => !i.Used && !i.Locked && Kinds().Contains(i.Kind));
            Status(ticked == 0 ? Tr.T("Tick the elements to clean.") : Tr.F("{0} elements ticked. Clean asks before it deletes.", ticked));
        }

        private void CleanAll()
        {
            foreach (var r in _tree.Roots) r.SetChecked(true, n => !n.Flag);
            _tree.Refresh();
            Counts();
            Clean();
        }

        private void Clean()
        {
            var ids = _tree.Ticked();
            if (ids.Count == 0) return;
            if (ConfirmWindow(Purge.Summary(_tree.Roots, _tree.Filter)).ShowDialog() != true) return;
            Progress(0);
            var r = _model.PurgeElements(ids, _deep.IsChecked == true, _quiet.IsChecked == true, Progress);
            Progress(1);
            Reload();
            if (r.Failures.Count > 0) Status(Tr.F("Deleted {0}; {1} could not go: {2}", r.Written, r.Failures.Count, r.Failures[0]), Tone.Warn);
            else Status(Tr.F("Deleted {0} elements. Undo in Revit brings them back.", r.Written), Tone.Good);
        }

        /// <summary>The review before deleting: what goes, and a box that takes the word DELETE.</summary>
        internal Window ConfirmWindow(IReadOnlyList<string> summary)
        {
            var w = SmallWindow(440);
            var ok = Ui.Button("Delete", () => w.DialogResult = true, Weight.Danger, Glyphs.Bin);
            ok.IsEnabled = false;
            var field = Ui.Field("", Purge.ConfirmWord);
            field.TextChanged += (s, e) => ok.IsEnabled = Purge.Confirmed(field.Text);
            var list = new StackPanel { Margin = new Thickness(0, 8, 0, 10) };
            foreach (var line in summary) list.Children.Add(Ui.Text(line, Ui.Body, "Text"));
            var question = Widgets.Stack(
                Ui.Text(Tr.T("These elements will be deleted"), Ui.Body, "Text", FontWeights.SemiBold),
                list,
                Ui.Muted(Tr.F("Type {0} to confirm.", Purge.ConfirmWord)));
            field.Margin = new Thickness(0, 6, 0, 0);
            w.Content = SmallBody(w, question, field, ok);
            w.Loaded += (s, e) => field.Focus();
            return w;
        }
    }

    /// <summary>Revision Cleanup: delete revision clouds in bulk, optionally keeping their revisions on the sheets.</summary>
    internal sealed class RevisionCleanupWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly System.Collections.ObjectModel.ObservableCollection<PickRow<RevisionCloudItem>> _rows = new System.Collections.ObjectModel.ObservableCollection<PickRow<RevisionCloudItem>>();
        private readonly DataGrid _grid;
        private readonly CheckBox _keep;
        private string _search = "";

        public RevisionCleanupWindow(IModel model, IntPtr owner)
            : base("Revision Cleanup", "Delete revision clouds in bulk", "Fam.Views", Glyphs.Bin, owner, 980, 620)
        {
            _model = model;
            _grid = Ui.Grid(readOnly: false);
            _grid.Columns.Add(Ui.CheckColumn("On"));
            _grid.Columns.Add(StarCol("Revision", "Item.RevisionText"));
            _grid.Columns.Add(StarCol("Drawn in", "Item.Owner"));
            _grid.Columns.Add(StarCol("Sheet", "Item.Sheet"));
            _grid.Columns.Add(StarCol("Comments", "Item.Comments"));
            _grid.Columns.Add(Ui.Column("Mark", "Item.Mark", 70));
            _grid.ItemsSource = _rows;
            var search = Ui.Search(t => { _search = t; Fill(); }, "Search revisions, sheets and views");
            _keep = Ui.Check("Keep Revisions on Sheet", true, null, "Sheets keep showing the revision in their schedule after the clouds are gone.");
            _keep.Name = "keep";
            _keep.Margin = new Thickness(0, 8, 0, 0);
            SetBody(Widgets.Fill(_grid, Widgets.Toolbar(search,
                Ui.Button("Tick all", () => Tick(true), glyph: Glyphs.Tick),
                Ui.Button("Clear", () => Tick(false), glyph: Glyphs.Close))).WithBottom(_keep));
            AddAction(Ui.Button("Remove", Remove, Weight.Danger, Glyphs.Bin, "Delete the ticked revision clouds"));
            Fill();
        }

        // Star columns share the width; each keeps a floor so text stays readable and the grid scrolls
        // sideways instead of squeezing a column away.
        private static DataGridTextColumn StarCol(string header, string binding)
        {
            var c = Ui.Column(header, binding, 1, star: true);
            c.MinWidth = 120;
            return c;
        }

        private List<RevisionCloudItem> _all = new List<RevisionCloudItem>();

        private void Fill()
        {
            if (_all.Count == 0) _all = _model.RevisionClouds();
            var ticked = new HashSet<long>(_rows.Where(r => r.On).Select(r => r.Item.Id));
            _rows.Clear();
            foreach (var c in _all)
            {
                var text = c.RevisionText + " " + c.Owner + " " + c.Sheet + " " + c.Comments + " " + c.Mark;
                if (_search.Length > 0 && text.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var row = new PickRow<RevisionCloudItem>(c, c.RevisionText);
                row.On = ticked.Contains(c.Id);
                _rows.Add(row);
            }
            Status(Tr.F("{0} revision clouds in the model.", _all.Count));
        }

        private void Tick(bool on) { foreach (var r in _rows) r.On = on; }

        private void Remove()
        {
            var ids = _rows.Where(r => r.On).Select(r => r.Item.Id).ToList();
            if (ids.Count == 0) { Status(Tr.T("Tick the clouds to remove."), Tone.Warn); return; }
            if (!Confirm(Tr.F("Delete {0} revision clouds?", ids.Count), "Remove")) return;
            var r = _model.RemoveClouds(ids, _keep.IsChecked == true);
            _all.Clear();
            Fill();
            if (r.Failures.Count > 0) Status(r.Failures[0], Tone.Bad);
            else Status(Tr.F("Removed {0} revision clouds.", r.Written), Tone.Good);
        }
    }
}
