using System;
using System.Collections.Generic;
using MountainPlanner.UI.Tools;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// A table's rows, kept between fills (Bug Bash 2 BB109): a fill names each row it shows, in order, with a signature of
    /// everything the row shows. A row whose signature is unchanged keeps its elements and its menus, so a setting chosen
    /// on one row builds one row (it was every row of the table, twice a pick), and the list keeps its place: the scroll
    /// view is the same one. Rows a fill doesn't name go.
    /// </summary>
    sealed class KeptRows
    {
        sealed class Entry
        {
            public string Sig;
            public VisualElement Row;
            public readonly List<ToolDropdown> Menus = new List<ToolDropdown>();
        }

        readonly Dictionary<ulong, Entry> _rows = new Dictionary<ulong, Entry>();
        readonly HashSet<ulong> _seen = new HashSet<ulong>();
        readonly List<ulong> _gone = new List<ulong>();
        VisualElement _note;
        int _at;

        /// <summary>The list the rows stand in; a fill puts it in its table.</summary>
        public readonly ScrollView View;

        /// <summary>The rows built so far, over every fill (tests: an unchanged table builds none).</summary>
        public int Built { get; private set; }

        public KeptRows(string viewClass)
        {
            View = new ScrollView(ScrollViewMode.Vertical);
            View.AddToClassList(viewClass);
        }

        public void Begin()
        {
            _at = 0;
            _seen.Clear();
            if (_note != null) { _note.RemoveFromHierarchy(); _note = null; }
        }

        /// <summary>
        /// The next row down. <paramref name="build"/> makes the row, adding its menus to the list it is given; it runs
        /// only when the row is new or its signature changed. Returns the row's menus.
        /// </summary>
        public IReadOnlyList<ToolDropdown> Row(ulong id, string sig, Func<List<ToolDropdown>, VisualElement> build)
        {
            if (!_rows.TryGetValue(id, out var e) || e.Sig != sig)
            {
                if (e != null) Drop(e);
                e = new Entry { Sig = sig };
                e.Row = build(e.Menus);
                _rows[id] = e;
                Built++;
            }
            _seen.Add(id);
            var box = View.contentContainer;
            if (_at >= box.childCount || box[_at] != e.Row) box.Insert(_at, e.Row);
            _at++;
            return e.Menus;
        }

        /// <summary>The fill is over: the rows it didn't name go. <paramref name="note"/> shows when it named none.</summary>
        public void End(VisualElement note = null)
        {
            _gone.Clear();
            foreach (var kv in _rows) if (!_seen.Contains(kv.Key)) _gone.Add(kv.Key);
            foreach (ulong id in _gone) { Drop(_rows[id]); _rows.Remove(id); }
            if (_at == 0 && note != null) { _note = note; View.Add(note); }
        }

        static void Drop(Entry e)
        {
            foreach (var d in e.Menus) d.Close();
            e.Row.RemoveFromHierarchy();
        }
    }
}
