using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Snowmaking
{
    /// <summary>
    /// Task 4.16 commit 3 (owner 2026-12-06, symbol gate rounds 1 and 2): each snow gun's status on the map as a white pin
    /// floating over the gun: its type in side profile (stick, ground gun, fan gun on its carriage, fan gun on its tower) in
    /// dark on a white disc, a ring in its light's colour (<see cref="GunStatus"/>) and a thin dark edge, with a white "!"
    /// badge for a supply problem. The hovered one grows and gets a white casing, as a hovered lift line does. Close in the
    /// model shows the gun: a pin is whole from <see cref="ShownFrom"/> and gone by <see cref="GoneBy"/>; far out (hundreds
    /// of guns on screen) it shrinks to a dot in its colour. Hidden whole behind the ground and never by a tree: the map
    /// names' own sight test (<see cref="Sight"/>), a bounded number of pins a frame.
    /// <para>Bug Bash 2 BB123 (owner 2026-12-16): with <see cref="Dots"/> (Settings › Interface › Snow gun icons) every pin
    /// is the dot at any distance and only the hovered gun shows its whole pin; a gun with a supply problem then keeps a
    /// "!" on its dot (the dot alone would hide it), and the pointer's reach stays the pin's.</para>
    /// <para>Every pin is baked whole in the atlas (tools/ui-parity/gun-icons.mjs) at twice its screen size, and each quad
    /// sits on whole screen pixels, so the game draws the approved sheet's pixels. One mesh of quads, rebuilt only when the
    /// camera moves or anything changes, into pooled lists (nothing allocated per frame), drawn by the view's own pass after
    /// post-processing: the day's grading and the night's exposure never touch the status colours.</para>
    /// </summary>
    public sealed class SnowGunIconsView : IDisposable
    {
        public const string ShaderResource = "MountainPlannerDesign/SnowGunPins";
        public const string AtlasResource = "MapIcons/SnowGunIcons";
        /// <summary>Whole from this far out (camera to pin, metres: 500 ft) and gone by this close (200 ft).</summary>
        public const float ShownFrom = 152.4f, GoneBy = 60.96f;
        /// <summary>Past this far (metres, about 4,000 ft) a pin is a dot.</summary>
        public const float DotFrom = 1219.2f;
        /// <summary>The pin's diameter in screen pixels, its growth when hovered (baked into the atlas), and the far dot's.</summary>
        public const float PinPixels = 30f, HoverGrowth = 1.15f, DotPixels = 7f;
        /// <summary>How far over a gun's nozzle its pin floats, metres.</summary>
        const float Lift = 3f;

        /// <summary>The gun's profile inside the pin.</summary>
        public enum Symbol { Stick = 0, Ground = 1, Fan = 2, FanTower = 3 }
        /// <summary>The atlas (gun-icons.mjs): 8 by 7 cells, each 48 screen pixels with its pin in the middle; the pins by
        /// <see cref="CellOf"/>, then the three far dots from <see cref="DotCells"/>, then the three dots with a "!"
        /// from <see cref="AlertDotCells"/> (BB123: the Dots setting).</summary>
        public const int Columns = 8, Rows = 7, DotCells = 48, AlertDotCells = 51;
        public const float CellPixels = 48f;

        public struct Icon
        {
            public ulong Key;
            public GunModel Model;
            /// <summary>The gun's top (its nozzle), world space; the pin floats over it.</summary>
            public Vector3 Top;
            public GunStatus Status;
        }

        static readonly Color Green = Hex(0x3fbf5a), Yellow = Hex(0xf2c230), Red = Hex(0xe0483a);

        readonly Mesh _mesh;
        readonly Material _material;
        readonly PinPass _pass;
        readonly List<Vector3> _vertices = new List<Vector3>(4096);
        readonly List<Color32> _colours = new List<Color32>(4096);
        readonly List<Vector2> _uvs = new List<Vector2>(4096);
        readonly List<int> _triangles = new List<int>(6144);
        readonly List<int> _cells = new List<int>(1024);
        Icon[] _icons = Array.Empty<Icon>();
        ulong _hover;
        bool _dirty = true, _visible, _occlude = true, _dots;
        bool[] _unseen = Array.Empty<bool>();
        int _sightNext, _sightLeft;
        // BB104: the pin each answer in _unseen is for (its gun and where its top was when tested), the pins a new set
        // brought that have no answer yet, and whether every pin is to be tested again whatever the camera did.
        ulong[] _sightKey = Array.Empty<ulong>();
        Vector3[] _sightTop = Array.Empty<Vector3>();
        readonly List<int> _fresh = new List<int>();
        readonly Dictionary<ulong, int> _sightOf = new Dictionary<ulong, int>();
        bool _lookAgain;
        /// <summary>A pin whose top moved less than this (metres) since its sight test keeps the answer: the test itself
        /// allows the ground 2 m over the line.</summary>
        const float SightStill = 0.5f;
        /// <summary>Sight tests run so far (tests).</summary>
        public int SightTests { get; private set; }
        Camera _camera;
        Vector3 _lastEye;
        Quaternion _lastTurn;
        float _lastFov;
        int _lastHeight;
        Vector3 _right, _up;
        float _perPixel;

        public SnowGunIconsView()
        {
            _mesh = new Mesh { name = "Snow gun pins", indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            var shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[SnowGunIconsView] The pin shader isn't available; snow guns won't be marked on the map.");
                return;
            }
            _material = new Material(shader) { name = "Snow gun pins" };
            var atlas = Resources.Load<Texture2D>(AtlasResource);
            if (atlas != null) _material.mainTexture = atlas;
            // Exactly this event: it tells URP something draws after post-processing, so the frame isn't resolved before it.
            _pass = new PinPass(_mesh, _material) { renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing };
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        public bool Visible
        {
            get => _visible;
            set
            {
                if (_visible == value) return;
                _visible = value;
                _dirty = true;
            }
        }

        /// <summary>Whether the ground hides a point from the eye (both world space): the map names' test, given by the
        /// game. None: nothing is hidden.</summary>
        public Func<Vector3, Vector3, bool> Sight { get; set; }
        /// <summary>Pins tested against the ground a frame: all of them within a few frames of the camera stopping.</summary>
        public const int SightsAFrame = 64;

        /// <summary>Hide behind the ground (on; off for a capture that compares).</summary>
        public bool Occlude
        {
            set
            {
                if (_occlude == value) return;
                _occlude = value;
                _dirty = true;
                _lookAgain = true;
            }
        }

        public int Count => _icons.Length;
        /// <summary>The quads built last (tests: a faded pin builds none).</summary>
        public int Quads => _cells.Count;
        /// <summary>The atlas cell of a quad built last, in drawing order (tests).</summary>
        public int CellAt(int quad) => _cells[quad];

        /// <summary>The pins to draw (when the guns, their status or the ground change; never per frame).</summary>
        /// <remarks>BB104: a pin that was here before, its top where it was, keeps its sight test's answer; only a new or
        /// moved pin is tested. Before, every set (each gun placed, each solve, and once a second for the snow under the
        /// guns) tested every pin against the ground again, 64 a frame.</remarks>
        public void Set(Icon[] icons)
        {
            _icons = icons ?? Array.Empty<Icon>();
            _dirty = true;
            int n = _icons.Length;
            bool same = n == _sightKey.Length;
            for (int i = 0; same && i < n; i++) same = _icons[i].Key == _sightKey[i];
            if (same)
            {
                for (int i = 0; i < n; i++)
                {
                    if ((_icons[i].Top - _sightTop[i]).sqrMagnitude <= SightStill * SightStill) continue;
                    _sightTop[i] = _icons[i].Top;
                    if (!_fresh.Contains(i)) _fresh.Add(i);
                }
                return;
            }
            bool midRound = _sightLeft > 0;
            _sightOf.Clear();
            for (int i = 0; i < _sightKey.Length; i++) _sightOf[_sightKey[i]] = i;
            foreach (int i in _fresh) _sightOf.Remove(_sightKey[i]);   // never answered
            var unseen = new bool[n]; var keys = new ulong[n]; var tops = new Vector3[n];
            _fresh.Clear();
            for (int i = 0; i < n; i++)
            {
                keys[i] = _icons[i].Key;
                if (_sightOf.TryGetValue(keys[i], out int was) && (_icons[i].Top - _sightTop[was]).sqrMagnitude <= SightStill * SightStill)
                {
                    unseen[i] = _unseen[was];
                    tops[i] = _sightTop[was];
                }
                else
                {
                    tops[i] = _icons[i].Top;
                    _fresh.Add(i);
                }
            }
            _unseen = unseen; _sightKey = keys; _sightTop = tops;
            _sightNext = 0;
            if (midRound) _sightLeft = n;   // the round under way starts over on the new set
        }

        /// <summary>Every pin as its dot whatever the distance, the hovered one whole (the Snow gun icons setting).</summary>
        public bool Dots
        {
            get => _dots;
            set { if (_dots != value) { _dots = value; _dirty = true; } }
        }

        /// <summary>The gun under the pointer (0 none): it grows and gets the white casing.</summary>
        public void Hover(ulong key)
        {
            if (key == _hover) return;
            _hover = key;
            _dirty = true;
        }

        /// <summary>The profile for a model: one for every stick height; the fan gun by its mount.</summary>
        public static Symbol SymbolOf(GunModel m) => m == GunModel.Ground ? Symbol.Ground
            : m == GunModel.SuperLynx ? Symbol.Fan : m == GunModel.SuperLynxTower ? Symbol.FanTower : Symbol.Stick;

        /// <summary>The atlas cell of a whole pin (gun-icons.mjs bakes them in this order).</summary>
        public static int CellOf(Symbol symbol, GunLight light, bool alert, bool hovered) =>
            (int)symbol + 4 * (int)light + (alert ? 12 : 0) + (hovered ? 24 : 0);

        /// <summary>The atlas cell of a light's far dot.</summary>
        public static int DotCellOf(GunLight light) => DotCells + (int)light;

        /// <summary>The atlas cell of a light's dot with the "!" badge (only with <see cref="Dots"/>).</summary>
        public static int AlertDotCellOf(GunLight light) => AlertDotCells + (int)light;

        public static Color ColourOf(GunLight l) => l == GunLight.Green ? Green : l == GunLight.Yellow ? Yellow : Red;

        /// <summary>The fade by the camera's distance to a pin: 0 within <see cref="GoneBy"/>, 1 from <see cref="ShownFrom"/>.</summary>
        public static float Fade(float distance) => Mathf.Clamp01((distance - GoneBy) / (ShownFrom - GoneBy));

        /// <summary>Each frame: rebuilds the mesh when the camera moved or anything changed.</summary>
        public void Follow(Camera camera)
        {
            _camera = camera;
            if (!_visible || camera == null) return;
            var t = camera.transform;
            bool moved = t.position != _lastEye || t.rotation != _lastTurn || camera.fieldOfView != _lastFov || camera.pixelHeight != _lastHeight;
            // The camera moved (or the ground's hiding was switched): every pin again. A new set alone tests its new pins.
            if (moved || _lookAgain) { _sightLeft = _icons.Length; _fresh.Clear(); }
            _lookAgain = false;
            if (Look(t.position)) _dirty = true;
            if (!_dirty && !moved) return;
            _dirty = false;
            _lastEye = t.position;
            _lastTurn = t.rotation;
            _lastFov = camera.fieldOfView;
            _lastHeight = camera.pixelHeight;
            Build(camera);
        }

        /// <summary>Tests the next few pins' sight lines (round and round while the camera moves, once round after it
        /// stops); true when a pin went behind the ground or came out.</summary>
        bool Look(Vector3 eye)
        {
            bool changed = false;
            if (Sight == null || !_occlude)
            {
                for (int i = 0; i < _unseen.Length; i++)
                    if (_unseen[i]) { _unseen[i] = false; changed = true; }
                _sightLeft = 0;
                _fresh.Clear();
                return changed;
            }
            int budget = SightsAFrame;
            // The pins a new set brought first, then the round.
            while (budget > 0 && _fresh.Count > 0)
            {
                int i = _fresh[_fresh.Count - 1];
                _fresh.RemoveAt(_fresh.Count - 1);
                bool hidden = Sight(eye, _icons[i].Top + Vector3.up * Lift);
                if (hidden != _unseen[i]) { _unseen[i] = hidden; changed = true; }
                budget--; SightTests++;
            }
            int n = Mathf.Min(_sightLeft, budget);
            for (int k = 0; k < n; k++)
            {
                if (_sightNext >= _icons.Length) _sightNext = 0;
                bool hidden = Sight(eye, _icons[_sightNext].Top + Vector3.up * Lift);
                if (hidden != _unseen[_sightNext]) { _unseen[_sightNext] = hidden; changed = true; }
                _sightNext++; SightTests++;
            }
            _sightLeft -= n;
            return changed;
        }

        void Build(Camera camera)
        {
            _vertices.Clear();
            _colours.Clear();
            _uvs.Clear();
            _triangles.Clear();
            _cells.Clear();
            _perPixel = 2 * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, camera.pixelHeight);
            var eye = camera.transform.position;
            _right = camera.transform.right;
            _up = camera.transform.up;
            // The hovered pin last, so it draws over its neighbours.
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < _icons.Length; i++)
                {
                    var ic = _icons[i];
                    bool lit = ic.Key == _hover && _hover != 0;
                    if (lit != (pass == 1) || _unseen[i]) continue;
                    var at = ic.Top + Vector3.up * Lift;
                    float d = Vector3.Distance(eye, at);
                    float fade = lit ? Mathf.Max(Fade(d), 0.6f) : Fade(d);   // a hovered gun stays marked close in
                    if (fade <= 0.001f) continue;
                    // On whole screen pixels: a cell's 96 texels land two to a pixel, so the baked pin is drawn as baked.
                    var s = camera.WorldToScreenPoint(at);
                    if (s.z <= camera.nearClipPlane) continue;
                    at = camera.ScreenToWorldPoint(new Vector3(Mathf.Round(s.x), Mathf.Round(s.y), s.z));
                    var light = ic.Status.Light;
                    // Far out a dot, as ever (no "!": hundreds on screen); with the Dots setting a dot at any distance, and
                    // then the "!" stays on it. The hovered gun is always its whole pin.
                    int cell = lit ? CellOf(SymbolOf(ic.Model), light, ic.Status.Alert, true)
                        : _dots ? (ic.Status.Alert ? AlertDotCellOf(light) : DotCellOf(light))
                        : d >= DotFrom ? DotCellOf(light) : CellOf(SymbolOf(ic.Model), light, ic.Status.Alert, false);
                    Quad(at, CellPixels * _perPixel * s.z, cell, (byte)Mathf.RoundToInt(fade * 255));
                }
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetColors(_colours);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetTriangles(_triangles, 0, false);
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
        }

        /// <summary>A camera-facing square of <paramref name="side"/> metres at <paramref name="at"/>, showing one atlas cell.</summary>
        void Quad(Vector3 at, float side, int cell, byte alpha)
        {
            var rx = _right * (side * 0.5f);
            var uy = _up * (side * 0.5f);
            int v = _vertices.Count;
            _vertices.Add(at - rx - uy);
            _vertices.Add(at - rx + uy);
            _vertices.Add(at + rx + uy);
            _vertices.Add(at + rx - uy);
            // The PNG's top row is v = 1: row 0 of the atlas is its top.
            int column = cell % Columns, row = cell / Columns;
            float u0 = column / (float)Columns, u1 = (column + 1) / (float)Columns;
            float v1 = 1f - row / (float)Rows, v0 = 1f - (row + 1) / (float)Rows;
            _uvs.Add(new Vector2(u0, v0));
            _uvs.Add(new Vector2(u0, v1));
            _uvs.Add(new Vector2(u1, v1));
            _uvs.Add(new Vector2(u1, v0));
            var c = new Color32(255, 255, 255, alpha);
            for (int k = 0; k < 4; k++) _colours.Add(c);
            _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
            _triangles.Add(v); _triangles.Add(v + 2); _triangles.Add(v + 3);
            _cells.Add(cell);
        }

        /// <summary>The gun whose pin is under a screen point (within <paramref name="slackPx"/> of its disc), else 0; the
        /// nearest to the eye wins. Faded pins and pins behind the ground don't pick.</summary>
        public ulong IconAt(Camera camera, Vector2 screen, float slackPx)
        {
            if (!_visible || camera == null) return 0;
            ulong best = 0;
            float bestD = float.MaxValue;
            var eye = camera.transform.position;
            for (int i = 0; i < _icons.Length; i++)
            {
                var ic = _icons[i];
                if (i < _unseen.Length && _unseen[i]) continue;
                var at = ic.Top + Vector3.up * Lift;
                float d = Vector3.Distance(eye, at);
                if (Fade(d) <= 0.001f && ic.Key != _hover) continue;
                var s = camera.WorldToScreenPoint(at);
                if (s.z <= 0) continue;
                float r = (d >= DotFrom ? DotPixels : PinPixels) * 0.5f + slackPx;
                if ((new Vector2(s.x, s.y) - screen).sqrMagnitude > r * r || d >= bestD) continue;
                bestD = d;
                best = ic.Key;
            }
            return best;
        }

        void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (!_visible || _pass == null || camera != _camera || _cells.Count == 0) return;
            var data = camera.GetUniversalAdditionalCameraData();
            if (data == null) return;
            data.scriptableRenderer.EnqueuePass(_pass);
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            Gone(_mesh);
            Gone(_material);
        }

        static void Gone(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);   // EditMode tests
        }

        /// <summary>Draws the pins' mesh over the finished frame (after grading, exposure and tonemapping).</summary>
        sealed class PinPass : ScriptableRenderPass
        {
            static readonly BaseRenderFunc<PassData, RasterGraphContext> Draw =
                (d, ctx) => ctx.cmd.DrawMesh(d.Mesh, Matrix4x4.identity, d.Material, 0, 0);

            readonly Mesh _mesh;
            readonly Material _material;

            public PinPass(Mesh mesh, Material material)
            {
                _mesh = mesh;
                _material = material;
                profilingSampler = new ProfilingSampler("Snow gun pins");
            }

            sealed class PassData
            {
                public Mesh Mesh;
                public Material Material;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (!resources.activeColorTexture.IsValid()) return;
                using (var builder = graph.AddRasterRenderPass<PassData>("Snow gun pins", out var data, profilingSampler))
                {
                    data.Mesh = _mesh;
                    data.Material = _material;
                    builder.SetRenderAttachment(resources.activeColorTexture, 0);
                    builder.SetRenderFunc(Draw);
                }
            }
        }
    }
}
