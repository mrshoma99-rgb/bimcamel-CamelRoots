using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Sheets
{
    /// <summary>
    /// Works out which sheets' "additional revisions" change when revisions are added to or
    /// removed from many sheets at once. Revisions a sheet shows because of a cloud on it are
    /// not additional ones and are never touched.
    /// </summary>
    public static class RevisionPlan
    {
        /// <param name="current">Each sheet's additional revision ids, as Revit holds them.</param>
        /// <param name="sheets">The ticked sheets.</param>
        /// <param name="revisions">The ticked revisions.</param>
        /// <param name="order">Every revision id in sequence order, so written lists stay sorted.</param>
        /// <param name="add">True to add, false to remove.</param>
        /// <returns>The new additional list for each sheet that changes, and nothing for the rest.</returns>
        public static Dictionary<long, List<long>> Plan(
            IReadOnlyDictionary<long, IReadOnlyCollection<long>> current,
            IEnumerable<long> sheets,
            IReadOnlyCollection<long> revisions,
            IReadOnlyList<long> order,
            bool add)
        {
            var rank = new Dictionary<long, int>();
            for (int i = 0; i < order.Count; i++) rank[order[i]] = i;
            var result = new Dictionary<long, List<long>>();
            foreach (var sheet in sheets.Distinct())
            {
                var had = current.TryGetValue(sheet, out var h) ? new HashSet<long>(h) : new HashSet<long>();
                var next = new HashSet<long>(had);
                if (add) next.UnionWith(revisions);
                else next.ExceptWith(revisions);
                if (next.SetEquals(had)) continue;
                result[sheet] = next.OrderBy(r => rank.TryGetValue(r, out var at) ? at : int.MaxValue).ThenBy(r => r).ToList();
            }
            return result;
        }
    }
}
