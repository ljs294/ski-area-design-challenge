using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Snowmaking
{
    /// <summary>
    /// Task 4.15's snowmaking network on the map (the approved mockup's Snowmaking tab and its Pipe pressure info layer): pipes
    /// as lines in their own blue over a dark edge (wider for a bigger pipe), hydrants as small white dots, junctions as
    /// white rings, pumps as an arrow in a disc (the way they push), pump houses as a dark square with a white edge, intakes
    /// and outlets as rings on the water, a dashed hose from each gun to its hydrant (task 4.16 commit 3: the guns' own marks are
    /// their status pins, <see cref="SnowGunIconsView"/>).
    /// <para>
    /// Bug Bash 2 BB123 part 2: Analysis › Snowmaking's three maps colour every pipe along its length (<see cref="SnowMapColours"/>):
    /// Water flow (how much water, arrows the way it goes), Water pressure (hatching over the pipe limit), Friction loss (with
    /// the arrows); a pipe no water reaches is grey and dashed; the guns' patches lie under the pipes. A result older than the
    /// last edit shows greyed.
    /// </para>
    /// <para>
    /// One mesh, coloured per vertex, its widths in screen pixels (SnowFlowLine, the Network view's shader with the maps'
    /// patterns, drawn over the ground and through the snow on it): laid out only when the network or its look changes, into
    /// pooled lists; the shader keeps every size in pixels as the camera moves (BB137).
    /// </para>
    /// <para>
    /// Hidden behind the ground (task 4.16 commit 3, owner 2026-12-06), as the guns' pins and the map's names are and never
    /// by a tree: a few points along each pipe and every mark are tested with the game's sight test (<see cref="Sight"/>),
    /// a bounded number a frame; a pipe fades out over the stretch between a seen point and a hidden one. The game's camera
    /// makes no depth texture, so a depth test in the shader would see nothing.
    /// </para>
    /// </summary>
    public sealed class SnowNetworkView : IDisposable
    {
        /// <summary>BB123 part 2: NetworkLine's rules plus the maps' patterns (arrows, hatching, dashes) worked out in the shader.</summary>
        public const string ShaderResource = "MountainPlannerDesign/SnowFlowLine";
        /// <summary>Sight tests a frame, and the most points tested along one pipe (the rest take the nearest one's answer).</summary>
        public const int SightsAFrame = 32, SitesAPipe = 12;   // BB137: 32 a frame (from 64), a round in under half a second

        public enum MarkKind : byte { Hydrant, Junction, Pump, House, Intake, Outlet, Gun, OneWay }

        public enum GunLook : byte
        {
            /// <summary>Running (or would, in the check).</summary>
            Running,
            /// <summary>Off, or Auto waiting for 4.16's schedules.</summary>
            Idle,
            /// <summary>On but short of pressure, air or water: red.</summary>
            Short,
        }

        /// <summary>A pipe: its route draped (local metres) and, for the map that is on (BB123 part 2), at each point the
        /// pressure (psi), the flow along the route (gpm, negative against it) or the friction loss (psi per 1,000 ft, already
        /// raised for fast water); NaN where no water reaches. Null when its map is off.</summary>
        public struct Pipe
        {
            public ulong Id;
            public Vector3[] Points;
            public float[] Psi;
            public float[] Gpm;
            public float[] Loss;
            public int DiameterIn;
        }

        public struct Mark
        {
            public ulong Id;
            public MarkKind Kind;
            public Vector3 At;
            /// <summary>A pump's push and a house's long axis, on the ground (x, z).</summary>
            public Vector2 Dir;
            /// <summary>A gun's hydrant (its hose ends there); no hydrant: a red ring.</summary>
            public bool Hooked;
            public Vector3 Hydrant;
            public GunLook Look;
        }

        // The mockup's colours (sRGB; turned linear for the vertices).
        static readonly Color Water = Hex(0x4f9be0), Edge = new Color(10 / 255f, 22 / 255f, 34 / 255f, 0.9f), White = Color.white;
        static readonly Color Ink = Hex(0x1b2127);
        static readonly Color Lit = new Color(1, 1, 1, 0.38f);
        /// <summary>How much of a line off a lit path still shows.</summary>
        const float OffPath = 0.25f;
        static readonly Color Going = new Color(0xe0 / 255f, 0x48 / 255f, 0x3a / 255f, 0.8f);   // the Remove tool's light (BB105)
        Color _litInk = Lit;
        bool _spotOn;
        Vector3 _spot;
        readonly HashSet<ulong> _path = new HashSet<ulong>();

        readonly GameObject _root;
        readonly Mesh _mesh, _litMesh;
        readonly Material _material, _litMaterial;
        bool _litDirty = true;
        List<Vector3> _vertices = new List<Vector3>(16384);
        List<Color32> _colours = new List<Color32>(16384);
        List<int> _triangles = new List<int>(32768);
        // Per vertex (BB123 part 2, BB137): along the line in metres, side -1..1, half width in pixels, pattern (the shader's).
        List<Vector4> _track = new List<Vector4>(16384);
        const float Arrows = 1, Hatch = 2, Dashes = 3;
        readonly HashSet<ulong> _lit = new HashSet<ulong>();

        Pipe[] _pipes = Array.Empty<Pipe>();
        Mark[] _marks = Array.Empty<Mark>();
        SnowMap _map;
        bool _stale, _dirty = true, _visible, _occlude = true, _plumesOn;
        Vector3[][] _plumes = Array.Empty<Vector3[]>();
        // The sight tests' sites: each pipe's (from _pipeSite[i], _pipeSites[i] of them), then one a mark.
        Vector3[] _sites = Array.Empty<Vector3>();
        bool[] _unseen = Array.Empty<bool>();
        int[] _pipeSite = Array.Empty<int>(), _pipeSites = Array.Empty<int>();
        int _markSite, _sightNext, _sightLeft;
        Vector3 _lastEye;
        Quaternion _lastTurn;
        float _lastFov;
        int _lastHeight;

        public SnowNetworkView(Transform parent, string name = "Snowmaking network")
        {
            _root = new GameObject(name);
            _root.transform.SetParent(parent, false);
            _mesh = new Mesh { name = "Snowmaking network", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            var shader = Resources.Load<Shader>(ShaderResource);
            _material = new Material(shader != null ? shader : Shader.Find("Universal Render Pipeline/Unlit")) { name = "Snowmaking network" };
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var r = _root.AddComponent<MeshRenderer>();
            r.sharedMaterial = _material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            // BB137 round 2: the lit parts' mesh, a child drawn one queue step before the network (a glow under the lines).
            _litMesh = new Mesh { name = "Snowmaking network, lit parts" };
            _litMesh.MarkDynamic();
            _litMaterial = new Material(_material) { name = "Snowmaking network, lit parts" };
            _litMaterial.renderQueue = _material.renderQueue - 1;
            var lit = new GameObject(name + " (lit)");
            lit.transform.SetParent(_root.transform, false);
            lit.AddComponent<MeshFilter>().sharedMesh = _litMesh;
            var lr = lit.AddComponent<MeshRenderer>();
            lr.sharedMaterial = _litMaterial;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            _root.SetActive(false);
        }

        /// <summary>Whether the ground hides a point of the network from the eye (the frame the points are in): the map
        /// names' test, given by the game. None: nothing is hidden.</summary>
        public Func<Vector3, Vector3, bool> Sight { get; set; }

        /// <summary>Hide behind the ground (on; off for a capture that compares).</summary>
        public bool Occlude
        {
            set
            {
                if (_occlude == value) return;
                _occlude = value;
                _seenDirty = true;
                _lookAgain = true;
            }
        }

        public bool Visible
        {
            get => _visible;
            set
            {
                if (_visible == value) return;
                _visible = value;
                _root.SetActive(value);
                _dirty = true;
            }
        }

        /// <summary>BB123 part 2: the map Analysis › Snowmaking has on (none: every pipe in its own blue).</summary>
        public SnowMap Map
        {
            get => _map;
            set { if (_map != value) { _map = value; _dirty = true; } }
        }

        float _flowFloor = SnowMapColours.NoFlowGpm;
        /// <summary>Water flow map: a pipe carrying less than this draws as no flow, with no arrows (the legend's Show choice).</summary>
        public float FlowFloorGpm
        {
            get => _flowFloor;
            set { if (_flowFloor != value) { _flowFloor = value; _dirty = true; } }
        }

        /// <summary>BB123 part 2 (owner 2026-12-16): each gun's landing patch on the ground, a dotted outline over black shading,
        /// under the pipes; shown while Analysis › Snowmaking is open.</summary>
        public bool PlumesOn
        {
            get => _plumesOn;
            set { if (_plumesOn != value) { _plumesOn = value; _dirty = true; } }
        }

        /// <summary>The guns' patches (each an outline on the ground, local metres), set when the guns change.</summary>
        public void SetPlumes(Vector3[][] outlines)
        {
            _plumes = outlines ?? Array.Empty<Vector3[]>();
            if (_plumesOn) _dirty = true;
        }

        public int PlumeCount => _plumes.Length;

        /// <summary>
        /// Bug Bash 2 BB123, a card's Show path: the lines water takes to the card's part stand out (a white casing) and
        /// every other line fades back. Null or empty: every line as usual.
        /// </summary>
        public void Path(IReadOnlyList<Domain.Design.SnowId> pipes)
        {
            int n = pipes?.Count ?? 0;
            bool same = n == _path.Count;
            for (int i = 0; same && i < n; i++) same = _path.Contains(pipes[i].Value);
            if (same) return;
            _path.Clear();
            for (int i = 0; i < n; i++) _path.Add(pipes[i].Value);
            _dirty = true;
        }

        /// <summary>Whether a card's path is lit (tests).</summary>
        public int PathCount => _path.Count;

        /// <summary>Bug Bash 2 BB123: a ring on the spot of a pipe the pointer's readout is for (null: none).</summary>
        public void Spot(Vector3? at)
        {
            if (at.HasValue == _spotOn && (!_spotOn || (at.Value - _spot).sqrMagnitude < 0.01f)) return;
            _spotOn = at.HasValue;
            _spot = at ?? default;
            _dirty = true;
        }

        /// <summary>The result is older than the last edit (HY-08's latency): drawn greyed until the new one lands.</summary>
        public bool Stale
        {
            get => _stale;
            set { if (_stale != value) { _stale = value; _dirty = true; } }
        }

        public int VertexCount => _vertices.Count;
        public int PipeCount => _pipes.Length;
        public int MarkCount => _marks.Length;

        /// <summary>The network to draw (rebuilt with the design or a new solve, never per frame).</summary>
        public void Set(Pipe[] pipes, Mark[] marks)
        {
            _pipes = pipes ?? Array.Empty<Pipe>();
            _marks = marks ?? Array.Empty<Mark>();
            _dirty = true;
            Sites();
            _seenDirty = true;
            // BB137: where the patterns' scale is measured (RefPx) when the camera looks above the horizon.
            var sum = Vector3.zero;
            int count = 0;
            foreach (var p in _pipes) if (p.Points != null) foreach (var v in p.Points) { sum += v; count++; }
            foreach (var m in _marks) { sum += m.At; count++; }
            _focusFallback = count > 0 ? sum / count : Vector3.zero;
            // An even sample of the pipes' points for the patterns' scale (RefPx).
            _scaleCount = 0;
            int stride = Mathf.Max(1, (count + ScaleSamples - 1) / ScaleSamples), at = 0;
            foreach (var p in _pipes)
                if (p.Points != null)
                    foreach (var v in p.Points)
                        if (at++ % stride == 0 && _scaleCount < ScaleSamples) _scaleSample[_scaleCount++] = v;
        }

        /// <summary>Lays out the sight tests' sites for a new network: up to <see cref="SitesAPipe"/> evenly along each pipe
        /// (both ends among them), then one at every mark. A site that was here before keeps its answer (BB104: a gun or a
        /// hydrant added, or a new solve, tests only what is new; before, every site was tested again, 64 a frame); a new
        /// one counts as seen until its test, the same frame or the next.</summary>
        void Sites()
        {
            if (_pipeSite.Length != _pipes.Length) { _pipeSite = new int[_pipes.Length]; _pipeSites = new int[_pipes.Length]; }
            int n = 0;
            for (int i = 0; i < _pipes.Length; i++)
            {
                _pipeSite[i] = n;
                _pipeSites[i] = Mathf.Min(_pipes[i].Points?.Length ?? 0, SitesAPipe);
                n += _pipeSites[i];
            }
            _markSite = n;
            n += _marks.Length;
            _nextSites.Clear();
            for (int i = 0; i < _pipes.Length; i++)
                for (int k = 0; k < _pipeSites[i]; k++)
                    _nextSites.Add(_pipes[i].Points[_pipeSites[i] < 2 ? 0 : k * (_pipes[i].Points.Length - 1) / (_pipeSites[i] - 1)]);
            for (int i = 0; i < _marks.Length; i++) _nextSites.Add(_marks[i].At);
            bool same = _sites.Length == n;
            for (int i = 0; same && i < n; i++) same = _sites[i] == _nextSites[i];
            if (same) return;   // a new solve of the same network: every answer stands
            bool midRound = _sightLeft > 0;
            _answers.Clear();
            for (int i = 0; i < _sites.Length; i++) _answers[_sites[i]] = _unseen[i];
            foreach (int i in _fresh) _answers.Remove(_sites[i]);   // never answered
            var sites = new Vector3[n]; var unseen = new bool[n];
            _fresh.Clear();
            for (int i = 0; i < n; i++)
            {
                sites[i] = _nextSites[i];
                if (_answers.TryGetValue(sites[i], out bool hidden)) unseen[i] = hidden;
                else _fresh.Add(i);
            }
            _sites = sites; _unseen = unseen;
            _sightNext = 0;
            if (midRound) _sightLeft = n;   // the round under way starts over on the new network
        }

        readonly List<Vector3> _nextSites = new List<Vector3>();
        readonly Dictionary<Vector3, bool> _answers = new Dictionary<Vector3, bool>();
        readonly List<int> _fresh = new List<int>();
        bool _lookAgain;
        /// <summary>Sight tests run so far (tests).</summary>
        public int SightTests { get; private set; }

        /// <summary>Tests the next few sites' sight lines (round and round while the camera moves, once round after it
        /// stops); true when one went behind the ground or came out.</summary>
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
            // The sites a new network brought first, then the round.
            while (budget > 0 && _fresh.Count > 0)
            {
                int i = _fresh[_fresh.Count - 1];
                _fresh.RemoveAt(_fresh.Count - 1);
                bool hidden = Sight(eye, _sites[i]);
                if (hidden != _unseen[i]) { _unseen[i] = hidden; changed = true; }
                budget--; SightTests++;
            }
            int n = Mathf.Min(_sightLeft, budget);
            for (int k = 0; k < n; k++)
            {
                if (_sightNext >= _sites.Length) _sightNext = 0;
                bool hidden = Sight(eye, _sites[_sightNext]);
                if (hidden != _unseen[_sightNext]) { _unseen[_sightNext] = hidden; changed = true; }
                _sightNext++; SightTests++;
            }
            _sightLeft -= n;
            return changed;
        }

        /// <summary>Lights pieces by id (a card's subject, a problem's "Show me"); empty for none.</summary>
        public void Light(IReadOnlyList<Domain.Design.SnowId> ids, bool going = false)
        {
            _litInk = going ? Going : Lit;   // going: red, what a removal takes (Bug Bash 2 BB105)
            _lit.Clear();
            if (ids != null) foreach (var id in ids) _lit.Add(id.Value);
            _litDirty = true;   // BB137 round 2: only the lit parts' small mesh
        }

        /// <summary>Each frame: lays the mesh out again only when the network or its look changed (BB137: never for a camera
        /// move; the shader keeps the sizes in pixels), tests a few sites against the ground, and tells the shader the
        /// patterns' scale.</summary>
        public void Follow(Camera camera)
        {
            if (!_visible || camera == null) return;
            var t = camera.transform;
            bool moved = t.position != _lastEye || t.rotation != _lastTurn || camera.fieldOfView != _lastFov || camera.pixelHeight != _lastHeight;
            // The camera moved (or the ground's hiding was switched): every site again. A new network alone tests its new sites.
            if (moved || _lookAgain) { _sightLeft = _sites.Length; _fresh.Clear(); }
            _lookAgain = false;
            if (Look(t.position)) _seenDirty = true;
            if (moved)
            {
                _lastEye = t.position;
                _lastTurn = t.rotation;
                _lastFov = camera.fieldOfView;
                _lastHeight = camera.pixelHeight;
                RefPxNow = RefPx(camera);
                _material.SetFloat(RefPxId, RefPxNow);
                _litMaterial.SetFloat(RefPxId, RefPxNow);
            }
            if (_dirty) { _dirty = false; Build(); }
            if (_litDirty) { _litDirty = false; BuildLit(); }
            if (_seenDirty) { _seenDirty = false; WriteSeen(); }
        }

        /// <summary>The patterns' scale last set: metres a pixel where the camera looks (tests).</summary>
        public float RefPxNow { get; private set; }

        static readonly int RefPxId = Shader.PropertyToID("_RefPx"), SeenId = Shader.PropertyToID("_Seen");
        const int SeenWidth = 1024;
        Texture2D _seen;
        byte[] _seenBytes = Array.Empty<byte>();
        bool _seenDirty = true;
        Vector3 _focusFallback;

        /// <summary>Metres a pixel at the network as the camera sees it: at the middle distance of the pipe points in view
        /// (a fixed sample of them), the one scale the patterns' spacing (chevrons, dashes) is measured in each frame. Near
        /// pipes show their chevrons a little wider apart and far ones closer, as perspective does.</summary>
        float RefPx(Camera camera)
        {
            var t = camera.transform;
            float tanY = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad), tanX = tanY * camera.aspect;
            float perPixel = 2 * tanY / Mathf.Max(1, camera.pixelHeight);
            // The network's points are the resort's (local to the view): the eye in the same frame.
            var local = _root.transform;
            var eye = local.InverseTransformPoint(t.position);
            var f = local.InverseTransformDirection(t.forward);
            var r = local.InverseTransformDirection(t.right);
            var u = local.InverseTransformDirection(t.up);
            int n = 0;
            for (int k = 0; k < _scaleCount; k++)
            {
                var v = _scaleSample[k] - eye;
                float z = Vector3.Dot(v, f);
                if (z <= 1 || Mathf.Abs(Vector3.Dot(v, r)) > z * tanX || Mathf.Abs(Vector3.Dot(v, u)) > z * tanY) continue;
                _scaleDistance[n++] = v.magnitude;
            }
            float d;
            if (n > 0)
            {
                Array.Sort(_scaleDistance, 0, n);
                d = _scaleDistance[n / 2];
            }
            else d = Vector3.Distance(eye, _focusFallback);
            return Mathf.Max(1e-4f, perPixel * Mathf.Max(1, d));
        }

        const int ScaleSamples = 256;
        readonly Vector3[] _scaleSample = new Vector3[ScaleSamples];
        readonly float[] _scaleDistance = new float[ScaleSamples];
        int _scaleCount;

        /// <summary>The sight answers into the shader's texture: 255 seen, 0 behind the ground (one texel a site).</summary>
        void WriteSeen()
        {
            int n = Mathf.Max(1, _unseen.Length), rows = (n + SeenWidth - 1) / SeenWidth;
            if (_seen == null || _seen.height != rows)
            {
                Gone(_seen);
                _seen = new Texture2D(SeenWidth, rows, TextureFormat.R8, false, true) { name = "Snowmaking sight", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                _material.SetTexture(SeenId, _seen);
                _litMaterial.SetTexture(SeenId, _seen);
                _seenBytes = new byte[SeenWidth * rows];
            }
            for (int i = 0; i < _seenBytes.Length; i++) _seenBytes[i] = (byte)(i < _unseen.Length && _unseen[i] ? 0 : 255);
            _seen.SetPixelData(_seenBytes, 0);
            _seen.Apply(false);
        }

        // ---------- building ----------
        // BB137 (snowmaking drawing is slow): the mesh is laid out once per change, never per camera move. Each vertex keeps
        // its anchor on the ground and how the shader moves it to keep a size in screen pixels: a line's end (the other end
        // and a side), a mark's corner facing the camera, or a shape lying on the ground; and the sight-test site whose
        // answer hides it (a small texture the shader reads, written only when an answer changes). Before, the whole mesh
        // was laid out again on the main thread every frame the camera moved: 8 ms a frame on a resort with 277 guns.

        const float KindFixed = 0, KindLine = 1, KindFacing = 2, KindGround = 3;
        const float HoseDashes = 4, PatchDashes = 5;
        List<Vector4> _shape = new List<Vector4>(16384);
        List<Vector4> _how = new List<Vector4>(16384);
        // BB137 round 2: the lit parts (the hovered or carded pipe's glow, a lit mark's disc) are their own small mesh, drawn
        // just under the network, so lighting a part under the pointer lays out a few dozen vertices, not the whole network
        // (the slow frames of the Snow pipes row were the network laid out again as the hover moved).
        List<Vector3> _litVertices = new List<Vector3>(256);
        List<Color32> _litColours = new List<Color32>(256);
        List<int> _litTriangles = new List<int>(512);
        List<Vector4> _litTrack = new List<Vector4>(256), _litShape = new List<Vector4>(256), _litHow = new List<Vector4>(256);
        /// <summary>Lit-part layouts so far (tests: lighting a part lays out only the lit mesh).</summary>
        public int LitBuilds { get; private set; }
        /// <summary>Vertices in the lit parts' mesh (tests).</summary>
        public int LitVertexCount { get; private set; }
        /// <summary>Mesh layouts so far (tests: a camera move lays nothing out).</summary>
        public int Builds { get; private set; }

        void Build()
        {
            Builds++;
            _vertices.Clear();
            _colours.Clear();
            _triangles.Clear();
            _track.Clear();
            _shape.Clear();
            _how.Clear();

            // The guns' patches under everything (BB123 part 2), then the hoses (dashed, thin), then the pipes: a glow when lit,
            // a dark edge, then the water.
            if (_plumesOn) foreach (var plume in _plumes) Plume(plume);
            for (int i = 0; i < _marks.Length; i++)
            {
                var m = _marks[i];
                if (m.Kind == MarkKind.Gun && m.Hooked) Dashed(m.Hydrant, m.At, 1.6f, Grey(White, 0.85f), HoseDashes, _markSite + i);
            }
            _litDirty = true;   // the lit parts follow the network's shape (widths, the map, the marks)
            for (int i = 0; i < _pipes.Length; i++)
                if (_pipes[i].Points != null && _pipes[i].Points.Length >= 2 && _path.Contains(_pipes[i].Id)) Line(i, Width(_pipes[i]) + 8, White, false);
            for (int i = 0; i < _pipes.Length; i++)
                if (_pipes[i].Points != null && _pipes[i].Points.Length >= 2) Line(i, Width(_pipes[i]) + 3, Edge, false);
            for (int i = 0; i < _pipes.Length; i++)
                if (_pipes[i].Points != null && _pipes[i].Points.Length >= 2) Line(i, Width(_pipes[i]), Water, _map != SnowMap.None);

            for (int i = 0; i < _marks.Length; i++)
            {
                var m = _marks[i];
                int site = _markSite + i;   // behind the ground: the shader hides it
                switch (m.Kind)
                {
                    case MarkKind.Hydrant:
                        DiscRaw(m.At, 3.4f, C(Edge), 10, site);
                        DiscRaw(m.At, 2.4f, C(Grey(White, 1)), 10, site);
                        break;
                    case MarkKind.Junction:
                        Ring(m.At, 4.2f, 2.2f, Edge, site);
                        Ring(m.At, 4.2f, 1.3f, Grey(White, 1), site);
                        break;
                    case MarkKind.Intake:
                    case MarkKind.Outlet:
                        DiscRaw(m.At, 6.5f, C(Edge), 16, site);
                        Ring(m.At, 4.6f, 1.8f, Grey(Water, 1), site);
                        if (m.Kind == MarkKind.Outlet) DiscRaw(m.At, 2.2f, C(Grey(Water, 1)), 10, site);
                        break;
                    case MarkKind.Pump:
                        DiscRaw(m.At, 8, C(Edge), 18, site);
                        DiscRaw(m.At, 6.6f, C(Grey(White, 1)), 18, site);
                        Arrow(m.At, m.Dir, 5.2f, Ink, site);
                        break;
                    case MarkKind.OneWay:
                        // BB131 (HY-06 v3): a booster's one-way valve, smaller than a pump: the way the water may go.
                        DiscRaw(m.At, 7.2f, C(Edge), 16, site);
                        DiscRaw(m.At, 6, C(Grey(White, 1)), 16, site);
                        Arrow(m.At, m.Dir, 4.8f, Ink, site);
                        break;
                    case MarkKind.House:
                        Square(m.At, m.Dir, 9.5f, Edge, site);
                        Square(m.At, m.Dir, 8, Grey(White, 1), site);
                        Square(m.At, m.Dir, 5.6f, Ink, site);
                        break;
                    case MarkKind.Gun:
                        break;   // task 4.16 commit 3: the gun's status pin marks it (SnowGunIconsView); only its hose here
                }
            }

            if (_spotOn)
            {
                Ring(_spot, 8.5f, 4.4f, Edge, -1);
                Ring(_spot, 8.5f, 2.2f, White, -1);
            }

            Upload(_mesh);
        }

        void Upload(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colours);
            mesh.SetUVs(0, _track);
            mesh.SetUVs(1, _shape);
            mesh.SetUVs(2, _how);
            mesh.SetTriangles(_triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
        }

        /// <summary>BB137 round 2: the lit parts alone into their own mesh: each lit pipe's glow, then each lit mark's disc.</summary>
        void BuildLit()
        {
            LitBuilds++;
            Swap();
            try
            {
                _vertices.Clear();
                _colours.Clear();
                _triangles.Clear();
                _track.Clear();
                _shape.Clear();
                _how.Clear();
                if (_lit.Count > 0)
                {
                    for (int i = 0; i < _pipes.Length; i++)
                        if (_pipes[i].Points != null && _pipes[i].Points.Length >= 2 && _lit.Contains(_pipes[i].Id)) Line(i, Width(_pipes[i]) + 12, _litInk, false);
                    for (int i = 0; i < _marks.Length; i++)
                        if (_lit.Contains(_marks[i].Id)) DiscRaw(_marks[i].At, 13, C(_litInk), 20, _markSite + i);
                }
                LitVertexCount = _vertices.Count;
                Upload(_litMesh);
            }
            finally { Swap(); }
        }

        // The builders write to the six lists; the lit mesh's are swapped in while it's built.
        void Swap()
        {
            (_vertices, _litVertices) = (_litVertices, _vertices);
            (_colours, _litColours) = (_litColours, _colours);
            (_triangles, _litTriangles) = (_litTriangles, _triangles);
            (_track, _litTrack) = (_litTrack, _track);
            (_shape, _litShape) = (_litShape, _shape);
            (_how, _litHow) = (_litHow, _how);
        }

        /// <summary>One vertex: its anchor, colour, pattern track (along in metres, side, half width px, pattern), its shape
        /// (a line's other end and side; a corner's offset in pixels) and how the shader places it (kind, site, half width px).</summary>
        void V(Vector3 at, Color32 c, Vector4 shape, float kind, int site, float halfPx, Vector4 track = default)
        {
            _vertices.Add(at);
            _colours.Add(c);
            _track.Add(track);
            _shape.Add(shape);
            _how.Add(new Vector4(kind, site, halfPx, 0));
        }

        /// <summary>The vertices drawn now: those whose site the ground doesn't hide (tests; the shader decides in the game).</summary>
        public int VisibleVertexCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _how.Count; i++)
                {
                    int s = (int)_how[i].y;
                    if (s < 0 || s >= _unseen.Length || !_unseen[s]) n++;
                }
                return n;
            }
        }

        // Wider while a map is on: the colour is the reading, so it needs the pixels (and the width still says the pipe's size).
        float Width(in Pipe p) => (2.2f + Mathf.Clamp(p.DiameterIn, 4, 24) * 0.17f) * (_map != SnowMap.None ? 1.8f : 1f);

        // A stale result keeps its shape, greyed: the mockup's "Updating the result".
        Color Grey(Color c, float a)
        {
            if (_stale) { float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f; c = new Color(l, l, l, c.a); }
            c.a *= a;
            return c;
        }

        Color32 C(Color colour)
        {
            Color32 c = colour.linear;
            c.a = (byte)Mathf.RoundToInt(colour.a * 255);
            return c;
        }

        /// <summary>The sight-test site nearest a pipe's point (its answer hides the point).</summary>
        int SiteOf(int pipe, int point)
        {
            int sites = _pipeSites[pipe], last = _pipes[pipe].Points.Length - 1;
            if (sites == 0) return -1;
            int k = sites < 2 || last < 1 ? 0 : (point * (sites - 1) + last / 2) / last;
            return _pipeSite[pipe] + k;
        }

        /// <summary>A pipe as a screen-width line, its own colour or (<paramref name="byMap"/>) each point's colour on the map that
        /// is on, with the map's pattern (arrows the way the water flows, hatching over the pipe limit, dashes where no water
        /// reaches); nothing where the ground hides it, fading out over the stretch from a seen point to a hidden one.</summary>
        void Line(int pipe, float widthPx, Color colour, bool byMap)
        {
            var p = _pipes[pipe];
            var pts = p.Points;
            var values = _map == SnowMap.Pressure ? p.Psi : _map == SnowMap.Flow ? p.Gpm : _map == SnowMap.Friction ? p.Loss : null;
            bool each = byMap && values != null;
            // BB123: with a card's path lit, the lines off it fade back.
            float back = _path.Count > 0 && !_path.Contains(p.Id) ? OffPath : 1f;
            Color32 flat = C(Grey(colour, 1));
            if (!byMap) flat.a = C(colour).a;
            flat.a = (byte)(flat.a * back);
            if (each)
            {
                if (_pointColours.Length < pts.Length) _pointColours = new Color32[pts.Length];
                for (int i = 0; i < pts.Length; i++)
                {
                    var c = C(Grey(MapColour(values[i]), 1));
                    c.a = (byte)(c.a * back);
                    _pointColours[i] = c;
                }
            }
            else if (byMap && values == null) flat = C(Grey(SnowMapColours.NoWater, 1 * back));   // no answer yet: grey
            // The joints first, so a stretch's arrows draw over them.
            Color32 j = C(Grey(colour, 1));
            j.a = (byte)(C(colour).a * back);
            for (int i = 0; i < pts.Length; i++)
            {
                bool hatched = each && _map == SnowMap.Pressure && SnowMapColours.Band(values[i]) == PressureBand.Over;
                bool none = each && float.IsNaN(values[i]);
                if (none) continue;   // a dashed line has no round joints
                DiscRaw(pts[i], widthPx * 0.5f, each ? _pointColours[i] : byMap ? flat : j, 8, SiteOf(pipe, i), hatched ? Hatch : 0);
            }
            float along = 0;   // metres; the shader turns it into pixels for the patterns
            for (int i = 0; i + 1 < pts.Length; i++)
            {
                float run = Vector3.Distance(pts[i], pts[i + 1]);
                Color32 a = each ? _pointColours[i] : flat;
                Color32 b = each ? _pointColours[i + 1] : flat;
                float pattern = 0;
                if (each)
                {
                    float va = values[i], vb = values[i + 1];
                    float mid = float.IsNaN(va) ? vb : float.IsNaN(vb) ? va : (va + vb) * 0.5f;
                    if (float.IsNaN(va) && float.IsNaN(vb)) pattern = Dashes;
                    else if (_map == SnowMap.Pressure) pattern = SnowMapColours.Band(mid) == PressureBand.Over ? Hatch : 0;
                    else
                    {
                        // Arrows on Water flow and Friction loss: the flow's way along the route.
                        float q = _map == SnowMap.Flow ? mid : FlowAt(p, i);
                        float least = _map == SnowMap.Flow ? Mathf.Max(SnowMapColours.NoFlowGpm, _flowFloor) : SnowMapColours.NoFlowGpm;
                        pattern = float.IsNaN(q) || Mathf.Abs(q) < least ? 0 : q > 0 ? Arrows : -Arrows;
                    }
                }
                Quad(pts[i], pts[i + 1], widthPx, a, b, SiteOf(pipe, i), SiteOf(pipe, i + 1), along, run, pattern);
                along += run;
            }
        }

        /// <summary>The flow at a point of a pipe for the arrows on the Friction loss map (its <see cref="Pipe.Gpm"/>, when given).</summary>
        static float FlowAt(in Pipe p, int i) => p.Gpm != null && i < p.Gpm.Length ? (float.IsNaN(p.Gpm[i]) && i + 1 < p.Gpm.Length ? p.Gpm[i + 1] : p.Gpm[i]) : float.NaN;

        Color MapColour(float v) => _map switch
        {
            SnowMap.Pressure => SnowMapColours.Pressure(v),
            SnowMap.Flow => SnowMapColours.Flow(v, _flowFloor),
            SnowMap.Friction => SnowMapColours.Friction(v),
            _ => Water,
        };

        static readonly Color PlumeShade = new Color(0, 0, 0, 0.25f), PlumeEdge = new Color(0, 0, 0, 0.85f);

        /// <summary>A gun's patch: black shading (a fan from its middle) and a dotted edge.</summary>
        void Plume(Vector3[] o)
        {
            if (o == null || o.Length < 3) return;
            var mid = Vector3.zero;
            foreach (var v in o) mid += v;
            mid /= o.Length;
            var shade = C(PlumeShade);
            int centre = _vertices.Count;
            V(mid, shade, default, KindFixed, -1, 0);
            for (int k = 0; k < o.Length; k++) V(o[k], shade, default, KindFixed, -1, 0);
            for (int k = 0; k < o.Length; k++)
            {
                _triangles.Add(centre);
                _triangles.Add(centre + 1 + k);
                _triangles.Add(centre + 1 + (k + 1) % o.Length);
            }
            for (int k = 0; k < o.Length; k++) Dashed(o[k], o[(k + 1) % o.Length], 1.6f, PlumeEdge, PatchDashes, -1);
        }

        Color32[] _pointColours = Array.Empty<Color32>();

        /// <summary>The unit circle's points for a disc or ring of <paramref name="sides"/> (worked out once a size).</summary>
        static Vector2[] Circle(int sides)
        {
            if (sides >= Circles.Length) return MakeCircle(sides);
            return Circles[sides] ??= MakeCircle(sides);
        }

        static Vector2[] MakeCircle(int sides)
        {
            var c = new Vector2[sides];
            for (int k = 0; k < sides; k++)
            {
                float a = k * Mathf.PI * 2 / sides;
                c[k] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            }
            return c;
        }

        static readonly Vector2[][] Circles = new Vector2[33][];

        /// <summary>A dashed line (a hose, a patch's edge): one stretch, its dashes cut in the shader.</summary>
        void Dashed(Vector3 a, Vector3 b, float widthPx, Color colour, float pattern, int site)
        {
            var c = C(colour);
            float len = Vector3.Distance(a, b);
            if (len < 1e-4f) return;
            Quad(a, b, widthPx, c, c, site, site, 0, len, pattern);
        }

        /// <summary>A stretch from a to b, <paramref name="widthPx"/> wide on the screen: four vertices on its ends, pushed
        /// sideways by the shader (across the stretch as the camera sees it).</summary>
        void Quad(Vector3 a, Vector3 b, float widthPx, Color32 ca, Color32 cb, int siteA, int siteB, float alongM = 0, float runM = 0, float pattern = 0)
        {
            if ((b - a).sqrMagnitude < 1e-12f) return;
            float hw = widthPx * 0.5f;
            int v = _vertices.Count;
            // The shader's side at an end points along cross(other - here, eye - mid): from b it is the other way round.
            V(a, ca, new Vector4(b.x, b.y, b.z, -1), KindLine, siteA, hw, new Vector4(alongM, -1, hw, pattern));
            V(a, ca, new Vector4(b.x, b.y, b.z, 1), KindLine, siteA, hw, new Vector4(alongM, 1, hw, pattern));
            V(b, cb, new Vector4(a.x, a.y, a.z, -1), KindLine, siteB, hw, new Vector4(alongM + runM, 1, hw, pattern));
            V(b, cb, new Vector4(a.x, a.y, a.z, 1), KindLine, siteB, hw, new Vector4(alongM + runM, -1, hw, pattern));
            _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
            _triangles.Add(v); _triangles.Add(v + 2); _triangles.Add(v + 3);
        }

        /// <summary>A vertex of a shape lying on the ground round <paramref name="at"/>: its offset in pixels (x, z).</summary>
        void G(Vector3 at, Color32 c, Vector3 offsetPx, int site) => V(at, c, new Vector4(offsetPx.x, 0, offsetPx.z, 0), KindGround, site, 0);

        /// <summary>An arrow on the ground through <paramref name="at"/> pointing along <paramref name="dir"/>, its size in pixels.</summary>
        void Arrow(Vector3 at, Vector2 dir, float sizePx, Color colour, int site)
        {
            var c = C(Grey(colour, 1));
            var u = new Vector3(dir.x, 0, dir.y);
            if (u.sqrMagnitude < 1e-8f) u = Vector3.forward;
            u.Normalize();
            var s = Vector3.Cross(Vector3.up, u);
            // The shaft: 1.8 px wide, from 0.8 behind to 0.2 ahead.
            int v = _vertices.Count;
            G(at, c, -u * (sizePx * 0.8f) - s * 0.9f, site);
            G(at, c, -u * (sizePx * 0.8f) + s * 0.9f, site);
            G(at, c, u * (sizePx * 0.2f) + s * 0.9f, site);
            G(at, c, u * (sizePx * 0.2f) - s * 0.9f, site);
            _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
            _triangles.Add(v); _triangles.Add(v + 2); _triangles.Add(v + 3);
            v = _vertices.Count;
            G(at, c, u * sizePx, site);
            G(at, c, -u * (sizePx * 0.15f) + s * (sizePx * 0.75f), site);
            G(at, c, -u * (sizePx * 0.15f) - s * (sizePx * 0.75f), site);
            _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
            _triangles.Add(v); _triangles.Add(v + 2); _triangles.Add(v + 1);
        }

        /// <summary>A square on the ground turned along <paramref name="dir"/>, its half-side in pixels.</summary>
        void Square(Vector3 at, Vector2 dir, float halfPx, Color colour, int site)
        {
            var c = C(Grey(colour, 1));
            var u = new Vector3(dir.x, 0, dir.y);
            if (u.sqrMagnitude < 1e-8f) u = Vector3.forward;
            u.Normalize();
            var s = Vector3.Cross(Vector3.up, u);
            int v = _vertices.Count;
            G(at, c, (u + s) * halfPx, site);
            G(at, c, (u - s) * halfPx, site);
            G(at, c, (-u - s) * halfPx, site);
            G(at, c, (-u + s) * halfPx, site);
            // Both windings: seen from above or below.
            _triangles.Add(v); _triangles.Add(v + 1); _triangles.Add(v + 2);
            _triangles.Add(v); _triangles.Add(v + 2); _triangles.Add(v + 3);
            _triangles.Add(v); _triangles.Add(v + 2); _triangles.Add(v + 1);
            _triangles.Add(v); _triangles.Add(v + 3); _triangles.Add(v + 2);
        }

        /// <summary>A disc facing the camera, its radius in pixels.</summary>
        void DiscRaw(Vector3 at, float radiusPx, Color32 c, int sides, int site, float pattern = 0)
        {
            int centre = _vertices.Count;
            var track = new Vector4(0, 0, 0, pattern);
            V(at, c, default, KindFacing, site, 0, track);
            var circle = Circle(sides);
            for (int k = 0; k < sides; k++)
                V(at, c, new Vector4(circle[k].x * radiusPx, circle[k].y * radiusPx, 0, 0), KindFacing, site, 0, track);
            for (int k = 0; k < sides; k++)
            {
                _triangles.Add(centre);
                _triangles.Add(centre + 1 + k);
                _triangles.Add(centre + 1 + (k + 1) % sides);
            }
        }

        /// <summary>A ring facing the camera, its radius and width in pixels.</summary>
        void Ring(Vector3 at, float radiusPx, float widthPx, Color colour, int site)
        {
            var c = C(colour);
            const int sides = 24;
            float outer = radiusPx + widthPx * 0.5f, inner = radiusPx - widthPx * 0.5f;
            int v0 = _vertices.Count;
            var circle = Circle(sides);
            for (int k = 0; k < sides; k++)
            {
                V(at, c, new Vector4(circle[k].x * outer, circle[k].y * outer, 0, 0), KindFacing, site, 0);
                V(at, c, new Vector4(circle[k].x * inner, circle[k].y * inner, 0, 0), KindFacing, site, 0);
            }
            for (int k = 0; k < sides; k++)
            {
                int a0 = v0 + 2 * k, b0 = v0 + 2 * ((k + 1) % sides);
                _triangles.Add(a0); _triangles.Add(a0 + 1); _triangles.Add(b0 + 1);
                _triangles.Add(a0); _triangles.Add(b0 + 1); _triangles.Add(b0);
            }
        }

        // ---------- picking ----------

        /// <summary>The mark (node, house or gun) nearest a screen point within <paramref name="radiusPx"/>, else 0.</summary>
        public ulong MarkAt(Camera camera, Vector2 screen, float radiusPx, out MarkKind kind)
        {
            kind = default;
            ulong best = 0;
            float bestD = radiusPx * radiusPx;
            foreach (var m in _marks)
            {
                var s = camera.WorldToScreenPoint(m.At);
                if (s.z <= 0) continue;
                float d = (new Vector2(s.x, s.y) - screen).sqrMagnitude;
                // Guns sit beside their hydrants: on a tie the gun wins (it's what a player clicks for).
                if (d < bestD || d == bestD && m.Kind == MarkKind.Gun) { bestD = d; best = m.Id; kind = m.Kind; }
            }
            return best;
        }

        /// <summary>The pipe nearest a screen point within <paramref name="radiusPx"/>, else 0, and the point index nearest it.</summary>
        public ulong PipeAt(Camera camera, Vector2 screen, float radiusPx, out int point)
        {
            point = -1;
            ulong best = 0;
            float bestD = radiusPx * radiusPx;
            foreach (var p in _pipes)
            {
                if (p.Points == null) continue;
                for (int i = 0; i + 1 < p.Points.Length; i++)
                {
                    float d = ScreenDistance(camera, p.Points[i], p.Points[i + 1], screen, out float t);
                    if (d < bestD) { bestD = d; best = p.Id; point = t < 0.5f ? i : i + 1; }
                }
            }
            return best;
        }

        static float ScreenDistance(Camera camera, Vector3 a, Vector3 b, Vector2 screen, out float t)
        {
            t = 0;
            var pa = camera.WorldToScreenPoint(a);
            var pb = camera.WorldToScreenPoint(b);
            if (pa.z <= 0 || pb.z <= 0) return float.MaxValue;
            var A = new Vector2(pa.x, pa.y);
            var B = new Vector2(pb.x, pb.y);
            var ab = B - A;
            t = ab.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(screen - A, ab) / ab.sqrMagnitude) : 0;
            return (A + ab * t - screen).sqrMagnitude;
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);

        public void Dispose()
        {
            Gone(_root);
            Gone(_mesh);
            Gone(_material);
            Gone(_litMesh);
            Gone(_litMaterial);
            Gone(_seen);
        }

        static void Gone(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);   // EditMode tests
        }
    }
}
