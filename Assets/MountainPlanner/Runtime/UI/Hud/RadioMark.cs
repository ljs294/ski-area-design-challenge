using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.UI.Hud
{
    /// <summary>
    /// A radio button's mark: its ring and, when chosen, its dot, drawn as one shape from one centre (owner 2026-12-08:
    /// the dots sat off centre). As two elements the ring and the dot were each snapped to whole pixels on their own, so
    /// at a window size where their edges fell on fractions the dot moved a pixel to one side. The colours come from USS
    /// (<c>--rm-ring</c>, <c>--rm-dot</c>; a clear dot is not drawn), so a row's state restyles it with no code.
    /// </summary>
    [UxmlElement]
    public partial class RadioMark : VisualElement
    {
        static readonly CustomStyleProperty<Color> Ring = new CustomStyleProperty<Color>("--rm-ring");
        static readonly CustomStyleProperty<Color> Dot = new CustomStyleProperty<Color>("--rm-dot");
        Color _ring = Color.clear, _dot = Color.clear;

        public RadioMark()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                if (!e.customStyle.TryGetValue(Ring, out _ring)) _ring = Color.clear;
                if (!e.customStyle.TryGetValue(Dot, out _dot)) _dot = Color.clear;
                MarkDirtyRepaint();
            });
        }

        void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            float size = Mathf.Min(r.width, r.height);
            if (float.IsNaN(size) || size <= 0) return;
            var p = mgc.painter2D;
            float line = Mathf.Max(1f, size * 0.1f);
            if (_ring.a > 0)
            {
                p.strokeColor = _ring;
                p.lineWidth = line;
                p.BeginPath();
                p.Arc(r.center, size / 2f - line / 2f, 0f, 360f);
                p.ClosePath();
                p.Stroke();
            }
            if (_dot.a > 0)
            {
                p.fillColor = _dot;
                p.BeginPath();
                p.Arc(r.center, size * 0.235f, 0f, 360f);
                p.ClosePath();
                p.Fill();
            }
        }
    }
}
