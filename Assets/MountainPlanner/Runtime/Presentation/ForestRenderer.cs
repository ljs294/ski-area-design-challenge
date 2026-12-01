using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using MountainPlanner.World;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Our own GPU-instanced forest (0.3 §4.5, TR2). All trees live in one GPU buffer; each frame a
    /// compute shader (ForestCull.compute) culls them against the camera and picks each tree's LOD by
    /// its height on screen, then a few hundred indirect draws (prototype × LOD × submesh) render every
    /// visible tree: mesh LODs with TreeInstanced.shader, far trees as impostors (TreeImpostor.shader,
    /// one quad each). The CPU cost doesn't grow with the number of trees, and nothing is allocated per
    /// frame.
    /// </summary>
    public sealed class ForestRenderer : IDisposable
    {
        public const int Lods = 4;
        /// <summary>
        /// Screen-height fractions where LOD0→1, 1→2, 2→impostor and impostor→culled. For a 20 m tree at the
        /// High preset's LOD bias of 2 (<see cref="QualityPresets"/>; Medium 1.5, Low 1, Ultra 3): LOD0 to about 100 m, LOD1 to 250 m, LOD2 to 700 m, the impostor beyond.
        /// The LODs keep LOD0's crown, brightness and snow (TreeImport's fidelity check), so the full model no
        /// longer has to stay on far into the distance. Task 09 (owner, option A) moved LOD0→1 from 0.25 and
        /// 1→2 from 0.10: Sugarloaf's dense forest was over budget (p95 24.6 → 18.5 ms) and every site got faster.
        /// </summary>
        public static readonly Vector4 Transitions = new Vector4(0.35f, 0.14f, 0.05f, 0.003f);
        /// <summary>This forest's transitions (<see cref="Transitions"/> unless a review run overrides them: -lodtransitions).</summary>
        public Vector4 LodTransitions = Transitions;

        /// <summary>
        /// Distance fade, continuous so nothing pops at a LOD switch (TreeCommon.hlsl): between x and y metres,
        /// branches keep z of their snow (forests keep their dark green against the snowfield) and crowns
        /// grow by w (a far canopy closes up rather than showing every gap).
        /// </summary>
        public static readonly Vector4 Fade = new Vector4(150f, 1600f, 0.35f, 0.08f);

        readonly ComputeShader _cull;
        readonly int _clear, _cullKernel, _writeArgs;
        readonly GraphicsBuffer _trees, _nativeHeights, _reach, _prototypeStart, _visible, _counts, _args, _drawCounter;
        readonly List<Draw> _draws = new List<Draw>();
        readonly Vector4[] _planes = new Vector4[6];
        readonly Plane[] _planeScratch = new Plane[6];
        readonly List<Material> _materials = new List<Material>();
        readonly int _treeCount, _countSlots;
        public int TreeCount => _treeCount;
        public int DrawCount => _draws.Count;
        /// <summary>GPU memory of the forest's own buffers (trees, visible lists, counters, draw arguments).</summary>
        public long GpuBytes
        {
            get
            {
                long total = 0;
                foreach (var b in new[] { _trees, _nativeHeights, _reach, _prototypeStart, _visible, _counts, _args, _drawCounter })
                    if (b != null) total += (long)b.count * b.stride;
                return total;
            }
        }
        /// <summary>-1: LOD by screen size. 0–3: draw every visible tree at that LOD (lineups and reviews).</summary>
        public int ForcedLod = -1;
        readonly double[] _slotTriangles;
        /// <summary>Snow on the branches, 0 (bare) to 1 (fresh snowfall); iteration 1 opens at 1.</summary>
        public float SnowLoad { get; private set; } = 1;

        /// <summary>Sets the snow load on every tree (the tree shader's TR4 input; later driven by weather).</summary>
        public void SetSnowLoad(float load)
        {
            SnowLoad = Mathf.Clamp01(load);
            foreach (var m in _materials) m.SetFloat("_SnowLoad", SnowLoad);
        }

        /// <summary>The wind in the trees (TR4), advanced and handed to the tree shader once a frame by <see cref="Render"/>.</summary>
        public ForestWind Wind { get; } = new ForestWind();
        /// <summary>
        /// LODs that sway. Farther LODs move under a pixel, and the wind code slows every vertex it's compiled
        /// into even where it's skipped (TreeInstanced.shader), so they're drawn without it.
        /// </summary>
        public const int WindLods = 2;
        readonly List<Material> _windMaterials = new List<Material>();
        int _windFrame = -1;
        bool _windOn;

        struct Draw
        {
            public Mesh Mesh;
            public RenderParams Params;
        }

        public ForestRenderer(TreePrototypeSet set, ForestInstance[] trees, ComputeShader cull, Shader shader, Shader impostorShader, float snowLoad = 1)
        {
            SnowLoad = snowLoad;
            _cull = cull;
            _clear = cull.FindKernel("Clear");
            _cullKernel = cull.FindKernel("Cull");
            _writeArgs = cull.FindKernel("WriteArgs");
            int prototypes = set.Prefabs.Length;
            _treeCount = trees.Length;
            _countSlots = prototypes * Lods;

            var perPrototype = new int[prototypes];
            foreach (var t in trees) perPrototype[t.Prototype]++;
            var start = new uint[prototypes];
            for (int p = 1; p < prototypes; p++) start[p] = start[p - 1] + (uint)perPrototype[p - 1];

            _trees = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(1, trees.Length), Marshal.SizeOf<ForestInstance>());
            if (trees.Length > 0) _trees.SetData(trees);
            _nativeHeights = new GraphicsBuffer(GraphicsBuffer.Target.Structured, prototypes, sizeof(float));
            _nativeHeights.SetData(set.NativeHeights);
            // How far each prototype reaches sideways from its trunk (LOD0 bounds), so wide, low models (krummholz
            // mats) are culled and switch LOD by their real size, not just their height.
            var reach = new float[prototypes];
            for (int p = 0; p < prototypes; p++)
            {
                var lods = set.Prefabs[p].GetComponent<LODGroup>().GetLODs();
                var b = lods[0].renderers[0].GetComponent<MeshFilter>().sharedMesh.bounds;
                reach[p] = Mathf.Max(new Vector2(b.min.x, b.min.z).magnitude, new Vector2(b.max.x, b.max.z).magnitude,
                                     new Vector2(b.min.x, b.max.z).magnitude, new Vector2(b.max.x, b.min.z).magnitude);
            }
            // How far each prototype's branches spread from the trunk across either axis (LOD0 bounds, not the box's corner):
            // the lift-line foliage rule cuts by it (LiftLanes, ANSI B77.1's 5 ft from the chairs).
            _branchReach = new float[prototypes];
            for (int p = 0; p < prototypes; p++)
            {
                var b = set.Prefabs[p].GetComponent<LODGroup>().GetLODs()[0].renderers[0].GetComponent<MeshFilter>().sharedMesh.bounds;
                _branchReach[p] = Mathf.Max(Mathf.Max(-b.min.x, b.max.x), Mathf.Max(-b.min.z, b.max.z));
            }
            _reach = new GraphicsBuffer(GraphicsBuffer.Target.Structured, prototypes, sizeof(float));
            _reach.SetData(reach);
            // Crown radii for the crown map: the impostor's crown cylinder (TreeImport), where the model has one.
            _crownRadius = new float[prototypes];
            for (int p = 0; p < prototypes; p++)
            {
                var lods = set.Prefabs[p].GetComponent<LODGroup>().GetLODs();
                var far = lods.Length > 3 && lods[3].renderers.Length > 0 ? lods[3].renderers[0].sharedMaterial : null;
                _crownRadius[p] = CrownShare * (far != null && far.HasProperty("_ImpSize") ? far.GetVector("_ImpSize").x : reach[p] * 0.7f);
            }
            _prototypeStart = new GraphicsBuffer(GraphicsBuffer.Target.Structured, prototypes, sizeof(uint));
            _prototypeStart.SetData(start);
            // Task 4.08 PR C-b: each prototype's tree well (its crown's radius; a broadleaf tree's half as strong).
            var wellShape = new Vector2[prototypes];
            for (int p = 0; p < prototypes; p++)
                wellShape[p] = new Vector2(_crownRadius[p], TreeWells.Strength(set.Prefabs[p].name));
            _wellShape = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(1, prototypes), sizeof(float) * 2);
            _wellShape.SetData(wellShape);
            _visible = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(1, trees.Length * Lods), sizeof(uint));
            _counts = new GraphicsBuffer(GraphicsBuffer.Target.Structured, _countSlots, sizeof(uint));

            // One indirect draw per prototype, LOD and visible submesh, for the prototypes this forest has: a
            // site uses a few of the library's species, and every draw costs CPU in each pass even when empty.
            var args = new List<GraphicsBuffer.IndirectDrawIndexedArgs>();
            var counters = new List<uint>();
            var bounds = new Bounds(Vector3.zero, new Vector3(40000, 20000, 40000));
            for (int p = 0; p < prototypes; p++)
            {
                if (perPrototype[p] == 0) continue;
                var group = set.Prefabs[p].GetComponent<LODGroup>();
                var lods = group.GetLODs();
                for (int l = 0; l < Lods && l < lods.Length; l++)
                {
                    var renderer = lods[l].renderers[0];
                    var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                    var materials = renderer.sharedMaterials;
                    for (int s = 0; s < mesh.subMeshCount && s < materials.Length; s++)
                    {
                        var source = materials[s];
                        if (source == null || source.name.StartsWith("Hidden")) continue;     // winter: no summer leaves
                        Material material;
                        if (source.HasProperty("_ImpAlbedo"))
                        {
                            // The impostor: one camera-facing quad, lit like the mesh LODs.
                            material = new Material(impostorShader) { name = source.name + " (forest)" };
                            foreach (string t in new[] { "_ImpAlbedo", "_ImpData" }) material.SetTexture(t, source.GetTexture(t));
                            foreach (string f in new[] { "_ImpFrames", "_ImpFrameSize" }) material.SetFloat(f, source.GetFloat(f));
                            foreach (string v in new[] { "_ImpCenter", "_ImpSize" }) material.SetVector(v, source.GetVector(v));
                        }
                        else
                        {
                            material = new Material(shader) { name = source.name + " (forest)" };
                            material.SetTexture("_BaseMap", source.GetTexture("_BaseMap"));
                            bool cutout = source.IsKeywordEnabled("_ALPHATEST_ON");
                            material.SetFloat("_Cutoff", cutout ? 0.4f : 0);   // a little lower than 0.5: soft edges would otherwise thin the crowns
                            material.SetFloat("_Foliage", cutout ? 1 : 0);
                            // Bark relief (the shader builds the tangent frame itself).
                            var bump = !cutout && source.HasProperty("_BumpMap") ? source.GetTexture("_BumpMap") : null;
                            if (bump != null)
                            {
                                material.SetTexture("_BumpMap", bump);
                                material.SetFloat("_BumpScale", 1f);
                            }
                            material.SetVector("_BackTint", BackTint(set.Prefabs[p].name));   // a vector: no colour-space conversion
                            if (l < WindLods) _windMaterials.Add(material);
                        }
                        material.SetFloat("_SnowLoad", snowLoad);
                        material.SetVector("_TreeFade", Fade);
                        material.SetFloat("_Brightness", set.Brightness(p, l));
                        material.SetFloat("_SnowScale", set.Snow(p, l));
                        _materials.Add(material);
                        var props = new MaterialPropertyBlock();
                        props.SetInt("_VisibleOffset", (int)(l * trees.Length + start[p]));
                        props.SetBuffer("_Trees", _trees);
                        props.SetBuffer("_Visible", _visible);
                        _draws.Add(new Draw
                        {
                            Mesh = mesh,
                            Params = new RenderParams(material)
                            {
                                worldBounds = bounds, matProps = props, receiveShadows = true,
                                shadowCastingMode = l <= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off,
                            },
                        });
                        args.Add(new GraphicsBuffer.IndirectDrawIndexedArgs
                        {
                            indexCountPerInstance = mesh.GetIndexCount(s), startIndex = mesh.GetIndexStart(s),
                            baseVertexIndex = mesh.GetBaseVertex(s), instanceCount = 0, startInstance = 0,
                        });
                        counters.Add((uint)(p * Lods + l));
                    }
                }
            }
            _args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Structured, Mathf.Max(1, args.Count),
                                       GraphicsBuffer.IndirectDrawIndexedArgs.size);
            _args.SetData(args);
            _drawCounter = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Mathf.Max(1, counters.Count), sizeof(uint));
            _drawCounter.SetData(counters);
            _slotTriangles = new double[_countSlots];
            for (int d = 0; d < args.Count; d++) _slotTriangles[counters[d]] += args[d].indexCountPerInstance / 3.0;

            _cull.SetBuffer(_clear, "_Counts", _counts);
            _cull.SetBuffer(_cullKernel, "_Trees", _trees);
            _cull.SetBuffer(_cullKernel, "_NativeHeights", _nativeHeights);
            _cull.SetBuffer(_cullKernel, "_Reach", _reach);
            _cull.SetBuffer(_cullKernel, "_PrototypeStart", _prototypeStart);
            _cull.SetBuffer(_cullKernel, "_Visible", _visible);
            _cull.SetBuffer(_cullKernel, "_Counts", _counts);
            _cull.SetBuffer(_writeArgs, "_Counts", _counts);
            _cull.SetBuffer(_writeArgs, "_Args", _args);
            _cull.SetBuffer(_writeArgs, "_DrawCounter", _drawCounter);
        }

        /// <summary>
        /// The underside of a species' sprays (TreeInstanced.shader's _BackTint): rgb times the needles' brightness,
        /// a how much. Pacific silver fir and noble fir are white-banded underneath (P2-09; the backlog's silvery undersides).
        /// </summary>
        public static Vector4 BackTint(string prefab) =>
            BackTintOn && (prefab.StartsWith("pacific_silver_fir") || prefab.StartsWith("noble_fir")) ? new Vector4(2.3f, 2.6f, 2.75f, 0.7f) : new Vector4(1, 1, 1, 0);

        /// <summary>Review runs only (-nobacktint): forests built while false draw every underside like its top.</summary>
        public static bool BackTintOn = true;

        /// <summary>Metres per crown-map texel over the core and over the ring (P2-09).</summary>
        public const float CrownCoreMetres = 2f, CrownRingMetres = 6f;
        /// <summary>The share of a crown's bounding cylinder that shades the ground below it (crowns are not solid discs).</summary>
        public const float CrownShare = 0.65f;
        public static readonly int CrownMapCoreId = Shader.PropertyToID("_CrownMapCore"), CrownMapRingId = Shader.PropertyToID("_CrownMapRing"),
                                   CrownRectCoreId = Shader.PropertyToID("_CrownRectCore"), CrownRectRingId = Shader.PropertyToID("_CrownRectRing"),
                                   CrownParamsId = Shader.PropertyToID("_CrownParams");
        readonly float[] _crownRadius;
        readonly float[] _branchReach;

        /// <summary>How far a prototype's branches reach from its trunk at width scale 1, metres (LOD0 bounds).</summary>
        public float BranchReach(int prototype) => prototype >= 0 && prototype < _branchReach.Length ? _branchReach[prototype] : 0;

        /// <summary>The widest any prototype reaches at width scale 1, metres.</summary>
        public float MaxBranchReach { get { float m = 0; foreach (float r in _branchReach) m = Mathf.Max(m, r); return m; } }
        RenderTexture _crownCore, _crownRing;

        /// <summary>
        /// Draws the crown map (P2-09): the share of the ground under tree crowns, at <see cref="CrownCoreMetres"/>
        /// over the core and <see cref="CrownRingMetres"/> over the ring, on the GPU, once. The terrain keeps its
        /// dark forest floor only there (MountainTerrain.shader); the maps are shader globals until this forest goes.
        /// </summary>
        public void BuildCrownMap(Rect core, Rect ring)
        {
            if (_treeCount == 0) return;
            _crownRadiusBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, _crownRadius.Length, sizeof(float));
            _crownRadiusBuffer.SetData(_crownRadius);
            _crownCoreRect = core;
            _crownCore = CreateCrownMap(core, CrownCoreMetres, "Crown map (core)");
            _crownRing = CreateCrownMap(ring, CrownRingMetres, "Crown map (ring)");
            DrawCrowns(_crownCore, core, CrownCoreMetres);
            DrawCrowns(_crownRing, ring, CrownRingMetres);
            Shader.SetGlobalTexture(CrownMapCoreId, _crownCore);
            Shader.SetGlobalTexture(CrownMapRingId, _crownRing);
            Shader.SetGlobalVector(CrownRectCoreId, new Vector4(core.xMin, core.yMin, 1f / core.width, 1f / core.height));
            Shader.SetGlobalVector(CrownRectRingId, new Vector4(ring.xMin, ring.yMin, 1f / ring.width, 1f / ring.height));
            Shader.SetGlobalVector(CrownParamsId, new Vector4(0, 0, 0, 1));
        }

        Rect _crownCoreRect;
        GraphicsBuffer _crownRadiusBuffer, _crownSum;

        /// <summary>
        /// Puts new instances in place for trees [<paramref name="start"/>, start + <paramref name="count"/>) (task P3-05:
        /// a terrain edit cleared trees or moved the ground under them). Allocates nothing.
        /// </summary>
        public void UpdateTrees(ForestInstance[] trees, int start, int count)
        {
            if (count <= 0) return;
            _trees.SetData(trees, start, start, count);
            _wellDirty = true;
        }

        // Task 4.08 PR C-b: the near-camera tree well map (TreeWells.hlsl).
        readonly GraphicsBuffer _wellShape;
        GraphicsBuffer _wellMax;
        RenderTexture _wellMap;
        Vector2 _wellWest = new Vector2(float.NaN, float.NaN);
        bool _wellDirty = true, _wellOnShown;
        int _wellFrame = -1;
        // SetInts takes params int[]: a cached array, so a re-splat allocates nothing (the Development benchmark caught 40 B
        // a re-splat, 71 KB a run).
        readonly int[] _wellSize = { TreeWells.Texels, TreeWells.Texels };

        /// <summary>
        /// Keeps the tree well map round the point the camera looks at: re-splats every tree into it when that point's
        /// 32 m step changes or the trees did (a clearing), once a frame at most. Allocates nothing after the first.
        /// </summary>
        void FollowWells(Camera camera)
        {
            if (_wellFrame == Time.frameCount) return;
            _wellFrame = Time.frameCount;
            if (!TreeWells.On)
            {
                if (_wellOnShown) { Shader.SetGlobalVector(TreeWells.RectId, Vector4.zero); _wellOnShown = false; _wellWest = new Vector2(float.NaN, float.NaN); }
                return;
            }
            Vector3 eye = camera.transform.position, forward = camera.transform.forward;
            var flat = new Vector2(forward.x, forward.z);
            var focus = new Vector2(eye.x, eye.z) + (flat.sqrMagnitude > 1e-6f ? flat.normalized * TreeWells.AheadMetres : Vector2.zero);
            var west = TreeWells.WindowWest(focus);
            if (!_wellDirty && west == _wellWest) return;
            _wellDirty = false;
            _wellWest = west;
            int side = TreeWells.Texels;
            if (_wellMap == null)
            {
                _wellMap = new RenderTexture(side, side, 0, GraphicsFormat.R16_UNorm)
                {
                    name = "Tree well map", enableRandomWrite = true, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                };
                _wellMap.Create();
                _wellMax = new GraphicsBuffer(GraphicsBuffer.Target.Structured, side * side, sizeof(uint));
                Shader.SetGlobalTexture(TreeWells.MapId, _wellMap);
            }
            int clear = _cull.FindKernel("WellClear"), splat = _cull.FindKernel("WellSplat"), resolve = _cull.FindKernel("WellResolve");
            _cull.SetVector("_WellRect", new Vector4(west.x, west.y, TreeWells.TexelMetres, 0));
            _cull.SetInts("_WellSize", _wellSize);
            _cull.SetInt("_TreeCount", _treeCount);
            _cull.SetBuffer(clear, "_WellMax", _wellMax);
            _cull.SetBuffer(splat, "_WellMax", _wellMax);
            _cull.SetBuffer(splat, "_Trees", _trees);
            _cull.SetBuffer(splat, "_WellShape", _wellShape);
            _cull.SetBuffer(resolve, "_WellMax", _wellMax);
            _cull.SetTexture(resolve, "_WellMap", _wellMap);
            _cull.Dispatch(clear, (side + 7) / 8, (side + 7) / 8, 1);
            _cull.Dispatch(splat, (_treeCount + 63) / 64, 1, 1);
            _cull.Dispatch(resolve, (side + 7) / 8, (side + 7) / 8, 1);
            Shader.SetGlobalVector(TreeWells.RectId, new Vector4(west.x, west.y, 1f / TreeWells.WindowMetres, TreeWells.Debug ? 2 : 1));
            _wellOnShown = true;
            if (TreeWells.Debug)
            {
                var at = west;
                AsyncGPUReadback.Request(_wellMap, 0, r =>
                {
                    if (r.hasError) { UnityEngine.Debug.Log("[TreeWells] readback failed"); return; }
                    var data = r.GetData<ushort>();
                    int max = 0, any = 0;
                    for (int k = 0; k < data.Length; k++) { if (data[k] > max) max = data[k]; if (data[k] > 0) any++; }
                    UnityEngine.Debug.Log($"[TreeWells] window {at.x:F0},{at.y:F0}: {any} texels with a well, max {max / 65535f:F3}, {_treeCount} trees");
                });
            }
        }

        /// <summary>
        /// Redraws the core's crown map from the current trees, so the forest floor and the snow between trees follow a
        /// clearing (CL-05). The ring holds no edits (SH-06). One clear, one splat over every tree and one resolve.
        /// </summary>
        public void RedrawCrownCore()
        {
            if (_crownCore == null) return;
            DrawCrowns(_crownCore, _crownCoreRect, CrownCoreMetres);
        }

        RenderTexture CreateCrownMap(Rect area, float metres, string name)
        {
            int w = Mathf.Max(1, Mathf.CeilToInt(area.width / metres)), h = Mathf.Max(1, Mathf.CeilToInt(area.height / metres));
            var map = new RenderTexture(w, h, 0, GraphicsFormat.R8_UNorm)
            {
                name = name, enableRandomWrite = true, useMipMap = true, autoGenerateMips = false,
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear,
            };
            map.Create();
            return map;
        }

        void DrawCrowns(RenderTexture map, Rect area, float metres)
        {
            int w = map.width, h = map.height;
            int clear = _cull.FindKernel("CrownClear"), splat = _cull.FindKernel("CrownSplat"), resolve = _cull.FindKernel("CrownResolve");
            // One sum buffer, sized for the larger map, kept for redraws.
            if (_crownSum == null || _crownSum.count < w * h)
            {
                _crownSum?.Dispose();
                _crownSum = new GraphicsBuffer(GraphicsBuffer.Target.Structured, w * h, sizeof(uint));
            }
            _cull.SetVector("_CrownRect", new Vector4(area.xMin, area.yMin, metres, 0));
            _cull.SetInts("_CrownSize", w, h);
            _cull.SetInt("_TreeCount", _treeCount);
            _cull.SetBuffer(clear, "_CrownSum", _crownSum);
            _cull.SetBuffer(splat, "_CrownSum", _crownSum);
            _cull.SetBuffer(splat, "_Trees", _trees);
            _cull.SetBuffer(splat, "_CrownRadius", _crownRadiusBuffer);
            _cull.SetBuffer(resolve, "_CrownSum", _crownSum);
            _cull.SetTexture(resolve, "_CrownMap", map);
            _cull.Dispatch(clear, (w + 7) / 8, (h + 7) / 8, 1);
            _cull.Dispatch(splat, (_treeCount + 63) / 64, 1, 1);
            _cull.Dispatch(resolve, (w + 7) / 8, (h + 7) / 8, 1);
            map.GenerateMips();
        }

        public void Render(Camera camera)
        {
            if (_treeCount == 0 || camera == null) return;
            if (_windFrame != Time.frameCount)
            {
                _windFrame = Time.frameCount;
                Wind.Advance(Time.deltaTime);
                Shader.SetGlobalVector(ForestWind.WindId, Wind.ShaderValue);
                if (_windOn != Wind.Strength > 0)
                {
                    _windOn = Wind.Strength > 0;   // calm: no wind code at all
                    foreach (var m in _windMaterials)
                        if (_windOn) m.EnableKeyword("_WIND"); else m.DisableKeyword("_WIND");
                }
            }
            FollowWells(camera);
            GeometryUtility.CalculateFrustumPlanes(camera, _planeScratch);
            for (int i = 0; i < 6; i++) _planes[i] = new Vector4(_planeScratch[i].normal.x, _planeScratch[i].normal.y, _planeScratch[i].normal.z, _planeScratch[i].distance);
            _cull.SetInt("_TreeCount", _treeCount);
            _cull.SetInt("_CountSlots", _countSlots);
            _cull.SetInt("_DrawCount", _draws.Count);
            _cull.SetVectorArray("_Planes", _planes);
            _cull.SetVector("_CameraPosition", camera.transform.position);
            // Same measure as Unity's LODGroup: screen height fraction times the quality LOD bias.
            _cull.SetFloat("_ScreenScale", QualitySettings.lodBias / (2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad)));
            _cull.SetVector("_Transitions", LodTransitions);
            _cull.SetInt("_ForcedLod", ForcedLod);
            _cull.Dispatch(_clear, (_countSlots + 63) / 64, 1, 1);
            _cull.Dispatch(_cullKernel, (_treeCount + 63) / 64, 1, 1);
            _cull.Dispatch(_writeArgs, (_draws.Count + 63) / 64, 1, 1);
            for (int d = 0; d < _draws.Count; d++)
                Graphics.RenderMeshIndirect(_draws[d].Params, _draws[d].Mesh, _args, 1, d);
        }

        /// <summary>
        /// Reads back the last frame's visible trees per LOD and the triangles they drew (benchmarks). The
        /// callback runs a frame or two later, on the main thread.
        /// </summary>
        public void RequestLodCounts(Action<int[], double> done)
        {
            AsyncGPUReadback.Request(_counts, r =>
            {
                if (r.hasError) { done(new int[Lods], 0); return; }
                var data = r.GetData<uint>();
                var perLod = new int[Lods];
                double triangles = 0;
                for (int slot = 0; slot < data.Length; slot++)
                {
                    perLod[slot % Lods] += (int)data[slot];
                    triangles += data[slot] * _slotTriangles[slot];
                }
                done(perLod, triangles);
            });
        }

        public void Dispose()
        {
            foreach (var b in new[] { _trees, _nativeHeights, _reach, _prototypeStart, _visible, _counts, _args, _drawCounter, _crownRadiusBuffer, _crownSum, _wellShape, _wellMax }) b?.Dispose();
            if (_wellMap != null)
            {
                Shader.SetGlobalVector(TreeWells.RectId, Vector4.zero);
                _wellMap.Release();
                UnityEngine.Object.Destroy(_wellMap);
                _wellMap = null;
            }
            if (_crownCore != null)
            {
                Shader.SetGlobalVector(CrownParamsId, Vector4.zero);
                _crownCore.Release();
                _crownRing.Release();
                UnityEngine.Object.Destroy(_crownCore);
                UnityEngine.Object.Destroy(_crownRing);
                _crownCore = _crownRing = null;
            }
            foreach (var m in _materials) UnityEngine.Object.Destroy(m);
            _materials.Clear();
            _windMaterials.Clear();
        }
    }

    /// <summary>Draws a <see cref="ForestRenderer"/> every frame for the main camera and frees it with the resort.</summary>
    public sealed class ForestView : MonoBehaviour
    {
        public ForestRenderer Renderer;
        public Camera Camera;

        void LateUpdate() => Renderer?.Render(Camera != null ? Camera : Camera.main);

        void OnDestroy()
        {
            Renderer?.Dispose();
            Renderer = null;
        }
    }
}
