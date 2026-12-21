using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Frame;
using CamelRoots.Core.Text;

namespace CamelRoots.Core.Cleanup
{
    /// <summary>The kinds of element Model Purge lists, in the order of its side bar.</summary>
    public enum PurgeKind
    {
        Views, Legends, Schedules, Sheets, ViewTemplates, Filters, Links, Imports, Images, Families, OtherStyles, Rooms, Spaces,
    }

    /// <summary>One element the model could lose.</summary>
    public sealed class PurgeItem
    {
        public long Id;
        public PurgeKind Kind;
        /// <summary>Sub-group inside the kind: the view type, the family's category, the style's kind.</summary>
        public string Group = "";
        public string Name = "";
        /// <summary>Used elements are listed only when "Show unused only" is off.</summary>
        public bool Used;
        /// <summary>Why it counts as used, shown as a note ("on 3 sheets", "12 placed").</summary>
        public string Note = "";
        /// <summary>The model refuses to delete it (the active view, the last sheet view).</summary>
        public bool Locked;
    }

    public static class Purge
    {
        public static readonly IReadOnlyList<PurgeKind> SideBar = (PurgeKind[])Enum.GetValues(typeof(PurgeKind));

        public static string Label(PurgeKind k) => k switch
        {
            PurgeKind.ViewTemplates => "View Templates",
            PurgeKind.Filters => "Parameter Filters",
            PurgeKind.OtherStyles => "Other Styles",
            _ => k.ToString(),
        };

        /// <summary>The word typed to confirm a clean. Case matters: it is a deliberate act.</summary>
        public const string ConfirmWord = "DELETE";

        public static bool Confirmed(string typed) => string.Equals((typed ?? "").Trim(), ConfirmWord, StringComparison.Ordinal);

        /// <summary>
        /// The tree for the kinds ticked in the side bar: kind, then sub-group (when a kind has more than one),
        /// then elements, all in natural order. Unused elements start ticked, used ones clear.
        /// </summary>
        public static List<CheckNode> Tree(IEnumerable<PurgeItem> items, ISet<PurgeKind> kinds)
        {
            var roots = new List<CheckNode>();
            var byKind = items.Where(i => kinds.Contains(i.Kind)).GroupBy(i => i.Kind).OrderBy(g => g.Key);
            foreach (var kind in byKind)
            {
                var root = new CheckNode(Label(kind.Key));
                var groups = kind.GroupBy(i => i.Group).OrderBy(g => g.Key, NaturalComparer.Instance).ToList();
                foreach (var g in groups)
                {
                    var parent = groups.Count > 1 ? root.Add(new CheckNode(g.Key.Length == 0 ? "Other" : g.Key)) : root;
                    foreach (var i in g.OrderBy(i => i.Name, NaturalComparer.Instance))
                    {
                        var leaf = parent.Add(new CheckNode(i.Name, i.Id, i.Note) { Flag = i.Used, Locked = i.Locked });
                        if (!i.Used && !i.Locked) leaf.SetChecked(true);
                    }
                }
                roots.Add(root);
            }
            return roots;
        }

        /// <summary>The filter for the side bar's options.</summary>
        public static CheckTreeFilter Filter(string search, bool unusedOnly, bool hideUnchecked) => new CheckTreeFilter
        {
            Search = search ?? "",
            HideUnchecked = hideUnchecked,
            Keep = unusedOnly ? (Func<CheckNode, bool>)(n => !n.Flag) : null,
        };

        /// <summary>A line per kind for the confirmation: "Views: 12".</summary>
        public static List<string> Summary(IEnumerable<CheckNode> roots, CheckTreeFilter filter)
        {
            var lines = new List<string>();
            foreach (var r in roots)
            {
                int n = r.Leaves().Count(l => l.Checked == true && filter.Shows(l));
                if (n > 0) lines.Add(r.Label + ": " + n);
            }
            return lines;
        }

        /// <summary>
        /// Order of deletion: sheets before views (a view on a sheet goes with its viewport), templates after the
        /// views that use them, families last. Fewer failures, same result.
        /// </summary>
        public static List<PurgeItem> DeleteOrder(IEnumerable<PurgeItem> items) =>
            items.OrderBy(i => i.Kind switch
            {
                PurgeKind.Sheets => 0,
                PurgeKind.Views or PurgeKind.Legends or PurgeKind.Schedules => 1,
                PurgeKind.ViewTemplates or PurgeKind.Filters => 2,
                PurgeKind.Families => 4,
                _ => 3,
            }).ToList();
    }
}
