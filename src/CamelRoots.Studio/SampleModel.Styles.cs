using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Styles;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel
    {
        public List<StyleEntry> Styles(StyleKind kind)
        {
            long id = 970000 + (int)kind * 1000;
            var list = new List<StyleEntry>();
            StyleEntry E(string name, int inst, string color = "", string group = "", bool builtIn = false, params string[] props)
            {
                var keys = StyleColumns.For(kind);
                var e = new StyleEntry { Id = id++, Kind = kind, Name = name, Instances = inst, Color = color, Group = group, BuiltIn = builtIn };
                for (int i = 0; i < keys.Count && i < props.Length; i++) e.Props.Add(new KeyValuePair<string, string>(keys[i], props[i]));
                list.Add(e);
                return e;
            }
            switch (kind)
            {
                case StyleKind.LineStyles:
                    E("<Hidden>", 0, "#000000", "", true, "Hidden 1/8\"", "1");
                    E("<Medium Lines>", 24, "#000000", "", true, "Solid", "3");
                    E("<Thin Lines>", 310, "#000000", "", true, "Solid", "1");
                    E("<Wide Lines>", 12, "#000000", "", true, "Solid", "5");
                    E("A-ANNO-DIMS", 0, "#000000", "", false, "Solid", "1");
                    E("A-WALL-PATT", 46, "#808080", "", false, "Solid", "1");
                    E("A-WALL", 128, "#808080", "", false, "Solid", "1");
                    E("Fine line (CAD import)", 0, "#000000", "", false, "Solid", "1");
                    E("Hidden - Dash", 8, "#000000", "", false, "Dash", "1");
                    E("Overhead 2", 3, "#0000FF", "", false, "Overhead 1/16\"", "1");
                    E("Overhead", 17, "#0000FF", "", false, "Overhead 1/16\"", "1");
                    E("Setting out - red", 22, "#FF0000", "", false, "Center 1/4\"", "2");
                    break;
                case StyleKind.LinePatterns:
                    E("Center 1/4\"", 3, props: "dash 6.35, space 1.59, dash 1.59, space 1.59");
                    E("Dash", 6, props: "dash 3.18, space 1.59");
                    E("Dash 1", 0, props: "dash 3.18, space 1.59");
                    E("Hidden 1/8\"", 4, props: "dash 3.18, space 1.59");
                    E("Overhead 1/16\"", 2, props: "dash 1.59, space 1.59");
                    break;
                case StyleKind.TextStyles:
                    E("2.5mm Arial", 412, "#000000", "", false, "Arial", "2.5 mm", "1", "Arrow 30 Degree");
                    E("2.5mm Arial 1", 7, "#000000", "", false, "Arial", "2.5 mm", "1", "Arrow 30 Degree");
                    E("2.5 mm Arial (CAD)", 0, "#000000", "", false, "Arial", "2.5 mm", "1", "Arrow 30 Degree");
                    E("3.5mm Arial Bold", 38, "#000000", "", false, "Arial", "3.5 mm", "1", "Arrow 30 Degree");
                    E("5mm Arial", 12, "#000000", "", false, "Arial", "5 mm", "1", "Arrow 30 Degree");
                    E("Notes - Red", 3, "#FF0000", "", false, "Arial Narrow", "2.5 mm", "0.8", "Dot 3mm");
                    break;
                case StyleKind.Families:
                    E("Single-Flush", 42, "", "Doors", false, "4", "Wall hosted");
                    E("Single-Flush 2", 3, "", "Doors", false, "2", "Wall hosted");
                    E("Single-Flush Vision", 8, "", "Doors", false, "3", "Wall hosted");
                    E("Double-Glass", 6, "", "Doors", false, "2", "Wall hosted");
                    E("Desk", 120, "", "Furniture", false, "5", "Level based");
                    E("Desk (1)", 4, "", "Furniture", false, "1", "Level based");
                    E("Chair-Task", 160, "", "Furniture", false, "2", "Level based");
                    break;
                default:
                    E("Default " + StyleColumns.Tab(kind), 10);
                    E("Copy of default", 0);
                    break;
            }
            return list;
        }

        public WriteResult MergeStyles(StyleKind kind, IReadOnlyList<(long From, long To)> pairs, Action<double>? progress = null) => new WriteResult { Written = pairs.Count };
        public WriteResult DeleteStyles(StyleKind kind, IReadOnlyList<long> ids) => new WriteResult { Written = ids.Count };
        public List<long> StyleUsers(StyleKind kind, long id) => new List<long> { 1, 2, 3 };
    }
}
