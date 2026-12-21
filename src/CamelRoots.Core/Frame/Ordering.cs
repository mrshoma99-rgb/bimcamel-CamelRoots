using System;
using System.Collections.Generic;
using System.Linq;

namespace CamelRoots.Core.Frame
{
    /// <summary>
    /// Moves picked rows of a list to the top, up one, down one or to the bottom, keeping the
    /// picked rows in their order and the others in theirs. Returns the new order as the old
    /// index of each position.
    /// </summary>
    public static class Ordering
    {
        public const int Top = 0, Up = 1, Down = 2, Bottom = 3;

        public static List<int> Move(int count, IEnumerable<int> picked, int how)
        {
            var order = Enumerable.Range(0, count).ToList();
            var set = new HashSet<int>(picked.Where(i => i >= 0 && i < count));
            if (set.Count == 0) return order;
            switch (how)
            {
                case Top:
                    return order.Where(set.Contains).Concat(order.Where(i => !set.Contains(i))).ToList();
                case Bottom:
                    return order.Where(i => !set.Contains(i)).Concat(order.Where(set.Contains)).ToList();
                case Up:
                    // A picked row swaps with the unpicked row above it; a block already at the top stays.
                    for (int i = 1; i < order.Count; i++)
                        if (set.Contains(order[i]) && !set.Contains(order[i - 1])) (order[i - 1], order[i]) = (order[i], order[i - 1]);
                    return order;
                case Down:
                    for (int i = order.Count - 2; i >= 0; i--)
                        if (set.Contains(order[i]) && !set.Contains(order[i + 1])) (order[i + 1], order[i]) = (order[i], order[i + 1]);
                    return order;
                default:
                    throw new ArgumentOutOfRangeException(nameof(how));
            }
        }
    }
}
