using MountainPlanner.Domain.Snow;
using Unity.Collections;
using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 PR A: the fine trail snow on the GPU (snow-rendering-design §3: the managed depth's atlas and page table, here
    /// SN-03 v3's fine field). One slot per 64 m tile of <see cref="FineTiles"/>, each the tile's fine cells with a two-cell
    /// gutter copied from its neighbours, so Snow.hlsl's curve needs one page lookup a point. The worker's tiles
    /// (<see cref="Simulation.FineStagingRing"/>) land in a CPU copy first (<see cref="Take"/>); a few go up a frame
    /// (<see cref="Upload"/>) through staging strips and CopyTexture, inside BG-11's 0.2 ms with the 8 m tiles.
    /// <para>The lift texel is the fine depth × the 8 m cell's keep (lakes, stations, the ring's edge), so the shell and
    /// <see cref="LiftAt"/> agree; a keep change re-sends every slot.</para>
    /// Allocates when bound to a layout; nothing per frame after.
    /// </summary>
    public sealed class FineSnowAtlas : System.IDisposable
    {
        static readonly int LiftId = Shader.PropertyToID("_FineLiftAtlas"), StateId = Shader.PropertyToID("_FineStateAtlas"),
                            PageId = Shader.PropertyToID("_FinePageTable"), ParamsId = Shader.PropertyToID("_FineParams"),
                            GridId = Shader.PropertyToID("_FineGrid"), OwnerId = Shader.PropertyToID("_FineOwnerAtlas");

        /// <summary>Gutter cells round each slot: the curve reads two cells past its own, and a point in a tile with no slot
        /// within two cells of one that has reads that slot (Snow.hlsl's FineSlot), so the trail's edge blends across tiles.</summary>
        public const int Gutter = 3;
        /// <summary>Slots uploaded a frame at most: 8 at 2 m (36 × 36 × 8 B ≈ 10 KB each), 2 at 1 m, 16 at 4 m.</summary>
        public const int SlotsPerFrame = 16;
        /// <summary>This layout's slots a frame (about 8,000 fine cells' worth).</summary>
        public int SlotsThisFrame { get; private set; } = 1;
        const int Strips = 3;
        const float MmPerUnit = 65535f;

        readonly Rect _ring;
        readonly float[] _keep;
        readonly int _gridWidth, _gridHeight;
        public FineTiles Tiles { get; private set; }
        public ulong LayoutHash { get; private set; }
        public float FineMetres { get; private set; }
        /// <summary>Per listed tile: its fine depths (mm) and four state bytes a cell, as the worker staged them; null until the
        /// tile first comes in.</summary>
        ushort[][] _depth;
        byte[][] _state;
        bool[] _dirty, _uploaded;
        int[] _slotVersion;
        /// <summary>Per listed tile: its place in the atlas's textures (row × <see cref="_perRow"/> + column), which the page
        /// holds + 1. A tile keeps its place from one layout to the next (BB104).</summary>
        int[] _place;
        readonly System.Collections.Generic.Queue<int> _queue = new System.Collections.Generic.Queue<int>();
        Texture2D _lift, _stateTex, _page;
        // Task 4.38 (BB134): each fine cell's layout trail + 1 (0 none), in the slots' places with their gutters, for
        // Analysis › Grooming's shaded areas. Made only while wanted (OwnersWanted), so the snow costs nothing more without it.
        Texture2D _owner;
        ulong _ownerHash;
        bool _ownersWanted;
        Texture2D[] _stripLift, _stripState;
        ushort[] _scratchLift;
        byte[] _scratchState;
        int[] _mogulRowSum, _mogulRowWeight;
        readonly int[] _placed = new int[SlotsPerFrame];
        int _strip, _perRow, _side, _pad;

        /// <summary>Task 4.08 B2a: SNOW_MOGULS, on while any slot on the GPU holds moguls (plan v10 L4: the terrain's mogul code
        /// is compiled out until there are moguls to draw, so a resort without them draws exactly as before them). Created
        /// lazily, as WeatherView's keywords, never in a static initializer.</summary>
        static class Keywords
        {
            public static readonly UnityEngine.Rendering.GlobalKeyword Moguls = UnityEngine.Rendering.GlobalKeyword.Create("SNOW_MOGULS");
            static Keywords() { }
        }
        bool[] _slotMoguls;
        bool _mogulCode;
        int _mogulSlots;
        /// <summary><c>-mogulcode off|on</c> (dev, the speed measures only): SNOW_MOGULS stays off, or stays on with or without
        /// moguls, so a view's cost without the moguls' code, or with it idle, can be set against the same view. 0 as the snow has it.</summary>
        static readonly int MogulCodeForced = ForcedMogulCode(System.Environment.GetCommandLineArgs());

        static int ForcedMogulCode(string[] args)
        {
            int k = System.Array.IndexOf(args, "-mogulcode");
            return k < 0 || k + 1 >= args.Length ? 0 : args[k + 1] == "on" ? 1 : args[k + 1] == "off" ? -1 : 0;
        }

        /// <summary>Slots on the GPU that hold moguls; the terrain draws them (SNOW_MOGULS) while there is one.</summary>
        public int MogulSlots => _mogulSlots;

        /// <summary>The deepest lift a slot has held (metres): the shell's culling pads take the larger of this and the 8 m one.</summary>
        public float LiftCeiling { get; private set; }
        /// <summary>Moves on whenever a slot goes up.</summary>
        public int Version { get; private set; }
        public int SlotsWaiting => _queue.Count;
        /// <summary>Tiles the textures hold places for (a layout with more makes them again).</summary>
        public int Places => _perRow * _perRow;
        public int TilesTaken { get; private set; }

        public FineSnowAtlas(Rect ring, float[] keep, int gridWidth, int gridHeight)
        {
            _ring = ring; _keep = keep; _gridWidth = gridWidth; _gridHeight = gridHeight;
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
        }

        /// <summary>
        /// Lays the atlas out for <paramref name="layout"/> (the one sent to the worker); a layout on another grid is refused.
        /// The same layout again keeps what is there. Until its tiles come in nothing draws from it, but for the tiles the
        /// layout before it listed too (BB104, <see cref="Carry"/>): those keep drawing what they held.
        /// </summary>
        public bool Bind(TrailSnowLayout layout)
        {
            if (layout == null) { Unbind(); return false; }
            if (layout.Hash() == LayoutHash) return true;
            if (layout.GridWidth != _gridWidth || layout.GridHeight != _gridHeight
                || Mathf.Abs(layout.OriginXMm / 1000f - _ring.xMin) > 0.01f || Mathf.Abs(layout.OriginYMm / 1000f - _ring.yMin) > 0.01f)
            {
                Debug.LogError($"[FineSnowAtlas] the trail snow's grid ({layout.GridWidth}x{layout.GridHeight}) isn't the snow map's ({_gridWidth}x{_gridHeight}): the trails draw the 8 m snow");
                Unbind();
                return false;
            }
            var tiles = new FineTiles(layout);
            int n = tiles.Count;
            int pad = tiles.TileFine + 2 * Gutter;
            // BB104: a layout the textures here still hold (the same fine size and grid, no more tiles than places: a snow
            // gun's apron added a few squares) takes them over, each tile both layouts list in the place it has.
            if (n > 0 && Tiles != null && _lift != null && pad == _pad && n <= _perRow * _perRow && layout.FineMetres == FineMetres
                && tiles.TilesX == Tiles.TilesX && tiles.TilesY == Tiles.TilesY)
            {
                Carry(tiles, layout);
                return true;
            }
            Unbind();
            Tiles = tiles; LayoutHash = layout.Hash(); FineMetres = layout.FineMetres;
            _stateStaged = null;
            _depth = new ushort[n][]; _state = new byte[n][]; _dirty = new bool[n]; _uploaded = new bool[n]; _slotVersion = new int[n];
            _slotMoguls = new bool[n]; _mogulSlots = 0;
            _place = new int[n];
            for (int s = 0; s < n; s++) _place[s] = s;
            SlotsThisFrame = Mathf.Clamp(8192 / (tiles.TileFine * tiles.TileFine), 1, SlotsPerFrame);
            if (n == 0) return true;
            _pad = pad;
            // One row and column to spare, so the tiles a later layout adds find a place without a new texture.
            _perRow = Mathf.CeilToInt(Mathf.Sqrt(n)) + 1;
            _side = _perRow * _pad;
            Debug.Log($"[FineSnowAtlas] the atlas made for {n} tiles ({_perRow * _perRow} places, {_side} x {_side} texels)");
            _lift = new Texture2D(_side, _side, TextureFormat.RG32, false, true)
            {
                name = "Fine snow lift", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
            };
            _stateTex = new Texture2D(_side, _side, TextureFormat.RGBA32, false, true)
            {
                name = "Fine snow state", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            _page = new Texture2D(tiles.TilesX, tiles.TilesY, TextureFormat.RFloat, false, true)
            {
                name = "Fine snow pages", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            };
            ClearTexture(_lift); ClearTexture(_stateTex);
            _page.GetPixelData<float>(0).AsSpan().Clear();
            _page.Apply(false);
            _stripLift = new Texture2D[Strips]; _stripState = new Texture2D[Strips];
            for (int k = 0; k < Strips; k++)
            {
                _stripLift[k] = new Texture2D(_pad, _pad * SlotsPerFrame, TextureFormat.RG32, false, true) { name = "Fine snow lift strip" };
                _stripState[k] = new Texture2D(_pad, _pad * SlotsPerFrame, TextureFormat.RGBA32, false, true) { name = "Fine snow state strip" };
            }
            _scratchLift = new ushort[_pad * _pad * SlotsPerFrame * 2];
            _scratchState = new byte[_pad * _pad * SlotsPerFrame * 4];
            _mogulRowSum = new int[_pad * _pad]; _mogulRowWeight = new int[_pad * _pad];
            Shader.SetGlobalTexture(LiftId, _lift);
            Shader.SetGlobalTexture(StateId, _stateTex);
            Shader.SetGlobalTexture(PageId, _page);
            Shader.SetGlobalVector(GridId, new Vector4(tiles.TilesX, tiles.TilesY, _perRow, 1f / _side));
            Shader.SetGlobalVector(ParamsId, new Vector4(0, FineMetres, tiles.TileFine, _pad));
            RefreshOwners();
            return true;
        }

        static void ClearTexture(Texture2D t)
        {
            t.GetPixelData<byte>(0).AsSpan().Clear();   // BB104: at once (a byte at a time was most of a layout's 22 ms frame)
            t.Apply(false);
        }

        /// <summary>
        /// BB104: a new layout over the textures of the one before. A tile both list keeps its place in the atlas, its copy
        /// and its page, so it draws on without a gap until the worker's tile for the new layout replaces it (every tile is
        /// staged again after a layout); a tile only the old one listed loses its page; a new tile takes a free place and
        /// draws when it comes in. Before, every layout (each snow gun whose snow lands off its trail) made the textures
        /// again and the trails drew the 8 m snow until every tile was back.
        /// </summary>
        void Carry(FineTiles tiles, TrailSnowLayout layout)
        {
            var old = Tiles;
            int n = tiles.Count, places = _perRow * _perRow;
            var depth = new ushort[n][]; var state = new byte[n][]; var uploaded = new bool[n]; var version = new int[n];
            var moguls = new bool[n]; var place = new int[n];
            var taken = new bool[places];
            int mogulSlots = 0, kept = 0;
            bool drawing = false;
            for (int s = 0; s < n; s++)
            {
                int was = old.Slot[tiles.Tiles[s]];
                if (was < 0) { place[s] = -1; continue; }
                place[s] = _place[was]; taken[place[s]] = true;
                depth[s] = _depth[was]; state[s] = _state[was]; uploaded[s] = _uploaded[was]; version[s] = _slotVersion[was];
                moguls[s] = _slotMoguls[was];
                if (moguls[s]) mogulSlots++;
                drawing |= uploaded[s];
                kept++;
            }
            for (int s = 0, next = 0; s < n; s++)
            {
                if (place[s] >= 0) continue;
                while (taken[next]) next++;
                place[s] = next; taken[next] = true;
            }
            var pages = _page.GetPixelData<float>(0);
            bool pagesChanged = false;
            for (int s = 0; s < old.Count; s++)
            {
                int t = old.Tiles[s];
                if (tiles.Slot[t] < 0 && pages[t] != 0) { pages[t] = 0; pagesChanged = true; }
            }
            if (pagesChanged) _page.Apply(false);
            Tiles = tiles; LayoutHash = layout.Hash();
            _depth = depth; _state = state; _uploaded = uploaded; _slotVersion = version; _slotMoguls = moguls; _place = place;
            _dirty = new bool[n]; _queue.Clear(); _stateStaged = null;
            _mogulSlots = mogulSlots;
            _drawing = drawing;
            Shader.SetGlobalVector(ParamsId, new Vector4(drawing ? 1 : 0, FineMetres, tiles.TileFine, _pad));
            Debug.Log($"[FineSnowAtlas] a new layout took the atlas over: {kept} tiles kept their places, {n - kept} new, {old.Count - kept} gone ({places} places)");
            RefreshOwners();
        }

        void Unbind()
        {
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
            Destroy(_lift); Destroy(_stateTex); Destroy(_page); Destroy(_owner); _owner = null; _ownerHash = 0;
            if (_stripLift != null) for (int k = 0; k < Strips; k++) { Destroy(_stripLift[k]); Destroy(_stripState[k]); }
            _lift = _stateTex = _page = null; _stripLift = _stripState = null;
            _pad = _perRow = _side = 0;
            Tiles = null; LayoutHash = 0; _queue.Clear(); _drawing = false; _stateStaged = null;
            _slotMoguls = null; _mogulSlots = 0; _mogulCode = false;
            Shader.SetKeyword(Keywords.Moguls, false);
        }

        bool _drawing;

        /// <summary>A tile the worker staged: into the CPU copy now, onto the GPU by <see cref="Upload"/> (with its neighbours'
        /// gutters). A tile staged for another layout is dropped.</summary>
        public void Take(int listed, int size, ulong layout, ushort[] depth, byte[] state, int offset)
        {
            if (Tiles == null || layout != LayoutHash || size != Tiles.TileFine || listed < 0 || listed >= Tiles.Count) return;
            int cells = size * size;
            _depth[listed] ??= new ushort[cells];
            _state[listed] ??= new byte[cells * 4];
            System.Array.Copy(depth, offset, _depth[listed], 0, cells);
            System.Buffer.BlockCopy(state, offset * 4, _state[listed], 0, cells * 4);
            if (_stateStaged != null && listed < _stateStaged.Length)
            {
                _stateStaged[listed] ??= new byte[cells * 4];
                System.Buffer.BlockCopy(state, offset * 4, _stateStaged[listed], 0, cells * 4);
                _galleryWrote[listed] = _gallery.width > 0 && GallerySlot(listed);
            }
            TilesTaken++;
            int t = Tiles.Tiles[listed], tx = t % Tiles.TilesX, ty = t / Tiles.TilesX;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = tx + dx, y = ty + dy;
                    if (x < 0 || y < 0 || x >= Tiles.TilesX || y >= Tiles.TilesY) continue;
                    int s = Tiles.Slot[y * Tiles.TilesX + x];
                    if (s >= 0 && _depth[s] != null) Queue(s);
                }
        }

        Rect _gallery;
        int _galleryPasses, _galleryMoguls;
        // The gallery only (never in play): each slot's state as the worker staged it, and which slots the gallery wrote on, so
        // a new window, or none, puts back what the last one overwrote (p4-08-findings R21).
        byte[][] _stateStaged;
        bool[] _galleryWrote;

        /// <summary>Task 4.08 PR B, <c>-snowtypes</c> (SurfaceStates.ShowTypeGallery): the fine cells with a block inside the
        /// window take the gallery's type, ungroomed, <paramref name="moguls"/>, <paramref name="passes"/> since the last grooming. A window before it is put back
        /// as the worker staged it; an empty window clears the gallery.</summary>
        public void ShowTypeGallery(Rect window, int passes, int moguls = 0)
        {
            _gallery = window;
            _galleryPasses = Mathf.Clamp(passes / 4, 0, 255);
            _galleryMoguls = Mathf.Clamp(moguls, 0, 255);
            if (Tiles == null) return;
            if (_stateStaged == null || _stateStaged.Length != Tiles.Count)
            {
                _stateStaged = new byte[Tiles.Count][];
                _galleryWrote = new bool[Tiles.Count];
                for (int s = 0; s < Tiles.Count; s++)
                    if (_state[s] != null) _stateStaged[s] = (byte[])_state[s].Clone();
            }
            for (int s = 0; s < Tiles.Count; s++)
            {
                if (_state[s] == null) continue;
                bool was = _galleryWrote[s];
                if (was && _stateStaged[s] != null) System.Buffer.BlockCopy(_stateStaged[s], 0, _state[s], 0, _state[s].Length);
                _galleryWrote[s] = window.width > 0 && GallerySlot(s);
                if (was || _galleryWrote[s]) Queue(s);
            }
        }

        bool GallerySlot(int s)
        {
            int T = Tiles.TileFine, t = Tiles.Tiles[s];
            int gx0 = t % Tiles.TilesX * T, gy0 = t / Tiles.TilesX * T;
            byte[] st = _state[s];
            bool any = false;
            for (int j = 0; j < T; j++)
                for (int i = 0; i < T; i++)
                {
                    int k = (j * T + i) * 4;
                    if ((st[k] & Simulation.FineStagingRing.Owned) == 0) continue;
                    int type = SurfaceStates.GalleryType(_gallery, _ring.xMin + (gx0 + i + 0.5f) * FineMetres, _ring.yMin + (gy0 + j + 0.5f) * FineMetres);
                    if (type == 0) continue;
                    st[k] = (byte)(Simulation.FineStagingRing.Owned | type);
                    st[k + 1] = (byte)_galleryMoguls;
                    st[k + 2] = (byte)_galleryPasses;
                    st[k + 3] = 0;
                    any = true;
                }
            return any;
        }

        void Queue(int s)
        {
            if (_dirty[s]) return;
            _dirty[s] = true;
            _queue.Enqueue(s);
        }

        /// <summary>The 8 m keep changed (a lake, a station): every slot that has come in goes up again.</summary>
        public void KeepChanged()
        {
            if (Tiles == null) return;
            for (int s = 0; s < Tiles.Count; s++) if (_depth[s] != null) Queue(s);
        }

        static bool CanCopy => (SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic) != 0;

        /// <summary>Up to <see cref="SlotsPerFrame"/> slots onto the GPU; their page entries switch on with them.</summary>
        public void Upload()
        {
            if (Tiles == null || _queue.Count == 0) return;
            bool copy = CanCopy;
            int staged = 0, texels = _pad * _pad;
            bool pagesChanged = false;
            var pages = _page.GetPixelData<float>(0);
            while (staged < SlotsThisFrame && _queue.Count > 0)
            {
                int s = _queue.Dequeue();
                _dirty[s] = false;
                Pad(s, staged * texels);
                _placed[staged++] = s;
                int t = Tiles.Tiles[s];
                if (pages[t] != _place[s] + 1) { pages[t] = _place[s] + 1; pagesChanged = true; }
            }
            if (copy)
            {
                var sl = _stripLift[_strip]; var ss = _stripState[_strip];
                _strip = (_strip + 1) % Strips;
                NativeArray<ushort>.Copy(_scratchLift, sl.GetPixelData<ushort>(0), staged * texels * 2);
                NativeArray<byte>.Copy(_scratchState, ss.GetPixelData<byte>(0), staged * texels * 4);
                sl.Apply(false); ss.Apply(false);
                for (int k = 0; k < staged; k++)
                {
                    int at = _place[_placed[k]], ox = at % _perRow * _pad, oy = at / _perRow * _pad;
                    Graphics.CopyTexture(sl, 0, 0, 0, k * _pad, _pad, _pad, _lift, 0, 0, ox, oy);
                    Graphics.CopyTexture(ss, 0, 0, 0, k * _pad, _pad, _pad, _stateTex, 0, 0, ox, oy);
                }
            }
            else
            {
                var lift = _lift.GetPixelData<ushort>(0);
                var state = _stateTex.GetPixelData<byte>(0);
                for (int k = 0; k < staged; k++)
                {
                    int at = _place[_placed[k]], ox = at % _perRow * _pad, oy = at / _perRow * _pad;
                    for (int j = 0; j < _pad; j++)
                    {
                        NativeArray<ushort>.Copy(_scratchLift, (k * texels + j * _pad) * 2, lift, ((oy + j) * _side + ox) * 2, _pad * 2);
                        NativeArray<byte>.Copy(_scratchState, (k * texels + j * _pad) * 4, state, ((oy + j) * _side + ox) * 4, _pad * 4);
                    }
                }
                _lift.Apply(false); _stateTex.Apply(false);
            }
            for (int k = 0; k < staged; k++)
            {
                int s = _placed[k];
                _uploaded[s] = true; _slotVersion[s]++;
                bool moguls = HoldsMoguls(_state[s]);
                if (moguls != _slotMoguls[s]) { _slotMoguls[s] = moguls; _mogulSlots += moguls ? 1 : -1; }
            }
            bool mogulCode = MogulCodeForced != 0 ? MogulCodeForced > 0 : _mogulSlots > 0;
            if (mogulCode != _mogulCode)
            {
                _mogulCode = mogulCode;
                Debug.Log($"[Moguls] terrain code {(mogulCode ? "on" : "off")} at {Time.realtimeSinceStartup:F1} s ({_mogulSlots} of {Tiles.Count} slots hold moguls)");
            }
            Shader.SetKeyword(Keywords.Moguls, mogulCode);
            if (pagesChanged) _page.Apply(false);
            if (!_drawing) { _drawing = true; Shader.SetGlobalVector(ParamsId, new Vector4(1, FineMetres, Tiles.TileFine, _pad)); }
            Version++;
        }

        /// <summary>Any owned cell with moguls (state byte 1) in a tile's states.</summary>
        static bool HoldsMoguls(byte[] st)
        {
            for (int k = 0; k < st.Length; k += 4)
                if (st[k + 1] != 0 && (st[k] & Simulation.FineStagingRing.Owned) != 0) return true;
            return false;
        }

        /// <summary>Slot <paramref name="s"/> with its gutters into the scratch from texel <paramref name="at"/>: the tile's own
        /// cells straight from its copy, the gutter ring from the neighbours'.</summary>
        void Pad(int s, int at)
        {
            int T = Tiles.TileFine, t = Tiles.Tiles[s], per = Tiles.Layout.PerSide;
            int gx0 = t % Tiles.TilesX * T, gy0 = t / Tiles.TilesX * T;
            ushort[] depth = _depth[s];
            byte[] state = _state[s];
            for (int j = 0; j < T; j++)
            {
                int cj = (gy0 + j) / per, row = at + (j + Gutter) * _pad + Gutter;
                System.Buffer.BlockCopy(state, j * T * 4, _scratchState, row * 4, T * 4);
                for (int i = 0; i < T; i++)
                {
                    int k = j * T + i, o = row + i;
                    if ((state[k * 4] & Simulation.FineStagingRing.Owned) == 0) { _scratchLift[o * 2] = 0; _scratchLift[o * 2 + 1] = 0; continue; }
                    int ci = (gx0 + i) / per;
                    float keep = ci < _gridWidth && cj < _gridHeight ? _keep[cj * _gridWidth + ci] : 0;
                    float lift = depth[k] / 1000f * keep;
                    _scratchLift[o * 2] = (ushort)Mathf.Clamp(Mathf.RoundToInt(lift * 1000f), 0, 65535);
                    _scratchLift[o * 2 + 1] = 65535;
                    if (lift > LiftCeiling) LiftCeiling = lift;
                }
            }
            for (int j = 0; j < _pad; j++)
            {
                bool edgeRow = j < Gutter || j >= T + Gutter;
                for (int i = 0; i < _pad; i++)
                {
                    if (!edgeRow && i == Gutter) i = T + Gutter;   // the tile's own cells are done
                    int o = at + j * _pad + i;
                    Cell(gx0 - Gutter + i, gy0 - Gutter + j, out float lift, out bool owned, out int stateAt, out byte[] st, uploadedOnly: false);
                    _scratchLift[o * 2] = owned ? (ushort)Mathf.Clamp(Mathf.RoundToInt(lift * 1000f), 0, 65535) : (ushort)0;
                    _scratchLift[o * 2 + 1] = owned ? (ushort)65535 : (ushort)0;
                    if (st != null) System.Buffer.BlockCopy(st, stateAt, _scratchState, o * 4, 4);
                    else { _scratchState[o * 4] = 0; _scratchState[o * 4 + 1] = 0; _scratchState[o * 4 + 2] = 0; _scratchState[o * 4 + 3] = 0; }
                }
            }
            SmoothMoguls(at);
        }

        static readonly int[] MogulTent = { 1, 2, 3, 2, 1 };

        /// <summary>Task 4.08 plan v11 M2 (review R1, the owner's "rectangular artifacting"): the moguls' amount the GPU draws,
        /// a 5 × 5 tent over the slot's owned cells (their own amounts only, so a field's edge isn't darkened), so the 8 wear
        /// lanes, the trail's segments and part-groomed cells blend over about two moguls instead of stepping cell by cell. The
        /// look only: the simulation's own amounts (<see cref="_state"/>, saves, the golden values) are untouched.</summary>
        void SmoothMoguls(int at)
        {
            int n = _pad, owned = Simulation.FineStagingRing.Owned;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int sum = 0, weight = 0;
                    for (int d = -2; d <= 2; d++)
                    {
                        int x = i + d;
                        if (x < 0 || x >= n) continue;
                        int o = (at + j * n + x) * 4;
                        if ((_scratchState[o] & owned) == 0) continue;
                        sum += MogulTent[d + 2] * _scratchState[o + 1];
                        weight += MogulTent[d + 2];
                    }
                    _mogulRowSum[j * n + i] = sum;
                    _mogulRowWeight[j * n + i] = weight;
                }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int o = (at + j * n + i) * 4;
                    if ((_scratchState[o] & owned) == 0) continue;
                    int sum = 0, weight = 0;
                    for (int d = -2; d <= 2; d++)
                    {
                        int y = j + d;
                        if (y < 0 || y >= n) continue;
                        sum += MogulTent[d + 2] * _mogulRowSum[y * n + i];
                        weight += MogulTent[d + 2] * _mogulRowWeight[y * n + i];
                    }
                    if (weight > 0) _scratchState[o + 1] = (byte)((sum + weight / 2) / weight);
                }
        }

        /// <summary>A fine cell of the whole grid (x, y in fine cells from the grid's south-west corner): its lift (metres, depth
        /// × the 8 m keep) and whether a block holds it, with its state bytes; with <paramref name="uploadedOnly"/> only from
        /// slots the GPU has (the CPU twin's view).</summary>
        void Cell(int x, int y, out float lift, out bool owned, out int stateAt, out byte[] state, bool uploadedOnly = true)
        {
            lift = 0; owned = false; stateAt = 0; state = null;
            int T = Tiles.TileFine;
            if (x < 0 || y < 0) return;
            int tx = x / T, ty = y / T;
            if (tx >= Tiles.TilesX || ty >= Tiles.TilesY) return;
            int s = Tiles.Slot[ty * Tiles.TilesX + tx];
            if (s < 0 || _depth[s] == null || (uploadedOnly && !_uploaded[s])) return;
            int k = (y - ty * T) * T + (x - tx * T);
            byte b0 = _state[s][k * 4];
            if ((b0 & Simulation.FineStagingRing.Owned) == 0) return;
            owned = true;
            state = _state[s]; stateAt = k * 4;
            int per = Tiles.Layout.PerSide, ci = x / per, cj = y / per;
            float keep = ci < _gridWidth && cj < _gridHeight ? _keep[cj * _gridWidth + ci] : 0;
            lift = _depth[s][k] / 1000f * keep;
        }

        /// <summary>
        /// The CPU twin of Snow.hlsl's lift at local x, z given the 8 m curve's <paramref name="lift8"/> there: the same
        /// B-spline over the fine cells' lift and presence, as far as the slots have gone up (the queue's tiles count, a frame
        /// early at most).
        /// </summary>
        public float LiftAt(float x, float z, float lift8, float scale) => LiftAt(x, z, lift8, scale, out _);

        /// <summary>The same, with how far the fine trail snow holds the point (the curve's G, 0-1; task 4.08 PR C-a).</summary>
        public float LiftAt(float x, float z, float lift8, float scale, out float trail)
        {
            trail = 0;
            if (!_drawing || Tiles == null) return lift8;
            float s = (x - _ring.xMin) / FineMetres - 0.5f, t = (z - _ring.yMin) / FineMetres - 0.5f;
            int i = Mathf.FloorToInt(s), j = Mathf.FloorToInt(t);
            Weights(s - i, out float a0, out float a1, out float a2, out float a3);
            Weights(t - j, out float b0, out float b1, out float b2, out float b3);
            float r = 0, g = 0;
            for (int y = 0; y < 4; y++)
            {
                float by = y == 0 ? b0 : y == 1 ? b1 : y == 2 ? b2 : b3;
                for (int xx = 0; xx < 4; xx++)
                {
                    float ax = xx == 0 ? a0 : xx == 1 ? a1 : xx == 2 ? a2 : a3;
                    Cell(i - 1 + xx, j - 1 + y, out float lift, out bool owned, out _, out _);
                    if (!owned) continue;
                    float w = ax * by;
                    r += w * Mathf.Round(Mathf.Min(lift * 1000f, 65535f)) / 1000f;
                    g += w;
                }
            }
            trail = Mathf.Clamp01(g);
            return Mathf.Max(0, lift8 * (1 - trail) + r * scale);
        }

        static void Weights(float f, out float w0, out float w1, out float w2, out float w3)
        {
            float f2 = f * f, f3 = f2 * f;
            w0 = (1 - 3 * f + 3 * f2 - f3) / 6;
            w1 = (4 - 6 * f2 + 3 * f3) / 6;
            w2 = (1 + 3 * f + 3 * f2 - 3 * f3) / 6;
            w3 = f3 / 6;
        }

        /// <summary>The benchmark's <c>-fineab</c>: the shader draws the fine snow (true, once its first slots are up) or the 8 m
        /// snow alone (false). The CPU twin is unchanged; for the GPU's A/B only.</summary>
        public void SetDrawn(bool on)
        {
            if (Tiles == null) return;
            Shader.SetGlobalVector(ParamsId, new Vector4(on && _drawing ? 1 : 0, FineMetres, Tiles.TileFine, _pad));
        }

        /// <summary>Moves on each time slot <paramref name="s"/> goes up (a copy elsewhere follows it, the skiers').</summary>
        public int SlotVersion(int s) => _slotVersion[s];

        /// <summary>Slot <paramref name="s"/>'s own cells' lift (metres, depth × keep; −1 where no block holds the cell) into
        /// <paramref name="into"/> from <paramref name="at"/>, rows of <see cref="FineTiles.TileFine"/>.</summary>
        public void CopySlotLift(int s, NativeArray<float> into, int at)
        {
            int T = Tiles.TileFine, t = Tiles.Tiles[s], per = Tiles.Layout.PerSide;
            int gx0 = t % Tiles.TilesX * T, gy0 = t / Tiles.TilesX * T;
            ushort[] depth = _depth[s];
            byte[] state = _state[s];
            for (int j = 0; j < T; j++)
            {
                int cj = (gy0 + j) / per;
                for (int i = 0; i < T; i++)
                {
                    int k = j * T + i;
                    if (depth == null || (state[k * 4] & Simulation.FineStagingRing.Owned) == 0) { into[at + k] = -1; continue; }
                    int ci = (gx0 + i) / per;
                    float keep = ci < _gridWidth && cj < _gridHeight ? _keep[cj * _gridWidth + ci] : 0;
                    into[at + k] = depth[k] / 1000f * keep;
                }
            }
        }

        /// <summary>The fine cell's state under local x, z (type, moguls, passes ÷ 4, age; type −1 where no block holds it).</summary>
        public (int Type, int Moguls, int Passes, int Age, bool Groomed) StateAt(float x, float z)
        {
            if (Tiles == null) return (-1, 0, 0, 0, false);
            int i = Mathf.FloorToInt((x - _ring.xMin) / FineMetres), j = Mathf.FloorToInt((z - _ring.yMin) / FineMetres);
            Cell(i, j, out _, out bool owned, out int at, out byte[] st);
            if (!owned) return (-1, 0, 0, 0, false);
            return (st[at] & Simulation.FineStagingRing.TypeMask, st[at + 1], st[at + 2] * 4, st[at + 3], (st[at] & Simulation.FineStagingRing.Groomed) != 0);
        }

        /// <summary>
        /// Task 4.38 (BB134): while true, <c>_FineOwnerAtlas</c> holds each fine cell's layout trail + 1 (0 where no trail owns
        /// it) in the same places as the lift and state, gutters included, so Snow.hlsl's GroomAreaTint finds a cell's trail
        /// with the slot lookup the snow already does. Filled from the bound layout (it changes only when the trails do); a
        /// slot draws once its page is on, as the snow's does. False drops the texture.
        /// </summary>
        public bool OwnersWanted
        {
            get => _ownersWanted;
            set
            {
                if (_ownersWanted == value) return;
                _ownersWanted = value;
                if (value) RefreshOwners();
                else { Destroy(_owner); _owner = null; _ownerHash = 0; Shader.SetGlobalTexture(OwnerId, null); }
            }
        }

        /// <summary>Whether the owner texture holds the bound layout (tests).</summary>
        public bool OwnersReady => _owner != null && _ownerHash == LayoutHash && LayoutHash != 0;

        void RefreshOwners()
        {
            if (!_ownersWanted || Tiles == null || Tiles.Count == 0 || _side <= 0) return;
            if (_owner != null && _ownerHash == LayoutHash && _owner.width == _side) return;
            if (_owner == null || _owner.width != _side)
            {
                Destroy(_owner);
                _owner = new Texture2D(_side, _side, TextureFormat.R16, false, true)
                {
                    name = "Fine snow owners", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                };
            }
            var px = _owner.GetPixelData<ushort>(0);
            px.AsSpan().Clear();
            var layout = Tiles.Layout;
            int T = Tiles.TileFine, per = layout.PerSide, bc = per * per;
            short[] owner = layout.Owner;
            for (int s = 0; s < Tiles.Count; s++)
            {
                int t = Tiles.Tiles[s], at = _place[s], ox = at % _perRow * _pad, oy = at / _perRow * _pad;
                int gx0 = t % Tiles.TilesX * T - Gutter, gy0 = t / Tiles.TilesX * T - Gutter;
                for (int j = 0; j < _pad; j++)
                {
                    int y = gy0 + j;
                    if (y < 0) continue;
                    int cj = y / per, fj = y - cj * per;
                    if (cj >= layout.GridHeight) break;
                    int lastCell = -1, block = -1, row = (oy + j) * _side + ox;
                    for (int i = 0; i < _pad; i++)
                    {
                        int x = gx0 + i;
                        if (x < 0) continue;
                        int ci = x / per;
                        if (ci >= layout.GridWidth) break;
                        int cell = cj * layout.GridWidth + ci;
                        if (cell != lastCell) { lastCell = cell; block = layout.BlockOf(cell); }
                        if (block < 0) continue;
                        int o = owner[block * bc + fj * per + (x - ci * per)];
                        if (o >= 0) px[row + i] = (ushort)(o + 1);
                    }
                }
            }
            _owner.Apply(false);
            _ownerHash = LayoutHash;
            Shader.SetGlobalTexture(OwnerId, _owner);
        }

        /// <summary>The owner texture's value at a fine cell of the whole grid (layout trail + 1, 0 none), as the GPU has it;
        /// −1 where the cell's tile has no place or the texture isn't made (tests).</summary>
        public int OwnerTexelAt(int x, int y)
        {
            if (!OwnersReady || x < 0 || y < 0) return -1;
            int T = Tiles.TileFine, tx = x / T, ty = y / T;
            if (tx >= Tiles.TilesX || ty >= Tiles.TilesY) return -1;
            int s = Tiles.Slot[ty * Tiles.TilesX + tx];
            if (s < 0) return -1;
            int at = _place[s], ox = at % _perRow * _pad + Gutter, oy = at / _perRow * _pad + Gutter;
            return _owner.GetPixelData<ushort>(0)[(oy + y - ty * T) * _side + ox + x - tx * T];
        }

        static void Destroy(Texture2D t)
        {
            if (t == null) return;
            if (Application.isPlaying) Object.Destroy(t);
            else Object.DestroyImmediate(t);
        }

        public void Dispose()
        {
            Unbind();
            Shader.SetGlobalTexture(LiftId, null);
            Shader.SetGlobalTexture(StateId, null);
            Shader.SetGlobalTexture(PageId, null);
            Shader.SetGlobalTexture(OwnerId, null);
        }
    }
}
