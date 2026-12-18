using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Design
{
    /// <summary>
    /// Task 4.38 (BB134, owner 2026-12-17): Analysis › Grooming's shaded trail areas. One colour per trail of the fine snow
    /// layout (its index, as <see cref="FineSnowAtlas.OwnersWanted"/>'s owner texture holds it), in a small palette texture
    /// the terrain and cliff shaders read (Snow.hlsl's GroomAreaTint): rgb the trail's colour, a how strongly it covers the
    /// ground (0 not shown). A lit trail (a hovered row, Show me) is drawn brighter and fuller. The colours are given as the
    /// key's swatches, raw values as the other info layers' are. Uploads only when a colour changed; nothing per frame.
    /// </summary>
    public sealed class GroomAreaMap : IDisposable
    {
        /// <summary>Trails a row of the palette (Snow.hlsl reads row t ÷ 256, column t mod 256).</summary>
        public const int Row = 256;
        /// <summary>How much of the ground's own look a trail's colour covers; a lit trail's; every other trail's while one is lit.</summary>
        public const float Cover = 0.8f, LitCover = 0.95f, DimCover = 0.3f;
        /// <summary>How dark the line between two trails, and round a trail's edge, is (0–1).</summary>
        public const float EdgeDarkness = 0.7f;
        /// <summary>How far a lit trail's colour moves toward white (0–1): lighter on any colour, dark or pale.</summary>
        public const float LitLighten = 0.3f;

        static readonly int PaletteId = Shader.PropertyToID("_GroomAreaPalette"), ParamsId = Shader.PropertyToID("_GroomAreaParams");

        Texture2D _palette;

        /// <summary>The palette (tests): sRGB, so the key's colours reach the linear shader as the key shows them.</summary>
        internal Texture2D Palette => _palette;
        Color32[] _px = Array.Empty<Color32>();
        bool _visible;

        /// <summary>Uploads so far (tests: a fill with nothing changed uploads nothing).</summary>
        public int Uploads { get; private set; }
        /// <summary>The trails the palette holds.</summary>
        public int Count { get; private set; }

        public GroomAreaMap() { Shader.SetGlobalVector(ParamsId, Vector4.zero); }

        /// <summary>Whether the shaders draw the areas (the view's shader number turns the code on; this gives it a palette).</summary>
        public bool Visible
        {
            get => _visible;
            set
            {
                _visible = value;
                Shader.SetGlobalVector(ParamsId, new Vector4(value && _palette != null ? 1 : 0, EdgeDarkness, 0, 0));
            }
        }

        /// <summary>
        /// The colours of <paramref name="count"/> layout trails: <paramref name="colourOf"/> gives a trail's colour, or null
        /// where it isn't shown (no row, a trail the tab doesn't list); <paramref name="lit"/> marks the trails drawn brighter.
        /// Returns whether it uploaded.
        /// </summary>
        public bool Fill(int count, Func<int, Color?> colourOf, Func<int, bool> lit)
        {
            count = Math.Max(0, count);
            int rows = Math.Max(1, (count + Row - 1) / Row);
            bool made = false;
            if (_palette == null || _palette.height != rows)
            {
                Destroy(_palette);
                _palette = new Texture2D(Row, rows, TextureFormat.RGBA32, false, false)
                {
                    name = "Grooming areas", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                };
                _px = new Color32[Row * rows];
                made = true;
                Shader.SetGlobalTexture(PaletteId, _palette);
            }
            bool changed = made || count != Count;
            bool anyLit = false;
            for (int t = 0; t < count && lit != null && !anyLit; t++) anyLit = lit(t);
            for (int t = 0; t < _px.Length; t++)
            {
                bool on = t < count && lit != null && lit(t);
                var c = t < count ? Entry(colourOf?.Invoke(t), on, anyLit && !on) : default;
                if (!changed && _px[t].Equals(c)) continue;
                _px[t] = c;
                changed = true;
            }
            Count = count;
            if (!changed) return false;
            _palette.SetPixels32(_px);
            _palette.Apply(false);
            Uploads++;
            Visible = _visible;
            return true;
        }

        /// <summary>
        /// A trail's palette entry: its colour and how much of the ground it covers. A lit trail is lighter and covers more;
        /// while one is lit, every other trail fades back (<paramref name="dim"/>), so the lit one stands out whatever its colour.
        /// </summary>
        public static Color32 Entry(Color? colour, bool lit, bool dim = false)
        {
            if (!colour.HasValue) return default;
            var c = colour.Value;
            if (lit) c = Color.Lerp(c, Color.white, LitLighten);
            c.a = lit ? LitCover : dim ? DimCover : Cover;
            return c;
        }

        /// <summary>The entry the palette holds for a trail (tests).</summary>
        public Color32 EntryAt(int t) => t >= 0 && t < _px.Length ? _px[t] : default;

        static void Destroy(Texture2D t)
        {
            if (t == null) return;
            if (Application.isPlaying) Object.Destroy(t);
            else Object.DestroyImmediate(t);
        }

        public void Dispose()
        {
            Destroy(_palette);
            _palette = null;
            _px = Array.Empty<Color32>();
            Count = 0;
            Shader.SetGlobalTexture(PaletteId, null);
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
        }
    }
}
