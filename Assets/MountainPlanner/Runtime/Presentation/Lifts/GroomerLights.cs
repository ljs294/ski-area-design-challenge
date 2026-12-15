using MountainPlanner.Presentation.Buildings;
using UnityEngine;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>
    /// Task 4.33 Gate 4 (owner 2026-12-10, GO-13 v2): the groomers' lamps as light on the mountain. Each lit machine
    /// goes into one short list the shaders read inside LampLight.hlsl (so the snow, cliffs, trees, lift steel and the
    /// machines themselves all take it): its front floodlights, a long pool ahead; its rear work lamps, a short pool over
    /// the tiller; its beacons, amber, flashing twice a second on the machine's own beat. The floods and the pools show
    /// only at night (they fade in with the building lamps); the beacon lenses flash by day as well
    /// (<c>_BeaconGlow</c>). A machine's lamps come up over a moment after it is put on a far run, so a jump reads as
    /// its lights dipping. One fixed array and three globals a frame: no allocation.
    /// </summary>
    public sealed class GroomerLights
    {
        public const int Cap = 32;
        const int Stride = 4;
        /// <summary>The lamps' strengths along their aim, candela (tuned on snow at night against the building lamps'
        /// pools: a low lamp far up a run lights it at a grazing angle).</summary>
        public const float FrontCandela = 450_000f, RearCandela = 14_000f, BeaconCandela = 7_000f;
        /// <summary>The beacon lenses' glow by day, against the night's 1.</summary>
        public const float BeaconDay = 0.5f;
        /// <summary>Seconds for a machine's lamps to come up.</summary>
        public const float RiseSeconds = 0.4f;
        // the lenses in the machine's own frame (x right, y up, z ahead), metres, and how far below level each aims
        static readonly Vector3 FrontLens = new Vector3(0f, 2.95f, 1.15f), RearLens = new Vector3(0f, 2.6f, -1.9f);
        static readonly Vector3 FrontAim = Dip(7f, 1f), RearAim = Dip(22f, -1f);
        static readonly Color White = new Color(0.90f, 0.95f, 1f), Amber = new Color(1f, 0.52f, 0.10f);

        static readonly int LampsId = Shader.PropertyToID("_CatLamps"), ParamsId = Shader.PropertyToID("_CatLampParams"),
                            BeaconGlowId = Shader.PropertyToID("_BeaconGlow"), CellsId = Shader.PropertyToID("_CatCells"),
                            GridId = Shader.PropertyToID("_CatGrid"), GridSizeId = Shader.PropertyToID("_CatGridSize");

        /// <summary>The shaders' groomer lamp code, compiled in only while a machine is lit: unlit scenes run the
        /// shaders as they were before the lamps (lamps off measured 0.05 to 0.18 ms slower with it always in, 2864).</summary>
        public const string Keyword = "GROOMER_LAMPS";
        static bool _keywordOn;

        /// <summary>True while the shaders have the lamp code compiled in (a machine is lit at night).</summary>
        public static bool LampsCompiledIn => _keywordOn;

        /// <summary>True while a machine's lamps are on (the list is in the shaders).</summary>
        public static bool LampsLit => _lit;

        static int _warmFrames;
        static bool _lit, _warmed;

        /// <summary>
        /// Once a session, when a resort first shows: the next <paramref name="frames"/> frames draw with the lamp code
        /// compiled in and no lamps (an empty grid, so the picture is unchanged), so the GPU sets those shader variants
        /// up at load and not mid-play the first time a machine lights up.
        /// </summary>
        public static void Warm(int frames = 2)
        {
            if (_warmed || !SystemInfo.supportsComputeShaders) return;
            _warmed = true;
            _warmFrames = frames;
            if (!_lit) Shader.SetGlobalVector(GridId, Vector4.zero);
            SetKeyword(true);
        }

        /// <summary>Counts the warm-up down, once a frame (the viewer, before the groomers).</summary>
        public static void TickWarm()
        {
            if (_warmFrames <= 0) return;
            if (--_warmFrames == 0) SetKeyword(_lit);
        }

        static void SetKeyword(bool on, bool force = false)
        {
            if (on == _keywordOn && !force) return;
            _keywordOn = on;
            if (on) Shader.EnableKeyword(Keyword); else Shader.DisableKeyword(Keyword);
        }

        /// <summary>The grid's cells, metres a side (at most <see cref="GridCells"/> a side; wider spreads get bigger cells).</summary>
        public const float CellMetres = 32f;
        public const int GridCells = 128;
        /// <summary>How far a machine's light reaches from its front lens: the front pool's reach and a margin
        /// (LampLight.hlsl's CAT_LAMP_REACH + 4), and behind it the rear pool's.</summary>
        const float AheadMetres = 60f, BehindMetres = 28f;
        readonly uint[] _cells = new uint[GridCells * GridCells];
        int _gridW, _gridH, _usedCells;
        float _gridX, _gridZ, _perMetre;
        GraphicsBuffer _cellBuffer;
        static GraphicsBuffer _noCells;

        readonly Vector4[] _lamps = new Vector4[Cap * Stride];
        readonly float[] _level = new float[Cap];
        readonly int[] _jumps = new int[Cap];
        int _count, _pushed = -1;
        Vector4 _params;
        float _beaconGlow = -1;

        /// <summary>Machines in this frame's list.</summary>
        public int Count => _count;
        /// <summary>Machine <paramref name="k"/> of the list: its front lens (world) and how far its lamps are up, 0 to 1.</summary>
        public Vector3 FrontLensAt(int k) => _lamps[k * Stride];
        public Vector3 FrontAimAt(int k) => _lamps[k * Stride + 1];
        public float LevelAt(int k) => _lamps[k * Stride + 1].w;

        /// <summary>Groomer <paramref name="i"/>'s beacon beat, 0 to 1: spread so no two of a fleet flash together.</summary>
        public static float Beat(int i) => Mathf.Repeat(i * 0.381966f, 1f);

        /// <summary>The flash the shaders make (LampLight.hlsl's BeaconFlash) at <paramref name="time"/> seconds.</summary>
        public static bool Flashing(float time, float beat)
        {
            float t = Mathf.Repeat(time + beat, 1f);
            return t <= 0.07f || t >= 0.15f && t <= 0.22f;
        }

        static Vector3 Dip(float degrees, float ahead)
        {
            float r = degrees * Mathf.Deg2Rad;
            return new Vector3(0f, -Mathf.Sin(r), ahead * Mathf.Cos(r));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Hide()
        {
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
            Shader.SetGlobalFloat(BeaconGlowId, 0f);
            _warmFrames = 0;
            _lit = false;
            SetKeyword(false, true);
            Shader.SetGlobalVector(GridId, Vector4.zero);
            Shader.SetGlobalVector(GridSizeId, Vector4.zero);
            // the shaders declare the buffer: bind one cell (an unbound buffer drew black ground on D3D12, 2026-11-07)
            if (!SystemInfo.supportsComputeShaders) return;
            if (_noCells == null || !_noCells.IsValid())
            {
                _noCells = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, 4) { name = "Groomer lamp cells (none)" };
                _noCells.SetData(new uint[1]);
                Application.quitting += () => { _noCells?.Release(); _noCells = null; };
            }
            Shader.SetGlobalBuffer(CellsId, _noCells);
        }

        /// <summary>Which listed machines' light reaches the point (<paramref name="x"/>, <paramref name="z"/>): a bit each,
        /// by their place in this frame's list, as the shaders read it (tests).</summary>
        public uint MaskAt(float x, float z)
        {
            int cx = Mathf.FloorToInt((x - _gridX) * _perMetre), cz = Mathf.FloorToInt((z - _gridZ) * _perMetre);
            return cx >= 0 && cz >= 0 && cx < _gridW && cz < _gridH ? _cells[cz * _gridW + cx] : 0u;
        }

        // The grid over this frame's machines: cells round them all, CellMetres a side unless they spread wider than
        // GridCells of those; each machine marks the cells its light can reach, a box from BehindMetres behind its front
        // lens to AheadMetres ahead and as wide each side as the pool is long (the pools turn with the machine).
        void BuildGrid()
        {
            System.Array.Clear(_cells, 0, _usedCells);
            if (_count == 0) { _gridW = _gridH = _usedCells = 0; return; }
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int k = 0; k < _count; k++)
            {
                Vector4 p = _lamps[k * Stride];
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z);
            }
            minX -= AheadMetres; minZ -= AheadMetres; maxX += AheadMetres; maxZ += AheadMetres;
            float cell = Mathf.Max(CellMetres, Mathf.Max(maxX - minX, maxZ - minZ) / GridCells);
            _perMetre = 1f / cell;
            _gridX = minX; _gridZ = minZ;
            _gridW = Mathf.Clamp(Mathf.CeilToInt((maxX - minX) * _perMetre), 1, GridCells);
            _gridH = Mathf.Clamp(Mathf.CeilToInt((maxZ - minZ) * _perMetre), 1, GridCells);
            _usedCells = _gridW * _gridH;
            for (int k = 0; k < _count; k++)
            {
                Vector4 p = _lamps[k * Stride], a = _lamps[k * Stride + 1];
                var ahead = new Vector2(a.x, a.z);
                ahead = ahead.sqrMagnitude > 1e-6f ? ahead.normalized : Vector2.up;
                var side = new Vector2(ahead.y, -ahead.x);
                // the box's corners, then every cell under its bounds that the box can touch
                float bx0 = float.MaxValue, bz0 = float.MaxValue, bx1 = float.MinValue, bz1 = float.MinValue;
                for (int c = 0; c < 4; c++)
                {
                    float along = (c & 1) == 0 ? -BehindMetres : AheadMetres, across = (c & 2) == 0 ? -AheadMetres * 0.6f : AheadMetres * 0.6f;
                    float x = p.x + ahead.x * along + side.x * across, z = p.z + ahead.y * along + side.y * across;
                    bx0 = Mathf.Min(bx0, x); bx1 = Mathf.Max(bx1, x); bz0 = Mathf.Min(bz0, z); bz1 = Mathf.Max(bz1, z);
                }
                int x0 = Mathf.Max(0, Mathf.FloorToInt((bx0 - _gridX) * _perMetre)), x1 = Mathf.Min(_gridW - 1, Mathf.FloorToInt((bx1 - _gridX) * _perMetre));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((bz0 - _gridZ) * _perMetre)), z1 = Mathf.Min(_gridH - 1, Mathf.FloorToInt((bz1 - _gridZ) * _perMetre));
                uint bit = 1u << k;
                float half = 0.5f * cell * 1.4143f;   // a cell's half diagonal
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        // the cell's middle, in the machine's frame: inside the box grown by half a cell's diagonal
                        float mx = _gridX + (cx + 0.5f) * cell - p.x, mz = _gridZ + (cz + 0.5f) * cell - p.z;
                        float along = mx * ahead.x + mz * ahead.y, across = mx * side.x + mz * side.y;
                        if (along < -BehindMetres - half || along > AheadMetres + half || Mathf.Abs(across) > AheadMetres * 0.6f + half) continue;
                        _cells[cz * _gridW + cx] |= bit;
                    }
            }
        }

        public void Begin() => _count = 0;

        /// <summary>
        /// Groomer <paramref name="i"/>'s machine this frame: <paramref name="lit"/> when its lamps are on,
        /// <paramref name="jumps"/> its motion's count of far moves (a new one dips the lamps), over
        /// <paramref name="seconds"/> of real time.
        /// </summary>
        public void Add(int i, Transform machine, bool lit, int jumps, float seconds)
        {
            if (machine != null) Add(i, machine.position, machine.rotation, lit, jumps, seconds);
        }

        /// <summary>The same, for a machine standing at <paramref name="position"/> turned <paramref name="rotation"/>.</summary>
        public void Add(int i, Vector3 position, Quaternion rotation, bool lit, int jumps, float seconds)
        {
            if (i < 0 || i >= Cap) return;
            if (!lit || jumps != _jumps[i]) { _level[i] = 0f; _jumps[i] = jumps; }
            if (!lit) return;
            _level[i] = Mathf.Min(1f, _level[i] + seconds / RiseSeconds);
            if (_count >= Cap) return;
            int k = _count++ * Stride;
            Vector3 front = position + rotation * FrontLens, rear = position + rotation * RearLens;
            Vector3 aim = rotation * FrontAim, back = rotation * RearAim;
            _lamps[k] = new Vector4(front.x, front.y, front.z, Beat(i));
            _lamps[k + 1] = new Vector4(aim.x, aim.y, aim.z, _level[i]);
            _lamps[k + 2] = new Vector4(rear.x, rear.y, rear.z, 0f);
            _lamps[k + 3] = new Vector4(back.x, back.y, back.z, 0f);
        }

        /// <summary>
        /// Hands the list to the shaders: <paramref name="night"/> 0 to 1 (SceneLighting.NightWeight), and
        /// <paramref name="exposureBack"/> 2^-exposure, which takes the post exposure out of the lenses' glow as the
        /// building lenses' is. <paramref name="on"/> false shows no pools (a test picture's lights-off half).
        /// </summary>
        public void Push(float night, float exposureBack, bool on = true)
        {
            int count = on && night > 0.004f ? _count : 0;
            if (count > 0)
            {
                Shader.SetGlobalVectorArray(LampsId, _lamps);
                BuildGrid();
                if (SystemInfo.supportsComputeShaders)
                {
                    _cellBuffer ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, GridCells * GridCells, 4) { name = "Groomer lamp cells" };
                    _cellBuffer.SetData(_cells, 0, 0, _usedCells);
                    Shader.SetGlobalBuffer(CellsId, _cellBuffer);
                    Shader.SetGlobalVector(GridId, new Vector4(_gridX, _gridZ, _perMetre, _gridW));
                    Shader.SetGlobalVector(GridSizeId, new Vector4(_gridH, 0, 0, 0));
                }
            }
            float gain = LampLightMap.Gain * night;
            var p = new Vector4(count, FrontCandela * gain, RearCandela * gain, BeaconCandela * gain);
            _lit = count > 0 && SystemInfo.supportsComputeShaders;   // the lamp code reads the cells
            if (!_lit && _warmFrames > 0) Shader.SetGlobalVector(GridId, Vector4.zero);   // warming: an empty grid
            SetKeyword(_lit || _warmFrames > 0);
            if (count != _pushed || p != _params)
            {
                _pushed = count;
                _params = p;
                Shader.SetGlobalVector(ParamsId, p);
            }
            float glow = _count > 0 ? Mathf.Max(night, BeaconDay) * exposureBack : 0f;
            if (glow != _beaconGlow) { _beaconGlow = glow; Shader.SetGlobalFloat(BeaconGlowId, glow); }
        }

        /// <summary>The far glare of every lit machine (the buildings' halo layer): its floods one way each, and its
        /// beacon all round while it flashes. Call between the layer's Gather and Draw.</summary>
        public void AddHalos(LampHaloLayer layer, float night, float time)
        {
            if (layer == null || night <= 0.004f) return;
            for (int k = 0; k < _count; k++)
            {
                int at = k * Stride;
                float level = _lamps[at + 1].w * night;
                Vector3 front = _lamps[at], rear = _lamps[at + 2];
                layer.Add(front, level, _lamps[at + 1], false, White);
                layer.Add(rear, level * 0.6f, _lamps[at + 3], false, White);
                if (Flashing(time, _lamps[at].w)) layer.Add(Vector3.Lerp(front, rear, 0.3f) + new Vector3(0f, 0.4f, 0f), level, Vector3.up, true, Amber);
            }
        }

        /// <summary>No machines: the shaders skip the list.</summary>
        public void Clear()
        {
            _count = 0;
            Push(0f, 1f);
        }

        /// <summary>Lets go of the grid's buffer and puts the empty one back.</summary>
        public void Dispose()
        {
            Clear();
            _cellBuffer?.Release();
            _cellBuffer = null;
            Hide();
        }
    }
}
