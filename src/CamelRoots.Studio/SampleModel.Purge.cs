using System;
using System.Collections.Generic;
using System.Linq;
using CamelRoots.Core.Cleanup;
using CamelRoots.Model;

namespace CamelRoots.Studio
{
    internal sealed partial class SampleModel
    {
        public List<PurgeItem> PurgeItems(IReadOnlyCollection<PurgeKind> kinds)
        {
            var list = new List<PurgeItem>();
            long id = 900000;
            void Add(PurgeKind k, string group, string name, bool used = false, string note = "", bool locked = false) =>
                list.Add(new PurgeItem { Id = id++, Kind = k, Group = group, Name = name, Used = used, Note = note, Locked = locked });

            foreach (var v in Views().Where(v => !v.IsTemplate))
            {
                if (v.IsSheet) { Add(PurgeKind.Sheets, "", v.Name, true, ""); continue; }
                var kind = v.Kind == "Legend" ? PurgeKind.Legends : v.Kind == "Schedule" ? PurgeKind.Schedules : PurgeKind.Views;
                bool onSheet = v.Sheet.Length > 0;
                Add(kind, kind == PurgeKind.Views ? v.Kind : "", v.Name, onSheet, onSheet ? "on " + v.Sheet : v.Name == "Level 1" ? "active view" : "", v.Name == "Level 1");
            }
            Add(PurgeKind.Views, "Floor Plan", "Level 1 - Copy 1");
            Add(PurgeKind.Views, "Floor Plan", "Level 2 - working (JM)");
            Add(PurgeKind.Views, "3D View", "{3D - jmorales}");
            Add(PurgeKind.Views, "3D View", "{3D - akhan}");
            Add(PurgeKind.Views, "Section", "Section 14");
            Add(PurgeKind.Legends, "", "Door legend - old");
            Add(PurgeKind.Schedules, "", "Room Schedule - Copy 1");
            Add(PurgeKind.ViewTemplates, "", "Architectural Plan", true, "8 views");
            Add(PurgeKind.ViewTemplates, "", "Structural Framing Plan");
            Add(PurgeKind.ViewTemplates, "", "Site Plan - 2019");
            Add(PurgeKind.Filters, "", "Fire rated walls", true, "4 views");
            Add(PurgeKind.Filters, "", "Phase - Existing");
            Add(PurgeKind.Filters, "", "Ducts - Supply");
            Add(PurgeKind.Links, "Revit", "STR_Central_R27.rvt", true, "1 placed");
            Add(PurgeKind.Links, "CAD", "Survey_2019.dwg");
            Add(PurgeKind.Imports, "", "Imported_Logo.dwg");
            Add(PurgeKind.Images, "", "site_photo_02.jpg");
            Add(PurgeKind.Images, "", "render_lobby.png", true, "1 placed");
            Add(PurgeKind.Families, "Doors", "Single-Flush", true, "42 placed");
            Add(PurgeKind.Families, "Doors", "Double-Glass 2");
            Add(PurgeKind.Families, "Furniture", "Desk - L shaped");
            Add(PurgeKind.Families, "Furniture", "Chair-Executive");
            Add(PurgeKind.Families, "Plumbing Fixtures", "WC - Wall Hung");
            Add(PurgeKind.Families, "Plumbing Fixtures", "Basin - Vanity", true, "16 placed");
            Add(PurgeKind.OtherStyles, "Line Patterns", "Dash dot 3/16\"");
            Add(PurgeKind.OtherStyles, "Fill Patterns", "Diagonal crosshatch 1.5mm");
            Add(PurgeKind.OtherStyles, "Text Types", "2.5mm Arial", true, "112 placed");
            Add(PurgeKind.OtherStyles, "Text Types", "3.5mm Arial Bold");
            Add(PurgeKind.OtherStyles, "Dimension Types", "Linear - 2.5mm Arial");
            Add(PurgeKind.OtherStyles, "Materials", "Concrete - old precast");
            Add(PurgeKind.Rooms, "", "105 - Store (not placed)");
            Add(PurgeKind.Rooms, "", "201 - Office", true, "Level 2");
            Add(PurgeKind.Spaces, "", "S-12 - Plant (not placed)");
            return list.Where(i => kinds.Contains(i.Kind)).ToList();
        }

        public WriteResult PurgeElements(IReadOnlyList<long> ids, bool deepClean, bool quiet, Action<double>? progress = null) =>
            new WriteResult { Written = ids.Count };

        public List<RevisionCloudItem> RevisionClouds()
        {
            var r = new List<RevisionCloudItem>();
            string[] revs = { "Seq. 1 - Issued for planning", "Seq. 2 - Issued for tender", "Seq. 3 - Client comments" };
            string[] owners = { "A101 - Ground Floor Plan", "Level 1", "Level 2", "A201 - Sections", "Section 3", "A102 - First Floor Plan" };
            string[] sheets = { "A101 - Ground Floor Plan", "A101 - Ground Floor Plan", "A102 - First Floor Plan", "A201 - Sections", "A201 - Sections", "A102 - First Floor Plan" };
            for (int i = 0; i < 14; i++)
                r.Add(new RevisionCloudItem { Id = 950000 + i, Revision = i % 3, RevisionText = revs[i % 3], Owner = owners[i % 6], Sheet = sheets[i % 6], Comments = i % 4 == 0 ? "Door swing changed" : "", Mark = i % 5 == 0 ? "C" + (i + 1) : "" });
            return r;
        }

        public WriteResult RemoveClouds(IReadOnlyList<long> ids, bool keepOnSheets) => new WriteResult { Written = ids.Count };
    }
}
