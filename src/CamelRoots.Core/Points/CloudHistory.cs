using System;
using System.Collections.Generic;

namespace CamelRoots.Core.Points
{
    /// <summary>Undo/redo of filter states.</summary>
    public sealed class CloudHistory<T>
    {
        private readonly List<T> _undo = new List<T>();
        private readonly List<T> _redo = new List<T>();
        private int _limit = 50;

        public CloudHistory(T initial) { Current = initial; }

        public T Current { get; private set; }

        public int Limit
        {
            get => _limit;
            set { _limit = Math.Max(0, value); Trim(); }
        }

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;

        public void Push(T state)
        {
            _undo.Add(Current);
            Current = state;
            _redo.Clear();
            Trim();
        }

        public T Undo()
        {
            if (!CanUndo) return Current;
            _redo.Add(Current);
            Current = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            return Current;
        }

        public T Redo()
        {
            if (!CanRedo) return Current;
            _undo.Add(Current);
            Current = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            return Current;
        }

        public T Reset(T initial)
        {
            _undo.Clear(); _redo.Clear();
            Current = initial;
            return Current;
        }

        private void Trim()
        {
            if (_undo.Count > _limit) _undo.RemoveRange(0, _undo.Count - _limit);
        }
    }
}
