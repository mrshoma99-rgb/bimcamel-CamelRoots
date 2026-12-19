using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Data;
using CamelRoots.Core.Tables;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Table Import and the Data Link schedule and type exports, on Revit.</summary>
    internal sealed partial class RevitModel
    {
        public List<KeyValuePair<string, long>> TextTypes() =>
            new FilteredElementCollector(_doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>()
                .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(t => new KeyValuePair<string, long>(t.Name, t.Id.Value())).ToList();

        public double TextSize(long textType)
        {
            var p = _doc.GetElement(Compat.Id(textType))?.get_Parameter(BuiltInParameter.TEXT_SIZE);
            return p == null ? 0 : p.AsDouble() * MmPerFoot;
        }

        public string CreateTable(string viewName, TableLayout layout, long textType, int scale)
        {
            var draftingType = new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .FirstOrDefault(t => t.ViewFamily == ViewFamily.Drafting) ?? throw new InvalidOperationException("The project has no drafting view type.");
            var taken = new HashSet<string>(new FilteredElementCollector(_doc).OfClass(typeof(ViewDrafting)).Cast<View>().Select(v => v.Name), StringComparer.OrdinalIgnoreCase);
            var name = Core.Text.NamePattern.Unique(viewName, taken);

            double F(double mm) => mm / MmPerFoot / scale;
            using var t = Quiet("CamelRoots import table");
            var view = ViewDrafting.Create(_doc, draftingType.Id);
            view.Scale = scale;
            view.Name = name;
            var options = new TextNoteOptions(Compat.Id(textType))
            {
                HorizontalAlignment = HorizontalTextAlignment.Left,
                VerticalAlignment = VerticalTextAlignment.Top,
            };
            foreach (var l in layout.Lines)
            {
                var a = new XYZ(F(l.X1), -F(l.Y1), 0);
                var b = new XYZ(F(l.X2), -F(l.Y2), 0);
                if (a.DistanceTo(b) < _doc.Application.ShortCurveTolerance) continue;
                _doc.Create.NewDetailCurve(view, Line.CreateBound(a, b));
            }
            foreach (var c in layout.Texts)
                TextNote.Create(_doc, view.Id, new XYZ(F(c.X), -F(c.Y), 0), c.Text, options);
            t.Commit();
            OpenLater(view.Id.Value());
            return name;
        }

        public List<ScheduleItem> Schedules() =>
            new FilteredElementCollector(_doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>()
                .Where(s => !s.IsTemplate && !s.IsTitleblockRevisionSchedule && !s.IsInternalKeynoteSchedule)
                .Select(s => new ScheduleItem
                {
                    Id = s.Id.Value(),
                    Name = s.Name,
                    Category = Category.GetCategory(_doc, s.Definition.CategoryId)?.Name ?? (s.Definition.IsKeySchedule ? "Key schedule" : "Multi-category"),
                })
                .ToList();

        public List<string?[]> ReadSchedule(long id)
        {
            var rows = new List<string?[]>();
            if (!(_doc.GetElement(Compat.Id(id)) is ViewSchedule s)) return rows;
            var data = s.GetTableData();
            // The header section holds the title; the column headings are the first body rows.
            foreach (var type in new[] { SectionType.Body })
            {
                var section = data.GetSectionData(type);
                if (section == null) continue;
                int cols = section.NumberOfColumns;
                for (int r = section.FirstRowNumber; r <= section.LastRowNumber; r++)
                {
                    var row = new string?[cols];
                    bool any = false;
                    for (int c = 0; c < cols; c++)
                    {
                        var text = s.GetCellText(type, r, section.FirstColumnNumber + c);
                        row[c] = text;
                        if (!string.IsNullOrEmpty(text)) any = true;
                    }
                    if (any) rows.Add(row);
                }
            }
            return rows;
        }

        public ParamTable ReadScheduleTable(long id)
        {
            if (!(_doc.GetElement(Compat.Id(id)) is ViewSchedule s)) return new ParamTable("Schedule");
            var elements = new FilteredElementCollector(_doc, s.Id).WhereElementIsNotElementType().ToElements().ToList();
            var infos = ModelData.Parameters(_doc, elements).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.First());
            var columns = new List<ParamColumn>();
            var def = s.Definition;
            foreach (var fid in def.GetFieldOrder())
            {
                var f = def.GetField(fid);
                var pid = f.ParameterId;
                if (pid == null || pid == ElementId.InvalidElementId) continue;
                string? rest = null;
                long v = pid.Value();
                if (v < 0) rest = "bip:" + v.ToString(CultureInfo.InvariantCulture);
                else if (_doc.GetElement(pid) is SharedParameterElement sp) rest = "guid:" + sp.GuidValue.ToString("D");
                else if (_doc.GetElement(pid) is ParameterElement pe) rest = "name:" + pe.GetDefinition().Name;
                if (rest == null) continue;
                bool onType = f.FieldType == ScheduleFieldType.ElementType;
                if (!infos.TryGetValue((onType ? "t:" : "i:") + rest, out var info) && !infos.TryGetValue((onType ? "i:" : "t:") + rest, out info)) continue;
                var c = info.ToColumn();
                c.Name = string.IsNullOrEmpty(f.ColumnHeading) ? info.Name : f.ColumnHeading;
                if (columns.All(x => x.Key != c.Key)) columns.Add(c);
            }
            foreach (var e in elements) _seen[e.Id.Value()] = e;
            return ModelData.Read(_doc, s.Name, elements, columns);
        }

        public ParamTable ReadTypes(string tableName, IReadOnlyList<long> ids, IReadOnlyList<ParamColumn> typeColumns)
        {
            var table = new ParamTable(tableName);
            table.Columns.Add(TableWorkbook.IdColumn());
            table.Columns.Add(new ParamColumn(ModelData.FamilyKey, "Family", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn(ModelData.TypeKey, "Type", ColumnKind.Identity));
            table.Columns.Add(new ParamColumn("@count", "Instances", ColumnKind.Identity));
            foreach (var c in typeColumns) if (table.IndexOfKey(c.Key) < 0) table.Columns.Add(new ParamColumn(c.Key, c.Name, c.Kind, c.ValueKind));

            // Ids may be instances (export) or the types themselves (reading back an edited sheet).
            var counts = new Dictionary<long, int>();
            var order = new List<long>();
            foreach (var id in ids)
            {
                var e = Get(id);
                if (e == null) continue;
                long tid = e is ElementType ? id : e.GetTypeId().Value();
                if (tid < 0) continue;
                if (!counts.ContainsKey(tid)) { counts[tid] = 0; order.Add(tid); }
                if (!(e is ElementType)) counts[tid]++;
            }
            foreach (var tid in order)
            {
                if (!(_doc.GetElement(Compat.Id(tid)) is ElementType type)) continue;
                var values = new string?[table.Columns.Count];
                values[0] = tid.ToString(CultureInfo.InvariantCulture);
                values[1] = type.FamilyName;
                values[2] = type.Name;
                values[3] = counts[tid].ToString(CultureInfo.InvariantCulture);
                for (int c = 4; c < values.Length; c++)
                {
                    var p = ModelData.Resolve(type, table.Columns[c].Key);
                    values[c] = p == null ? null : ModelData.Text(p);
                }
                table.Rows.Add(new ParamRow(tid, -1, values));
            }
            return table;
        }
    }
}
