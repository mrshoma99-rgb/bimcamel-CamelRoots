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
        internal void Demo(string[] categories, IEnumerable<Condition> conditions, bool matchAll, string colourBy)
        {
            foreach (var c in _categories) c.On = categories.Contains(c.Name);
            _rules.Conditions.Clear();
            _ruleRows.Children.Clear();
            _rules.MatchAll = matchAll;
            foreach (var c in conditions) AddCondition(c);
            if (_colourBy != null) _colourBy.SelectedItem = colourBy;
            Find();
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
