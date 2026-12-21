using System.Collections.Generic;

namespace CamelRoots.Core.Frame
{
    /// <summary>Where a row of a staging grid stands against the model.</summary>
    public enum StageState
    {
        /// <summary>As it is in the model.</summary>
        Unchanged = 0,
        /// <summary>Edited here, not yet written.</summary>
        Modified = 1,
        /// <summary>New here; Apply creates it.</summary>
        ToCreate = 2,
        /// <summary>Marked for deletion; Apply deletes it.</summary>
        ToDelete = 3,
        /// <summary>Its source changed since it was written; Apply updates it.</summary>
        Outdated = 4,
        /// <summary>Its source is gone; it cannot be updated.</summary>
        Missing = 5,
    }

    /// <summary>The footer counts of a staging grid.</summary>
    public readonly struct StageCounts
    {
        public StageCounts(int total, int selected, int unchanged, int modified, int toCreate, int toDelete)
        {
            Total = total; Selected = selected; Unchanged = unchanged; Modified = modified; ToCreate = toCreate; ToDelete = toDelete;
        }

        public int Total { get; }
        public int Selected { get; }
        public int Unchanged { get; }
        public int Modified { get; }
        public int ToCreate { get; }
        public int ToDelete { get; }

        /// <summary>Whether Apply has anything to write.</summary>
        public bool HasChanges => Modified + ToCreate + ToDelete > 0;

        public static StageCounts Of(IEnumerable<(StageState State, bool Selected)> rows)
        {
            int total = 0, sel = 0, un = 0, mod = 0, cre = 0, del = 0;
            foreach (var (state, selected) in rows)
            {
                total++;
                if (selected) sel++;
                switch (state)
                {
                    case StageState.Modified: mod++; break;
                    case StageState.ToCreate: cre++; break;
                    case StageState.ToDelete: del++; break;
                    default: un++; break;
                }
            }
            return new StageCounts(total, sel, un, mod, cre, del);
        }
    }

    /// <summary>
    /// Tracks a row's edits against the values it was loaded with, so a value typed back to
    /// what it was counts as unchanged again. Keys are column names.
    /// </summary>
    public sealed class StagedValues
    {
        private readonly Dictionary<string, string> _original = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _current = new Dictionary<string, string>();

        public StagedValues(IEnumerable<KeyValuePair<string, string>>? original = null, bool isNew = false)
        {
            if (original != null) foreach (var kv in original) { _original[kv.Key] = kv.Value ?? ""; _current[kv.Key] = kv.Value ?? ""; }
            IsNew = isNew;
        }

        public bool IsNew { get; }
        public bool MarkedForDelete { get; set; }

        public string this[string key]
        {
            get => _current.TryGetValue(key, out var v) ? v : "";
            set => _current[key] = value ?? "";
        }

        public string Original(string key) => _original.TryGetValue(key, out var v) ? v : "";

        public bool Changed(string key) => this[key] != Original(key);

        /// <summary>The columns whose value differs from the model.</summary>
        public IEnumerable<string> ChangedKeys()
        {
            foreach (var k in _current.Keys) if (Changed(k)) yield return k;
        }

        public StageState State
        {
            get
            {
                if (MarkedForDelete) return StageState.ToDelete;
                if (IsNew) return StageState.ToCreate;
                foreach (var k in _current.Keys) if (Changed(k)) return StageState.Modified;
                return StageState.Unchanged;
            }
        }

        /// <summary>Back to the values the row was loaded with.</summary>
        public void Revert()
        {
            _current.Clear();
            foreach (var kv in _original) _current[kv.Key] = kv.Value;
            MarkedForDelete = false;
        }

        /// <summary>After Apply wrote the row: its current values are now the model's.</summary>
        public void Accept()
        {
            _original.Clear();
            foreach (var kv in _current) _original[kv.Key] = kv.Value;
        }
    }
}
