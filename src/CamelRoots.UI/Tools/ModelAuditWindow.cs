using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Audit;
using CamelRoots.Model;
using CamelRoots.UI;
using Microsoft.Win32;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Model Audit: one look at what makes a model heavy or untidy. Unused families and types
    /// (purge them), views on no sheet (delete them), and warnings grouped by text (select the
    /// elements behind them). Everything can be saved as one Excel report.
    /// </summary>
    internal sealed partial class ModelAuditWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly ObservableCollection<PickRow<PurgeTarget>> _unused = new ObservableCollection<PickRow<PurgeTarget>>();
        private readonly ObservableCollection<PickRow<LooseView>> _views = new ObservableCollection<PickRow<LooseView>>();
        private readonly ObservableCollection<PickRow<WarningGroup>> _warnings = new ObservableCollection<PickRow<WarningGroup>>();
        // One summary per tab (an element has one parent), all kept current.
        private readonly List<TextBlock> _summaries = new List<TextBlock>();
        private AuditResult _result = new AuditResult();

        public ModelAuditWindow(IModel model, IntPtr owner)
            : base("Model Audit", "Unused families, loose views and warnings in one report", "Fam.Model", Glyphs.ModelAudit, owner, 1100, 680)
        {
            _model = model;
            Run();
            AddTab("Unused families", () => Tab(Widgets.TickList("Unused families and types", _unused, null, out _, "", showDetail: true, detailHeader: "Category"),
                "Families with no placed instance go whole; in families that are used, only the unused types go. " +
                "In-place families, profiles, title blocks, tags and railing parts are left out, because they are used without placed instances."));
            AddTab("Views on no sheet", () => Tab(Widgets.TickList("Views on no sheet", _views, null, out _, "", showDetail: true, detailHeader: "Kind"),
                "Working views often belong here on purpose. Tick only the ones you are sure of: their annotation and dependent views go with them."));
            AddTab("Warnings", () => Tab(Widgets.TickList("Warnings", _warnings, null, out _, "Count"),
                "Warnings with the same text are grouped. Tick groups and select their elements to fix them in Revit."));

            AddAction(Ui.Button("Save report…", SaveReport, glyph: Glyphs.Save, tip: "Save every finding as an Excel workbook"));
            AddAction(Ui.Button("Purge ticked", Purge, Weight.Danger, Glyphs.Bin, "Delete the ticked families and types"), 0);
            AddAction(Ui.Button("Delete ticked views", DeleteViews, Weight.Danger, Glyphs.Bin, "Delete the ticked views"), 1);
            AddAction(Ui.Button("Select elements", SelectWarned, Weight.Primary, Glyphs.Find, "Select the elements of the ticked warnings in Revit"), 2);
        }

        private UIElement Tab(FrameworkElement list, string note)
        {
            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("This model"));
            var summary = Ui.Text(SummaryText(), Ui.Body, "Text");
            summary.LineHeight = 22;
            _summaries.Add(summary);
            o.Children.Add(summary);
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("About this list"));
            o.Children.Add(Ui.Muted(note));
            return ToolWindow.DataWithOptions(list, o);
        }

        /// <summary>Read everything once. A model of any size is a few collector passes.</summary>
        private void Run()
        {
            _result = new AuditResult { Model = _model.Title, When = DateTime.Now };
            _result.Unused.AddRange(PurgePlan.Plan(_model.FamilyTypeUse()));
            foreach (var v in _model.Views())
                if (!v.IsSheet && !v.IsTemplate && v.Sheet.Length == 0) _result.LooseViews.Add(new LooseView(v.Id, v.Name, v.Kind));
            _result.Warnings.AddRange(Core.Audit.Warnings.Group(_model.Warnings()));

            _unused.Clear();
            foreach (var u in _result.Unused)
                _unused.Add(new PickRow<PurgeTarget>(u, u.WholeFamily ? u.Family + "  " + (u.Types == 1 ? Tr.T("(whole family, 1 type)") : Tr.F("(whole family, {0} types)", u.Types)) : u.Family + " : " + u.Type, u.Category));
            _views.Clear();
            foreach (var v in _result.LooseViews.OrderBy(v => v.Kind, Core.Text.NaturalComparer.Instance).ThenBy(v => v.Name, Core.Text.NaturalComparer.Instance))
                _views.Add(new PickRow<LooseView>(v, v.Name, v.Kind));
            _warnings.Clear();
            foreach (var g in _result.Warnings)
                _warnings.Add(new PickRow<WarningGroup>(g, g.Description, count: g.Count));
            foreach (var t in _summaries) t.Text = SummaryText();
            Status(SummaryText().Replace("\n", ", ") + ".");
        }

        private string SummaryText()
        {
            var c = CultureInfo.CurrentCulture;
            int families = _result.Unused.Count(u => u.WholeFamily);
            int views = _result.LooseViews.Count;
            return (families == 1 ? Tr.T("1 unused family") : Tr.F("{0} unused families", families.ToString("N0", c))) + "\n" +
                   Tr.F("{0} unused types in all", _result.UnusedTypes.ToString("N0", c)) + "\n" +
                   (views == 1 ? Tr.T("1 view on no sheet") : Tr.F("{0} views on no sheet", views.ToString("N0", c))) + "\n" +
                   Tr.F("{0} warnings of {1} kinds", _result.WarningCount.ToString("N0", c), _result.Warnings.Count.ToString("N0", c));
        }

        private void Purge()
        {
            var ticked = _unused.Where(u => u.On).Select(u => u.Item).ToList();
            if (ticked.Count == 0) { Status("Tick the families and types to purge.", Tone.Warn); return; }
            int types = ticked.Sum(t => t.Types);
            var text = Tr.F("Delete {0} families and {1} more types ({2} types in all)?", ticked.Count(t => t.WholeFamily), ticked.Count(t => !t.WholeFamily), types) + "\n\n" +
                       string.Join("\n", ticked.Take(15).Select(t => t.WholeFamily ? t.Family : t.Family + " : " + t.Type)) + (ticked.Count > 15 ? "\n…" : "") +
                       "\n\n" + Tr.T("This is one undo step in Revit.");
            if (MessageBox.Show(this, text, Tr.T("Model Audit"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            Report(_model.DeleteElements(ticked.Select(t => t.Id).ToList(), "CamelRoots purge"), "Purged");
        }

        private void DeleteViews()
        {
            var ticked = _views.Where(v => v.On).Select(v => v.Item).ToList();
            if (ticked.Count == 0) { Status("Tick the views to delete.", Tone.Warn); return; }
            var text = (ticked.Count == 1 ? Tr.T("Delete 1 view?") : Tr.F("Delete {0} views?", ticked.Count)) + "\n\n" + string.Join("\n", ticked.Take(15).Select(v => v.Name)) + (ticked.Count > 15 ? "\n…" : "") +
                       "\n\n" + Tr.T("Dependent views, and the annotation drawn in these views, go with them. This is one undo step in Revit.");
            if (MessageBox.Show(this, text, Tr.T("Model Audit"), MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            Report(_model.DeleteViews(ticked.Select(v => v.Id).ToList()), "Deleted");
        }

        private void Report(WriteResult r, string verb)
        {
            Run();
            if (r.Failures.Count == 0) Status(Tr.T(verb) + " " + r.Written + ". " + SummaryText().Replace("\n", ", ") + ".", Tone.Good);
            else
            {
                Status(Tr.F("{0} {1}; {2} could not be removed.", Tr.T(verb), r.Written, r.Failures.Count), Tone.Warn);
                _model.Report("CamelRoots Model Audit", string.Join("\n", r.Failures.Take(40)));
            }
        }

        private void SelectWarned()
        {
            var ids = _warnings.Where(w => w.On).SelectMany(w => w.Item.Elements).Distinct().ToList();
            if (ids.Count == 0) { Status("Tick the warnings whose elements you want.", Tone.Warn); return; }
            _model.Select(ids);
            Close();
        }

        private void SaveReport()
        {
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + " - Model Audit.xlsx", OverwritePrompt = true };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                using var fs = new FileStream(dlg.FileName, FileMode.Create, FileAccess.Write, FileShare.None);
                _result.Write(fs);
            }
            catch (IOException ex) { Status(Tr.F("Could not write the file. Is it open in Excel? {0}", ex.Message), Tone.Bad); return; }
            Status(Tr.F("Saved {0}.", Path.GetFileName(dlg.FileName)), Tone.Good);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch (Exception) { }
        }
    }
}
