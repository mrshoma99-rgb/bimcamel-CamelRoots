using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Data;
using CamelRoots.Core.Filtering;
using CamelRoots.Model;
using CamelRoots.UI;

// Studio-only halves of the tool windows: put a window into the state a screenshot shows,
// through the same methods a click would call.

namespace CamelRoots.Tools
{
    internal sealed partial class DataLinkWindow
    {
        internal void Demo(string[] categories, string[] parameters, string[] alsoTicked)
        {
            foreach (var c in _categories) c.On = categories.Contains(c.Name);
            foreach (var name in parameters)
            {
                var p = _available.FirstOrDefault(a => a.Name == name);
                if (p != null) p.On = true;
            }
            AddPicked();
            foreach (var name in alsoTicked)
            {
                var p = _available.FirstOrDefault(a => a.Name == name);
                if (p != null) p.On = true;
            }
        }

        internal void DemoAnnotation(string[] categories)
        {
            ShowTab(1);
            foreach (var c in _categories) c.On = categories.Contains(c.Name);
        }

        internal List<ParamTable> DemoTables() => BuildTables() ?? new List<ParamTable>();
    }

    internal sealed partial class SmartFilterWindow
    {
        private void DemoTick(int tab, params string[] categories)
        {
            foreach (var c in P(tab).Categories) c.On = categories.Contains(c.Name);
        }

        internal void DemoFilter()
        {
            ShowTab(TabFilter);
            DemoTick(TabFilter, "Doors", "Windows");
            LoadFilterParams();
            if (_byValue != null) _byValue.SelectedItem = Pseudo.Family;
            if (_op != null) _op.SelectedIndex = 2;
            if (_value != null) _value.Text = "Single";
            _filterApplied = true;
            RunFilter();
        }

        internal void DemoRules(IEnumerable<Condition> conditions)
        {
            ShowTab(TabRules);
            DemoTick(TabRules, "Doors");
            LoadRuleParams();
            var group = new RuleGroup { MatchAll = true };
            group.Conditions.AddRange(conditions);
            _editor.Load(group);
            _rulesApplied = true;
            RunRules();
        }

        internal void DemoContains()
        {
            ShowTab(TabContains);
            DemoTick(TabContains, "Doors", "Furniture");
            foreach (var c in _containers.Take(4)) c.On = true;
            LoadDefineValues();
            FindContained();
        }

        internal void DemoVisualize()
        {
            ShowTab(TabVisualize);
            DemoTick(TabVisualize, "Doors");
            LoadVisualizeParams();
            foreach (var p in _vizParams) p.On = p.Name == "Fire Rating";
            if (!_vizParams.Any(p => p.On) && _vizParams.Count > 4) _vizParams[4].On = true;
            LoadColours();
        }

        internal void DemoSelections()
        {
            ShowTab(TabSelections);
            if (_selections.Count > 0) _selections[0].On = true;
            LoadCategories(TabSelections, SelectionCategory);
            foreach (var c in P(TabSelections).Categories) c.On = true;
            RunSelections();
        }

        internal void DemoRuleFilters()
        {
            ShowTab(TabRuleFilters);
            foreach (var f in _ruleFilters.Take(1)) f.On = true;
            LoadCategories(TabRuleFilters, RuleFilterCategory);
            foreach (var c in P(TabRuleFilters).Categories) c.On = true;
            RunRuleFilters();
        }

        internal void DemoLevels()
        {
            ShowTab(TabLevels);
            DemoTick(TabLevels, "Furniture", "Lighting Fixtures");
            _levelRules.Clear();
            var levels = _levelRefs.Where(r => r.Kind == LevelRefKind.Level).ToList();
            if (levels.Count > 1)
            {
                _levelRules.Add(new LevelRuleRow { Side = Tr.T("Above"), Name = RefName(levels[1]) });
                _levelRules.Add(new LevelRuleRow { Side = Tr.T("Below"), Name = levels.Count > 2 ? RefName(levels[2]) : RefName(levels[1]) });
            }
            _levelsApplied = true;
            RunLevels();
        }
    }

    internal sealed partial class RenameWindow
    {
        internal void DemoTickAll() => Tick(true);
    }
}

namespace CamelRoots.UI
{
    internal sealed partial class ChangeReview
    {
        internal static ChangeReview Demo(ChangeSet set, IReadOnlyList<string> readNotes) => new ChangeReview(set, IntPtr.Zero, readNotes);
    }
}
