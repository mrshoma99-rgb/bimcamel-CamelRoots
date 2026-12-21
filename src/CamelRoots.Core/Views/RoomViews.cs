using System.Linq;
using System;
using System.Collections.Generic;
using CamelRoots.Core.Text;

namespace CamelRoots.Core.Views
{
    [Flags]
    public enum RoomViewKinds { None = 0, Elevations = 1, Callout = 2, ThreeD = 4 }

    public sealed class RoomRef
    {
        public RoomRef(long id, string number, string name, string level) { Id = id; Number = number; Name = name; Level = level; }
        public long Id { get; }
        public string Number { get; }
        public string Name { get; }
        public string Level { get; }
    }

    /// <summary>One view to make for a room: elevation side 0-3, or -1 for a callout or 3D view.</summary>
    public sealed class RoomViewName
    {
        public RoomViewName(long room, RoomViewKinds kind, int side, string name) { Room = room; Kind = kind; Side = side; Name = name; }
        public long Room { get; }
        public RoomViewKinds Kind { get; }
        public int Side { get; }
        public string Name { get; }
    }

    /// <summary>Names every view made per room, unique against the project's own view names.</summary>
    public static class RoomViews
    {
        private static readonly string[] Sides = { "A", "B", "C", "D" };

        /// <param name="taken">View names already used, per Revit view kind ("Elevation", "Floor Plan", "3D View").</param>
        public static List<RoomViewName> Plan(IReadOnlyList<RoomRef> rooms, string pattern, RoomViewKinds kinds, IDictionary<string, HashSet<string>> taken)
        {
            var list = new List<RoomViewName>();
            HashSet<string> Taken(string kind)
            {
                if (!taken.TryGetValue(kind, out var set)) taken[kind] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                return set;
            }
            int position = 0;
            foreach (var r in rooms)
            {
                position++;
                var name = NamePattern.Format(pattern, new Dictionary<string, string> { ["number"] = r.Number, ["name"] = r.Name, ["level"] = r.Level }, position).Trim();
                if (name.Length == 0) name = (r.Number + " " + r.Name).Trim();
                if (name.Length == 0) name = "Room";
                if ((kinds & RoomViewKinds.Elevations) != 0)
                    for (int s = 0; s < 4; s++)
                        list.Add(new RoomViewName(r.Id, RoomViewKinds.Elevations, s, NamePattern.Unique(name + " - Elevation " + Sides[s], Taken("Elevation"))));
                if ((kinds & RoomViewKinds.Callout) != 0)
                    list.Add(new RoomViewName(r.Id, RoomViewKinds.Callout, -1, NamePattern.Unique(name + " - Plan", Taken("Floor Plan"))));
                if ((kinds & RoomViewKinds.ThreeD) != 0)
                    list.Add(new RoomViewName(r.Id, RoomViewKinds.ThreeD, -1, NamePattern.Unique(name + " - 3D", Taken("3D View"))));
            }
            return list;
        }

        /// <summary>
        /// How many of a room's views of one kind already exist under the names this tool gives
        /// them: 0 none, the full count all (4 for elevations, 1 otherwise).
        /// </summary>
        public static int Existing(RoomRef r, string pattern, RoomViewKinds kind, IDictionary<string, HashSet<string>> taken, int position)
        {
            var name = NamePattern.Format(pattern, new Dictionary<string, string> { ["number"] = r.Number, ["name"] = r.Name, ["level"] = r.Level }, position).Trim();
            if (name.Length == 0) name = (r.Number + " " + r.Name).Trim();
            if (name.Length == 0) name = "Room";
            bool Has(string k, string n) => taken.TryGetValue(k, out var set) && set.Contains(n);
            switch (kind)
            {
                case RoomViewKinds.Elevations: return Sides.Count(s => Has("Elevation", name + " - Elevation " + s));
                case RoomViewKinds.Callout: return Has("Floor Plan", name + " - Plan") ? 1 : 0;
                case RoomViewKinds.ThreeD: return Has("3D View", name + " - 3D") ? 1 : 0;
                default: return 0;
            }
        }
    }
}
