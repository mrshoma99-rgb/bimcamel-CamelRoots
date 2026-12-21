using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using CamelRoots.Core.Params;
using CamelRoots.Model;

namespace CamelRoots.Host
{
    /// <summary>Parameter Manager, on Revit.</summary>
    internal sealed partial class RevitModel
    {
        private List<KeyValuePair<string, object>>? _groups;

        private IEnumerable<(Definition Def, ElementBinding Binding)> Bindings()
        {
            var it = _doc.ParameterBindings.ForwardIterator();
            it.Reset();
            while (it.MoveNext())
                if (it.Key is Definition d && it.Current is ElementBinding b) yield return (d, b);
        }

        public List<ProjectParam> ProjectParameters()
        {
            var list = new List<ProjectParam>();
            foreach (var (d, b) in Bindings())
            {
                Guid? guid = null;
                if (d is InternalDefinition id && _doc.GetElement(id.Id) is SharedParameterElement sp) guid = sp.GuidValue;
                var cats = new List<string>();
                foreach (Category c in b.Categories) cats.Add(c.Name);
                cats.Sort(StringComparer.CurrentCultureIgnoreCase);
                list.Add(new ProjectParam(d.Name, b is InstanceBinding, guid.HasValue, Compat.DataTypeLabel(d), Compat.GroupLabel(d), cats, guid));
            }
            return list;
        }

        public string? SharedParameterFile
        {
            get
            {
                var f = _doc.Application.SharedParametersFilename;
                return string.IsNullOrEmpty(f) ? null : f;
            }
        }

        // The file is read by the engine, not by Revit, so browsing never changes Revit's setting.
        public List<SharedDef> ReadSharedFile(string path)
        {
            var file = Core.Params.SharedParameterFile.Load(path);
            return file.Parameters.Select(p => new SharedDef(p.Guid, p.Name, file.Group(p.GroupId)?.Name ?? "", p.DataType)).ToList();
        }

        public List<KeyValuePair<string, long>> BindableCategories()
        {
            var list = new List<KeyValuePair<string, long>>();
            foreach (Category c in _doc.Settings.Categories)
                if (c.AllowsBoundParameters) list.Add(new KeyValuePair<string, long>(c.Name, c.Id.Value()));
            list.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        public List<string> ParameterGroups()
        {
            _groups ??= Compat.ParameterGroups();
            return _groups.Select(g => g.Key).ToList();
        }

        public WriteResult Bind(string sharedFile, IReadOnlyList<Guid> guids, IReadOnlyList<long> categories, bool instance, string groupLabel)
        {
            var result = new WriteResult();
            _groups ??= Compat.ParameterGroups();
            var group = _groups.FirstOrDefault(g => g.Key == groupLabel);
            if (group.Key == null) group = _groups.First();

            var app = _doc.Application;
            var previous = app.SharedParametersFilename;
            try
            {
                // Revit only binds definitions from its current shared file, so point it at ours
                // for the call and put the user's setting back afterwards.
                app.SharedParametersFilename = sharedFile;
                var file = app.OpenSharedParameterFile();
                if (file == null) { result.Failures.Add("Revit could not open " + sharedFile + "."); return result; }
                var wanted = new HashSet<Guid>(guids);
                var defs = new List<ExternalDefinition>();
                foreach (DefinitionGroup g in file.Groups)
                    foreach (Definition d in g.Definitions)
                        if (d is ExternalDefinition ed && wanted.Contains(ed.GUID)) defs.Add(ed);

                var set = app.Create.NewCategorySet();
                foreach (var id in categories)
                {
                    var c = Category.GetCategory(_doc, Compat.Id(id));
                    if (c != null && c.AllowsBoundParameters) set.Insert(c);
                }
                if (set.IsEmpty) { result.Failures.Add("None of the ticked categories can take parameters."); return result; }

                using (var t = new Transaction(_doc, "CamelRoots add parameters"))
                {
                    t.Start();
                    foreach (var d in defs)
                    {
                        Binding binding = instance ? (Binding)app.Create.NewInstanceBinding(set) : app.Create.NewTypeBinding(set);
                        try
                        {
                            if (Compat.Bind(_doc, d, binding, group.Value)) result.Written++;
                            else result.Failures.Add(d.Name + ": Revit refused the binding.");
                        }
                        catch (Exception ex) { result.Failures.Add(d.Name + ": " + ex.Message); }
                    }
                    if (result.Written > 0) t.Commit(); else t.RollBack();
                }
                foreach (var g in guids) if (defs.All(d => d.GUID != g)) result.Failures.Add(g + ": not found in the file.");
            }
            finally
            {
                try { app.SharedParametersFilename = previous ?? ""; } catch (Exception) { }
            }
            return result;
        }

        public WriteResult CreateShared(string sharedFile, IReadOnlyList<NewParameter> items)
        {
            var result = new WriteResult();
            var file = File.Exists(sharedFile) ? Core.Params.SharedParameterFile.Load(sharedFile) : new Core.Params.SharedParameterFile();
            var taken = new HashSet<string>(file.Parameters.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
            var fresh = new List<NewParameter>();
            foreach (var p in items)
            {
                if (taken.Add(p.Name)) fresh.Add(p);
                else result.Failures.Add(p.Name + ": already in the file.");
            }
            result.Written = ParamDefinitions.AddTo(file, fresh).Count;
            if (result.Written > 0)
            {
                var dir = Path.GetDirectoryName(sharedFile);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                file.Save(sharedFile);
            }
            return result;
        }

        public WriteResult RemoveParameters(IReadOnlyList<string> names)
        {
            var result = new WriteResult();
            var wanted = new HashSet<string>(names, StringComparer.Ordinal);
            var defs = Bindings().Select(b => b.Def).Where(d => wanted.Contains(d.Name)).ToList();
            using (var t = new Transaction(_doc, "CamelRoots remove parameters"))
            {
                t.Start();
                foreach (var d in defs)
                {
                    try
                    {
                        // Deleting the parameter element removes the binding and every value.
                        if (d is InternalDefinition id && id.Id != ElementId.InvalidElementId) _doc.Delete(id.Id);
                        else _doc.ParameterBindings.Remove(d);
                        result.Written++;
                    }
                    catch (Exception ex) { result.Failures.Add(d.Name + ": " + ex.Message); }
                }
                if (result.Written > 0) t.Commit(); else t.RollBack();
            }
            return result;
        }

        public WriteResult ApplyParameters(string sharedFile, string sharedGroup, IReadOnlyList<ParamChange> changes)
        {
            var result = new WriteResult();
            var deletes = changes.Where(c => c.Kind == ParamChangeKind.Delete).Select(c => c.Param.Name).ToList();
            if (deletes.Count > 0) Add(result, RemoveParameters(deletes));

            var ids = BindableCategories().GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
            List<long> Cats(StagedParam p) => p.Categories.Where(ids.ContainsKey).Select(c => ids[c]).ToList();

            // Re-bind: same definition, new categories, kind or group.
            var rebinds = changes.Where(c => c.Kind == ParamChangeKind.Rebind).ToList();
            if (rebinds.Count > 0)
            {
                _groups ??= Compat.ParameterGroups();
                var defs = Bindings().ToDictionary(b => b.Def.Name, b => b.Def, StringComparer.Ordinal);
                var app = _doc.Application;
                using var t = new Transaction(_doc, "CamelRoots change parameters");
                t.Start();
                foreach (var c in rebinds)
                {
                    if (!defs.TryGetValue(c.Param.Name, out var def)) { result.Failures.Add(c.Param.Name + ": no longer in the project."); continue; }
                    var set = app.Create.NewCategorySet();
                    foreach (var id in Cats(c.Param)) { var cat = Category.GetCategory(_doc, Compat.Id(id)); if (cat != null) set.Insert(cat); }
                    if (set.IsEmpty) { result.Failures.Add(c.Param.Name + ": none of its categories can take parameters."); continue; }
                    var group = _groups.FirstOrDefault(g => g.Key == c.Param.Group);
                    if (group.Key == null) group = _groups.First();
                    Binding binding = c.Param.Instance ? (Binding)app.Create.NewInstanceBinding(set) : app.Create.NewTypeBinding(set);
                    try
                    {
                        if (Compat.Bind(_doc, def, binding, group.Value)) result.Written++;
                        else result.Failures.Add(c.Param.Name + ": Revit refused the change.");
                    }
                    catch (Exception ex) { result.Failures.Add(c.Param.Name + ": " + ex.Message); }
                }
                if (result.Written > 0) t.Commit(); else t.RollBack();
            }

            // Create: new definitions go into the shared file first, so they bind as shared parameters.
            var creates = changes.Where(c => c.Kind == ParamChangeKind.Create).Select(c => c.Param).ToList();
            if (creates.Count > 0)
            {
                if (string.IsNullOrWhiteSpace(sharedFile)) { result.Failures.Add("Choose a shared parameter file for the new parameters."); return result; }
                var fresh = creates.Where(p => p.Guid == null).ToList();
                if (fresh.Count > 0)
                {
                    var items = fresh.Select((p, i) => new NewParameter(p.Name, ParamDefinitions.TryParseKind(p.DataType, out var k) ? k : SpecKind.Text, sharedGroup, i + 1)).ToList();
                    var made = CreateShared(sharedFile, items);
                    result.Failures.AddRange(made.Failures);
                    var file = Core.Params.SharedParameterFile.Load(sharedFile);
                    foreach (var p in fresh) p.Guid = file.Parameters.FirstOrDefault(x => string.Equals(x.Name, p.Name, StringComparison.OrdinalIgnoreCase))?.Guid;
                }
                foreach (var g in creates.Where(p => p.Guid != null).GroupBy(p => (p.Instance, p.Group, string.Join("|", Cats(p).OrderBy(x => x)))))
                {
                    var first = g.First();
                    Add(result, Bind(sharedFile, g.Select(p => p.Guid!.Value).ToList(), Cats(first), first.Instance, first.Group));
                }
            }
            return result;
        }

        private static void Add(WriteResult into, WriteResult from)
        {
            into.Written += from.Written;
            into.Failures.AddRange(from.Failures);
        }
    }
}
