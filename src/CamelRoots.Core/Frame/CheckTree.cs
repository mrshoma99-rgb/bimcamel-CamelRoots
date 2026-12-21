using System;
using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Frame
{
    /// <summary>
    /// A node of a ticked tree: groups hold children, leaves hold an id. A group's tick is worked out from its
    /// leaves (all, none or some), so the tree never disagrees with itself.
    /// </summary>
    public sealed class CheckNode
    {
        public CheckNode(string label, long id = -1, string detail = "")
        {
            Label = label;
            Id = id;
            Detail = detail;
        }

        public string Label { get; set; }
        /// <summary>Model id of a leaf; -1 for a group.</summary>
        public long Id { get; }
        /// <summary>A muted note after the label, such as "unused" or a sheet number.</summary>
        public string Detail { get; set; }
        /// <summary>Free flag the tool uses for filtering, such as "in use".</summary>
        public bool Flag { get; set; }
        /// <summary>A leaf that can't be ticked (the model won't let it go); group ticks pass it by.</summary>
        public bool Locked { get; set; }
        public bool Expanded { get; set; }
        public CheckNode? Parent { get; private set; }
        public List<CheckNode> Children { get; } = new List<CheckNode>();
        private bool _checked;

        public bool IsLeaf => Children.Count == 0 && Id >= 0;

        public CheckNode Add(CheckNode child)
        {
            child.Parent = this;
            Children.Add(child);
            return child;
        }

        public IEnumerable<CheckNode> Leaves()
        {
            if (IsLeaf) { yield return this; yield break; }
            foreach (var c in Children)
                foreach (var l in c.Leaves()) yield return l;
        }

        /// <summary>True, false, or null when only some leaves are ticked.</summary>
        public bool? Checked
        {
            get
            {
                if (IsLeaf) return _checked;
                bool any = false, all = true, seen = false;
                foreach (var l in Leaves()) { seen = true; if (l._checked) any = true; else all = false; }
                if (!seen) return false;
                return all ? true : any ? (bool?)null : false;
            }
        }

        /// <summary>Tick or clear this node and everything under it. A part-ticked group clicked becomes ticked.</summary>
        public void SetChecked(bool value)
        {
            if (IsLeaf) { if (!Locked) _checked = value; return; }
            foreach (var l in Leaves()) if (!l.Locked) l._checked = value;
        }

        /// <summary>Tick or clear only the leaves that pass a test, leaving the rest as they are.</summary>
        public void SetChecked(bool value, Func<CheckNode, bool> which)
        {
            foreach (var l in Leaves()) if (!l.Locked && which(l)) l._checked = value;
        }

        /// <summary>"(ticked/total)" for a group.</summary>
        public (int Ticked, int Total) Count()
        {
            int t = 0, n = 0;
            foreach (var l in Leaves()) { n++; if (l._checked) t++; }
            return (t, n);
        }
    }

    /// <summary>One line of the flattened tree, as a list shows it.</summary>
    public readonly struct CheckRow
    {
        public CheckRow(CheckNode node, int depth, bool hasChildren) { Node = node; Depth = depth; HasChildren = hasChildren; }
        public CheckNode Node { get; }
        public int Depth { get; }
        public bool HasChildren { get; }
    }

    /// <summary>What the tree shows: a search, and leaf filters. Groups left empty by the filter are hidden.</summary>
    public sealed class CheckTreeFilter
    {
        public string Search = "";
        public bool HideUnchecked;
        /// <summary>Optional extra test on leaves, such as "unused only".</summary>
        public Func<CheckNode, bool>? Keep;

        public bool Shows(CheckNode leaf)
        {
            if (HideUnchecked && leaf.Checked != true) return false;
            if (Keep != null && !Keep(leaf)) return false;
            if (Search.Length == 0) return true;
            for (var n = leaf; n != null; n = n.Parent)
                if (n.Label.IndexOf(Search, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }

    public static class CheckTree
    {
        /// <summary>
        /// The rows to draw, top to bottom. Children show under expanded groups; while searching, every group
        /// with a match is shown open so the matches are visible.
        /// </summary>
        public static List<CheckRow> Flatten(IEnumerable<CheckNode> roots, CheckTreeFilter filter)
        {
            var rows = new List<CheckRow>();
            foreach (var r in roots) Walk(r, 0, filter, rows);
            return rows;
        }

        private static bool Visible(CheckNode n, CheckTreeFilter f)
        {
            if (n.IsLeaf) return f.Shows(n);
            foreach (var c in n.Children) if (Visible(c, f)) return true;
            return false;
        }

        private static void Walk(CheckNode n, int depth, CheckTreeFilter f, List<CheckRow> rows)
        {
            if (!Visible(n, f)) return;
            rows.Add(new CheckRow(n, depth, !n.IsLeaf));
            if (n.IsLeaf || !(n.Expanded || f.Search.Length > 0)) return;
            foreach (var c in n.Children) Walk(c, depth + 1, f, rows);
        }

        /// <summary>Ids of every ticked leaf under the roots that the filter shows.</summary>
        public static List<long> Ticked(IEnumerable<CheckNode> roots, CheckTreeFilter? filter = null) =>
            roots.SelectMany(r => r.Leaves()).Where(l => l.Checked == true && (filter == null || filter.Shows(l))).Select(l => l.Id).Distinct().ToList();
    }
}
