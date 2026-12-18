using System.Collections.Generic;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// A card's key-and-value rows, kept between fills (Bug Bash 2 BB110): a fill names its rows in order and each keeps
    /// its two labels, so the live update twice a second sets text and builds nothing. Rows past the last one named go.
    /// </summary>
    sealed class KvRows
    {
        readonly VisualElement _into;
        readonly List<(VisualElement Row, Label K, Label V)> _rows = new List<(VisualElement, Label, Label)>();
        int _at;

        public KvRows(VisualElement into) { _into = into; }

        public void Begin() => _at = 0;

        public void Row(string k, string v, bool warn = false)
        {
            if (_at == _rows.Count)
            {
                var row = new VisualElement();
                row.AddToClassList("tw-kv__row");
                var kl = new Label();
                kl.AddToClassList("tw-kv__k");
                var vl = new Label();
                vl.AddToClassList("tw-kv__v");
                vl.AddToClassList("mono");
                row.Add(kl);
                row.Add(vl);
                _into.Add(row);
                _rows.Add((row, kl, vl));
            }
            var r = _rows[_at++];
            r.K.text = k;
            r.V.text = v;
            r.V.EnableInClassList("tw-kv__v--warn", warn);
        }

        public void End()
        {
            for (int i = _rows.Count - 1; i >= _at; i--)
            {
                _rows[i].Row.RemoveFromHierarchy();
                _rows.RemoveAt(i);
            }
        }
    }
}
