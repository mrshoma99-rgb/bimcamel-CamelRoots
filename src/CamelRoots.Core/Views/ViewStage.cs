using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CamelRoots.Core.Frame;

namespace CamelRoots.Core.Views
{
    /// <summary>How a staged copy of a view is made.</summary>
    public enum ViewDuplicate { Duplicate = 0, WithDetailing = 1, AsDependent = 2 }

    /// <summary>One row of the Views or View Templates staging grid.</summary>
    public sealed class StagedView
    {
        public const string NameKey = "View Name";

        private StagedView(long id, string kind, bool template, StagedValues values)
        {
            Id = id; Kind = kind; IsTemplate = template; Values = values;
        }

        public static StagedView Existing(long id, string name, string kind, bool template, IEnumerable<KeyValuePair<string, string>>? parameters = null)
        {
            var all = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(NameKey, name) };
            if (parameters != null) all.AddRange(parameters);
            return new StagedView(id, kind, template, new StagedValues(all));
        }

        /// <summary>A copy Apply makes of <paramref name="source"/>.</summary>
        public static StagedView Copy(StagedView source, string name, ViewDuplicate mode)
        {
            var v = new StagedView(0, source.Kind, source.IsTemplate, new StagedValues(new[] { new KeyValuePair<string, string>(NameKey, name) }, isNew: true))
            {
                Source = source.Id > 0 ? source.Id : source.Source,
                Mode = mode,
            };
            return v;
        }

        public long Id { get; }
        /// <summary>For a copy: the view it is made from.</summary>
        public long Source { get; private set; }
        public ViewDuplicate Mode { get; private set; }
        public string Kind { get; }
        public bool IsTemplate { get; }
        public StagedValues Values { get; }
        public string Name { get => Values[NameKey]; set => Values[NameKey] = value; }
        public bool MarkedForDelete { get => Values.MarkedForDelete; set => Values.MarkedForDelete = value; }
        public StageState State => Values.State;
    }

    public enum ViewChangeKind { Delete, Update, Duplicate }

    public sealed class ViewChange
    {
        public ViewChangeKind Kind;
        public StagedView View = null!;
        /// <summary>For Update: the columns that changed.</summary>
        public List<string> Columns = new List<string>();
    }

    /// <summary>Checks and plans the Views and View Templates grids.</summary>
    public static class ViewStage
    {
        /// <summary>Revit names must be unique among views of one kind, and among templates.</summary>
        private static string Group(StagedView v) => v.IsTemplate ? "template" : v.Kind;

        public static Dictionary<StagedView, string> Problems(IReadOnlyList<StagedView> rows)
        {
            var problems = new Dictionary<StagedView, string>();
            var live = rows.Where(r => !r.MarkedForDelete).ToList();
            var counts = live.GroupBy(r => Group(r) + "|" + r.Name.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            foreach (var r in live)
            {
                if (r.State == StageState.Unchanged) continue;
                var n = r.Name.Trim();
                if (n.Length == 0) problems[r] = "The view name is empty.";
                else if (!Naming.RevitNames.IsValid(n, out var why)) problems[r] = why;
                else if (counts[Group(r) + "|" + n] > 1) problems[r] = (r.IsTemplate ? "Another template" : "Another " + r.Kind) + " is named " + n + ".";
            }
            return problems;
        }

        /// <summary>Copies named "Name Copy 1", "Name Copy 2"… past every name already used.</summary>
        public static List<StagedView> Duplicate(StagedView source, ViewDuplicate mode, int copies, IEnumerable<StagedView> all)
        {
            var taken = new HashSet<string>(all.Where(r => Group(r) == Group(source)).Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
            var made = new List<StagedView>();
            string stem = mode == ViewDuplicate.AsDependent ? source.Name + " - Dependent" : source.Name + " Copy";
            int n = 1;
            for (int i = 0; i < copies; i++)
            {
                string name;
                do { name = stem + " " + (n++).ToString(CultureInfo.InvariantCulture); } while (taken.Contains(name));
                taken.Add(name);
                made.Add(StagedView.Copy(source, name, mode));
            }
            return made;
        }

        /// <summary>Deletes first, then renames and values, then copies. Rows with a problem are left out.</summary>
        public static List<ViewChange> Plan(IReadOnlyList<StagedView> rows, out Dictionary<StagedView, string> problems)
        {
            problems = Problems(rows);
            var skip = problems;
            var changes = new List<ViewChange>();
            foreach (var r in rows.Where(r => r.MarkedForDelete && r.Id > 0))
                changes.Add(new ViewChange { Kind = ViewChangeKind.Delete, View = r });
            foreach (var r in rows.Where(r => r.Id > 0 && !r.MarkedForDelete && !skip.ContainsKey(r)))
            {
                var cols = r.Values.ChangedKeys().ToList();
                if (cols.Count > 0) changes.Add(new ViewChange { Kind = ViewChangeKind.Update, View = r, Columns = cols });
            }
            foreach (var r in rows.Where(r => r.Id == 0 && !r.MarkedForDelete && !skip.ContainsKey(r)))
                changes.Add(new ViewChange { Kind = ViewChangeKind.Duplicate, View = r });
            return changes;
        }
    }

    /// <summary>One plane of a plan's view range: a level and an offset from it, mm.</summary>
    public struct RangePlane
    {
        public RangePlane(long level, double offsetMm) { Level = level; OffsetMm = offsetMm; }
        /// <summary>The level id; -1 for "Unlimited" (top or depth only), -2 for "Level Above", -3 for "Level Below".</summary>
        public long Level;
        public double OffsetMm;
    }

    /// <summary>The rules Revit holds a view range to: top over cut over bottom over depth.</summary>
    public static class ViewRangeRules
    {
        public const long Unlimited = -1;

        /// <summary>Why the range is refused, or null. Elevations of the levels are in mm.</summary>
        public static string? Check(RangePlane top, RangePlane cut, RangePlane bottom, RangePlane depth, IReadOnlyDictionary<long, double> levelElevations)
        {
            double? At(RangePlane p) => p.Level >= 0 && levelElevations.TryGetValue(p.Level, out var e) ? e + p.OffsetMm : (double?)null;
            if (cut.Level < 0 || bottom.Level < 0) return "The cut plane and the bottom need a level.";
            var c = At(cut); var b = At(bottom);
            if (c == null || b == null) return "A level of the range no longer exists.";
            var t = top.Level == Unlimited ? double.PositiveInfinity : At(top);
            var d = depth.Level == Unlimited ? double.NegativeInfinity : At(depth);
            if (t == null || d == null) return "A level of the range no longer exists.";
            if (c > t) return "The cut plane is above the top.";
            if (b > c) return "The bottom is above the cut plane.";
            if (d > b) return "The view depth is above the bottom.";
            return null;
        }
    }
}
