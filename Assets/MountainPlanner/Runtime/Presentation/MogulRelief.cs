using System;
using System.Threading.Tasks;
using MountainPlanner.Domain.Design;
using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 B2a (owner 2026-11-26: moguls "readable from far out but also look great zoomed in"; the owner's gate,
    /// O-MR2/O-MR3 2026-11-27: "Moguls have a pattern to them based on skiers turns", and plan v10's prototype batches, the
    /// owner choosing each: real size, A's round domes with soft saddles, "different sizes, but relatively the same shape"):
    /// the one mogul tile the terrain shader lays down every trail's ribbon (TrailSurface: the rows counted down the trail, a
    /// skier's turn each, the skiers' lanes across it, the offset across it and the trail's seed, which starts the tile at
    /// the trail's own place). <see cref="Moguls"/> lanes × <see cref="Moguls"/> rows: a mogul every second row of each lane,
    /// staggered lane by lane, so the skiers' lines weave between diagonal neighbours. Each mogul a round dome (a soft
    /// maximum, a little wider across, steeper on its downhill face), the saddles between from the domes alone (never carved:
    /// "deep troughs ... look like buttes instead of soft pillows"); each its own height and width, nudged a little, the rows
    /// bending gently over the tile (<see cref="JitterHeight"/>, ...), by keyed hashes, the tile wrapping both ways. Units: the
    /// tile's across (a, lanes) and down (b, rows); on the ground a down unit is the ribbon's row spacing S and an across unit
    /// <see cref="TrailSurface.MogulAcrossShare"/> × S (the bake's metric); height 0 at the deepest trough, 1 at the median
    /// crest (the tallest a little above). Baked at load, the same every time:
    /// - <c>_MogulRelief</c> (RGBA half, mipmapped, repeat): height, its slopes per mogul across and down (alpha unused);
    /// - <c>_MogulBirth</c> (RGBA half, mipmapped, repeat): R the field's amount at which each mogul starts to grow (MR6: a
    ///   young field is its first-born moguls, scattered low piles that fill in to the rows as it grows), G and B the step
    ///   to its mogul's centre (lanes, rows) and A its width (plan v11: each mogul reads the snow map and the trail's edge at
    ///   its own centre, so it grows and is kept or dropped whole), all blended where bumps meet as the births are, so a
    ///   saddle between a kept and a dropped mogul blends rather than creases;
    /// - <c>_MogulHorizon0</c>, <c>_MogulHorizon1</c> (RGBA8): the horizon's tangent at unit height in 8 directions on the
    ///   ground (across, then 45° steps toward down), ÷ <see cref="HorizonScale"/>: a mogul H metres tall and S apart shades
    ///   the sun under tan(elevation) &lt; that × H ÷ S;
    /// - <c>_MogulFar</c> (RGBA half, clamp): the tile's mean sun light, its own shade included, over flat snow's, by the sun's
    ///   height over the ground (u) and its direction on the ground (v), one height ratio H ÷ S per channel
    ///   (<see cref="FarRatios"/>): what a mogul field looks like once a mogul is a few pixels.
    /// No shade of its own on the troughs (owner 2026-11-27, plan v10 batch 5: "These look kinda dark, but the no shade one
    /// looks good"): the moguls read by their slopes and their own shade.
    /// </summary>
    public static class MogulRelief
    {
        /// <summary>Moguls a tile side.</summary>
        public const int Moguls = 16;
        /// <summary>Texels a side: the relief and births, the horizons.</summary>
        public const int ReliefSize = 512, HorizonSize = 256;
        /// <summary>Directions the horizons are taken in.</summary>
        public const int Directions = 8;
        /// <summary>The horizon textures hold tan ÷ this (a unit-height mogul's horizons stay under it).</summary>
        public const float HorizonScale = 4;
        /// <summary>The bake's across unit on the ground over the down unit (TrailSurface.MogulAcrossShare).</summary>
        public const float Aspect = (float)TrailSurface.MogulAcrossShare;
        /// <summary>The nearest moguls' distance (the slope table's: diagonal neighbours, a lane across and a row down) in rows.</summary>
        public const float Neighbour = (float)(1 / TrailSurface.MogulRowShare);
        /// <summary>A mogul (plan v10, the owner's batches 1-4: A's round dome, "soft pillows"): its radius down the slope (of the
        /// nearest moguls' distance), how much wider it is across (1.1 : 1, as real ones are), and how much steeper its downhill
        /// face is and gentler its uphill one. Neighbours meet in saddles about a quarter of the height (batch 3: 24 %).</summary>
        public const float Radius = 0.6f, Stretch = 1.1f, Downhill = 1.3f, Uphill = 0.82f;
        /// <summary>The bumps meet in a soft maximum this sharp (a sum would merge a small mogul into its neighbour's
        /// shoulder): every mogul keeps its own crest, with saddles between.</summary>
        public const float Sharpness = 8;
        /// <summary>How far a mogul's birth reaches, in its bump's radii (smooth to nothing there).</summary>
        public const float BirthReach = 2;
        /// <summary>Plan v11: how sharply a texel's mogul centre goes to the nearest bump (a soft minimum of the footprints,
        /// exp(−k q)): two bumps share a texel only within about ±1/k of q of their saddle.</summary>
        public const float CentreSharpness = 12;
        /// <summary>Each mogul's variation (plan v10 batch 3, option 3: "different sizes, but relatively the same shape"): its
        /// height (a share either way, and as much again in slow patches <see cref="PatchLanes"/> lanes and
        /// <see cref="PatchRows"/> rows a wave), its width (a share either way), its place (nudged, of the nearest moguls'
        /// distance) and the rows' slow bend (one wave over the tile, of that distance), so no line runs dead straight.</summary>
        public const float JitterHeight = 0.1f, PatchHeight = 0.1f, JitterWidth = 0.06f, Nudge = 0.05f, Bend = 0.15f;
        public const int PatchLanes = 8, PatchRows = 8;
        /// <summary>The far table's size: sun heights (0-90° over the ground) by directions (a full turn).</summary>
        public const int FarElevations = 32, FarAzimuths = 32;
        /// <summary>The far table's height ratios H ÷ S, one per channel
        /// (plan v10 review P1: rows a turn apart, a steep field's ratio reaches 0.4.)</summary>
        public static readonly float[] FarRatios = { 0.04f, 0.10f, 0.20f, 0.42f };
        const ulong Seed = 0x4D4F_4755_4C53_3033UL;   // "MOGULS03"

        static readonly int ReliefId = Shader.PropertyToID("_MogulRelief"), BirthId = Shader.PropertyToID("_MogulBirth"),
                            Horizon0Id = Shader.PropertyToID("_MogulHorizon0"), Horizon1Id = Shader.PropertyToID("_MogulHorizon1"),
                            FarId = Shader.PropertyToID("_MogulFar"), ParamsId = Shader.PropertyToID("_MogulParams");

        static Texture2D _relief, _birth, _horizon0, _horizon1, _far;
        static float _parallax = 2;

        /// <summary>The tile's heights (0-1), <see cref="ReliefSize"/> a side, rows down the trail.</summary>
        public static float[] Heights { get { if (_heights == null) _heights = Bake(ReliefSize, out _births, out _centres); return _heights; } }
        /// <summary>Each texel's birth (the field's amount its mogul starts at), blended where bumps meet.</summary>
        public static float[] Births { get { if (_births == null) _heights = Bake(ReliefSize, out _births, out _centres); return _births; } }
        /// <summary>Plan v11: each texel's step to its mogul's centre (lanes, rows) and that mogul's width, three a texel,
        /// blended where bumps meet as the births are.</summary>
        public static float[] Centres { get { if (_centres == null) _heights = Bake(ReliefSize, out _births, out _centres); return _centres; } }
        static float[] _heights, _births, _centres;

        /// <summary>The horizons, <see cref="HorizonSize"/> a side × <see cref="Directions"/>, tan at unit height.</summary>
        public static float[] Horizons => _horizons ??= BakeHorizons(Heights, ReliefSize, HorizonSize);
        static float[] _horizons;

        /// <summary>The far table, FarElevations × FarAzimuths × the ratios (channel fastest).</summary>
        public static float[] Far => _farTable ??= BakeFar(Heights, ReliefSize, Horizons, HorizonSize);
        static float[] _farTable;

        /// <summary>How long the bake took on its thread (ms), for the dev log.</summary>
        public static double BakeMs { get; private set; }

        static Task _baking;
        static Raw _raw;

        /// <summary>Starts the bake on a worker thread (about 0.7 s of arrays: the tile, its horizons and far table, plan v9
        /// risk: not on the load's path) and binds the textures once it's done, at the next frame's render; until then the
        /// moguls are off (_MogulParams.x 0). Nothing without a graphics device.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Bind()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (_relief != null) { SetGlobals(); return; }
            if (_baking != null) return;
            Shader.SetGlobalVector(ParamsId, new Vector4(0, _parallax, Debug, HorizonScale));
            _ = Debug;   // the command line, read here on the main thread
            _baking = Task.Run(() =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                _raw = Pack(Heights, Births, Centres, Horizons, Far);
                BakeMs = clock.Elapsed.TotalMilliseconds;
            });
            Application.onBeforeRender += Finish;
        }

        static void Finish()
        {
            if (!_baking.IsCompleted) return;
            Application.onBeforeRender -= Finish;
            if (_baking.IsFaulted) { UnityEngine.Debug.LogException(_baking.Exception); return; }
            Make();
            SetGlobals();
        }

        static void SetGlobals()
        {
            Shader.SetGlobalTexture(ReliefId, _relief);
            Shader.SetGlobalTexture(BirthId, _birth);
            Shader.SetGlobalTexture(Horizon0Id, _horizon0);
            Shader.SetGlobalTexture(Horizon1Id, _horizon1);
            Shader.SetGlobalTexture(FarId, _far);
            Shader.SetGlobalVector(ParamsId, new Vector4(1, _parallax, Debug, _horizonMost));
        }

        /// <summary>-mogulsdebug (dev, not saved): the trails show the moguls' height (red, ÷ 1 m), growth (green) and amount
        /// (blue) as the shader has them.</summary>
        static float Debug => _debug ??= Array.IndexOf(Environment.GetCommandLineArgs(), "-mogulsdebug") >= 0 ? 1 : 0;
        static float? _debug;

        // The tile's tallest horizon as the textures hold it (unit height): past it no mogul casts shade, so the shader
        // skips the shade's reads (findings W6).
        static float _horizonMost = HorizonScale;

        /// <summary>Parallax on the moguls: High and Ultra only (plan v8, M3), wherever it moves the picture more than about
        /// half a pixel (plan v11 M3; kept by the owner, 2026-11-28).</summary>
        public static void SetParallax(bool on)
        {
            _parallax = on ? 1 : 0;
            if (_relief != null) Shader.SetGlobalVector(ParamsId, new Vector4(1, _parallax, Debug, _horizonMost));
        }

        /// <summary>The textures' bytes, packed on the worker (plan v10 review P9: the main thread only uploads them).</summary>
        sealed class Raw
        {
            public ushort[] Relief, Far, Birth;
            public byte[] Horizon0, Horizon1;
            public float HorizonMost;
        }

        static Raw Pack(float[] h, float[] births, float[] centres, float[] hz, float[] far)
        {
            int n = ReliefSize, m = HorizonSize;
            var raw = new Raw
            {
                Relief = new ushort[n * n * 4], Birth = new ushort[n * n * 4],
                Horizon0 = new byte[m * m * 4], Horizon1 = new byte[m * m * 4], Far = new ushort[FarElevations * FarAzimuths * 4],
            };
            float perUnit = n / (float)Moguls;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int p = j * n + i;
                    float ha = (h[j * n + (i + 1) % n] - h[j * n + (i + n - 1) % n]) * perUnit / 2;
                    float hb = (h[(j + 1) % n * n + i] - h[(j + n - 1) % n * n + i]) * perUnit / 2;
                    raw.Relief[4 * p] = Half(h[p]);
                    raw.Relief[4 * p + 1] = Half(ha);
                    raw.Relief[4 * p + 2] = Half(hb);
                    raw.Relief[4 * p + 3] = 0;   // half 0 (alpha unused)
                    raw.Birth[4 * p] = Half(births[p]);
                    raw.Birth[4 * p + 1] = Half(centres[3 * p]);
                    raw.Birth[4 * p + 2] = Half(centres[3 * p + 1]);
                    raw.Birth[4 * p + 3] = Half(centres[3 * p + 2]);
                }
            for (int p = 0; p < m * m; p++)
                for (int d = 0; d < 4; d++)
                {
                    raw.Horizon0[4 * p + d] = (byte)Mathf.Clamp(Mathf.RoundToInt(hz[p * Directions + d] / HorizonScale * 255), 0, 255);
                    raw.Horizon1[4 * p + d] = (byte)Mathf.Clamp(Mathf.RoundToInt(hz[p * Directions + 4 + d] / HorizonScale * 255), 0, 255);
                    raw.HorizonMost = Mathf.Max(raw.HorizonMost, Mathf.Max(raw.Horizon0[4 * p + d], raw.Horizon1[4 * p + d]) / 255f * HorizonScale);
                }
            for (int k = 0; k < raw.Far.Length; k++) raw.Far[k] = Half(far[k]);
            return raw;
        }

        /// <summary>A half float's bits (Unity.Mathematics: plain C#, safe on the worker).</summary>
        static ushort Half(float v) => (ushort)Unity.Mathematics.math.f32tof16(v);

        static void Make()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var raw = _raw;
            _horizonMost = raw.HorizonMost;
            int n = ReliefSize, m = HorizonSize;
            _relief = new Texture2D(n, n, TextureFormat.RGBAHalf, true, true)
            { name = "Mogul relief", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            _relief.SetPixelData(raw.Relief, 0);
            _relief.Apply(true, true);
            _birth = new Texture2D(n, n, TextureFormat.RGBAHalf, true, true)
            { name = "Mogul births", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            _birth.SetPixelData(raw.Birth, 0);
            _birth.Apply(true, true);
            _horizon0 = new Texture2D(m, m, TextureFormat.RGBA32, true, true)
            { name = "Mogul horizons 0-3", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            _horizon0.SetPixelData(raw.Horizon0, 0);
            _horizon0.Apply(true, true);
            _horizon1 = new Texture2D(m, m, TextureFormat.RGBA32, true, true)
            { name = "Mogul horizons 4-7", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.DontSave };
            _horizon1.SetPixelData(raw.Horizon1, 0);
            _horizon1.Apply(true, true);
            _far = new Texture2D(FarElevations, FarAzimuths, TextureFormat.RGBAHalf, false, true)
            { name = "Mogul far tone", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            _far.wrapModeV = TextureWrapMode.Repeat;   // the directions go round
            _far.SetPixelData(raw.Far, 0);
            _far.Apply(false, true);
            // The arrays are on the GPU now (P9: free them; the getters bake again if a test asks).
            _raw = null; _heights = null; _births = null; _centres = null; _horizons = null; _farTable = null;
            UnityEngine.Debug.Log($"[Moguls] tile baked in {BakeMs:F0} ms on a worker, textures {clock.Elapsed.TotalMilliseconds:F0} ms on the main thread ({Moguls} lanes x {Moguls / 2} moguls, {n} texels, horizons {m})");
        }

        /// <summary>A keyed hash in [0, 1).</summary>
        static float Hash(int i, int j, int salt)
        {
            ulong h = Seed ^ ((ulong)(uint)i * 0x9E37_79B9_7F4A_7C15UL) ^ ((ulong)(uint)j * 0xC2B2_AE3D_27D4_EB4FUL) ^ ((ulong)(uint)salt * 0x1656_67B1_9E37_79F9UL);
            h ^= h >> 33; h *= 0xFF51_AFD7_ED55_8CCDUL; h ^= h >> 33; h *= 0xC4CE_B9FE_1A85_EC53UL; h ^= h >> 33;
            return (h >> 40) / (float)(1UL << 24);
        }

        /// <summary>One mogul of the tile: its centre (lanes, rows), size and height (shares) and birth.</summary>
        public struct Mogul
        {
            public float A, B, Size, Height, Birth;
        }

        /// <summary>The tile's moguls, lane by lane (keyed hashes: the same every time): in lane k one every second row, rows
        /// 1.5, 3.5, ... in even lanes and 0.5, 2.5, ... in odd, each nudged and the rows bent (centres only), each its own
        /// height (and its patch's) and width.</summary>
        public static Mogul[] Layout()
        {
            var o = new Mogul[Moguls * Moguls / 2];
            const float TwoPi = 2 * Mathf.PI;
            for (int k = 0; k < Moguls; k++)
                for (int m = 0; m < Moguls / 2; m++)
                {
                    float a = k + 0.5f, b = ((k & 1) == 1 ? 0.5f : 1.5f) + 2 * m;
                    // In the nearest moguls' distance: a lane is Aspect rows on the ground, a row one; the bend one wave over
                    // the tile (it wraps), so neighbours move together.
                    a += ((Hash(k, m, 1) * 2 - 1) * Nudge + Bend * Mathf.Sin(TwoPi * (b / Moguls + Hash(0, 0, 21)))) * Neighbour / Aspect;
                    b += ((Hash(k, m, 2) * 2 - 1) * Nudge + Bend * Mathf.Sin(TwoPi * (a / Moguls + Hash(0, 0, 22)))) * Neighbour;
                    float patch = Mathf.Sin(TwoPi * (k / (float)PatchLanes + Hash(1, 0, 23))) * Mathf.Sin(TwoPi * (b / PatchRows + Hash(2, 0, 24)));
                    o[k * (Moguls / 2) + m] = new Mogul
                    {
                        A = a,
                        B = b,
                        Size = 1 + (Hash(k, m, 3) * 2 - 1) * JitterWidth,
                        Height = 1 + (Hash(k, m, 4) * 2 - 1) * JitterHeight + PatchHeight * patch,
                        Birth = Hash(k, m, 7) * Hash(k, m, 7) * MogulLight.BirthLast,   // crowded toward the start (MogulLight.BirthLast)
                    };
                }
            return o;
        }

        /// <summary>The tile's heights, <paramref name="n"/> a side: 0 at the deepest trough, 1 at the median crest.</summary>
        public static float[] BakeHeights(int n) => Bake(n, out _, out _);

        /// <summary>The tile's heights and births (as <see cref="Bake(int, out float[], out float[])"/>).</summary>
        public static float[] Bake(int n, out float[] births) => Bake(n, out births, out _);

        /// <summary>The tile's heights (0 at the deepest trough, 1 at the median crest) and births, <paramref name="n"/> a side.</summary>
        /// <para>Plan v11: and each texel's step to its mogul's centre (lanes, rows) and that mogul's width, three a texel
        /// (<paramref name="centres"/>), blended by the births' weights.</para>
        public static float[] Bake(int n, out float[] births, out float[] centres)
        {
            var moguls = Layout();
            var sum = new float[n * n];
            var birthSum = new float[n * n];
            var weightSum = new float[n * n];
            var stepA = new float[n * n];
            var stepB = new float[n * n];
            var sizeSum = new float[n * n];
            var centreWeight = new float[n * n];
            float perUnit = n / (float)Moguls;
            // Each bump over the texels it can reach, wrapping; in the moguls' order.
            foreach (var g in moguls)
            {
                // Births reach twice as far as the bump, so every texel (the floor between bumps) takes a smooth blend of its
                // neighbours' births (gate run 4: the floor fell back to the last birth and lit plates).
                float rd = Radius * Neighbour * g.Size, reach = BirthReach * rd * Mathf.Sqrt(Stretch * Stretch + 1 / (Uphill * Uphill));
                int ia = Mathf.CeilToInt(reach / Aspect * perUnit) + 1, ib = Mathf.CeilToInt(reach * perUnit) + 1;
                int ci = Mathf.FloorToInt(g.A * perUnit), cj = Mathf.FloorToInt(g.B * perUnit);
                for (int dj = -ib; dj <= ib; dj++)
                {
                    int j = ((cj + dj) % n + n) % n;
                    float b = (cj + dj + 0.5f) / perUnit - g.B;
                    for (int di = -ia; di <= ia; di++)
                    {
                        int i = ((ci + di) % n + n) % n;
                        float a = (ci + di + 0.5f) / perUnit - g.A;
                        float u = a * Aspect, v = b;                    // on the ground, in S
                        v *= v > 0 ? Downhill : Uphill;                 // rows count down the trail: the downhill face is the steeper
                        float q = u * u / (rd * rd * Stretch * Stretch) + v * v / (rd * rd);
                        if (q >= BirthReach * BirthReach) continue;
                        // The births blend by each bump's smooth footprint (not the heights' sharp maximum), so a young mogul
                        // fades in over its whole bump, never in a crease at the trough (gate run 3's plates).
                        float f = 1 - q / (BirthReach * BirthReach), w = f * f * f * f;   // smooth to 0 at the reach: no edge
                        birthSum[j * n + i] += w * g.Birth;
                        weightSum[j * n + i] += w;
                        // The texel to its mogul's centre (a and b run from the centre; wrapping: a step, not a place) and that
                        // mogul's width, by a soft minimum of the bumps' footprints: the nearest bump's own over its whole
                        // dome, two blended only in a narrow band at their saddle (the births' wide weights missed the centre
                        // by half a spacing on the dome).
                        float wc = Mathf.Exp(-CentreSharpness * q);
                        stepA[j * n + i] -= wc * a;
                        stepB[j * n + i] -= wc * b;
                        sizeSum[j * n + i] += wc * g.Size;
                        centreWeight[j * n + i] += wc;
                        if (q >= 1) continue;
                        float c = Mathf.Cos(0.5f * Mathf.PI * Mathf.Sqrt(q));   // a round top and a soft foot (A's dome)
                        sum[j * n + i] += Mathf.Exp(Sharpness * g.Height * c * c) - 1;
                    }
                }
            }
            var h = new float[n * n];
            births = new float[n * n];
            centres = new float[n * n * 3];
            float lo = float.MaxValue;
            for (int p = 0; p < h.Length; p++)
            {
                float v = Mathf.Log(1 + sum[p]) / Sharpness;
                h[p] = v;
                bool reached = weightSum[p] > 1e-6f;
                births[p] = reached ? birthSum[p] / weightSum[p] : MogulLight.BirthLast;
                centres[3 * p] = reached ? stepA[p] / centreWeight[p] : 0;
                centres[3 * p + 1] = reached ? stepB[p] / centreWeight[p] : 0;
                centres[3 * p + 2] = reached ? sizeSum[p] / centreWeight[p] : 1;
                lo = Mathf.Min(lo, v);
            }
            // The median crest is 1 (plan v10 review P12: the field's height by the pitch is its typical mogul's).
            var crests = new float[moguls.Length];
            for (int k = 0; k < moguls.Length; k++) crests[k] = HeightAt(h, n, moguls[k].A, moguls[k].B);
            Array.Sort(crests);
            float crest = 0.5f * (crests[crests.Length / 2 - 1] + crests[crests.Length / 2]);
            for (int p = 0; p < h.Length; p++) h[p] = (h[p] - lo) / (crest - lo);
            return h;
        }

        /// <summary>The height (0-1) at (a, b) moguls, bilinear, wrapping.</summary>
        public static float HeightAt(float[] h, int n, float a, float b)
        {
            float x = a * n / Moguls - 0.5f, y = b * n / Moguls - 0.5f;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            int X(int v) => ((v % n) + n) % n;
            float h00 = h[X(y0) * n + X(x0)], h10 = h[X(y0) * n + X(x0 + 1)], h01 = h[X(y0 + 1) * n + X(x0)], h11 = h[X(y0 + 1) * n + X(x0 + 1)];
            return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fy);
        }

        /// <summary>The direction <paramref name="d"/>'s unit vector on the ground (across, down; in S).</summary>
        public static Vector2 Direction(int d) => new Vector2(Mathf.Cos(d * Mathf.PI / 4), Mathf.Sin(d * Mathf.PI / 4));

        /// <summary>A step on the ground (across, down; in S) in the tile's moguls.</summary>
        public static Vector2 ToTile(Vector2 ground) => new Vector2(ground.x / Aspect, ground.y);

        /// <summary>How far (in S on the ground) and in how many steps the horizons are marched, the steps growing as the
        /// square (fine near the point, where the tangent changes fastest).</summary>
        public const float HorizonReach = 1.5f;
        public const int HorizonSteps = 32;

        /// <summary>Each texel's horizon tangent at unit height in each direction on the ground (≥ 0).</summary>
        public static float[] BakeHorizons(float[] h, int n, int m)
        {
            var o = new float[m * m * Directions];
            Parallel.For(0, m, j =>
            {
                for (int i = 0; i < m; i++)
                {
                    float a = (i + 0.5f) * Moguls / m, b = (j + 0.5f) * Moguls / m, h0 = HeightAt(h, n, a, b);
                    for (int d = 0; d < Directions; d++)
                    {
                        var dir = ToTile(Direction(d));
                        float best = 0;
                        for (int s = 1; s <= HorizonSteps; s++)
                        {
                            float q = s / (float)HorizonSteps, t = HorizonReach * q * q;
                            best = Mathf.Max(best, (HeightAt(h, n, a + dir.x * t, b + dir.y * t) - h0) / t);
                        }
                        o[(j * m + i) * Directions + d] = best;
                    }
                }
            });
            return o;
        }

        /// <summary>The horizon tangent (unit height) at a texel toward an azimuth (radians on the ground, from across toward
        /// down), between the two nearest directions, as the shader reads it (MogulHorizon).</summary>
        public static float HorizonToward(float[] hz, int texel, float azimuth)
        {
            float k = Mathf.Repeat(azimuth / (Mathf.PI / 4), Directions);
            int k0 = Mathf.FloorToInt(k) % Directions, k1 = (k0 + 1) % Directions;
            float f = k - Mathf.Floor(k);
            return Mathf.Lerp(hz[texel * Directions + k0], hz[texel * Directions + k1], f);
        }

        /// <summary>The tile's normal on the ground at a texel for a height ratio H ÷ S (its slopes a mogul over the across and
        /// down units' lengths).</summary>
        public static Vector3 Normal(float ha, float hb, float ratio) => new Vector3(-ratio * ha / Aspect, -ratio * hb, 1).normalized;

        /// <summary>The far table: for each sun height and direction, the tile's mean sun light (its slopes and its own
        /// shade at each ratio) over flat snow's.</summary>
        public static float[] BakeFar(float[] h, int n, float[] hz, int m)
        {
            const int grid = 64;
            var o = new float[FarElevations * FarAzimuths * 4];
            int step = n / grid, hstep = m / grid;
            float perUnit = n / (float)Moguls;
            var ha = new float[grid * grid];
            var hb = new float[grid * grid];
            var tex = new int[grid * grid];
            for (int j = 0; j < grid; j++)
                for (int i = 0; i < grid; i++)
                {
                    int x = i * step, y = j * step, g = j * grid + i;
                    ha[g] = (h[y * n + (x + 1) % n] - h[y * n + (x + n - 1) % n]) * perUnit / 2;
                    hb[g] = (h[(y + 1) % n * n + x] - h[(y + n - 1) % n * n + x]) * perUnit / 2;
                    tex[g] = j * hstep * m + i * hstep;
                }
            Parallel.For(0, FarElevations, e =>
            {
                float el = (e + 0.5f) / FarElevations * Mathf.PI / 2, tanE = Mathf.Tan(el), sinE = Mathf.Sin(el), cosE = Mathf.Cos(el);
                for (int z = 0; z < FarAzimuths; z++)
                {
                    float az = z / (float)FarAzimuths * 2 * Mathf.PI;
                    var L = new Vector3(cosE * Mathf.Cos(az), cosE * Mathf.Sin(az), sinE);
                    for (int r = 0; r < 4; r++)
                    {
                        float ratio = FarRatios[r], sum = 0;
                        for (int g = 0; g < ha.Length; g++)
                        {
                            float ndl = Mathf.Max(0, Vector3.Dot(Normal(ha[g], hb[g], ratio), L));
                            sum += ndl * MogulLight.SunShadow(tanE, HorizonToward(hz, tex[g], az), ratio);
                        }
                        o[(z * FarElevations + e) * 4 + r] = sum / ha.Length / sinE;
                    }
                }
            });
            return o;
        }
    }
}
