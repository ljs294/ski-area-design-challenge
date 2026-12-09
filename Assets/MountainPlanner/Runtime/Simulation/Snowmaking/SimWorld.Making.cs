using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// Task 4.16 (SG-05 v2, WS-05, SM-06): the guns make snow. One rule, worked once a face hour on the cold hour solve (the
    /// state's own, never the screen's):
    /// - **Drawn.** Each running gun's step draws gpm × the face hour's water seconds ÷ 60 (<see cref="GunYield"/>), taken
    ///   from the sources feeding its network by their intakes' share (<see cref="DrawWater"/>); a source at its floor gives
    ///   less and every gun on it takes its share of what came. Above <see cref="Pacing.GunWindLimitMph"/> a gun stops.
    /// - **Landed.** Drawn × (1 − the model's loss); a gun forced on while too warm lands nothing (SM-02). Whole mL, each gun
    ///   carrying its fraction, so no water is made or lost in rounding.
    /// - **Where and when.** The hour's landed water waits for the hour's snow to land (BG-02 v4's landing tick, so a save
    ///   or a skip lands it the same), then <see cref="GunStencil"/> spreads it on 1 m cells downwind: trail cells take it as
    ///   machine made snow at <see cref="Pacing.GunSnowDensityKg"/> up to <see cref="Pacing.WhaleMaxMm"/> (as a paint does),
    ///   other cells into the 8 m natural field. Water past the map or over a whale's cap is ledgered, not lost.
    /// - **Balance (SM-06):** drawn = landed into snow + lost (drift, warm) + spilled + off the map + still waiting, to the
    ///   mL, every hour (<see cref="GunLedger"/>).
    /// Nothing here runs, hashes or saves until a network has guns, so a resort without them is byte for byte as before.
    /// </summary>
    public sealed partial class SimWorld
    {
        /// <summary>The guns' water, mL, since the season began (SM-06).</summary>
        public struct GunLedger
        {
            public long Drawn, Lost, Landed, Spilled, OffMap, Waiting;
            /// <summary>Zero when every mL drawn is accounted for.</summary>
            public long Balance => Drawn - Lost - Landed - Spilled - OffMap - Waiting;

            internal void AddTo(ref StateHasher h) { h.Add(Drawn); h.Add(Lost); h.Add(Landed); h.Add(Spilled); h.Add(OffMap); h.Add(Waiting); }
            internal void Write(SidecarWriter o) { o.I64(Drawn); o.I64(Lost); o.I64(Landed); o.I64(Spilled); o.I64(OffMap); o.I64(Waiting); }
            internal static GunLedger Read(SidecarReader r) => new GunLedger
                { Drawn = r.I64(), Lost = r.I64(), Landed = r.I64(), Spilled = r.I64(), OffMap = r.I64(), Waiting = r.I64() };
        }

        // Per gun, by id (ascending, like the graph's guns): the live figures, the hour's landed water waiting to land, and
        // the fraction of a mL each carries.
        ulong[] _gunIds = Array.Empty<ulong>();
        long[] _gunSeasonMl = Array.Empty<long>(), _gunTonightMl = Array.Empty<long>(), _gunDrawnMgal = Array.Empty<long>();
        long[] _gunPendingMl = Array.Empty<long>(), _gunRemE9 = Array.Empty<long>();
        int[] _gunRunHours = Array.Empty<int>();
        byte[] _gunStep = Array.Empty<byte>(), _gunWhy = Array.Empty<byte>();
        /// <summary>The hour's wind the waiting water lands in (mph; where it blows to, centidegrees) and whether any waits.</summary>
        int _gunWindMph, _gunWindTo;
        bool _gunPending;
        int _gunSeason;
        GunLedger _gunLedger;
        SimGunFigures _gunFigures;

        // Pooled: the stencils by key, and the hour's adds per fine cell and per 8 m cell.
        readonly Dictionary<long, GunStencil> _stencils = new Dictionary<long, GunStencil>();
        long[] _fineAdd = Array.Empty<long>(), _cellAdd = Array.Empty<long>();
        readonly List<int> _fineTouched = new List<int>(), _cellTouched = new List<int>();

        /// <summary>
        /// BG-04's bench only (GunBenchTests): called at the seams of the guns' hour so a test can time its parts. 10 to 13:
        /// <see cref="MakeSnow"/> (start, before and after the draw, end); 0 to 8: <see cref="LandGunSnow"/> (start, stencils laid,
        /// fine cells' density, fine slump, 8 m cells' density, 8 m slump, bounds, refresh, fine due). Null in the game: no
        /// state, nothing hashed or saved.
        /// </summary>
        internal Action<int> GunBenchMark;
        /// <summary>The fine and 8 m cells the last landing's stencils touched (the bench's count).</summary>
        internal int GunLandFineCells => _fineTouched.Count;
        internal int GunLandCells => _cellTouched.Count;
        long[] _gunWant = Array.Empty<long>();

        /// <summary>The guns' water ledger (SM-06; tests, the dashboard).</summary>
        public GunLedger GunWater => _gunLedger;
        /// <summary>The guns' live figures as of the last face hour, or null without guns.</summary>
        public SimGunFigures GunFigures => _gunFigures;

        /// <summary>Why a gun made no snow this hour (beside its solve state).</summary>
        public enum GunWhy : byte { None = 0, Wind = 1, NoSource = 2 }

        /// <summary>Keeps the per-gun arrays lined up with the graph's guns by id (a new network keeps each gun's figures).</summary>
        void AlignGuns(HydraulicGraph g)
        {
            int n = g.Guns.Length;
            bool same = n == _gunIds.Length;
            for (int i = 0; same && i < n; i++) same = g.Guns[i].Id.Value == _gunIds[i];
            if (same) return;
            var ids = new ulong[n];
            var season = new long[n]; var tonight = new long[n]; var drawn = new long[n]; var pending = new long[n]; var rem = new long[n];
            var hours = new int[n]; var step = new byte[n]; var why = new byte[n]; var auto = new byte[n];
            for (int i = 0; i < n; i++)
            {
                ids[i] = g.Guns[i].Id.Value;
                int was = Array.BinarySearch(_gunIds, ids[i]);
                if (was < 0) continue;
                season[i] = _gunSeasonMl[was]; tonight[i] = _gunTonightMl[was]; drawn[i] = _gunDrawnMgal[was];
                pending[i] = _gunPendingMl[was]; rem[i] = _gunRemE9[was]; hours[i] = _gunRunHours[was];
                if (was < _gunAuto.Length) auto[i] = _gunAuto[was];
                _gunPendingMl[was] = 0;
            }
            // A removed gun's waiting water still lands where it was: here it is ledgered as spilled instead (the gun is gone).
            foreach (long left in _gunPendingMl) if (left > 0) { _gunLedger.Waiting -= left; _gunLedger.Spilled += left; }
            _gunIds = ids; _gunSeasonMl = season; _gunTonightMl = tonight; _gunDrawnMgal = drawn; _gunPendingMl = pending;
            _gunRemE9 = rem; _gunRunHours = hours; _gunStep = step; _gunWhy = why; _gunAuto = auto; _gunAutoWhy = new byte[n];
            if (_gunWant.Length < n) _gunWant = new long[n];
        }

        /// <summary>
        /// The hour's guns, after the state's solve (<see cref="HourStepSnowmaking"/>): draws each running gun's water and
        /// keeps its landed share to land with the hour's snow.
        /// </summary>
        void MakeSnow()
        {
            var g = _snowNet.Graph;
            if (g.Guns.Length == 0 && _gunIds.Length == 0) return;
            GunBenchMark?.Invoke(10);
            AlignGuns(g);
            var sol = _snowSolve;
            var s = sol.Solver;
            int seconds = WaterSeconds;
            long hour = FaceMs / HourMs;
            if (hour % 24 == 12) Array.Clear(_gunTonightMl, 0, _gunTonightMl.Length);   // "tonight" runs from noon
            if (_gunSeason != SeasonNumber) { _gunSeason = SeasonNumber; Array.Clear(_gunSeasonMl, 0, _gunSeasonMl.Length); Array.Clear(_gunDrawnMgal, 0, _gunDrawnMgal.Length); Array.Clear(_gunRunHours, 0, _gunRunHours.Length); }
            int windMph = 0, windTo = 0;
            if (_weather != null && _wxHourSet) { windMph = _wxHour.Wind / 10; windTo = ((_wxHour.Direction + 180) % 360) * 100; }

            // Each gun's ask for the hour; then each network component's guns from its sources.
            Array.Clear(_gunStep, 0, _gunStep.Length);
            Array.Clear(_gunWhy, 0, _gunWhy.Length);
            bool any = false;
            for (int i = 0; i < g.Guns.Length; i++)
            {
                _gunWant[i] = 0;
                var st = sol.GunStates[i];
                if (st != GunState.Running && st != GunState.RunningWarm) continue;
                if (windMph > Pacing.GunWindLimitMph) { _gunWhy[i] = (byte)GunWhy.Wind; continue; }
                _gunWant[i] = GunYield.DrawnMilliGallons(sol.GunStages[i].WaterGpm, seconds);
                _gunStep[i] = (byte)sol.GunStages[i].Number;
                any |= _gunWant[i] > 0;
            }
            GunBenchMark?.Invoke(11);
            if (any) DrawForGuns(g, s);
            GunBenchMark?.Invoke(12);
            bool pending = false;
            for (int i = 0; i < g.Guns.Length; i++)
            {
                long got = _gunWant[i];
                if (got <= 0) continue;
                var spec = GunCatalog.Spec(g.Guns[i].Model);
                bool warm = sol.GunStates[i] == GunState.RunningWarm;
                long landedMgal = warm ? 0 : GunYield.LandedMilliGallons(spec, got);
                long r = _gunRemE9[i];
                long drawnMl = GunYield.Millilitres(got, ref r);   // the drawn water, as mL, with the gun's fraction
                _gunRemE9[i] = r;
                long landedMl = got == 0 ? 0 : drawnMl * landedMgal / got;
                _gunLedger.Drawn += drawnMl;
                _gunLedger.Lost += drawnMl - landedMl;
                _gunLedger.Waiting += landedMl;
                _gunPendingMl[i] += landedMl;
                _gunDrawnMgal[i] += got;
                _gunRunHours[i]++;
                pending |= _gunPendingMl[i] > 0;
            }
            if (pending) { _gunPending = true; _gunWindMph = windMph; _gunWindTo = windTo; }
            PublishGunFigures(g, sol, seconds);
            GunBenchMark?.Invoke(13);
        }

        /// <summary>
        /// WS-05: each component's guns' water from the sources feeding it, by their intakes' share; what a source can't give
        /// comes off its guns in proportion. Overwrites <see cref="_gunWant"/> with what each gun got (thousandths of a gallon).
        /// </summary>
        void DrawForGuns(HydraulicGraph g, HydraulicSolver s)
        {
            int components = g.ComponentHasWater.Length;
            for (int c = 0; c < components; c++)
            {
                long want = 0;
                for (int i = 0; i < g.Guns.Length; i++) if (_gunWant[i] > 0 && g.GunNode[i] >= 0 && g.Component[g.GunNode[i]] == c) want += _gunWant[i];
                if (want <= 0) continue;
                double feed = 0;
                int last = -1;
                for (int j = 0; j < g.LinkCount; j++) if (IsFeed(g, s, j, c)) { feed += Math.Round(s.Q[j], 1); last = j; }
                long got = 0;
                if (feed > 0)
                {
                    long left = want;
                    for (int j = 0; j < g.LinkCount && left > 0; j++)
                    {
                        if (!IsFeed(g, s, j, c)) continue;
                        long share = j == last ? left : (long)Math.Floor(want * Math.Round(s.Q[j], 1) / feed);
                        left -= share;
                        int from = _sources != null ? _sources.IndexOf(g.Source[g.A[j]]) : -1;
                        // A source the area's table doesn't have (a test's bare lake) isn't metered: its water comes whole.
                        got += from < 0 ? share : DrawMilli(from, share);
                    }
                }
                if (got >= want) continue;
                // Short: every gun of the component takes its share of what came (floors, the remainder to the last).
                long given = 0;
                int lastGun = -1;
                for (int i = 0; i < g.Guns.Length; i++)
                {
                    if (_gunWant[i] <= 0 || g.GunNode[i] < 0 || g.Component[g.GunNode[i]] != c) continue;
                    long part = got * _gunWant[i] / want;
                    if (part <= 0) _gunWhy[i] = (byte)GunWhy.NoSource;
                    _gunWant[i] = part;
                    given += part;
                    lastGun = i;
                }
                if (lastGun >= 0) _gunWant[lastGun] += got - given;
            }
        }

        /// <summary><see cref="DrawWater"/> to the thousandth of a gallon (a gun's hour isn't whole gallons): ledgered as the draw.</summary>
        long DrawMilli(int source, long milliGallons)
        {
            if (source < 0 || source >= _srcCount || milliGallons <= 0) return 0;
            short faceDay = (short)(FaceMs / DayMs % Calendar.YearFaceDays);
            long got = Take(source, milliGallons, faceDay);
            _srcLedger[source].Draw += got; _waterLedger.Draw += got; _srcHourOut[source] += got;
            return got;
        }

        /// <summary>
        /// The landing (from <see cref="LandSnowNow"/>, after the field lands): the guns' waiting water into the snow. Fine
        /// trail cells first (machine made, capped as a whale), then the 8 m field off the trails.
        /// </summary>
        void LandGunSnow()
        {
            if (!_gunPending) return;
            _gunPending = false;
            if (_snowNet == null || !Snow.Live || _wxTerrain == null || _snowNet.Graph.Guns.Length != _gunIds.Length) return;
            GunBenchMark?.Invoke(0);
            var g = _snowNet.Graph;
            var field = Snow.Field;
            int w = Snow.Width, h = Snow.Height;
            const int cellMm = Domain.Snow.SurfaceGrid.CellMetres * 1000;
            long ox = _wxTerrain.OriginXMm, oy = _wxTerrain.OriginYMm;
            var L = _trailLayout != null && _fine != null && _trailLayout.GridWidth == w && _trailLayout.GridHeight == h ? _trailLayout : null;
            int fineMm = L != null ? L.FineMetres * 1000 : 0;
            if (_cellAdd.Length != w * h) _cellAdd = new long[w * h];
            if (L != null && _fineAdd.Length != L.FineCells) _fineAdd = new long[L.FineCells];
            _fineTouched.Clear(); _cellTouched.Clear();
            int i0 = int.MaxValue, j0 = int.MaxValue, i1 = -1, j1 = -1;

            for (int k = 0; k < g.Guns.Length; k++)
            {
                long ml = _gunPendingMl[k];
                if (ml <= 0) continue;
                var gun = g.Guns[k];
                var spec = GunCatalog.Spec(gun.Model);
                long key = GunStencil.Key(spec, gun.AimCentideg);
                if (!_stencils.TryGetValue(key, out var st))
                    _stencils[key] = st = GunStencil.Build(spec, gun.AimCentideg);
                if (st.Count == 0) continue;
                long gx = Math.DivRem(gun.At.X, 1000, out long rx) * 1000, gy = Math.DivRem(gun.At.Y, 1000, out long ry) * 1000;
                if (rx < 0) gx -= 1000;
                if (ry < 0) gy -= 1000;
                long given = 0;
                for (int c = 0; c < st.Count; c++)
                {
                    long add = ml * st.Weight[c] / GunStencil.Total;
                    if (add <= 0) continue;
                    given += add;
                    long x = gx + st.Dx[c] * 1000L + 500, y = gy + st.Dy[c] * 1000L + 500;
                    long ci = FloorDiv(x - ox, cellMm), cj = FloorDiv(y - oy, cellMm);
                    if (ci < 0 || cj < 0 || ci >= w || cj >= h) { _gunLedger.OffMap += add; continue; }
                    int cell = (int)(cj * w + ci);
                    int b = L != null ? L.BlockOf(cell) : -1;
                    if (b >= 0)
                    {
                        int fi = (int)((x - ox - ci * cellMm) / fineMm), fj = (int)((y - oy - cj * cellMm) / fineMm);
                        int f = b * L.BlockCells + fj * L.PerSide + fi;
                        if (_fineAdd[f] == 0) _fineTouched.Add(f);
                        _fineAdd[f] += add;
                    }
                    else
                    {
                        if (_cellAdd[cell] == 0) _cellTouched.Add(cell);
                        _cellAdd[cell] += add;
                    }
                    i0 = Math.Min(i0, (int)ci); i1 = Math.Max(i1, (int)ci); j0 = Math.Min(j0, (int)cj); j1 = Math.Max(j1, (int)cj);
                }
                // What the stencil's floors didn't hand out waits for the next hour (never more than one mL a cell).
                _gunPendingMl[k] = ml - given;
                _gunLedger.Waiting -= given;
                _gunSeasonMl[k] += given;
                _gunTonightMl[k] += given;
                if (_gunPendingMl[k] > 0) _gunPending = true;
            }
            GunBenchMark?.Invoke(1);
            if (i1 < 0) return;

            int densityKg = Pacing.GunSnowDensityKg;
            if (L != null && _fineTouched.Count > 0)
            {
                var fine = _fine;
                ushort dn = FineSnow.DensityOf(densityKg * 1000);
                long area = (long)L.FineMetres * L.FineMetres;   // m²: 1 mL on 1 m² is 1 µm of water
                Array.Clear(_blockTouched, 0, _blockTouched.Length);
                foreach (int f in _fineTouched)
                {
                    long ml = _fineAdd[f];
                    _fineAdd[f] = 0;
                    long add = ml / area;
                    long rest = ml - add * area;
                    long depth = fine.DepthUm(f);
                    long addDepth = add * 1000 * FineSnow.DensityOne / dn;
                    long swe = fine.Swe[f] + add;
                    if (swe > int.MaxValue) { swe = fine.Swe[f]; add = 0; addDepth = 0; }
                    _gunLedger.Spilled += ml - add * area - rest;
                    _gunLedger.Landed += add * area;
                    _gunLedger.Spilled += rest;   // under a µm on the cell: a dusting the field can't hold
                    if (add <= 0) continue;
                    fine.Swe[f] = (int)swe;
                    fine.Density[f] = (ushort)Math.Max(1, Math.Min(917 * FineSnow.DensityOne, swe * 1000 * FineSnow.DensityOne / (depth + addDepth)));
                    MakeMachine(fine, f);
                    _blockTouched[f / L.BlockCells] = true;
                }
                // SN-27 v3: the pile slumps to its angle of repose and spreads off the cap (the water stays).
                GunBenchMark?.Invoke(2);
                SlumpFine(L, w, h, ref i0, ref j0, ref i1, ref j1);
                RollUpPainted();
                GunBenchMark?.Invoke(3);
            }
            if (_cellTouched.Count > 0)
            {
                foreach (int c in _cellTouched)
                {
                    long ml = _cellAdd[c];
                    _cellAdd[c] = 0;
                    const long area = (long)cellMm / 1000 * cellMm / 1000;   // 64 m²
                    long add = ml / area;
                    ref var pk = ref field.Pack[c];
                    if (add > 0 && pk.Swe <= 0) { field.Seed(c, 1, Snow.Rules.SeedDensity); pk.Swe = 0; pk.Density = densityKg * 1000; }   // a bare cell's pack, empty
                    long depth = pk.Swe <= 0 || pk.Density <= 0 ? 0 : (long)pk.Swe * 1000 * 1000 / pk.Density;   // µm
                    long addDepth = add * 1000 * 1000 / ((long)densityKg * 1000);
                    long swe = (long)pk.Swe + add;
                    if (swe > int.MaxValue) { add = 0; addDepth = 0; swe = pk.Swe; }
                    _gunLedger.Landed += add * area;
                    _gunLedger.Spilled += ml - add * area;
                    if (add <= 0) continue;
                    long before = pk.Swe;
                    pk.Swe = (int)swe;
                    pk.Density = (int)Math.Max(1, Math.Min(917_000, swe * 1000 * 1000 / Math.Max(1, depth + addDepth)));
                    pk.Albedo = Math.Max(pk.Albedo, Pacing.AlbedoFresh * 1000);
                    field.Type[c] = (byte)SnowType.MM;
                    field.Age[c] = 0;
                    // The field's ledger counts it where a paint's goes: the resort's term, as a negative take.
                    _trailRemovedToday += before - pk.Swe;
                    _trailRemovedTotal += before - pk.Swe;
                }
                GunBenchMark?.Invoke(4);
                SlumpCells(L, w, h, ref i0, ref j0, ref i1, ref j1);
                GunBenchMark?.Invoke(5);
            }
            i0 = Math.Max(0, i0 - 1); j0 = Math.Max(0, j0 - 1);
            i1 = Math.Min(w - 1, i1 + 1); j1 = Math.Min(h - 1, j1 + 1);
            GunBenchMark?.Invoke(6);
            Snow.Refresh(i0, j0, i1, j1);
            GunBenchMark?.Invoke(7);
            if (L != null) FineDue(i0, j0, i1, j1);
            GunBenchMark?.Invoke(8);
        }

        // ---------------- SN-27 v3: whales slump ----------------

        /// <summary>tan 35°, ‰: the steepest a machine made pile's side stands (loose snow's angle of repose).</summary>
        public const int ReposeRisePermille = 700;
        /// <summary>The most cell visits one hour's slump makes (a guard: a night's whales settle in far fewer).</summary>
        const int SlumpMaxVisits = 4_000_000;
        // The slump's work queue (cells whose sides may stand too steep) and which cells are in it: kept, so a tick allocates
        // nothing once warm.
        int[] _slumpQueue = Array.Empty<int>();
        bool[] _slumpIn = Array.Empty<bool>();
        /// <summary>A step under this (µm of depth) isn't worth moving.</summary>
        const long SlumpToleranceUm = 5_000;

        static readonly int[] StepX = { 1, 0, -1, 0 }, StepY = { 0, 1, 0, -1 };

        static void MakeMachine(FineSnow fine, int f)
        {
            fine.Type[f] = (byte)SnowType.MM;
            fine.Age[f] = 0; fine.Passes[f] = 0; fine.Moguls[f] = 0;
            // (New machine snow on a cell a push worked is a raw pile again: it needs a push, SN-23 v9.)
            fine.Flags[f] = (byte)(fine.Flags[f] & ~(FineSnow.Packed | FineSnow.GroomMask | FineSnow.PushedGreen | FineSnow.RainWet | FineSnow.Pushed));
        }

        /// <summary>A fine cell's neighbour a step east/north/west/south, across blocks, or −1 where no block holds it.</summary>
        static int FineNeighbour(Domain.Snow.TrailSnowLayout L, int w, int h, int ci, int cj, int fi, int fj, int dir)
        {
            int p = L.PerSide;
            fi += StepX[dir]; fj += StepY[dir];
            if (fi < 0) { ci--; fi += p; } else if (fi >= p) { ci++; fi -= p; }
            if (fj < 0) { cj--; fj += p; } else if (fj >= p) { cj++; fj -= p; }
            if (ci < 0 || cj < 0 || ci >= w || cj >= h) return -1;
            int b = L.BlockOf(cj * w + ci);
            return b < 0 ? -1 : b * L.BlockCells + fj * p + fi;
        }

        /// <summary>The 8 m cell a step from a fine cell when no block holds that neighbour (the fine field's edge), or −1 off the map.</summary>
        static int CellBeyond(Domain.Snow.TrailSnowLayout L, int w, int h, int ci, int cj, int fi, int fj, int dir)
        {
            int p = L.PerSide;
            fi += StepX[dir]; fj += StepY[dir];
            if (fi < 0) ci--; else if (fi >= p) ci++;
            if (fj < 0) cj--; else if (fj >= p) cj++;
            if (ci < 0 || cj < 0 || ci >= w || cj >= h) return -1;
            int c = cj * w + ci;
            return L.BlockOf(c) < 0 ? c : -1;
        }

        /// <summary>
        /// How much depth (µm) to move from a cell <paramref name="d"/> deep to one <paramref name="dn"/> deep: half the
        /// step over the angle of repose, or what stands over the cap (to any lower neighbour: the top flattens at the cap). On the depth alone (the
        /// ground under a whale is taken as level at a cell's scale).
        /// </summary>
        static long SlideUm(long d, long dn, long maxStepUm, long capUm)
        {
            long slope = (d - dn - maxStepUm) / 2;
            long over = d > capUm && dn < d ? Math.Min(d - capUm, (d - dn) / 2) : 0;   // a top over the cap flattens onto any lower side
            long move = Math.Max(slope, over);
            return move > SlumpToleranceUm ? move : 0;
        }

        /// <summary>
        /// SN-27 v3 on the fine cells: from every cell this hour's snow landed on, machine made snow slides to any lower
        /// neighbour past the angle of repose (or off the cap), and each neighbour that took some is looked at in turn, first
        /// in first out, until every side stands. Integer only and in a fixed order (SI-06); every µm of water stays (it moves
        /// only between fine cells, so it never leaves the aprons). The 8 m cells it changed widen the box.
        /// </summary>
        void SlumpFine(Domain.Snow.TrailSnowLayout L, int w, int h, ref int i0, ref int j0, ref int i1, ref int j1)
        {
            var fine = _fine;
            int p = L.PerSide, bc = L.BlockCells, n = fine.Cells;
            long maxStep = (long)L.FineMetres * 1_000_000 * ReposeRisePermille / 1000;
            long capUm = (long)Pacing.WhaleMaxMm * 1000;
            // Off the fine field's edge the neighbour is an 8 m cell, its centre half of both cells away.
            long edgeStep = ((long)Domain.Snow.SurfaceGrid.CellMetres + L.FineMetres) * 500_000 * ReposeRisePermille / 1000;
            var field = Snow.Field;
            if (_slumpIn.Length < n) { _slumpIn = new bool[n]; _slumpQueue = new int[n]; }
            int head = 0, count = 0, cap = _slumpQueue.Length;
            void Push(int f)
            {
                if (_slumpIn[f]) return;
                _slumpIn[f] = true;
                _slumpQueue[(head + count) % cap] = f;
                count++;
            }
            foreach (int f in _fineTouched) Push(f);
            for (int visits = 0; count > 0; visits++)
            {
                int f = _slumpQueue[head];
                head = (head + 1) % cap; count--;
                _slumpIn[f] = false;
                if (visits >= SlumpMaxVisits) continue;   // drain the flags; the next hour carries on
                // Any snow slumps, not only cells still typed machine made (finding F8: a thaw passes the 8 m cell's type
                // to a whale's fine cells, and they then stood over the cap and steeper than repose for good).
                if (fine.Swe[f] <= 0) continue;
                long d = fine.DepthUm(f);
                if (d <= maxStep && d <= capUm) continue;
                int b = f / bc, k = f - b * bc, fi = k % p, fj = k / p, cell = L.BlockCell[b], ci = cell % w, cj = cell / w;
                bool gave = false;
                for (int dir = 0; dir < 4; dir++)
                {
                    int nb = FineNeighbour(L, w, h, ci, cj, fi, fj, dir);
                    if (nb < 0)
                    {
                        // Finding F8: a pile that fills its fine squares spills onto the 8 m snow beyond them (it could
                        // only build a wall at the edge and rise past the cap). Whole 8 m µm, so every mL stays.
                        int oc = CellBeyond(L, w, h, ci, cj, fi, fj, dir);
                        if (oc < 0) continue;
                        ref var pn = ref field.Pack[oc];
                        long on = pn.Swe <= 0 || pn.Density <= 0 ? 0 : (long)pn.Swe * 1_000_000 / pn.Density;
                        long out8 = SlideUm(d, on, edgeStep, capUm) * fine.Density[f] / (1000L * FineSnow.DensityOne) / bc;   // 8 m µm of water
                        if (out8 <= 0 || out8 * bc > fine.Swe[f] || (long)pn.Swe + out8 > int.MaxValue) continue;
                        long rho8 = Math.Max(1, (long)fine.Density[f] * 1000 / FineSnow.DensityOne);   // kg/m³ × 1000
                        if (pn.Swe <= 0) { field.Seed(oc, 1, Snow.Rules.SeedDensity); pn.Swe = 0; on = 0; }
                        long to8 = pn.Swe + out8;
                        pn.Density = (int)Math.Max(1, Math.Min(917_000, to8 * 1_000_000 / Math.Max(1, on + out8 * 1_000_000 / rho8)));
                        pn.Swe = (int)to8;
                        pn.Albedo = Math.Max(pn.Albedo, Pacing.AlbedoFresh * 1000);
                        field.Type[oc] = (byte)SnowType.MM;
                        field.Age[oc] = 0;
                        _trailRemovedToday -= out8; _trailRemovedTotal -= out8;   // the field's ledger: the resort's term (its block gives it up at the roll-up)
                        fine.Swe[f] -= (int)(out8 * bc);
                        _blockTouched[b] = true;
                        _cellTouched.Add(oc);   // the 8 m slump carries it on
                        int oi = oc % w, oj = oc / w;
                        if (oi < i0) i0 = oi; if (oi > i1) i1 = oi; if (oj < j0) j0 = oj; if (oj > j1) j1 = oj;
                        gave = true;
                        d = fine.DepthUm(f);
                        if (d <= maxStep && d <= capUm) break;
                        continue;
                    }
                    long dn = fine.DepthUm(nb);
                    long move = SlideUm(d, dn, maxStep, capUm);
                    if (move <= 0) continue;
                    long swe = move * fine.Density[f] / (1000L * FineSnow.DensityOne);
                    if (swe <= 0 || swe > fine.Swe[f]) continue;
                    long target = (long)fine.Swe[nb] + swe;
                    if (target > int.MaxValue) continue;
                    bool wasBare = fine.Swe[nb] <= 0;
                    fine.Swe[f] -= (int)swe;
                    fine.Swe[nb] = (int)target;
                    fine.Density[nb] = (ushort)Math.Max(1, Math.Min(917 * FineSnow.DensityOne, target * 1000 * FineSnow.DensityOne / Math.Max(1, dn + move)));
                    // SN-23 v9: a push's own snow that slumps is still pushed snow: from snow a push has worked, onto bare
                    // ground or other pushed snow; from a pile a push has in hand, onto snow that push has already worked.
                    // (A pile slumping while its push went on wiped the mark from the worked cells beside it, and the
                    // nightly groom then left a ridge at the pile's edges.) Raw snow that slumps in makes a raw pile.
                    bool pushed = (fine.Flags[nb] & FineSnow.Pushed) != 0;
                    bool keep = (fine.Flags[f] & FineSnow.Pushed) != 0 ? wasBare || pushed : (fine.Flags[f] & FineSnow.PushPile) != 0 && pushed;
                    if (wasBare || fine.Type[nb] != (byte)SnowType.MM) MakeMachine(fine, nb);
                    if (keep) fine.Flags[nb] = (byte)(fine.Flags[nb] | FineSnow.Pushed);
                    else if (pushed) fine.Flags[nb] = (byte)(fine.Flags[nb] & ~FineSnow.Pushed);
                    _blockTouched[b] = true;
                    int nbb = nb / bc;
                    _blockTouched[nbb] = true;
                    int nc = L.BlockCell[nbb], nci = nc % w, ncj = nc / w;
                    if (nci < i0) i0 = nci; if (nci > i1) i1 = nci; if (ncj < j0) j0 = ncj; if (ncj > j1) j1 = ncj;
                    Push(nb);
                    gave = true;
                    d = fine.DepthUm(f);
                    if (d <= maxStep && d <= capUm) break;
                }
                if (!gave) continue;
                Push(f);   // what it gave may have left another side steep
                // And it now stands lower, so a higher neighbour's side onto it may be too steep (finding F8: only the
                // receiver was looked at again, and the slump stopped with faces still standing).
                for (int dir = 0; dir < 4; dir++)
                {
                    int nb = FineNeighbour(L, w, h, ci, cj, fi, fj, dir);
                    if (nb >= 0 && fine.Swe[nb] > 0) Push(nb);
                }
            }
        }

        /// <summary>
        /// SN-27 v4 after the groomers (task 4.16 round 3; owner 2026-12-02, finding F1: "snow piles from snowmaking gets
        /// lumps around them"): a till works only snow 1 to 10 ft deep, so it carved a pile's skirt night after night and
        /// left its core standing as a cliff (measured: 0.7 m steps as made, 2.6 m after two nights). Wherever a cell of a
        /// trail groomed this hour stands steeper than repose over a neighbour, the pile slumps onto the groomed snow.
        /// </summary>
        void SlumpGroomed()
        {
            var L = _trailLayout;
            var fine = _fine;
            if (L == null || fine == null || !Snow.Live || L.GridWidth != Snow.Width || L.GridHeight != Snow.Height) return;
            int w = Snow.Width, h = Snow.Height, p = L.PerSide, bc = L.BlockCells;
            long maxStep = (long)L.FineMetres * 1_000_000 * ReposeRisePermille / 1000;
            _fineTouched.Clear(); _cellTouched.Clear();
            for (int t = 0; t < L.Trails && t < _gGroomedHour.Length; t++)
            {
                if (_gGroomedHour[t] != HourIndex + 1) continue;
                for (int i = _trailStart[t]; i < _trailStart[t + 1]; i++)
                {
                    int f = _trailOrder[i];
                    long d = fine.DepthUm(f);
                    if (d <= maxStep) continue;   // too shallow to stand over anything
                    int b = f / bc, k = f - b * bc, fi = k % p, fj = k / p, cell = L.BlockCell[b], ci = cell % w, cj = cell / w;
                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nb = FineNeighbour(L, w, h, ci, cj, fi, fj, dir);
                        if (nb < 0 || d - fine.DepthUm(nb) <= maxStep + SlumpToleranceUm * 2) continue;
                        _fineTouched.Add(f);
                        break;
                    }
                }
            }
            if (_fineTouched.Count == 0) return;
            int i0 = int.MaxValue, j0 = int.MaxValue, i1 = -1, j1 = -1;
            SlumpFine(L, w, h, ref i0, ref j0, ref i1, ref j1);
            if (_cellTouched.Count > 0)
            {
                SlumpCells(L, w, h, ref i0, ref j0, ref i1, ref j1);
                if (i1 >= 0) Snow.Refresh(Math.Max(0, i0 - 1), Math.Max(0, j0 - 1), Math.Min(w - 1, i1 + 1), Math.Min(h - 1, j1 + 1));
            }
            _fineTouched.Clear(); _cellTouched.Clear();
        }

        /// <summary>SN-27 v3 on the 8 m field's cells (where no fine block lies), the same rule at 8 m, from this hour's cells.</summary>
        void SlumpCells(Domain.Snow.TrailSnowLayout L, int w, int h, ref int i0, ref int j0, ref int i1, ref int j1)
        {
            var field = Snow.Field;
            int n = w * h;
            long maxStep = (long)Domain.Snow.SurfaceGrid.CellMetres * 1_000_000 * ReposeRisePermille / 1000;
            long capUm = (long)Pacing.WhaleMaxMm * 1000;
            if (_slumpIn.Length < n) { _slumpIn = new bool[n]; _slumpQueue = new int[n]; }
            int head = 0, count = 0, cap = _slumpQueue.Length;
            void Push(int c)
            {
                if (_slumpIn[c]) return;
                _slumpIn[c] = true;
                _slumpQueue[(head + count) % cap] = c;
                count++;
            }
            foreach (int c in _cellTouched) Push(c);
            for (int visits = 0; count > 0; visits++)
            {
                int c = _slumpQueue[head];
                head = (head + 1) % cap; count--;
                _slumpIn[c] = false;
                if (visits >= SlumpMaxVisits) continue;
                if (field.Type[c] != (byte)SnowType.MM || (L != null && L.BlockOf(c) >= 0)) continue;
                ref var pk = ref field.Pack[c];
                if (pk.Swe <= 0 || pk.Density <= 0) continue;
                long d = (long)pk.Swe * 1_000_000 / pk.Density;
                if (d <= maxStep && d <= capUm) continue;
                int ci = c % w, cj = c / w;
                bool gave = false;
                for (int dir = 0; dir < 4; dir++)
                {
                    int ni = ci + StepX[dir], nj = cj + StepY[dir];
                    if (ni < 0 || nj < 0 || ni >= w || nj >= h) continue;
                    int nc = nj * w + ni;
                    if (L != null && L.BlockOf(nc) >= 0) continue;
                    ref var pn = ref field.Pack[nc];
                    long dn = pn.Swe <= 0 || pn.Density <= 0 ? 0 : (long)pn.Swe * 1_000_000 / pn.Density;
                    long move = SlideUm(d, dn, maxStep, capUm);
                    if (move <= 0) continue;
                    long swe = move * pk.Density / 1_000_000;
                    if (swe <= 0 || swe > pk.Swe) continue;
                    if (pn.Swe <= 0) { field.Seed(nc, 1, Snow.Rules.SeedDensity); pn.Swe = 0; dn = 0; }
                    long target = (long)pn.Swe + swe;
                    if (target > int.MaxValue) continue;
                    pk.Swe -= (int)swe;
                    pn.Swe = (int)target;
                    pn.Density = (int)Math.Max(1, Math.Min(917_000, target * 1_000_000 / Math.Max(1, dn + move)));
                    pn.Albedo = Math.Max(pn.Albedo, Pacing.AlbedoFresh * 1000);
                    field.Type[nc] = (byte)SnowType.MM;
                    field.Age[nc] = 0;
                    if (ni < i0) i0 = ni; if (ni > i1) i1 = ni; if (nj < j0) j0 = nj; if (nj > j1) j1 = nj;
                    Push(nc);
                    gave = true;
                    d = (long)pk.Swe * 1_000_000 / pk.Density;
                    if (d <= maxStep && d <= capUm) break;
                }
                if (gave) Push(c);
            }
        }

        static long FloorDiv(long a, long b) { long q = a / b; return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q; }

        void PublishGunFigures(HydraulicGraph g, SnowSolve sol, int seconds)
        {
            int n = g.Guns.Length;
            var f = new SimGunFigures(n, FaceMs / HourMs);
            for (int i = 0; i < n; i++)
            {
                f.Ids[i] = _gunIds[i];
                f.Step[i] = _gunStep[i];
                f.Why[i] = _gunWhy[i];
                var spec = GunCatalog.Spec(g.Guns[i].Model);
                f.GpmNow[i] = _gunStep[i] > 0 ? sol.GunStages[i].WaterGpm : 0;
                f.SnowNowFt3[i] = _gunStep[i] > 0 && sol.GunStates[i] == GunState.Running && _gunWhy[i] == 0
                    ? (float)GunYield.SnowFt3PerFaceHour(spec, sol.GunStages[i], seconds, Pacing.GunSnowDensityKg) : 0f;
                f.TonightFt3[i] = (float)GunYield.SnowFt3(_gunTonightMl[i], Pacing.GunSnowDensityKg);
                f.SeasonFt3[i] = (float)GunYield.SnowFt3(_gunSeasonMl[i], Pacing.GunSnowDensityKg);
                f.SeasonGallons[i] = _gunDrawnMgal[i] / 1000;
                f.RunHours[i] = _gunRunHours[i];
                f.AutoWhy[i] = i < _gunAutoWhy.Length ? _gunAutoWhy[i] : (byte)0;
                int t = i < _gunTrail.Length ? _gunTrail[i] : -1;
                f.Trail[i] = t >= 0 && _trailLayout != null && t < _trailLayout.Trails ? _trailLayout.TrailId[t] : 0;
            }
            f.WindMph = _gunWindMph;
            f.WindToCentideg = _gunWindTo;
            _gunFigures = f;
        }

        void HashGuns(ref StateHasher h)
        {
            if (_gunIds.Length == 0 && _gunLedger.Drawn == 0) return;
            h.Add(_gunIds.Length);
            for (int i = 0; i < _gunIds.Length; i++)
            {
                h.Add(_gunIds[i]); h.Add(_gunSeasonMl[i]); h.Add(_gunTonightMl[i]); h.Add(_gunDrawnMgal[i]);
                h.Add(_gunPendingMl[i]); h.Add(_gunRemE9[i]); h.Add(_gunRunHours[i]); h.Add(_gunAuto[i]);
            }
            h.Add(_gunWindMph); h.Add(_gunWindTo); h.Add(_gunPending ? 1 : 0); h.Add(_gunSeason);
            _gunLedger.AddTo(ref h);
        }

        /// <summary>Sidecar v17 (task 4.16): the gun count, per gun its id, counters and Auto latch (commit 3, SM-02 v4), the
        /// waiting water's wind, the ledger.</summary>
        void WriteGunState(SidecarWriter o)
        {
            o.I32(_gunIds.Length);
            for (int i = 0; i < _gunIds.Length; i++)
            {
                o.U64(_gunIds[i]); o.I64(_gunSeasonMl[i]); o.I64(_gunTonightMl[i]); o.I64(_gunDrawnMgal[i]);
                o.I64(_gunPendingMl[i]); o.I64(_gunRemE9[i]); o.I32(_gunRunHours[i]); o.U8(_gunAuto[i]);
            }
            o.I32(_gunWindMph); o.I32(_gunWindTo); o.Bool(_gunPending); o.I32(_gunSeason);
            _gunLedger.Write(o);
        }

        void ReadGunState(SidecarReader r)
        {
            int n = r.Count(Domain.Design.SnowRules.MaxGuns);
            _gunIds = new ulong[n]; _gunSeasonMl = new long[n]; _gunTonightMl = new long[n]; _gunDrawnMgal = new long[n];
            _gunPendingMl = new long[n]; _gunRemE9 = new long[n]; _gunRunHours = new int[n]; _gunStep = new byte[n]; _gunWhy = new byte[n];
            _gunAuto = new byte[n]; _gunAutoWhy = new byte[n]; _gunTrailKey = 0;
            _gunWant = new long[n];
            for (int i = 0; i < n; i++)
            {
                _gunIds[i] = r.U64();
                if (i > 0 && _gunIds[i] <= _gunIds[i - 1]) throw new System.IO.InvalidDataException("The guns aren't in id order.");
                _gunSeasonMl[i] = r.I64(); _gunTonightMl[i] = r.I64(); _gunDrawnMgal[i] = r.I64();
                _gunPendingMl[i] = r.I64(); _gunRemE9[i] = r.I64(); _gunRunHours[i] = r.I32(); _gunAuto[i] = r.U8();
                if (_gunAuto[i] > AutoMet) throw new System.IO.InvalidDataException("A gun's Auto latch is out of range.");
                if (_gunRemE9[i] < 0 || _gunRemE9[i] >= 1_000_000_000L || _gunPendingMl[i] < 0) throw new System.IO.InvalidDataException("A gun's water is out of range.");
            }
            _gunWindMph = r.I32(); _gunWindTo = r.I32(); _gunPending = r.Bool(); _gunSeason = r.I32();
            _gunLedger = GunLedger.Read(r);
            _gunFigures = null;
        }
    }

    /// <summary>
    /// Task 4.16: every gun's live figures for the screen (its card, the dashboard), made once a face hour on the worker and
    /// handed over by reference (immutable once published). Indexed like the graph's guns (by id, ascending).
    /// </summary>
    public sealed class SimGunFigures
    {
        public readonly long FaceHour;
        public readonly ulong[] Ids;
        /// <summary>The step it ran at this hour (0: not running) and why not, beside its solve state.</summary>
        public readonly byte[] Step, Why;
        public readonly int[] GpmNow, RunHours;
        public readonly float[] SnowNowFt3, TonightFt3, SeasonFt3;
        public readonly long[] SeasonGallons;
        /// <summary>Commit 3 (SM-01 v2, SM-02 v4): the trail each gun belongs to (0: none) and why an Auto gun waits
        /// (<see cref="SimWorld.AutoWhy"/>).</summary>
        public readonly ulong[] Trail;
        public readonly byte[] AutoWhy;
        public int WindMph, WindToCentideg;

        public SimGunFigures(int n, long faceHour)
        {
            FaceHour = faceHour;
            Ids = new ulong[n]; Step = new byte[n]; Why = new byte[n]; GpmNow = new int[n]; RunHours = new int[n];
            SnowNowFt3 = new float[n]; TonightFt3 = new float[n]; SeasonFt3 = new float[n]; SeasonGallons = new long[n];
            Trail = new ulong[n]; AutoWhy = new byte[n];
        }

        /// <summary>The gun's index, or −1.</summary>
        public int IndexOf(ulong id)
        {
            int i = Array.BinarySearch(Ids, id);
            return i >= 0 ? i : -1;
        }
    }
}
