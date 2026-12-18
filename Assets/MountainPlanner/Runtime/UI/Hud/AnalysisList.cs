using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// An Analysis tab's list (task 08, owner TL9; task 09 reuses it for Lifts), ported from the mockup's listTab: a count
    /// and Clear filters (greyed until something is sorted or filtered); a sortable or filterable column's title opens its spreadsheet-style menu (4.21, owner)
    /// (sort, the values to show, Clear filter); rows that light their thing on the map while hovered and open its card
    /// when chosen (owner, #87). Rows are rebuilt only when the rows or the filters change, never per frame.
    /// </summary>
    public sealed class AnalysisList
    {
        public sealed class Column
        {
            public string Title;
            public bool Numeric;
            public float Grow = 1;
            public Func<Row, string> Cell;
            /// <summary>Sorts by it when set (the mockup's Length and Vertical).</summary>
            public Func<Row, double> SortKey;
            /// <summary>Filters by it when set: each row's value, and the values with their labels, in menu order.</summary>
            public Func<Row, string> Bin;
            public (string Value, string Label)[] Bins;
            /// <summary>A class on its header and cells (e.g. an-cell--gap, a text column after a figure).</summary>
            public string Class;
            /// <summary>Task 4.11 PR B: a small plate before the text (a lift's number or letter), when set.</summary>
            public Func<Row, string> Lead;
        }

        public sealed class Row
        {
            public ulong Id;
            public object Data;
        }

        public VisualElement Root { get; }
        /// <summary>A row under the pointer (0 when none): the thing lights on the map.</summary>
        public event Action<ulong> Hovered;
        /// <summary>A row clicked or chosen with Enter: its focus card opens.</summary>
        public event Action<ulong> Chosen;

        readonly string _noun, _id;
        readonly Column[] _cols;
        readonly Label _count, _foot;
        readonly Button _clear;
        readonly VisualElement _head, _rows, _menu;
        readonly List<Row> _all = new List<Row>();
        readonly Dictionary<int, HashSet<string>> _hidden = new Dictionary<int, HashSet<string>>();
        int _sortCol = -1;
        bool[] _leadRoom;
        bool _sortUp;
        int _menuCol = -1;
        ulong _focused;
        string _footText;
        readonly Dictionary<ulong, Button> _rowButtons = new Dictionary<ulong, Button>();
        // Bug Bash 2 BB110 and BB109: what is on screen, so a redraw that changes only cell text sets the text. The titles,
        // the row buttons and the open column menu used to be made again twice a second while the clock ran, under the
        // pointer: a click that landed across a redraw was lost and the scroll jumped.
        string _headSig, _menuSig, _rowsSig;
        readonly List<ulong> _builtIds = new List<ulong>();
        readonly System.Text.StringBuilder _sig = new System.Text.StringBuilder();

        /// <param name="id">The elements' name part when two lists share a noun (task P3-10's Network tab); the noun by default.</param>
        public AnalysisList(string noun, Column[] columns, string id = null)
        {
            _noun = noun;
            _id = id ?? noun;
            _cols = columns;
            Root = new VisualElement { name = "an-list-" + _id };
            Root.AddToClassList("an-list");
            var tools = new VisualElement();
            tools.AddToClassList("an-tools");
            _count = new Label { name = "an-count-" + _id };
            _count.AddToClassList("an-tools__count");
            tools.Add(_count);
            var gap = new VisualElement();
            gap.style.flexGrow = 1;
            tools.Add(gap);
            // 4.21 (owner): a column's title opens its sort and filter menu, so the Filter toggle became Clear filters, greyed
            // until something is sorted or filtered.
            _clear = new Button(ClearFilters) { name = "an-clear-" + _id, text = "Clear filters", tooltip = "Show every row in its first order" };
            _clear.AddToClassList("an-tb");
            tools.Add(_clear);
            Root.Add(tools);
            _head = new VisualElement();
            _head.AddToClassList("an-row");
            _head.AddToClassList("an-row--head");
            Root.Add(_head);
            _rows = new ScrollView(ScrollViewMode.Vertical);
            _rows.AddToClassList("an-rows");
            Root.Add(_rows);
            _foot = new Label();
            _foot.AddToClassList("an-foot");
            Root.Add(_foot);
            _menu = new VisualElement { name = "an-menu-" + _id };
            _menu.AddToClassList("an-menu");
            Root.Add(_menu);
            Redraw();
        }

        /// <summary>The list's rows (in the order given) and its foot note.</summary>
        public void SetRows(IReadOnlyList<Row> rows, string foot)
        {
            _all.Clear();
            _all.AddRange(rows);
            _footText = foot;
            Redraw();
        }

        /// <summary>Redraws the rows it has, keeping its sort and filters (live cells: the simulation's words, at a bounded rate).</summary>
        public void Refresh() => Redraw();

        /// <summary>The row whose card is open, marked.</summary>
        public void SetFocused(ulong id)
        {
            _focused = id;
            foreach (var kv in _rowButtons) kv.Value.EnableInClassList("an-row--on", kv.Key == id);
        }

        public int Shown { get; private set; }

        void ClearFilters()
        {
            _hidden.Clear();
            _sortCol = -1;
            _menuCol = -1;
            Redraw();
        }

        bool Passes(Row r)
        {
            foreach (var kv in _hidden)
                if (kv.Value.Count > 0 && kv.Value.Contains(_cols[kv.Key].Bin(r))) return false;
            return true;
        }

        void Redraw()
        {
            // The header: each title (with the sort arrow). A sortable or filterable column's title is a button that opens its
            // menu (4.21, owner); it reads stronger while its column is sorted, filtered or its menu is open.
            _sig.Clear();
            _sig.Append(_sortCol).Append(_sortUp ? '+' : '-').Append(_menuCol);
            for (int c = 0; c < _cols.Length; c++) _sig.Append(_hidden.TryGetValue(c, out var hc) && hc.Count > 0 ? '1' : '0');
            string headSig = _sig.ToString();
            bool headSame = headSig == _headSig;
            _headSig = headSig;
            if (!headSame) _head.Clear();
            for (int c = 0; c < _cols.Length && !headSame; c++)
            {
                var col = _cols[c];
                var cell = new VisualElement();
                cell.AddToClassList("an-cell");
                if (col.Numeric) cell.AddToClassList("an-cell--n");
                if (col.Class != null) cell.AddToClassList(col.Class);
                cell.style.flexGrow = col.Grow;
                cell.style.flexBasis = 0;
                string text = col.Title + (_sortCol == c ? (_sortUp ? " ↑" : " ↓") : "");
                if (col.Bin != null || col.SortKey != null)
                {
                    int at = c;
                    var title = new Button(() => { _menuCol = _menuCol == at ? -1 : at; Redraw(); })
                        { name = $"an-head-{_id}-{c}", text = text, tooltip = col.Bin != null ? "Sort and filter" : "Sort" };
                    title.AddToClassList("an-head");
                    title.AddToClassList("an-head--btn");
                    title.EnableInClassList("an-head--act", _menuCol == c || _sortCol == c || (_hidden.TryGetValue(c, out var h) && h.Count > 0));
                    cell.Add(title);
                }
                else
                {
                    var title = new Label(text);
                    title.AddToClassList("an-head");
                    cell.Add(title);
                }
                _head.Add(cell);
            }

            // The rows that pass the filters, sorted if asked.
            var shown = new List<Row>();
            foreach (var r in _all) if (Passes(r)) shown.Add(r);
            if (_sortCol >= 0 && _cols[_sortCol].SortKey != null)
            {
                var key = _cols[_sortCol].SortKey;
                bool up = _sortUp;
                shown.Sort((a, b) => up ? key(a).CompareTo(key(b)) : key(b).CompareTo(key(a)));
            }
            // A lead (the lift's plate) is optional: once any shown row has one, every row in that column makes its room, so
            // the names line up.
            if (_leadRoom == null || _leadRoom.Length != _cols.Length) _leadRoom = new bool[_cols.Length];
            _sig.Clear();
            for (int c = 0; c < _cols.Length; c++)
            {
                _leadRoom[c] = false;
                if (_cols[c].Lead == null) continue;
                foreach (var r in shown)
                {
                    string s = _cols[c].Lead(r) ?? "";
                    if (s.Length > 0) _leadRoom[c] = true;
                    _sig.Append(s).Append('\u001f');
                }
                _sig.Append('\u001e');
            }
            string rowsSig = _sig.ToString();
            bool sameRows = rowsSig == _rowsSig && shown.Count == _builtIds.Count;
            for (int i = 0; sameRows && i < shown.Count; i++) sameRows = shown[i].Id == _builtIds[i];
            if (sameRows)
            {
                // The same rows in the same order with the same plates: only the cells' text can have moved.
                foreach (var r in shown)
                {
                    var b = _rowButtons[r.Id];
                    for (int c = 0; c < _cols.Length; c++) ((Label)b[c]).text = _cols[c].Cell(r);
                }
            }
            else
            {
                _rows.Clear();
                _rowButtons.Clear();
                _builtIds.Clear();
                foreach (var r in shown) _builtIds.Add(r.Id);
            }
            _rowsSig = rowsSig;
            foreach (var r in shown)
            {
                if (sameRows) break;
                var row = r;
                var b = new Button(() => Chosen?.Invoke(row.Id)) { name = $"an-row-{_id}-{row.Id:x}" };
                b.AddToClassList("an-row");
                b.AddToClassList("an-row--item");
                b.EnableInClassList("an-row--on", row.Id == _focused);
                b.RegisterCallback<PointerEnterEvent>(_ => Hovered?.Invoke(row.Id));
                b.RegisterCallback<PointerLeaveEvent>(_ => Hovered?.Invoke(0));
                b.RegisterCallback<FocusInEvent>(_ => Hovered?.Invoke(row.Id));
                for (int c = 0; c < _cols.Length; c++)
                {
                    var l = new Label(_cols[c].Cell(row)) { pickingMode = PickingMode.Ignore };
                    l.AddToClassList("an-cell");
                    if (_cols[c].Lead?.Invoke(row) is string lead && lead.Length > 0)
                    {
                        // The plate leads the text inside the cell: padding makes its room, so the cell stays one Label.
                        var plate = new Label(lead) { pickingMode = PickingMode.Ignore };
                        plate.AddToClassList("mp-plate");
                        plate.AddToClassList("mp-plate--built");
                        plate.AddToClassList("an-cell__plate");
                        l.Add(plate);
                    }
                    if (_leadRoom[c]) l.AddToClassList("an-cell--plated");
                    if (_cols[c].Numeric) { l.AddToClassList("an-cell--n"); l.AddToClassList("mono"); }
                    if (_cols[c].Class != null) l.AddToClassList(_cols[c].Class);
                    l.style.flexGrow = _cols[c].Grow;
                    l.style.flexBasis = 0;
                    b.Add(l);
                }
                _rows.Add(b);
                _rowButtons[row.Id] = b;
            }
            Shown = shown.Count;
            string noun = _all.Count == 1 && _noun.EndsWith("s") ? _noun.Substring(0, _noun.Length - 1) : _noun;
            _count.text = shown.Count == _all.Count ? $"{_all.Count} {noun} on the map" : $"{shown.Count} of {_all.Count} {_noun} on the map";
            int active = 0;
            foreach (var h in _hidden.Values) active += h.Count;
            _clear.SetEnabled(active > 0 || _sortCol >= 0);
            _foot.text = shown.Count > 0 ? _footText + " Hover a row to find it on the mountain; click it for its card." : $"No {_noun} match the filters.";

            // The open column's menu (the mockup's amenu). Its lines are listed first: the same lines leave it as it is.
            _menu.EnableInClassList("hidden", _menuCol < 0);
            if (_menuCol < 0) { _menu.Clear(); _menuSig = null; return; }
            var mc = _cols[_menuCol];
            int ci = _menuCol;
            var items = new List<(string Text, Action Act, bool Enabled)>();
            if (mc.SortKey != null)
            {
                items.Add(("Sort smallest to largest", () => { _sortCol = ci; _sortUp = true; _menuCol = -1; Redraw(); }, true));
                items.Add(("Sort largest to smallest", () => { _sortCol = ci; _sortUp = false; _menuCol = -1; Redraw(); }, true));
            }
            if (mc.Bin != null && mc.Bins != null)
            {
                if (!_hidden.TryGetValue(ci, out var hide)) _hidden[ci] = hide = new HashSet<string>();
                foreach (var (value, label) in mc.Bins)
                {
                    int n = 0;
                    foreach (var r in _all) if (mc.Bin(r) == value) n++;
                    string v = value;
                    items.Add(($"{(hide.Contains(v) ? "☐" : "☑")}  {label}  ({n})", () =>
                    {
                        if (!hide.Remove(v)) hide.Add(v);
                        Redraw();
                    }, true));
                }
                items.Add(("Clear filter", () => { hide.Clear(); Redraw(); }, hide.Count > 0));
            }
            _sig.Clear();
            _sig.Append(ci);
            foreach (var it in items) _sig.Append('\u001f').Append(it.Text).Append(it.Enabled ? '1' : '0');
            string menuSig = _sig.ToString();
            if (menuSig == _menuSig) return;
            _menuSig = menuSig;
            _menu.Clear();
            foreach (var it in items) MenuItem(it.Text, it.Act).SetEnabled(it.Enabled);
            // Under its column, as the mockup's menu hangs from its ▾.
            float left = 0;
            for (int c = 0; c < ci; c++) left += _cols[c].Grow;
            float total = 0;
            foreach (var c in _cols) total += c.Grow;
            _menu.style.left = new Length(100f * left / total, LengthUnit.Percent);
            // It hangs just under the titles (laid out already: its title was clicked), else where the stylesheet puts it.
            float headBottom = _head.layout.yMax;
            if (!float.IsNaN(headBottom) && headBottom > 0) _menu.style.top = headBottom + 2;
            else _menu.style.top = StyleKeyword.Null;
        }

        /// <summary>A column's menu open (-1 closes it): tests and captures.</summary>
        public void OpenMenuForCapture(int column)
        {
            _menuCol = column;
            Redraw();
        }

        Button MenuItem(string text, Action act)
        {
            var b = new Button(act) { text = text };
            b.AddToClassList("an-mi");
            _menu.Add(b);
            return b;
        }
    }
}
