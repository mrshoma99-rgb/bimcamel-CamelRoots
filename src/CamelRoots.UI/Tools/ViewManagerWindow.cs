using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// View Manager: every view and sheet in one list, filterable by kind and by whether it is on
    /// a sheet; open one, delete many. A second tab hides (or shows again) the selected elements
    /// in many views at once.
    /// </summary>
    internal sealed partial class ViewManagerWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly ViewList _list;
        private readonly ViewList _hideList;
        private bool _hide = true;

        public ViewManagerWindow(IModel model, IntPtr owner)
            : base("View Manager", "Views and sheets: find, open, clean up", "Fam.Views", Glyphs.ViewManager, owner)
        {
            _model = model;
            _list = new ViewList(v => true);
            _hideList = new ViewList(v => v.CanHide && !v.IsTemplate && !v.IsSheet, () => Status(HideStatus()));

            AddTab("Views and sheets", ListTab);
            AddTab("Hide elements in views", HideTab);
            AddAction(Ui.Button("Delete ticked", Delete, Weight.Danger, Glyphs.Bin, "Delete the ticked views and sheets"), 0);
            AddAction(Ui.Button("Open", Open, Weight.Primary, Glyphs.Open, "Open the highlighted view when this window closes"), 0);
            AddAction(Ui.Button("Apply", ApplyHide, Weight.Primary, Glyphs.Tick), 1);
        }

        protected override void OnTabShown(int index)
        {
            if (index == 0) Status(ListStatus());
            else Status(HideStatus());
        }

        private UIElement ListTab()
        {
            _list.Load(_model.Views());
            var ui = _list.Build("Views and sheets", showUnplaced: true);
            _list.Grid.MouseDoubleClick += (s, e) => Open();
            return ui;
        }

        private string ListStatus()
        {
            var all = _list.All.Select(r => r.View).ToList();
            int unplaced = all.Count(v => !v.IsSheet && !v.IsTemplate && v.Sheet.Length == 0 && v.Kind != "Schedule" && v.Kind != "Legend");
            return Tr.F("{0} views, {1} sheets, {2} templates. {3} views are not on a sheet.", all.Count(v => !v.IsSheet && !v.IsTemplate), all.Count(v => v.IsSheet), all.Count(v => v.IsTemplate), unplaced);
        }

        private void Open()
        {
            if (!(_list.Grid.SelectedItem is ViewRow r)) { Status("Highlight a view to open.", Tone.Warn); return; }
            if (r.View.IsTemplate) { Status("A template cannot be opened.", Tone.Warn); return; }
            _model.OpenLater(r.View.Id);
            Close();
        }

        private void Delete()
        {
            var ticked = _list.Ticked;
            if (ticked.Count == 0) { Status("Tick the views and sheets to delete.", Tone.Warn); return; }
            var text = (ticked.Count == 1 ? Tr.T("Delete 1 view or sheet?") : Tr.F("Delete {0} views and sheets?", ticked.Count)) + "\n\n" + string.Join("\n", ticked.Take(20).Select(v => v.IsSheet ? v.Sheet + " - " + v.Name : v.Name)) + (ticked.Count > 20 ? "\n…" : "") +
                       "\n\n" + Tr.T("Dependent views, and the annotation drawn in these views, go with them. You can undo this in Revit.");
            if (MessageBox.Show(this, text, Tr.T("View Manager"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            var r = _model.DeleteViews(ticked.Select(v => v.Id).ToList());
            _list.Load(_model.Views());
            if (r.Failures.Count == 0) Status(Tr.F("Deleted {0}.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Deleted {0}; {1} could not be deleted.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots View Manager", string.Join("\n", r.Failures.Take(40)));
            }
        }

        // ── Hide elements ──

        private UIElement HideTab()
        {
            _hideList.Load(_model.Views());
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Elements"));
            int n = _model.Selection.Count;
            o.Children.Add(Ui.Text(n == 0 ? Tr.T("Nothing is selected") : n == 1 ? Tr.T("1 selected element") : Tr.F("{0} selected elements", n), Ui.Body, n == 0 ? "AmberTx" : "Text", FontWeights.SemiBold));
            o.Children.Add(Ui.Muted("Select the elements in Revit before opening the tool."));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("In the ticked views"));
            o.Children.Add(Ui.Segments(new[] { "Hide", "Show again" }, 0, i => { _hide = i == 0; Status(HideStatus()); }));
            o.Children.Add(Ui.Muted("Hides the elements themselves (Hide in View > Elements), so templates and filters are left alone."));
            return ToolWindow.DataWithOptions(_hideList.Build("Views", showTemplate: true, showSheet: true), o);
        }

        private string HideStatus()
        {
            int views = _hideList.Ticked.Count, n = _model.Selection.Count;
            if (n == 0) return "Select elements in Revit first.";
            if (views == 0) return _hide ? "Tick the views to hide the selection in." : "Tick the views to show the selection in.";
            return Tr.F(_hide ? "Hide {0} elements in {1} views." : "Show {0} elements in {1} views.", n, views);
        }

        private void ApplyHide()
        {
            var views = _hideList.Ticked.Select(v => v.Id).ToList();
            if (_model.Selection.Count == 0 || views.Count == 0) { Status(HideStatus(), Tone.Warn); return; }
            var r = _model.HideInViews(_model.Selection, views, _hide);
            if (r.Failures.Count == 0) Status(Tr.F(_hide ? "Hidden in {0} views." : "Shown in {0} views.", r.Written), Tone.Good);
            else
            {
                Status(Tr.F("Done in {0} views; {1} views refused.", r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots View Manager", string.Join("\n", r.Failures.Take(40)));
            }
        }
    }
}
