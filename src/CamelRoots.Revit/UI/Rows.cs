using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Data;
using System.Windows.Media;
using CamelRoots.Core.Data;
using CamelRoots.Core.Text;

namespace CamelRoots.UI
{
    /// <summary>Base for grid rows that notify.</summary>
    internal abstract class Notify : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>A tickable row with a name, a detail column and a count.</summary>
    internal sealed class PickRow<T> : Notify
    {
        private bool _on;

        public PickRow(T item, string name, string detail = "", int count = 0, Brush? dot = null)
        {
            Item = item;
            Name = name;
            Detail = detail;
            Count = count;
            Dot = dot ?? Brushes.Transparent;
        }

        public T Item { get; }
        public string Name { get; }
        public string Detail { get; }
        public int Count { get; }
        public Brush Dot { get; }

        public bool On
        {
            get => _on;
            set => Set(ref _on, value);
        }
    }

    internal static class Lists
    {
        /// <summary>Put a search filter over a collection's default view.</summary>
        public static void Filter<T>(ObservableCollection<PickRow<T>> rows, string query)
        {
            var q = SearchQuery.Parse(query);
            var view = CollectionViewSource.GetDefaultView(rows);
            view.Filter = q.IsEmpty ? null : (o => o is PickRow<T> r && (q.Matches(r.Name) || q.Matches(r.Name + " " + r.Detail)));
        }

        public static Brush KindBrush(ColumnKind kind) => kind switch
        {
            ColumnKind.Instance => Skin.Of("KindInstance"),
            ColumnKind.Type => Skin.Of("KindType"),
            ColumnKind.ReadOnly => Skin.Of("KindReadOnly"),
            _ => Skin.Of("Faint"),
        };
    }
}
