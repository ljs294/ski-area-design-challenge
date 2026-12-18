using System;
using MountainPlanner.Domain.Design;
using UnityEngine;

namespace MountainPlanner.Presentation.Design
{
    /// <summary>
    /// The committed design, drawn plainly until tasks 08 and 09 draw the real thing (P3-06): each lift a line with a dot
    /// at each end (the trail map's lift), each trail its painted edges with a dot at the head and tail; plans orange
    /// (CF-06). Redrawn when the design changes (snapshots out), never per frame.
    /// </summary>
    public sealed class DesignOverlay : IDisposable
    {
        readonly PendingPreview _lines;
        readonly DesignHistory _history;

        /// <summary>The history it draws.</summary>
        public DesignHistory History => _history;
        readonly Vector2[] _pair = new Vector2[2];
        Vector2[] _left = new Vector2[64], _right = new Vector2[64];

        public DesignOverlay(Transform parent, World.ITerrainSurface surface, Material lineMaterial, DesignHistory history)
        {
            _lines = new PendingPreview(parent, "Design overlay", surface, lineMaterial);
            _history = history;
            _history.Changed += OnChanged;
            Draw(history.Document);
        }

        // BB104: the overlay draws lifts and trails only, so a change that left both lists the very same draws nothing new.
        void OnChanged(DesignSnapshot snapshot)
        {
            var doc = snapshot.Document;
            if (doc != null && ReferenceEquals(doc.Lifts, _drawnLifts) && ReferenceEquals(doc.Trails, _drawnTrails)) return;
            // BB109: nor does a trail's grooming or snowmaking setting chosen (every trail the same but for those).
            if (doc != null && ReferenceEquals(doc.Lifts, _drawnLifts) && _drawnTrails is System.Collections.Generic.IReadOnlyList<Trail> drawn && SameButUpkeep(doc.Trails, drawn))
            {
                _drawnTrails = doc.Trails;
                return;
            }
            Draw(doc);
        }

        object _drawnLifts, _drawnTrails;

        static bool SameButUpkeep(System.Collections.Generic.IReadOnlyList<Trail> a, System.Collections.Generic.IReadOnlyList<Trail> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!a[i].SameButUpkeep(b[i])) return false;
            return true;
        }

        public bool Visible
        {
            get => _lines.Root.gameObject.activeSelf;
            set => _lines.Root.gameObject.SetActive(value);
        }

        /// <summary>
        /// Whether built work is drawn too. Once the mountain draws built trails and lifts as they are (task 07's built
        /// view, decision SK11) the overlay keeps to plans.
        /// </summary>
        public bool ShowBuilt
        {
            get => _showBuilt;
            set
            {
                if (_showBuilt == value) return;
                _showBuilt = value;
                Draw(_history.Document);
            }
        }

        bool _showBuilt = true;

        void Draw(DesignDocument doc)
        {
            _drawnLifts = doc.Lifts;
            _drawnTrails = doc.Trails;
            int slot = 0;
            foreach (var lift in doc.Lifts)
            {
                if (!_showBuilt && lift.Stage == WorkStage.Built) continue;
                var ink = lift.Stage == WorkStage.Plan ? PreviewInk.Plan : PreviewInk.Lift;
                _pair[0] = DesignFrame.ToLocal(lift.Bottom);
                _pair[1] = DesignFrame.ToLocal(lift.Top);
                _lines.Line(slot++, _pair, 2, ink);
                _lines.Dot(slot++, _pair[0], ink);
                _lines.Dot(slot++, _pair[1], ink);
            }
            foreach (var trail in doc.Trails)
            {
                if (!_showBuilt && trail.Stage == WorkStage.Built) continue;
                var ink = trail.Stage == WorkStage.Plan ? PreviewInk.Plan : PreviewInk.Paint;
                // The clearing's outline, holes included (sections finding 7: a trail keeps its shape, not its strokes).
                foreach (var ring in trail.Shape.Rings)
                {
                    int n = ring.Length;
                    if (_left.Length < n + 1) { _left = new Vector2[(n + 1) * 2]; _right = new Vector2[(n + 1) * 2]; }
                    for (int k = 0; k < n; k++) _left[k] = DesignFrame.ToLocal(ring[k]);
                    _left[n] = _left[0];
                    _lines.Line(slot++, _left, n + 1, ink);
                }
                if (trail.HasEnds)
                {
                    _lines.Dot(slot++, DesignFrame.ToLocal(trail.Head.Value), ink);
                    _lines.Dot(slot++, DesignFrame.ToLocal(trail.Tail.Value), ink);
                }
            }
            _lines.HideFrom(slot);
        }

        public void Follow(Camera camera) => _lines.Follow(camera);

        /// <summary>For tests: how many lines and dots are showing.</summary>
        public int VisibleParts => _lines.Visible;

        public void Dispose()
        {
            _history.Changed -= OnChanged;
            _lines.Dispose();
        }
    }
}
