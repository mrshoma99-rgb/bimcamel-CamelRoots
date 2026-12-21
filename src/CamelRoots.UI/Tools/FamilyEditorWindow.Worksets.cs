using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using CamelRoots.Core.Families;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Text;
using CamelRoots.Core.Xlsx;
using CamelRoots.Model;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    // Worksets: put elements of chosen categories on worksets by hand or by saved rules.
    // Health: open each loadable family once and report its warnings, errors and file size.
    internal sealed partial class FamilyEditorWindow
    {
        private sealed class WsRow : Notify
        {
            private bool _on;
            private string _workset;
            public WsRow(WorksetRow r, string workset) { Item = r; Original = _workset = workset; }
            public WorksetRow Item { get; }
            public string Original { get; private set; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string Category => Item.Category;
            public string Family => Item.Family;
            public string Type => Item.Type;
            public string Level => Item.Level;
            public string Workset { get => _workset; set { Set(ref _workset, value); Raise(nameof(State)); } }
            public StageState State => _workset != Original ? StageState.Modified : StageState.Unchanged;
            public void Accept() { Original = _workset; Raise(nameof(State)); }
        }

        private Scope _wsScope = Scope.WholeModel;
        private readonly ObservableCollection<PickRow<CategoryInfo>> _wsCats = new ObservableCollection<PickRow<CategoryInfo>>();
        private readonly List<WsRow> _wsAll = new List<WsRow>();
        private readonly ObservableCollection<WsRow> _wsRows = new ObservableCollection<WsRow>();
        private readonly ObservableCollection<string> _wsNames = new ObservableCollection<string>();
        private readonly ObservableCollection<WorksetRule> _rules = new ObservableCollection<WorksetRule>();
        private List<KeyValuePair<string, long>> _worksets = new List<KeyValuePair<string, long>>();

        private UIElement WorksetsTab()
        {
            if (!_model.IsWorkshared)
                return Ui.Banner(Tr.T("This model is not workshared, so it has no worksets. Turn on worksharing in Revit (Collaborate > Worksets) to use this tab."), Tone.Info, dismissable: false);
            LoadWorksetNames();
            var scope = Widgets.ScopeRow(Scope.WholeModel, s => { _wsScope = s; LoadWsCategories(); });
            LoadWsCategories();
            var cats = Widgets.TickList("Categories", _wsCats, LoadWsRows, out _, "Elements", hideUnchecked: true);

            var manage = Ui.Button("Manage Worksets", ManageWorksets, Weight.Secondary, Glyphs.Pencil);
            var newRule = Ui.Button("New Rule", NewRule, Weight.Secondary, Glyphs.Add);
            var rulesMenu = Widgets.MenuButton("Rules", Glyphs.Folder, ("Open Rules", OpenRules), ("Save Rules", SaveRules), ("Apply Rules to ticked", () => RunRules(true)), ("Apply Rules to all", () => RunRules(false)));
            var refresh = Ui.Button("Refresh", LoadWsRows, Weight.Quiet, Glyphs.Undo, "Read the elements and worksets again");
            var all = Ui.Button("All", () => { foreach (var r in _wsRows) r.On = true; }, Weight.Quiet);
            var none = Ui.Button("None", () => { foreach (var r in _wsRows) r.On = false; }, Weight.Quiet);
            var bar = Widgets.Toolbar(null, manage, newRule, rulesMenu, refresh, all, none);

            var g = Ui.Grid(readOnly: false);
            g.ItemsSource = _wsRows;
            g.Columns.Add(Ui.CheckColumn("On"));
            g.Columns.Add(Widgets.StateColumn());
            g.Columns.Add(ReadOnlyCol("Category", nameof(WsRow.Category), 120));
            g.Columns.Add(ReadOnlyCol("Family Name", nameof(WsRow.Family), star: true, min: 140));
            g.Columns.Add(ReadOnlyCol("Type Name", nameof(WsRow.Type), star: true, min: 120));
            g.Columns.Add(ReadOnlyCol("Level", nameof(WsRow.Level), 80));
            g.Columns.Add(new DataGridComboBoxColumn
            {
                Header = Tr.T("Workset"),
                ItemsSource = _wsNames,
                SelectedItemBinding = new System.Windows.Data.Binding(nameof(WsRow.Workset)) { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged },
                Width = 160,
                ElementStyle = Ui.CenteredCombo(),
            });
            g.BeginningEdit += (s, e) => { if (e.Row.Item is WsRow r && r.Item.ReadOnly) e.Cancel = true; };
            g.CellEditEnding += (s, e) => Dispatcher.BeginInvoke(new Action(CountWs), System.Windows.Threading.DispatcherPriority.Background);

            var rules = new ListBox { ItemsSource = _rules, DisplayMemberPath = null, MinHeight = 50, MaxHeight = 140, BorderThickness = new Thickness(1) };
            rules.ItemTemplate = RuleTemplate();
            rules.SetResourceReference(Control.BorderBrushProperty, "Bd");
            rules.SetResourceReference(Control.BackgroundProperty, "Card");
            var removeRule = Ui.Button("Remove", () => { if (rules.SelectedItem is WorksetRule r) _rules.Remove(r); }, Weight.Quiet, Glyphs.Bin);
            var rulesPanel = Widgets.Fill(rules, ToolWindow.ListHeader("Rules", Ui.Text("", Ui.Small, "Faint"), removeRule));
            DockPanel.SetDock(rulesPanel, Dock.Bottom);
            rulesPanel.Margin = new Thickness(0, 10, 0, 0);
            var right = new DockPanel();
            right.Children.Add(rulesPanel);
            right.Children.Add(Widgets.Fill(g, bar));
            return Widgets.Fill(Widgets.ColumnsSized(12, new[] { new GridLength(280), new GridLength(1, GridUnitType.Star) }, cats, right), scope);
        }

        private static DataTemplate RuleTemplate()
        {
            var f = new FrameworkElementFactory(typeof(TextBlock));
            f.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding { Converter = new RuleText() });
            f.SetValue(TextBlock.MarginProperty, new Thickness(4, 2, 4, 2));
            f.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            return new DataTemplate { VisualTree = f };
        }

        private sealed class RuleText : System.Windows.Data.IValueConverter
        {
            public object Convert(object value, Type t, object p, CultureInfo c)
            {
                if (!(value is WorksetRule r)) return "";
                string op = r.Op == RuleOp.Contains ? Tr.T("contains") : r.Op == RuleOp.NotEqualsTo ? Tr.T("is not") : Tr.T("is");
                string what = r.Field.Length == 0 ? Tr.T("every element") : Tr.T(r.Field) + " " + op + " \u201c" + r.Value + "\u201d";
                return (r.Category.Length > 0 ? r.Category : Tr.T("Any category")) + ": " + what + "  \u2192  " + r.Workset;
            }
            public object ConvertBack(object v, Type t, object p, CultureInfo c) => System.Windows.Data.Binding.DoNothing;
        }

        private void LoadWorksetNames()
        {
            _worksets = _model.Worksets();
            _wsNames.Clear();
            foreach (var w in _worksets) _wsNames.Add(w.Key);
        }

        private void LoadWsCategories()
        {
            var keep = new HashSet<long>(_wsCats.Where(c => c.On).Select(c => c.Item.Id));
            _wsCats.Clear();
            foreach (var c in _model.Categories(_wsScope, false).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
                _wsCats.Add(new PickRow<CategoryInfo>(c, c.Name, "", c.Count) { On = keep.Contains(c.Id) });
            LoadWsRows();
        }

        private void LoadWsRows()
        {
            var cats = _wsCats.Where(c => c.On).Select(c => c.Item.Id).ToList();
            _wsAll.Clear();
            _wsRows.Clear();
            if (cats.Count > 0)
            {
                var names = _worksets.ToDictionary(w => w.Value, w => w.Key);
                foreach (var r in _model.ElementWorksets(_wsScope, cats))
                {
                    var row = new WsRow(r, names.TryGetValue(r.Workset, out var n) ? n : "");
                    _wsAll.Add(row);
                    _wsRows.Add(row);
                }
            }
            CountWs();
        }

        private void CountWs()
        {
            if (_shownTab != 3) return;
            int changed = _wsAll.Count(r => r.State == StageState.Modified);
            Status(_wsCats.All(c => !c.On) ? Tr.T("Tick the categories to list their elements.") : Tr.F("Elements {0}", _wsRows.Count) + " · " + Tr.F("Modified {0}", changed));
        }

        private void ManageWorksets()
        {
            var w = SmallWindow(420);
            var list = new ListBox { ItemsSource = _wsNames.ToList(), Height = 220 };
            list.SetResourceReference(Control.BackgroundProperty, "Card");
            list.SetResourceReference(Control.ForegroundProperty, "Text");
            var add = Ui.Button("New", () =>
            {
                var name = Ask("Name of the new workset", "");
                if (string.IsNullOrWhiteSpace(name)) return;
                var r = _model.CreateWorkset(name!.Trim());
                if (r.Failures.Count > 0) Status(r.Failures[0], Tone.Warn);
                LoadWorksetNames();
                list.ItemsSource = _wsNames.ToList();
            }, Weight.Secondary, Glyphs.Add);
            var rename = Ui.Button("Rename", () =>
            {
                if (!(list.SelectedItem is string old)) return;
                var name = Ask("New name of the workset", old);
                if (string.IsNullOrWhiteSpace(name) || name == old) return;
                var id = _worksets.First(x => x.Key == old).Value;
                var r = _model.RenameWorkset(id, name!.Trim());
                if (r.Failures.Count > 0) Status(r.Failures[0], Tone.Warn);
                LoadWorksetNames();
                foreach (var row in _wsAll.Where(x => x.Workset == old)) row.Workset = name!.Trim();
                list.ItemsSource = _wsNames.ToList();
            }, Weight.Secondary, Glyphs.Rename);
            var ok = Ui.Button("Close", () => w.DialogResult = true, Weight.Primary);
            w.Content = SmallBody(w, Ui.Text(Tr.T("Worksets"), Ui.Body, "Text", FontWeights.SemiBold), Widgets.Stack(list, Widgets.Row(add, rename)), ok);
            w.ShowDialog();
        }

        private static readonly string[] RuleFields = { "Family Name", "Type Name", "Level" };

        private void NewRule()
        {
            var cats = new List<string> { Tr.T("Any category") };
            cats.AddRange(_wsCats.Where(c => c.On).Select(c => c.Item.Name));
            var cat = Ui.Combo(cats, cats[cats.Count > 1 ? 1 : 0]);
            var fields = new List<string> { Tr.T("Every element") };
            fields.AddRange(RuleFields.Select(Tr.T));
            var field = Ui.Combo(fields, fields[1]);
            var ops = new[] { "Equals To", "Not Equals To", "Contains" };
            var op = Ui.Combo(ops.Select(Tr.T).ToList(), Tr.T(ops[2]));
            var value = Ui.Field("", "Value");
            var ws = Ui.Combo(_wsNames.ToList(), _wsNames.FirstOrDefault());
            var w = SmallWindow(460);
            var ok = Ui.Button("Add Rule", () => w.DialogResult = true, Weight.Primary);
            var body = Widgets.Stack(Ui.Labelled("Category", cat, 100), Ui.Labelled("Field", field, 100), Ui.Labelled("Condition", op, 100), Ui.Labelled("Value", value, 100), Ui.Labelled("Workset", ws, 100));
            w.Content = SmallBody(w, Ui.Text(Tr.T("New workset rule"), Ui.Body, "Text", FontWeights.SemiBold), body, ok);
            if (w.ShowDialog() != true || !(ws.SelectedItem is string wsName)) return;
            int fi = field.SelectedIndex;
            _rules.Add(new WorksetRule
            {
                Category = cat.SelectedIndex <= 0 ? "" : (string)cat.SelectedItem,
                Field = fi <= 0 ? "" : RuleFields[fi - 1],
                Op = (RuleOp)Math.Max(0, op.SelectedIndex),
                Value = value.Text.Trim(),
                Workset = wsName,
            });
        }

        private static string RulesFolder => Path.Combine(Path.GetDirectoryName(UserSettings.DefaultPath)!, "Workset rules");

        private void SaveRules()
        {
            if (_rules.Count == 0) { Status("There are no rules to save.", Tone.Warn); return; }
            Directory.CreateDirectory(RulesFolder);
            var dlg = new SaveFileDialog { Filter = "CamelRoots workset rules (*.txt)|*.txt", InitialDirectory = RulesFolder, FileName = "Workset rules.txt" };
            if (dlg.ShowDialog(this) != true) return;
            try { File.WriteAllText(dlg.FileName, WorksetRules.Write(_rules)); Status(Tr.F("Saved {0} rules.", _rules.Count), Tone.Good); }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }

        private void OpenRules()
        {
            Directory.CreateDirectory(RulesFolder);
            var dlg = new OpenFileDialog { Filter = "CamelRoots workset rules (*.txt)|*.txt", InitialDirectory = RulesFolder };
            if (dlg.ShowDialog(this) != true) return;
            _rules.Clear();
            foreach (var r in WorksetRules.Read(SafeRead(dlg.FileName))) _rules.Add(r);
            var missing = _rules.Select(r => r.Workset).Distinct().Where(n => !_wsNames.Contains(n)).ToList();
            Status(missing.Count == 0 ? Tr.F("Opened {0} rules.", _rules.Count) : Tr.F("Opened {0} rules; these worksets are not in this model: {1}.", _rules.Count, string.Join(", ", missing)), missing.Count == 0 ? Tone.Good : Tone.Warn);
        }

        private void RunRules(bool tickedOnly)
        {
            if (_rules.Count == 0) { Status("Add or open a rule first.", Tone.Warn); return; }
            int n = 0;
            foreach (var r in _wsRows.Where(r => !tickedOnly || r.On))
            {
                if (r.Item.ReadOnly) continue;
                var fields = new Dictionary<string, string> { ["Family Name"] = r.Family, ["Type Name"] = r.Type, ["Level"] = r.Level };
                var ws = WorksetRules.Pick(_rules, r.Category, fields);
                if (ws != null && _wsNames.Contains(ws) && ws != r.Workset) { r.Workset = ws; n++; }
            }
            Status(Tr.F("Rules moved {0} elements. Apply writes them.", n), n > 0 ? Tone.Good : Tone.Neutral);
        }

        private void ApplyWorksets()
        {
            var ids = _worksets.ToDictionary(w => w.Key, w => w.Value);
            var changed = _wsAll.Where(r => r.State == StageState.Modified && ids.ContainsKey(r.Workset)).ToList();
            if (changed.Count == 0) { Status("Nothing to apply: no workset changed.", Tone.Warn); return; }
            var r = _model.SetWorksets(changed.Select(x => new KeyValuePair<long, long>(x.Item.Id, ids[x.Workset])).ToList());
            foreach (var x in changed) x.Accept();
            Finish("Worksets", r, "Moved {0} elements.");
            CountWs();
        }

        // ── Health ──

        private sealed class HealthRow : Notify
        {
            private string _size = "", _status = "", _messages = "";
            public HealthRow(FamilyTypeRow t) { Item = t; }
            public FamilyTypeRow Item { get; }
            public string Family => Item.Family;
            public string Type => Item.Type;
            public string Category => Item.Category;
            public string Size { get => _size; set => Set(ref _size, value); }
            public string Status { get => _status; set => Set(ref _status, value); }
            public string Messages { get => _messages; set => Set(ref _messages, value); }
            public HealthStatus Result { get; set; }
        }

        private readonly ObservableCollection<HealthRow> _health = new ObservableCollection<HealthRow>();
        private bool _cancelHealth;

        private UIElement HealthTab()
        {
            foreach (var t in _model.FamilyTypes(Scope.WholeModel, false).Where(t => t.Kind == FamilyKind.Loadable)
                .OrderBy(t => t.Family, StringComparer.CurrentCultureIgnoreCase).ThenBy(t => t.Type, StringComparer.CurrentCultureIgnoreCase))
                _health.Add(new HealthRow(t));
            var run = Ui.Button("Run Health Check", RunHealth, Weight.Secondary, Glyphs.Find, "Open each family once and check it");
            var cancel = Ui.Button("Cancel", () => _cancelHealth = true, Weight.Quiet);
            var excel = Ui.Button("Export to Excel", ExportHealth, Weight.Secondary, Glyphs.Table);
            var bar = Widgets.Toolbar(null, run, cancel, excel);
            var g = Ui.Grid();
            g.ItemsSource = _health;
            g.Columns.Add(ReadOnlyCol("Family Name", nameof(HealthRow.Family), star: true, min: 140));
            g.Columns.Add(ReadOnlyCol("Type Name", nameof(HealthRow.Type), star: true, min: 120));
            g.Columns.Add(ReadOnlyCol("Category", nameof(HealthRow.Category), 120));
            g.Columns.Add(ReadOnlyCol("File Size (MB)", nameof(HealthRow.Size), 100));
            g.Columns.Add(ReadOnlyCol("Status", nameof(HealthRow.Status), 90));
            g.Columns.Add(ReadOnlyCol("Messages", nameof(HealthRow.Messages), star: true, min: 200));
            var menu = new ContextMenu();
            var sel = new MenuItem { Header = Tr.T("Select Highlighted Elements") };
            sel.Click += (s, e) => _model.Select(g.SelectedItems.OfType<HealthRow>().Select(r => r.Item.TypeId).ToList());
            menu.Items.Add(sel);
            g.ContextMenu = menu;
            var note = Ui.Muted("The check opens each family once, so a large project takes a while. Valid means these checks found nothing, not that the family is perfect. File size is the family file's, not the memory it uses.");
            note.Margin = new Thickness(0, 0, 0, 8);
            return Widgets.Fill(g, bar, note);
        }

        private void RunHealth()
        {
            if (_health.Count == 0) { Status("The project has no editable loadable families.", Tone.Warn); return; }
            if (_model.RevitYear >= 2027 && !Confirm("Revit 2027 may close unexpectedly while it opens many families. Save your project first. Continue?", "Run")) return;
            CheckHealthNow();
        }

        private void CheckHealthNow()
        {
            _cancelHealth = false;
            var results = _model.CheckHealth(_health.Select(h => h.Item).ToList(), f => Progress(f), () => _cancelHealth);
            Progress(-1);
            foreach (var h in _health)
            {
                if (!results.TryGetValue(h.Item.TypeId, out var r)) { h.Size = h.Status = h.Messages = ""; h.Result = HealthStatus.NotChecked; continue; }
                h.Result = r.Status;
                h.Size = r.SizeMb == null ? "" : r.SizeMb.Value.ToString("0.00", CultureInfo.CurrentCulture);
                h.Status = Tr.T(r.Status.ToString());
                h.Messages = string.Join(" · ", r.Messages);
            }
            Status(Tr.F("Valid {0}", _health.Count(h => h.Result == HealthStatus.Valid)) + " · " + Tr.F("Warning {0}", _health.Count(h => h.Result == HealthStatus.Warning)) + " · " + Tr.F("Invalid {0}", _health.Count(h => h.Result == HealthStatus.Invalid)));
        }

        private void ExportHealth()
        {
            var dlg = new SaveFileDialog { Filter = "Excel workbook (*.xlsx)|*.xlsx", FileName = _model.Title + " - family health.xlsx" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                XlsxWriter.WriteFile(dlg.FileName, w =>
                {
                    w.BeginSheet("Health", new SheetOptions { FreezeRows = 1, AutoFilterColumns = 6, ColumnWidths = new[] { 36.0, 30, 22, 14, 12, 80 } });
                    w.WriteRow(new List<XlsxCell> { "Family Name", "Type Name", "Category", "File Size (MB)", "Status", "Warnings" });
                    foreach (var h in _health) w.WriteRow(new List<XlsxCell> { h.Family, h.Type, h.Category, h.Size, h.Status, h.Messages });
                });
                Status(Tr.F("Wrote {0} rows to {1}.", _health.Count, Path.GetFileName(dlg.FileName)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }
    }
}
