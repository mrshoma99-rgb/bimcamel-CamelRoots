using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using CamelRoots.Core.Naming;
using CamelRoots.Core.Text;
using CamelRoots.Host;
using CamelRoots.UI;

using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = System.Windows.Controls.TextBox;

namespace CamelRoots.Tools
{
    /// <summary>
    /// Rename: families, types, views and sheets in bulk, with find and replace, prefixes,
    /// suffixes, case and numbering tokens. Every name is checked against Revit's rules and
    /// against the names it would collide with before anything is written.
    /// </summary>
    internal sealed class RenameWindow : ToolWindow
    {
        private sealed class Item : Notify
        {
            private bool _on;
            private string _newName = "";
            private string _status = "";

            public Item(Element e, string name, string scope, string category)
            {
                Element = e; Name = name; Scope = scope; Category = category;
            }

            public Element Element { get; }
            public string Name { get; }
            public string Scope { get; }
            public string Category { get; }
            public bool On { get => _on; set => Set(ref _on, value); }
            public string NewName { get => _newName; set => Set(ref _newName, value); }
            public string Status { get => _status; set => Set(ref _status, value); }
        }

        private static readonly string[] Kinds = { "Families", "Types", "Views", "Sheets" };

        private readonly Document _doc;
        private int _kind;
        private readonly ObservableCollection<Item> _items = new ObservableCollection<Item>();
        private readonly TextBlock _count = Ui.Text("", Ui.Small, "Faint");
        private string _categoryFilter = AllCategories;
        private SearchQuery _search = SearchQuery.Empty;
        private ComboBox? _categoryCombo;
        private List<RenameResult> _results = new List<RenameResult>();
        private const string AllCategories = "All categories";

        // Rule fields.
        private string _find = "", _with = "", _prefix = "", _suffix = "";
        private bool _regex, _matchCase, _tidy;
        private int _case, _removeFirst, _removeLast;

        public RenameWindow(UIDocument uidoc, IntPtr owner)
            : base("Rename", "Families, types, views and sheets in bulk", "Fam.Model", Glyphs.Rename, owner)
        {
            _doc = uidoc.Document;
            SetBody(Build());
            Load();
            AddAction(Ui.Button("Rename", Apply, Weight.Primary, Glyphs.Tick));
        }

        private UIElement Build()
        {
            var kinds = Ui.Segments(Kinds, 0, i => { _kind = i; Load(); });
            _categoryCombo = Ui.Combo(new[] { AllCategories }, AllCategories, v => { _categoryFilter = v; Refilter(); }, 220);
            var search = Ui.Search(q => { _search = SearchQuery.Parse(q); Refilter(); }, "Search names", 240);
            var top = Widgets.Row(Ui.Text("Rename", Ui.Small, "Muted"), kinds, _categoryCombo, search);
            top.Margin = new Thickness(0, 0, 0, 10);

            var grid = Ui.Grid(readOnly: false);
            grid.Columns.Add(Ui.CheckColumn("On"));
            var c1 = Ui.Column("Current name", "Name", 1, star: true); c1.IsReadOnly = true; grid.Columns.Add(c1);
            var c2 = Ui.Column("New name", "NewName", 1, star: true); c2.IsReadOnly = true; grid.Columns.Add(c2);
            var c3 = Ui.Column("Category / scope", "Category", 160); c3.IsReadOnly = true; grid.Columns.Add(c3);
            var c4 = Ui.Column("", "Status", 200); c4.IsReadOnly = true; grid.Columns.Add(c4);
            grid.ItemsSource = _items;

            var all = Ui.Button("All", () => Tick(true), Weight.Quiet);
            var none = Ui.Button("None", () => Tick(false), Weight.Quiet);
            var data = Widgets.Fill(grid, ToolWindow.ListHeader("Names", _count, all, none));

            var o = new StackPanel();
            o.Children.Add(Ui.Eyebrow("Find and replace"));
            o.Children.Add(Ui.Labelled("Find", Field("", v => _find = v), 70));
            o.Children.Add(Ui.Labelled("Replace", Field("", v => _with = v), 70));
            o.Children.Add(Widgets.Row(Ui.Check("Pattern (regex)", false, v => { _regex = v; Preview(); }), Ui.Check("Match case", false, v => { _matchCase = v; Preview(); })));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Add"));
            o.Children.Add(Ui.Labelled("Prefix", Field("", v => _prefix = v), 70));
            o.Children.Add(Ui.Labelled("Suffix", Field("", v => _suffix = v), 70));
            o.Children.Add(Ui.Muted("{n}, {nn} and {nnn} insert the row's position: 1, 01, 001."));
            o.Children.Add(Ui.Divider());
            o.Children.Add(Ui.Eyebrow("Tidy"));
            o.Children.Add(Ui.Labelled("Case", Ui.Combo(new[] { "Keep", "UPPER", "lower", "Title Case" }, "Keep", v => { _case = Array.IndexOf(new[] { "Keep", "UPPER", "lower", "Title Case" }, v); Preview(); }), 70));
            o.Children.Add(Ui.Labelled("Remove first", Field("0", v => _removeFirst = Int(v)), 90));
            o.Children.Add(Ui.Labelled("Remove last", Field("0", v => _removeLast = Int(v)), 90));
            o.Children.Add(Ui.Check("Trim and collapse spaces", false, v => { _tidy = v; Preview(); }));

            return Widgets.Fill(ToolWindow.DataWithOptions(data, o, 300), top);
        }

        private TextBox Field(string text, Action<string> set)
        {
            var tb = Ui.Field(text);
            tb.TextChanged += (s, e) => { set(tb.Text); Preview(); };
            return tb;
        }

        private static int Int(string s) => int.TryParse(s.Trim(), out var v) && v > 0 ? v : 0;

        private List<Item> _all = new List<Item>();

        private void Load()
        {
            _all = new List<Item>();
            switch (_kind)
            {
                case 0:
                    foreach (var f in new FilteredElementCollector(_doc).OfClass(typeof(Family)).Cast<Family>())
                        _all.Add(new Item(f, f.Name, "family", f.FamilyCategory?.Name ?? ""));
                    break;
                case 1:
                    foreach (var t in new FilteredElementCollector(_doc).WhereElementIsElementType().Cast<ElementType>())
                    {
                        if (t.Category == null || string.IsNullOrEmpty(t.FamilyName)) continue;
                        _all.Add(new Item(t, t.Name, "type|" + t.FamilyName, t.Category.Name + " · " + t.FamilyName));
                    }
                    break;
                case 2:
                    foreach (var v in new FilteredElementCollector(_doc).OfClass(typeof(View)).Cast<View>())
                    {
                        if (v is ViewSheet || v.ViewType == ViewType.ProjectBrowser || v.ViewType == ViewType.SystemBrowser || v.ViewType == ViewType.Internal || v.ViewType == ViewType.Undefined) continue;
                        _all.Add(new Item(v, v.Name, "view|" + v.ViewType + (v.IsTemplate ? "|template" : ""), (v.IsTemplate ? "Template · " : "") + v.ViewType));
                    }
                    break;
                default:
                    foreach (var s in new FilteredElementCollector(_doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
                        _all.Add(new Item(s, s.Name, "sheet|" + s.Id.Value(), s.SheetNumber));
                    break;
            }
            _all.Sort((a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name));

            if (_categoryCombo != null)
            {
                var cats = _all.Select(i => _kind == 1 ? i.Category.Split('·')[0].Trim() : i.Category).Where(c => c.Length > 0).Distinct().OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList();
                cats.Insert(0, AllCategories);
                _categoryCombo.ItemsSource = cats;
                _categoryCombo.SelectedIndex = 0;
                _categoryCombo.Visibility = _kind <= 1 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
                _categoryFilter = AllCategories;
            }
            foreach (var i in _all) i.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(Item.On)) Preview(); };
            Refilter();
        }

        private void Refilter()
        {
            _items.Clear();
            foreach (var i in _all)
            {
                if (_categoryFilter != AllCategories && !i.Category.StartsWith(_categoryFilter, StringComparison.Ordinal)) continue;
                if (!_search.Matches(i.Name)) continue;
                _items.Add(i);
            }
            Preview();
        }

        private bool _bulk;

        private void Tick(bool on)
        {
            _bulk = true;
            foreach (var i in _items) i.On = on;
            _bulk = false;
            Preview();
        }

        private RenameRule Rule()
        {
            var r = new RenameRule();
            if (_find.Length > 0) r.Steps.Add(RenameStep.Replace(_find, _with, _regex, _matchCase));
            if (_removeFirst > 0) r.Steps.Add(new RenameStep { Action = RenameAction.RemoveFirst, Count = _removeFirst });
            if (_removeLast > 0) r.Steps.Add(new RenameStep { Action = RenameAction.RemoveLast, Count = _removeLast });
            if (_tidy) r.Steps.Add(new RenameStep { Action = RenameAction.Tidy });
            if (_case == 1) r.Steps.Add(new RenameStep { Action = RenameAction.Upper });
            if (_case == 2) r.Steps.Add(new RenameStep { Action = RenameAction.Lower });
            if (_case == 3) r.Steps.Add(new RenameStep { Action = RenameAction.Title });
            if (_prefix.Length > 0) r.Steps.Add(RenameStep.Prefix(_prefix));
            if (_suffix.Length > 0) r.Steps.Add(RenameStep.Suffix(_suffix));
            return r;
        }

        private void Preview()
        {
            if (_bulk) return;
            var rule = Rule();
            var picked = _items.Where(i => i.On).ToList();
            var pickedSet = new HashSet<Item>(picked);
            var targets = picked.Select(i => new Nameable(i.Element.Id.Value(), i.Name, i.Scope)).ToList();
            var others = _all.Where(i => !pickedSet.Contains(i)).Select(i => new Nameable(i.Element.Id.Value(), i.Name, i.Scope));
            _results = RenamePreview.Build(targets, rule, others);

            var byId = _results.ToDictionary(r => r.Item.Id);
            foreach (var i in _items)
            {
                if (byId.TryGetValue(i.Element.Id.Value(), out var r))
                {
                    i.NewName = r.NewName;
                    i.Status = r.Status switch { RenameStatus.Unchanged => "Unchanged", RenameStatus.Renamed => "", _ => r.Why ?? r.Status.ToString() };
                }
                else
                {
                    i.NewName = "";
                    i.Status = "";
                }
            }

            int renamed = _results.Count(r => r.Status == RenameStatus.Renamed);
            int blocked = _results.Count(r => r.Status == RenameStatus.Duplicate || r.Status == RenameStatus.Invalid);
            _count.Text = picked.Count + " ticked of " + _items.Count;
            Status(blocked > 0 ? blocked + " names would clash or are not allowed; those are skipped." : renamed + " will be renamed.", blocked > 0 ? Tone.Warn : Tone.Neutral);
        }

        private void Apply()
        {
            var order = RenamePreview.WriteOrder(_results);
            if (order.Count == 0) { Status("Nothing to rename.", Tone.Warn); return; }

            int done = 0;
            var failures = new List<string>();
            using (var t = new Transaction(_doc, "CamelRoots rename"))
            {
                t.Start();
                foreach (var kv in order)
                {
                    var e = _doc.GetElement(Compat.Id(kv.Key));
                    if (e == null) continue;
                    try { e.Name = kv.Value; done++; }
                    catch (Exception ex) { failures.Add(kv.Value + ": " + ex.Message); }
                }
                t.Commit();
            }

            int renamed = _results.Count(r => r.Status == RenameStatus.Renamed);
            Status(failures.Count == 0 ? "Renamed " + renamed + "." : "Renamed with " + failures.Count + " failures.", failures.Count == 0 ? Tone.Good : Tone.Warn);
            if (failures.Count > 0) TaskDialog.Show("CamelRoots Rename", string.Join("\n", failures.Take(30)));
            Load();
        }
    }
}
