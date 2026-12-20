using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Ids;
using CamelRoots.Core.Params;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    internal sealed partial class RevitModel
    {
        // ── IDS Checker: mapping, parameters, export ──

        public Dictionary<string, List<string>> IfcCategories()
        {
            // Only categories with elements in the model, so the column names what will export.
            var present = new HashSet<long>();
            foreach (var e in new FilteredElementCollector(_doc).WhereElementIsNotElementType())
            {
                var c = e.Category;
                if (c != null && c.CategoryType == CategoryType.Model) present.Add(c.Id.Value());
            }
            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (Category c in _doc.Settings.Categories)
            {
                if (c.CategoryType != CategoryType.Model || !present.Contains(c.Id.Value()) || NotIfc.Contains(c.Id.Value())) continue;
                var (entity, _) = IfcMapping.For(c.BuiltIn().ToString(), null);
                if (entity.Length == 0) continue;
                if (!map.TryGetValue(entity, out var list)) map[entity] = list = new List<string>();
                list.Add(c.Name);
            }
            foreach (var l in map.Values) l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return map;
        }

        public List<string> MappableParameters(IReadOnlyCollection<string> categories)
        {
            var wanted = new HashSet<string>(categories, StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var c in Categories(Scope.WholeModel, false).Where(c => wanted.Contains(c.Name)))
                foreach (var p in Parameters(c, 100)) names.Add(p.Name);
            return names.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>CamelRoots' own shared file for parameters made from IDS properties.</summary>
        private static string IdsSharedFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BIMCamel", "CamelRoots", "IDS parameters.txt");

        public WriteResult CreateIdsParameters(IReadOnlyList<IdsParamRow> rows)
        {
            var result = new WriteResult();
            var path = IdsSharedFile;
            var file = File.Exists(path) ? Core.Params.SharedParameterFile.Load(path) : new Core.Params.SharedParameterFile();
            var fresh = new List<NewParameter>();
            foreach (var r in rows)
                if (!file.Parameters.Any(p => string.Equals(p.Name, r.Name, StringComparison.OrdinalIgnoreCase)))
                    fresh.Add(new NewParameter(r.Name, Kind(r.RevitType), "IDS", 0));
            if (fresh.Count > 0)
            {
                ParamDefinitions.AddTo(file, fresh);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                file.Save(path);
            }

            var byName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (Category c in _doc.Settings.Categories) byName[c.Name] = c.Id.Value();
            foreach (var r in rows)
            {
                var def = file.Parameters.First(p => string.Equals(p.Name, r.Name, StringComparison.OrdinalIgnoreCase));
                var cats = r.Categories.Where(byName.ContainsKey).Select(n => byName[n]).ToList();
                if (cats.Count == 0) { result.Failures.Add(r.Name + ": none of its categories are in this model."); continue; }
                var b = Bind(path, new[] { def.Guid }, cats, r.Instance, r.Group);
                result.Written += b.Written;
                result.Failures.AddRange(b.Failures.Select(f => f.StartsWith(r.Name, StringComparison.OrdinalIgnoreCase) ? f : r.Name + ": " + f));
            }
            return result;
        }

        private static SpecKind Kind(string revitType) => revitType switch
        {
            "YesNo" => SpecKind.YesNo,
            "Integer" => SpecKind.Integer,
            "Number" => SpecKind.Number,
            "Length" => SpecKind.Length,
            "Area" => SpecKind.Area,
            "Volume" => SpecKind.Volume,
            "Angle" => SpecKind.Angle,
            _ => SpecKind.Text,
        };

        public WriteResult ExportIdsIfc(IfcSettings s, bool activeView, string psetFile, string path)
        {
            var r = new WriteResult();
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir)) { r.Failures.Add("No folder to export to."); return r; }
            // The IFC exporter needs an open transaction; nothing it does is kept.
            using var t = new Transaction(_doc, "CamelRoots IFC export");
            t.Start();
            try
            {
                var o = new IFCExportOptions
                {
                    FileVersion = s.Version switch { 1 => IFCVersion.IFC4RV, 2 => IFCVersion.IFC4DTV, 3 => IFCVersion.IFC2x3BFM, 4 => IFCVersion.IFCCOBIE, _ => IFCVersion.IFC2x3CV2 },
                    ExportBaseQuantities = s.BaseQuantities,
                };
                var view = _uidoc.ActiveView;
                if (activeView && view != null) o.FilterViewId = view.Id;
                o.AddOption("VisibleElementsOfCurrentView", activeView ? "true" : "false");
                o.AddOption("ExportIFCCommonPropertySets", "true");
                o.AddOption("ExportUserDefinedPsets", "true");
                o.AddOption("ExportUserDefinedPsetsFileName", psetFile);
                if (!_doc.Export(dir, Path.GetFileName(path), o)) r.Failures.Add("the IFC exporter reported a failure.");
                else r.Written = 1;
            }
            catch (Exception ex) { r.Failures.Add(ex.Message); }
            finally { t.RollBack(); }
            return r;
        }

        public WriteResult BoxAround(IReadOnlyCollection<long> ids)
        {
            var r = new WriteResult();
            XYZ? min = null, max = null;
            foreach (var id in ids)
            {
                var bb = _doc.GetElement(Compat.Id(id))?.get_BoundingBox(null);
                if (bb == null) continue;
                foreach (var c in Corners(bb))
                {
                    min = min == null ? c : new XYZ(Math.Min(min.X, c.X), Math.Min(min.Y, c.Y), Math.Min(min.Z, c.Z));
                    max = max == null ? c : new XYZ(Math.Max(max.X, c.X), Math.Max(max.Y, c.Y), Math.Max(max.Z, c.Z));
                }
            }
            if (min == null || max == null) { r.Failures.Add("These elements have no 3D extent."); return r; }
            // The active 3D view, or else the default 3D view.
            var view = _uidoc.ActiveView as View3D;
            if (view == null || view.IsTemplate)
                view = new FilteredElementCollector(_doc).OfClass(typeof(View3D)).Cast<View3D>()
                    .Where(v => !v.IsTemplate && !v.IsPerspective).OrderBy(v => v.Name.StartsWith("{3D", StringComparison.Ordinal) ? 0 : 1).FirstOrDefault();
            if (view == null) { r.Failures.Add("The model has no 3D view to box."); return r; }
            double o = 300 / MmPerFoot;
            using (var t = new Transaction(_doc, "CamelRoots section box"))
            {
                t.Start();
                try
                {
                    view.IsSectionBoxActive = true;
                    view.SetSectionBox(new BoundingBoxXYZ { Min = new XYZ(min.X - o, min.Y - o, min.Z - o), Max = new XYZ(max.X + o, max.Y + o, max.Z + o) });
                    t.Commit();
                    r.Written = 1;
                    OpenLater(view.Id.Value());
                }
                catch (Exception ex) { t.RollBack(); r.Failures.Add(ex.Message); }
            }
            return r;
        }
    }
}
