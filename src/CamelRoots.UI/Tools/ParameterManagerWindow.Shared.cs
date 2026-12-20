using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using CamelRoots.Core.Params;
using CamelRoots.Core.Text;
using CamelRoots.UI;

namespace CamelRoots.Tools
{
    /// <summary>The Shared Editor tab: groups and parameters of a shared parameter file.</summary>
    internal sealed partial class ParameterManagerWindow
    {
        private sealed class GroupRow : Notify
        {
            public GroupRow(SharedGroup g) { Group = g; }
            public SharedGroup Group { get; }
            public string Name { get => Group.Name; set { if (value.Trim().Length > 0) { Group.Name = value.Trim(); Raise(nameof(Name)); } } }
            public int Count { get; set; }
            public void Recount(SharedParameterFile f) { Count = f.Parameters.Count(p => p.GroupId == Group.Id); Raise(nameof(Count)); }
        }

        private sealed class DefRow : Notify
        {
            public DefRow(SharedParameter p, Func<int, string> groupName) { Def = p; _groupName = groupName; }
            private readonly Func<int, string> _groupName;
            public SharedParameter Def { get; }
            public string Name { get => Def.Name; set { if (value.Trim().Length > 0) { Def.Name = value.Trim(); Raise(nameof(Name)); } } }
            public string DataType
            {
                get => ParamDefinitions.TryParseKind(Def.DataType, out var k) ? ParamDefinitions.Label(k) : Def.DataType;
                set { if (ParamDefinitions.TryParseKind(value, out var k)) { Def.DataType = ParamDefinitions.FileToken(k); Raise(nameof(DataType)); } }
            }
            public string Description { get => Def.Description; set => Def.Description = value ?? ""; }
            public bool Visible { get => Def.Visible; set => Def.Visible = value; }
            public bool Editable { get => Def.UserModifiable; set => Def.UserModifiable = value; }
            public string Guid => Def.Guid.ToString();
            public string GroupName => _groupName(Def.GroupId);
        }

        private SharedParameterFile? _shared;
        private string _sharedPath = "";
        private bool _sharedDirty;
        private readonly ObservableCollection<GroupRow> _sharedGroups = new ObservableCollection<GroupRow>();
        private readonly ObservableCollection<DefRow> _sharedDefs = new ObservableCollection<DefRow>();
        private DataGrid _groupGrid = null!, _defGrid = null!;
        private TextBox? _sharedField;

        private UIElement SharedTab()
        {
            _sharedField = Ui.Field(_file, "Shared parameter file (.txt)");
            System.Windows.Automation.AutomationProperties.SetName(_sharedField, "Shared file to edit");
            var open = Ui.Button("Open", () => { var f = PickFile(false); if (f != null) { _sharedField.Text = f; LoadShared(force: true); } }, Weight.Secondary, Glyphs.Folder);
            var make = Ui.Button("New file", NewSharedFile, Weight.Secondary, Glyphs.Add, "Start a new, empty shared parameter file");
            open.Margin = make.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(make, Dock.Right);
            DockPanel.SetDock(open, Dock.Right);
            var fileRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            fileRow.Children.Add(make);
            fileRow.Children.Add(open);
            fileRow.Children.Add(_sharedField);

            _groupGrid = Ui.Grid(readOnly: false);
            _groupGrid.ItemsSource = _sharedGroups;
            var gname = Ui.Column("Group", nameof(GroupRow.Name), 1, star: true);
            ((Binding)gname.Binding).UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
            _groupGrid.Columns.Add(gname);
            var gcount = Ui.Column("Parameters", nameof(GroupRow.Count), 90);
            gcount.IsReadOnly = true;
            _groupGrid.Columns.Add(gcount);
            _groupGrid.SelectionChanged += (s, e) => ShowDefs();
            _groupGrid.CellEditEnding += (s, e) => _sharedDirty = true;
            var gbar = Widgets.Toolbar(null, Ui.Button("New group", NewGroup, Weight.Secondary, Glyphs.Add), Ui.Button("Delete group", DeleteGroup, Weight.Secondary, Glyphs.Bin, "Delete an empty group"));
            var left = Widgets.Fill(_groupGrid, gbar);

            _defGrid = Ui.Grid(readOnly: false);
            _defGrid.ItemsSource = _sharedDefs;
            _defGrid.SelectionMode = DataGridSelectionMode.Extended;
            var dname = Ui.Column("Parameter Name", nameof(DefRow.Name), 1, star: true);
            dname.MinWidth = 160;
                        ((Binding)dname.Binding).UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
            _defGrid.Columns.Add(dname);
            _defGrid.Columns.Add(ComboColumn("Data Type", nameof(DefRow.DataType), _types, 120));
            var desc = Ui.Column("Description", nameof(DefRow.Description), 1, star: true);
            ((Binding)desc.Binding).UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
            desc.MinWidth = 120;
            _defGrid.Columns.Add(desc);
            // The tick columns are as wide as their header text (also in Italian), not the 36 px of a plain tick.
            var visible = Ui.CheckColumn(nameof(DefRow.Visible), Tr.T("Visible"));
            visible.Width = 80;
            _defGrid.Columns.Add(visible);
            var editable = Ui.CheckColumn(nameof(DefRow.Editable), Tr.T("Editable"));
            editable.Width = 100;
            _defGrid.Columns.Add(editable);
            var guid = Ui.Column("GUID", nameof(DefRow.Guid), 250);
            guid.IsReadOnly = true;
            _defGrid.Columns.Add(guid);
            _defGrid.CellEditEnding += (s, e) => _sharedDirty = true;
            var dbar = Widgets.Toolbar(null,
                Ui.Button("New parameter", NewDef, Weight.Secondary, Glyphs.Add),
                Ui.Button("Delete", DeleteDefs, Weight.Secondary, Glyphs.Bin, "Delete the highlighted parameters from the file"),
                Ui.Button("Move to group…", MoveDefs, Weight.Secondary, Glyphs.Right, "Move the highlighted parameters to another group"));
            var right = Widgets.Fill(_defGrid, dbar);

            var note = Ui.Muted("Changing a name or type here doesn't change parameters already in projects: they keep the GUID. Save file writes the changes.");
            note.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(note, Dock.Bottom);
            var body = Widgets.ColumnsSized(14, new[] { new GridLength(250), new GridLength(1, GridUnitType.Star) }, left, right);
            var dock = new DockPanel();
            DockPanel.SetDock(fileRow, Dock.Top);
            dock.Children.Add(fileRow);
            dock.Children.Add(note);
            dock.Children.Add(body);
            return dock;
        }

        private void LoadShared(bool force = false)
        {
            var path = _sharedField?.Text.Trim() ?? _file;
            if (!force && _shared != null && path == _sharedPath) return;
            if (_sharedDirty && _shared != null && !Confirm(Tr.F("Drop the unsaved changes to {0}?", Path.GetFileName(_sharedPath)), "Drop changes")) return;
            _sharedGroups.Clear();
            _sharedDefs.Clear();
            _shared = null;
            _sharedDirty = false;
            _sharedPath = path;
            if (path.Length == 0 || !File.Exists(path)) { Status("Open a shared parameter file, or start a new one.", Tone.Warn); return; }
            var notes = new List<string>();
            try { _shared = SharedParameterFile.Load(path, notes); }
            catch (Exception ex) { Status(Tr.F("Could not read the file: {0}", ex.Message), Tone.Bad); return; }
            FillShared();
            Status(Tr.F("{0} parameters in {1} groups.", _shared.Parameters.Count, _shared.Groups.Count) + (notes.Count > 0 ? " " + notes[0] : ""));
        }

        private void FillShared()
        {
            if (_shared == null) return;
            var keep = (_groupGrid.SelectedItem as GroupRow)?.Group.Id;
            _sharedGroups.Clear();
            foreach (var g in _shared.Groups.OrderBy(g => g.Name, NaturalComparer.Instance))
            {
                var row = new GroupRow(g);
                row.Recount(_shared);
                _sharedGroups.Add(row);
            }
            _groupGrid.SelectedItem = _sharedGroups.FirstOrDefault(g => g.Group.Id == keep) ?? _sharedGroups.FirstOrDefault();
            ShowDefs();
        }

        private void ShowDefs()
        {
            _sharedDefs.Clear();
            if (_shared == null || !(_groupGrid.SelectedItem is GroupRow g)) return;
            foreach (var p in _shared.Parameters.Where(p => p.GroupId == g.Group.Id).OrderBy(p => p.Name, NaturalComparer.Instance))
                _sharedDefs.Add(new DefRow(p, id => _shared.Group(id)?.Name ?? ""));
        }

        private void NewSharedFile()
        {
            var path = PickFile(true, name: "CamelRoots shared parameters.txt");
            if (path == null) return;
            _shared = new SharedParameterFile();
            _shared.GroupNamed(_fileGroup);
            _sharedPath = path;
            if (_sharedField != null) _sharedField.Text = path;
            _sharedDirty = true;
            FillShared();
            Status("New file. Add groups and parameters, then Save file.");
        }

        private void NewGroup()
        {
            if (_shared == null) { Status("Open or start a file first.", Tone.Warn); return; }
            var name = Ask("Name the new group", "New group", "Add");
            if (string.IsNullOrWhiteSpace(name)) return;
            var g = _shared.GroupNamed(name!.Trim());
            _sharedDirty = true;
            FillShared();
            _groupGrid.SelectedItem = _sharedGroups.FirstOrDefault(r => r.Group == g);
        }

        private void DeleteGroup()
        {
            if (_shared == null || !(_groupGrid.SelectedItem is GroupRow g)) return;
            if (_shared.Parameters.Any(p => p.GroupId == g.Group.Id)) { Status("Move or delete the group's parameters first.", Tone.Warn); return; }
            _shared.Groups.Remove(g.Group);
            _sharedDirty = true;
            FillShared();
        }

        private void NewDef()
        {
            if (_shared == null || !(_groupGrid.SelectedItem is GroupRow g)) { Status("Pick a group first.", Tone.Warn); return; }
            var taken = new HashSet<string>(_shared.Parameters.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            var p = new SharedParameter { Guid = Guid.NewGuid(), Name = NamePattern.Unique("New Parameter", taken), DataType = "TEXT", GroupId = g.Group.Id };
            _shared.Parameters.Add(p);
            _sharedDirty = true;
            g.Recount(_shared);
            ShowDefs();
            _defGrid.SelectedItem = _sharedDefs.FirstOrDefault(d => d.Def == p);
        }

        private void DeleteDefs()
        {
            if (_shared == null) return;
            var picked = _defGrid.SelectedItems.OfType<DefRow>().ToList();
            if (picked.Count == 0) { Status("Highlight the parameters to delete.", Tone.Warn); return; }
            if (!Confirm(Tr.F("Delete {0} parameters from the file? Projects that use them keep them.", picked.Count), "Delete")) return;
            foreach (var d in picked) _shared.Parameters.Remove(d.Def);
            _sharedDirty = true;
            FillShared();
        }

        private void MoveDefs()
        {
            if (_shared == null) return;
            var picked = _defGrid.SelectedItems.OfType<DefRow>().ToList();
            if (picked.Count == 0) { Status("Highlight the parameters to move.", Tone.Warn); return; }
            var name = Ask("Move to which group?", _shared.Groups.FirstOrDefault()?.Name ?? "", "Move");
            if (string.IsNullOrWhiteSpace(name)) return;
            var g = _shared.GroupNamed(name!.Trim());
            foreach (var d in picked) d.Def.GroupId = g.Id;
            _sharedDirty = true;
            FillShared();
        }

        private void SaveShared()
        {
            if (_shared == null) { Status("Open or start a file first.", Tone.Warn); return; }
            var dupes = _shared.Parameters.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (dupes.Count > 0) { Status(Tr.F("Two parameters share the name {0}. Rename one first.", dupes[0]), Tone.Warn); return; }
            try
            {
                _shared.Save(_sharedPath);
                _sharedDirty = false;
                Status(Tr.F("Saved {0}.", Path.GetFileName(_sharedPath)), Tone.Good);
            }
            catch (Exception ex) { Status(Tr.F("Could not write the file: {0}", ex.Message), Tone.Bad); }
        }
    }
}
