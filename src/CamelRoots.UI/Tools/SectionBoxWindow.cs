using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CamelRoots.Core.Text;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Section Box: a section box around the selection, grown by an offset, in a chosen 3D view
    /// or a copy of it, with the selection isolated if wanted. A small window, as the tool is
    /// one step; its choices are kept for next time.
    /// </summary>
    internal sealed class SectionBoxWindow : ToolWindow
    {
        private readonly IModel _model;
        private readonly List<KeyValuePair<string, long>> _views;
        private readonly string _unit;
        private readonly UserSettings _settings = UserSettings.Load();
        private readonly ComboBox _view;
        private readonly TextBox _offset, _copyName;
        private readonly CheckBox _copy, _isolate, _close;

        public SectionBoxWindow(IModel model, IntPtr owner)
            : base("Section Box", "A section box around the selection", "Fam.Inspect", Glyphs.SectionBox, owner, 520, 560)
        {
            _model = model;
            _views = model.ThreeDViews();
            _unit = model.LengthUnit;

            var names = _views.Select(v => v.Key).ToList();
            string last = _settings.Get("sectionbox.view", "{3D}");
            _view = Ui.Combo(names, names.Contains(last) ? last : names.FirstOrDefault(), v => SuggestName());
            System.Windows.Automation.AutomationProperties.SetName(_view, "Select 3D View");
            double mm = double.TryParse(_settings.Get("sectionbox.offset", "300"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v0) ? v0 : 300;
            _offset = Ui.Field(LengthText.Show(mm, _unit));
            _offset.TextChanged += (s, e) => Check();
            _copy = Ui.Check("Duplicate Selected View", _settings.Get("sectionbox.copy") == "1", on => { _copyName!.IsEnabled = on; SuggestName(); Check(); }, "Make a copy of the 3D view first and box that, leaving the original as it is");
            _copyName = Ui.Field("", "Duplicate View Name");
            _copyName.IsEnabled = _copy.IsChecked == true;
            _copyName.Margin = new Thickness(24, 4, 0, 10);
            _isolate = Ui.Check("Isolate Selected Elements", _settings.Get("sectionbox.isolate") == "1", null, "Temporary isolate of the selection in the boxed view");
            if (model.SelectionIsOnlyLinks)
            {
                _isolate.IsChecked = false;
                _isolate.IsEnabled = false;
                _isolate.ToolTip = Tr.T("Only linked models are selected, and Revit isolates a link only as a whole.");
            }
            _close = Ui.Check("Close after applying", _settings.Get("sectionbox.close", "1") == "1");
            SuggestName();

            var body = Widgets.Stack(
                Ui.Eyebrow("Select 3D View"), _view,
                Ui.Divider(),
                Ui.Eyebrow(Tr.F("Offset buffer from selection bounding box ({0})", _unit)), _offset,
                Ui.Muted("Type a length as in Revit, with or without a unit, such as 300, 0.3 m or 1' 6\". Without a unit it is in project units."),
                Ui.Divider(),
                _copy, _copyName, _isolate, _close);
            body.Margin = new Thickness(0, 4, 0, 0);
            foreach (var c in new FrameworkElement[] { _isolate, _close }) c.Margin = new Thickness(0, 4, 0, 6);
            SetBody(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = body });
            AddAction(Ui.Button("Apply", Apply, Weight.Primary, Glyphs.SectionBox, "Box the selection"));
            Check();
        }

        private void SuggestName()
        {
            if (_copy.IsChecked != true || !(_view.SelectedItem is string name)) return;
            var taken = new HashSet<string>(_views.Select(v => v.Key), StringComparer.OrdinalIgnoreCase);
            string pick = "";
            for (int i = 1; i < 1000; i++)
            {
                pick = name + " Copy " + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                if (!taken.Contains(pick)) break;
            }
            _copyName.Text = pick;
        }

        private void Check()
        {
            int n = _model.Selection.Count;
            if (n == 0) { Status("Select the elements to box in Revit, then open the tool again.", Tone.Warn); return; }
            if (_views.Count == 0) { Status("The project has no 3D view. Open the default 3D view once, then try again.", Tone.Warn); return; }
            if (LengthText.ToMm(_offset.Text, _unit) == null) { Status("The offset is not a length.", Tone.Warn); return; }
            Status(Tr.F("Selected elements {0}", n));
        }

        private void Apply()
        {
            var mm = LengthText.ToMm(_offset.Text, _unit);
            var view = _views.FirstOrDefault(v => v.Key == _view.SelectedItem as string);
            if (_model.Selection.Count == 0 || view.Key == null || mm == null || mm < 0) { Check(); return; }
            string copy = _copy.IsChecked == true ? _copyName.Text.Trim() : "";
            if (_copy.IsChecked == true && copy.Length == 0) { Status("Name the copy of the view.", Tone.Warn); return; }
            Save(view.Key, mm.Value);
            var r = _model.SectionBox(view.Value, mm.Value, copy, _isolate.IsChecked == true);
            if (r.Written == 0) { Status(r.Failures.FirstOrDefault() ?? "The section box could not be made.", Tone.Bad); return; }
            if (r.Failures.Count > 0) _model.Report("CamelRoots Section Box", string.Join("\n", r.Failures));
            if (_close.IsChecked == true) Close();
            else Status(copy.Length > 0 ? Tr.F("Boxed in {0}.", copy) : Tr.F("Boxed in {0}.", view.Key), Tone.Good);
        }

        private void Save(string view, double mm)
        {
            _settings.Set("sectionbox.view", view);
            _settings.Set("sectionbox.offset", mm.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _settings.Set("sectionbox.copy", _copy.IsChecked == true ? "1" : "0");
            _settings.Set("sectionbox.isolate", _isolate.IsChecked == true ? "1" : "0");
            _settings.Set("sectionbox.close", _close.IsChecked == true ? "1" : "0");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(UserSettings.DefaultPath)!);
                File.WriteAllText(UserSettings.DefaultPath, _settings.Write());
            }
            catch (Exception) { }
        }

        internal void DemoCopy()
        {
            _copy.IsChecked = true;
            _isolate.IsChecked = true;
        }
    }
}
