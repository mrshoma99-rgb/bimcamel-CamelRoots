using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Families;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Family Editor's library tabs on Revit: export, import, names, worksets and health.</summary>
    internal sealed partial class RevitModel
    {
        public int RevitYear => int.Parse(Compat.BuiltFor, CultureInfo.InvariantCulture);

        public List<FamilyTypeRow> FamilyTypes(Scope scope, bool includeLinks)
        {
            HashSet<long>? used = null;
            if (scope != Scope.WholeModel && !_isLink)
            {
                used = new HashSet<long>();
                foreach (var e in ModelData.Elements(_doc, _uidoc, scope, true))
                {
                    var t = e.GetTypeId();
                    if (t != ElementId.InvalidElementId) used.Add(t.Value());
                }
            }
            var list = TypesOf(_doc, "", -1, used, all: true);
            if (includeLinks)
                foreach (var link in new FilteredElementCollector(_doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                {
                    var ld = link.GetLinkDocument();
                    if (ld == null) continue;
                    if (list.Any(r => r.LinkId >= 0 && r.Link == ld.Title)) continue;
                    list.AddRange(TypesOf(ld, ld.Title, link.Id.Value(), null, all: false));
                }
            return list;
        }

        private static List<FamilyTypeRow> TypesOf(Document doc, string link, long linkId, HashSet<long>? used, bool all)
        {
            var list = new List<FamilyTypeRow>();
            foreach (var t in new FilteredElementCollector(doc).WhereElementIsElementType().Cast<ElementType>())
            {
                if (used != null && !used.Contains(t.Id.Value())) continue;
                var cat = t.Category;
                if (cat == null) continue;
                FamilyKind kind;
                long famId;
                string fam;
                if (t is FamilySymbol fs)
                {
                    if (fs.Family == null || fs.Family.IsInPlace || !fs.Family.IsEditable) continue;
                    kind = FamilyKind.Loadable; famId = fs.Family.Id.Value(); fam = fs.Family.Name;
                }
                else if (!all) continue;
                else if (t is GroupType)
                {
                    if (cat.Id.Value() != (long)BuiltInCategory.OST_IOSModelGroups) continue;
                    kind = FamilyKind.ModelGroup; famId = t.Id.Value(); fam = t.Name;
                }
                else if (t is AssemblyType) { kind = FamilyKind.Assembly; famId = t.Id.Value(); fam = t.Name; }
                else
                {
                    if (cat.CategoryType != CategoryType.Model || string.IsNullOrEmpty(t.FamilyName)) continue;
                    kind = FamilyKind.System; famId = -1; fam = t.FamilyName;
                }
                list.Add(new FamilyTypeRow { FamilyId = famId, TypeId = t.Id.Value(), Family = fam, Type = t.Name, Category = cat.Name, Kind = kind, Link = link, LinkId = linkId });
            }
            return list;
        }

        public WriteResult RenameFamilyNames(IReadOnlyList<KeyValuePair<long, string>> renames)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots rename families");
            // Through a temporary name first, so swapping two names never collides.
            var staged = new List<(Element E, string Name)>();
            foreach (var kv in renames)
            {
                var e = _doc.GetElement(Compat.Id(kv.Key));
                if (e == null) continue;
                try { e.Name = "~cr~" + e.Id.Value().ToString(CultureInfo.InvariantCulture); staged.Add((e, kv.Value)); }
                catch (Exception ex) { r.Failures.Add(e.Name + ": " + ex.Message); }
            }
            foreach (var (e, name) in staged)
            {
                try { e.Name = name; r.Written++; }
                catch (Exception ex) { r.Failures.Add(name + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        private static int FileYear(string path)
        {
            try
            {
                var f = BasicFileInfo.Extract(path).Format;
                return int.TryParse(new string((f ?? "").Where(char.IsDigit).Take(4).ToArray()), out var y) ? y : 0;
            }
            catch (Exception) { return 0; }
        }

        public Dictionary<string, int> FileYears(IReadOnlyList<string> paths) => paths.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(p => p, FileYear, StringComparer.OrdinalIgnoreCase);

        private const string AliasSuffix = ".alias.txt";

        public WriteResult ExportFamilies(IReadOnlyList<ExportTarget> rows, LibraryPrefs prefs, Action<double>? progress = null)
        {
            var r = new WriteResult();
            int year = RevitYear;
            for (int i = 0; i < rows.Count; i++)
            {
                progress?.Invoke((double)i / Math.Max(1, rows.Count));
                var row = rows[i];
                if (row.TooLong) { r.Failures.Add(row.Name + ": the path is longer than Windows allows; choose a shorter folder."); continue; }
                Document? source = _doc;
                if (row.Link.Length > 0)
                    source = new FilteredElementCollector(_doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>().Select(l => l.GetLinkDocument()).FirstOrDefault(d => d != null && d.Title == row.Link);
                if (!(source?.GetElement(Compat.Id(row.Family)) is Family fam)) { r.Failures.Add(row.Name + ": the family is gone."); continue; }
                Document? fd = null;
                try
                {
                    var dir = Path.GetDirectoryName(row.Path)!;
                    Directory.CreateDirectory(dir);
                    string path = row.Path;
                    if (File.Exists(path) && FileYear(path) > year)
                    {
                        path = FamilyLibrary.Versioned(path, year);
                        File.WriteAllText(path + AliasSuffix, fam.Name);
                        r.Notes.Add(Path.GetFileName(row.Path) + " is from a newer Revit; saved as " + Path.GetFileName(path) + ".");
                    }
                    fd = source.EditFamily(fam);
                    fd.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true, MaximumBackups = Math.Max(1, prefs.MaxBackups) });
                    fd.Close(false);
                    fd = null;
                    Tidy(path, prefs);
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(row.Name + ": " + ex.Message); }
                finally { try { fd?.Close(false); } catch (Exception) { } }
            }
            progress?.Invoke(1);
            return r;
        }

        /// <summary>Revit's numbered backups go to zBackup, keeping the newest few, or are deleted.</summary>
        private static void Tidy(string path, LibraryPrefs prefs)
        {
            try
            {
                var dir = Path.GetDirectoryName(path)!;
                var backupDir = Path.Combine(dir, "zBackup");
                var beside = Directory.EnumerateFiles(dir, "*.rfa").ToList();
                var kept = Directory.Exists(backupDir) ? Directory.EnumerateFiles(backupDir, "*.rfa").ToList() : new List<string>();
                var (delete, move) = FamilyLibrary.Backups(path, beside, kept, prefs.DeleteBackups, prefs.MaxBackups);
                foreach (var f in delete) try { File.Delete(f); } catch (Exception) { }
                if (move.Count > 0) Directory.CreateDirectory(backupDir);
                foreach (var f in move)
                    try
                    {
                        var to = Path.Combine(backupDir, Path.GetFileName(f));
                        if (File.Exists(to)) File.Delete(to);
                        File.Move(f, to);
                    }
                    catch (Exception) { }
            }
            catch (Exception) { }
        }

        public WriteResult LoadFamilies(IReadOnlyList<string> paths, Action<double>? progress = null)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots load families");
            for (int i = 0; i < paths.Count; i++)
            {
                progress?.Invoke((double)i / Math.Max(1, paths.Count));
                try
                {
                    if (!_doc.LoadFamily(paths[i], new Overwrite(), out Family f) || f == null)
                    {
                        // Revit returns false when the same family is already loaded and unchanged.
                        r.Notes.Add(Path.GetFileName(paths[i]) + ": already loaded and unchanged.");
                        continue;
                    }
                    var alias = paths[i] + AliasSuffix;
                    if (File.Exists(alias))
                    {
                        var name = File.ReadAllText(alias).Trim();
                        if (name.Length > 0 && name != f.Name) try { f.Name = name; } catch (Exception) { r.Notes.Add(Path.GetFileName(paths[i]) + ": kept the file's name; " + name + " is taken."); }
                    }
                    r.Written++;
                }
                catch (Exception ex) { r.Failures.Add(Path.GetFileName(paths[i]) + ": " + ex.Message); }
            }
            Finish(t, r);
            progress?.Invoke(1);
            return r;
        }

        // ── Worksets ──

        public bool IsWorkshared => _doc.IsWorkshared;

        public List<KeyValuePair<string, long>> Worksets() =>
            new FilteredWorksetCollector(_doc).OfKind(WorksetKind.UserWorkset).ToWorksets()
                .OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(w => new KeyValuePair<string, long>(w.Name, w.Id.IntegerValue)).ToList();

        public WriteResult CreateWorkset(string name)
        {
            var r = new WriteResult();
            if (!_doc.IsWorkshared) { r.Failures.Add("The model is not workshared."); return r; }
            if (!WorksetTable.IsWorksetNameUnique(_doc, name)) { r.Failures.Add(name + " is taken."); return r; }
            using (var t = new Transaction(_doc, "CamelRoots create workset"))
            {
                t.Start();
                try { Workset.Create(_doc, name); t.Commit(); r.Written = 1; }
                catch (Exception ex) { t.RollBack(); r.Failures.Add(ex.Message); }
            }
            return r;
        }

        public WriteResult RenameWorkset(long id, string name)
        {
            var r = new WriteResult();
            using (var t = new Transaction(_doc, "CamelRoots rename workset"))
            {
                t.Start();
                try { WorksetTable.RenameWorkset(_doc, new WorksetId((int)id), name); t.Commit(); r.Written = 1; }
                catch (Exception ex) { t.RollBack(); r.Failures.Add(ex.Message); }
            }
            return r;
        }

        public List<WorksetRow> ElementWorksets(Scope scope, IReadOnlyCollection<long> categories)
        {
            var cats = new HashSet<long>(categories);
            var list = new List<WorksetRow>();
            foreach (var e in ModelData.Elements(_doc, _isLink ? null : _uidoc, scope, false))
            {
                if (e.Category == null || !cats.Contains(e.Category.Id.Value())) continue;
                var p = e.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM);
                if (p == null) continue;
                var type = _doc.GetElement(e.GetTypeId()) as ElementType;
                var level = e.LevelId != ElementId.InvalidElementId ? _doc.GetElement(e.LevelId)?.Name ?? "" : "";
                list.Add(new WorksetRow
                {
                    Id = e.Id.Value(), Category = e.Category.Name,
                    Family = type?.FamilyName ?? "", Type = type?.Name ?? e.Name, Level = level,
                    Workset = e.WorksetId.IntegerValue, ReadOnly = p.IsReadOnly,
                });
            }
            return list;
        }

        public WriteResult SetWorksets(IReadOnlyList<KeyValuePair<long, long>> elementToWorkset)
        {
            var r = new WriteResult();
            var t = Quiet("CamelRoots set worksets");
            foreach (var kv in elementToWorkset)
            {
                var e = _doc.GetElement(Compat.Id(kv.Key));
                var p = e?.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM);
                if (p == null || p.IsReadOnly) { r.Failures.Add(kv.Key + ": the workset can't be changed (it may be hosted or in a group)."); continue; }
                try { p.Set((int)kv.Value); r.Written++; }
                catch (Exception ex) { r.Failures.Add(kv.Key + ": " + ex.Message); }
            }
            Finish(t, r);
            return r;
        }

        // ── Health ──

        public Dictionary<long, HealthResult> CheckHealth(IReadOnlyList<FamilyTypeRow> types, Action<double>? progress, Func<bool> cancelled)
        {
            var results = new Dictionary<long, HealthResult>();
            var byFamily = types.Where(t => t.Kind == FamilyKind.Loadable && t.LinkId < 0).GroupBy(t => t.FamilyId).ToList();
            for (int i = 0; i < byFamily.Count; i++)
            {
                if (cancelled()) break;
                progress?.Invoke((double)i / Math.Max(1, byFamily.Count));
                var family = new HealthResult();
                double? size = null;
                int parameters = 0;
                bool opened = false;
                bool hasCategory = false, hasFamily = _doc.GetElement(Compat.Id(byFamily[i].Key)) is Family;
                Document? fd = null;
                try
                {
                    if (_doc.GetElement(Compat.Id(byFamily[i].Key)) is Family f)
                    {
                        hasCategory = f.FamilyCategory != null;
                        fd = _doc.EditFamily(f);
                        parameters = fd.FamilyManager.Parameters.Size;
                        opened = true;
                        foreach (var w in fd.GetWarnings())
                        {
                            var text = w.GetDescriptionText();
                            if (w.GetSeverity() == FailureSeverity.Error || w.GetSeverity() == FailureSeverity.DocumentCorruption) family.Errors.Add(text);
                            else family.Warnings.Add(text);
                        }
                        var path = fd.PathName;
                        if (!string.IsNullOrEmpty(path))
                        {
                            if (File.Exists(path)) size = new FileInfo(path).Length / 1048576.0;
                            else family.Errors.Add("File not found: " + path);
                        }
                        else
                        {
                            var tmp = Path.Combine(Path.GetTempPath(), "cr-health-" + Guid.NewGuid().ToString("N") + ".rfa");
                            fd.SaveAs(tmp, new SaveAsOptions { OverwriteExistingFile = true });
                            size = new FileInfo(tmp).Length / 1048576.0;
                            try { File.Delete(tmp); } catch (Exception) { }
                        }
                    }
                }
                catch (Exception ex) { family.Errors.Add("Could not be checked: " + ex.Message); }
                finally { try { fd?.Close(false); } catch (Exception) { } }

                foreach (var t in byFamily[i])
                {
                    var r = new HealthResult { SizeMb = size };
                    r.Errors.AddRange(family.Errors);
                    r.Warnings.AddRange(family.Warnings);
                    FamilyHealth.Basics(r, hasCategory || !opened, hasFamily, opened ? parameters : 1, t.Type);
                    results[t.TypeId] = r;
                }
            }
            progress?.Invoke(1);
            return results;
        }
    }
}
