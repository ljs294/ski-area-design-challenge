using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MountainPlanner.Domain.Geo;
using MountainPlanner.Domain.Measure;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Persistence;
using MountainPlanner.Presentation;
using MountainPlanner.UI.Flow;
using MountainPlanner.World;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>What the opener is doing, for the loading status line (U6).</summary>
    public readonly struct OpenProgress
    {
        public readonly string Detail;
        public readonly float Fraction;

        public OpenProgress(string detail, float fraction)
        {
            Detail = detail;
            Fraction = fraction;
        }
    }

    /// <summary>What the forest needs: the tree library, the culling compute shader and the tree shader.</summary>
    public sealed class ForestAssets
    {
        public TreePrototypeSet Trees;
        /// <summary>Cliff shells (optional): the Cliff.shader material.</summary>
        public Material Cliff;
        /// <summary>The diorama base at the edge of the data (optional): the DioramaWall.shader material.</summary>
        public Material Edge;
        public ComputeShader Cull;
        public Shader Shader;
        /// <summary>Far trees (TreeImpostor.shader).</summary>
        public Shader ImpostorShader;
        public bool IsComplete => Trees != null && Cull != null && Shader != null && ImpostorShader != null && SystemInfo.supportsComputeShaders;
    }

    /// <summary>A resort on screen.</summary>
    public sealed class OpenedResort
    {
        public PackageManifest Manifest;
        public CacheManifest Cache;
        public GameObject Root;
        public Dictionary<(int, int), Terrain> Tiles;
        public ITerrainSurface Surface;
        public LocalFrame Frame;
        public GroundLayers Ground;
        public string PackageFolder;
        /// <summary>Holds the cache open while the area is on screen (task P2-04): no game deletes it meanwhile. Dispose when closing.</summary>
        public IDisposable CacheLease;
        /// <summary>The ring (local x/z): where the downloaded data ends and the diorama walls stand.</summary>
        public Rect Ring;
        /// <summary>The core (local x/z): the site square inside the ring.</summary>
        public Rect Core;
        /// <summary>The top of the diorama's plinth (local y): the lowest the camera may go off the terrain.</summary>
        public float PlinthTop;
        /// <summary>Task 10's seams: the snow-depth field and the water's surface state, and their upload to the GPU.</summary>
        public SurfaceStates States;
        /// <summary>Completes when every tile's ground cover is painted (it streams in after the terrain is playable).</summary>
        public Task CoverReady = Task.CompletedTask;
        public double CoverSeconds;
        /// <summary>When the natural snowpack (task 12b) was in the snow-depth field, seconds after opening began.</summary>
        public double SnowpackSeconds;
        /// <summary>Contour labels (task 12b.2), by <see cref="UnitSystem"/>: every 200 ft, or every 50 m. Empty until the snowpack pass ends.</summary>
        public ContourLabel[][] ContourLabels = { Array.Empty<ContourLabel>(), Array.Empty<ContourLabel>() };
        public long TreesPlanted;
        /// <summary>The forest's instances as uploaded (task P3-05: terrain edits update them by range), each tile's together.</summary>
        public ForestInstance[] TreeInstances;
        /// <summary>Each tile's first instance and count in <see cref="TreeInstances"/>.</summary>
        public Dictionary<(int, int), (int Start, int Count)> TreeRanges;
        public ForestRenderer Forest;
        /// <summary>The snowpack's inputs (8 m cells over the ring), kept for terrain edits to rebuild the snow.</summary>
        public float[] SnowElevation, SnowCanopy;
        /// <summary>SN-01 v2 (task 4.07 PR A2): the 8 m cells' mean heights (mm) and canopy (0–255) as downloaded, for terrain
        /// edits to patch the snow's inputs from.</summary>
        public int[] SnowMm;
        public byte[] SnowCanopyBytes;
        /// <summary>
        /// The snow's static inputs (task 4.07 PR A2), built after the snowpack from the downloaded heights (the skyline is the
        /// slow part); terrain edits patch this copy in place and the worker gets clones. Null until <see cref="SnowTerrainReady"/>
        /// ends (or for good if the build failed).
        /// </summary>
        public SnowTerrain SnowTerrain;
        /// <summary>The snow's inputs' build, once the snowpack has landed (null before).</summary>
        public Task SnowTerrainReady;
        /// <summary>
        /// WX-35's base and summit (ft) from the downloaded heights over the core (10th and 95th percentiles, as the weather
        /// build takes them), set with the snowpack before any terrain edit: the typical mountain's reference points (task
        /// 4.05). 0 until then.
        /// </summary>
        public int WeatherBaseFeet, WeatherSummitFeet;
        /// <summary>
        /// WX-35's static inputs (task 4.05 PR B2), built with the snowpack from the same downloaded heights, before any terrain
        /// edit: the weather over the map. Null until then.
        /// </summary>
        public MountainPlanner.Domain.Weather.WeatherTerrain WeatherTerrain;
        /// <summary>LK-01 v2's water bodies (task 4.09), built with the snowpack on the same grid. Null until then.</summary>
        public MountainPlanner.Domain.Water.WaterBodyTable WaterBodies;
        public long CliffTriangles;
        /// <summary>Each cache tile's cliff shell, for terrain edits to trim where the ground moves.</summary>
        public readonly System.Collections.Generic.Dictionary<(int, int), CliffShells.Placed> Cliffs = new System.Collections.Generic.Dictionary<(int, int), CliffShells.Placed>();
        public Material CliffMaterial;
        /// <summary>The diorama walls (their snow cap follows the Snow layer).</summary>
        public Material EdgeMaterial;
        public double ForestSeconds;
        public double Seconds;
    }

    /// <summary>
    /// Opens a downloaded resort from disk (0.3 §4.3 step 4; task 06). No network: everything comes from
    /// the package. Heights decode on worker threads while the main thread creates a few Terrain tiles
    /// per frame, so the window stays responsive and the status line keeps moving.
    /// </summary>
    public static class ResortOpener
    {
        public const int TilesPerFrame = 4;

        /// <param name="readOnly">
        /// A package built into the game (task P2-03): opened without writing a byte. It takes no cache lease (nothing
        /// can delete it) and its cache must already be current, since it can't be built in place.
        /// </param>
        /// <param name="load">The stage-by-stage record the loading box shows (task P2-03.1); written on the main thread.</param>
        public static async Task<OpenedResort> OpenAsync(string packageFolder, Transform parent, TerrainDetail detail,
                                                         IProgress<OpenProgress> progress, CancellationToken ct = default, Material material = null,
                                                         ForestAssets forest = null, bool readOnly = false, LoadProgress load = null)
        {
            var clock = Stopwatch.StartNew();
            progress?.Report(new OpenProgress("Opening: reading the package", 0));
            load?.Begin(LoadStage.Package);
            // Held from the start, so no game (another branch's included) deletes this cache while it opens or shows.
            var lease = readOnly ? null : await Task.Run(() => TerrainCache.Hold(packageFolder), ct);
            try { return await OpenHeldAsync(packageFolder, parent, detail, progress, ct, material, forest, clock, lease, load); }
            catch
            {
                lease?.Dispose();
                throw;
            }
        }

        static async Task<OpenedResort> OpenHeldAsync(string packageFolder, Transform parent, TerrainDetail detail, IProgress<OpenProgress> progress,
                                                      CancellationToken ct, Material material, ForestAssets forest, Stopwatch clock, IDisposable lease, LoadProgress load)
        {
            var manifest = await Task.Run(() => ResortPackage.ReadManifest(packageFolder), ct);

            bool current = await Task.Run(() => TerrainCache.IsCurrent(packageFolder, manifest), ct);
            if (!current && lease == null) throw new System.IO.InvalidDataException(BundledAreas.StaleCache);
            load?.End(LoadStage.Package);
            if (current) load?.Skip(LoadStage.Preparing);
            else
            {
                // The build reports from many threads; this Progress was made here, so its reports come back on the main thread.
                load?.Begin(LoadStage.Preparing);
                var tileProgress = new Progress<CacheProgress>(p =>
                {
                    progress?.Report(new OpenProgress($"Preparing terrain: tile {p.Tile} of {p.Tiles}", 0.5f * p.Tile / p.Tiles));
                    load?.Advance(LoadStage.Preparing, p.Tile, p.Tiles);
                });
                await Task.Run(() => TerrainCache.Build(packageFolder, manifest, tileProgress, ct, new BurstForestPlanter()), ct);   // the forest grows with Burst
                load?.End(LoadStage.Preparing);
            }
            var cache = await Task.Run(() => TerrainCache.ReadManifest(packageFolder), ct);
            load?.Begin(LoadStage.Terrain, cache.Tiles.Count);
            var frame = new LocalFrame(new AlbersPoint(manifest.Site.CentreX, manifest.Site.CentreY));

            var root = new GameObject($"Resort: {manifest.Site.Name}");
            if (parent != null) root.transform.SetParent(parent, false);
            var ground = new GroundLayers();
            var ringBox = SiteSquare.Create(frame.Origin, manifest.Site.SizeMetres / 1000.0).Ring;
            var (rw, rs) = frame.ToLocal(new AlbersPoint(ringBox.West, ringBox.South));
            var ringRect = new Rect((float)rw, (float)rs, (float)ringBox.Width, (float)ringBox.Height);
            var coreBox = SiteSquare.Create(frame.Origin, manifest.Site.SizeMetres / 1000.0).Core;
            var (cw, cs) = frame.ToLocal(new AlbersPoint(coreBox.West, coreBox.South));
            var coreRect = new Rect((float)cw, (float)cs, (float)coreBox.Width, (float)coreBox.Height);
            if (TerrainTiles.UsesMountainShader(material))
            {
                material = new Material(material) { name = material.name + " (" + manifest.Site.Name + ")" };
                ground.Configure(material, ringRect);
                ground.SetElevationRange((float)cache.HeightMin, (float)(cache.HeightMin + cache.HeightRange));
            }
            // Tiles start with just the snow layer (all a fresh tile shows); the ground layers join when its
            // cover is painted. Six layers per tile up front added about half a second to opening.
            var layers = new[] { ground.Layers[0] };
            var tiles = new Dictionary<(int, int), Terrain>();

            // Decode every tile on worker threads (in order of distance from the centre, so the view fills in
            // from the middle); create Terrains on the main thread as they become ready.
            var order = cache.Tiles.OrderBy(t => Distance(t, cache, frame)).ToList();
            var decoded = order.Select(t => Task.Run(() => TerrainTiles.LoadHeights(packageFolder, t), ct)).ToList();
            // Cover decodes alongside; it's painted after the terrain is up (snow is layer 0, so tiles already read as snow).
            var covers = order.Select(t => Task.Run(() => SplatTexels.Load(packageFolder, t), ct)).ToList();
            List<Task<ForestInstance[]>> forests = null;
            if (forest != null && forest.IsComplete)
            {
                float[] nativeHeights = forest.Trees.NativeHeights;
                float tileMetres = (float)cache.TileMetres, heightMin = (float)cache.HeightMin, heightRange = (float)cache.HeightRange;
                forests = order.Select((t, i) =>
                {
                    var (ox, oz) = frame.ToLocal(new AlbersPoint(t.West, t.North - cache.TileMetres));
                    var origin = new Vector3((float)ox, 0, (float)oz);
                    var heightsTask = decoded[i];
                    return Task.Run(async () => ForestInstance.Decode(TerrainCache.ReadTrees(packageFolder, t), nativeHeights,
                                                                      await heightsTask.ConfigureAwait(false), origin, tileMetres, heightMin, heightRange), ct);
                }).ToList();
            }
            List<Task<CliffShells.Prepared>> cliffTasks = null;
            if (forest != null && forest.Cliff != null)
                cliffTasks = order.Select(t => Task.Run(() => CliffShells.Prepare(TerrainCache.ReadCliffs(packageFolder, t)), ct)).ToList();
            float start = current ? 0 : 0.5f;   // a first open spent the first half building the cache
            double waited = 0, created = 0;
            var part = Stopwatch.StartNew();
            for (int n = 0; n < order.Count; n++)
            {
                part.Restart();
                float[,] heights = await decoded[n];
                waited += part.Elapsed.TotalSeconds;
                part.Restart();
                var tile = order[n];
                tiles[(tile.Column, tile.Row)] = TerrainTiles.Create(root.transform, cache, tile, heights, frame, material, layers, detail, TerrainTiles.UnpaintedSplatResolution);
                created += part.Elapsed.TotalSeconds;
                progress?.Report(new OpenProgress($"Opening terrain: tile {n + 1} of {order.Count}", start + (1 - start) * (n + 1) / order.Count));
                load?.Advance(LoadStage.Terrain, n + 1);
                if ((n + 1) % TilesPerFrame == 0) await Task.Yield();
            }
            TerrainTiles.ConnectNeighbours(tiles);
            if (ground.ShellMaterial != null)
            {
                // Task 4.07 PR A3 round 3: the snow shell over every tile, on the tile's own data, linked as the tiles are.
                var shells = new Dictionary<(int, int), Terrain>(tiles.Count);
                foreach (var kv in tiles) shells[kv.Key] = TerrainTiles.CreateShell(kv.Value, ground.ShellMaterial, detail, ground.SnowOn);
                TerrainTiles.ConnectNeighbours(shells);
                ground.ShellTiles = tiles.Values;
            }
            UnityEngine.Debug.Log($"[ResortOpener] {order.Count} tiles: waiting for decode {waited:F2} s, creating terrains {created:F2} s " +
                                  $"(setup {TerrainTiles.ProfileSetup:F2}, heights {TerrainTiles.ProfileSetHeights:F2}, sync {TerrainTiles.ProfileSync:F2}), total {clock.Elapsed.TotalSeconds:F2} s");

            var first = cache.Tiles.OrderBy(t => t.Row).ThenBy(t => t.Column).First();
            var (tw, tn) = frame.ToLocal(new AlbersPoint(first.West, first.North));
            var surface = new UnityTerrainSurface(tiles, (float)tw, (float)tn, (float)cache.TileMetres, ringRect);
            progress?.Report(new OpenProgress("Ready", 1));
            var resort = new OpenedResort
            {
                Manifest = manifest, Cache = cache, Root = root, Tiles = tiles, Surface = surface, Frame = frame, Seconds = clock.Elapsed.TotalSeconds,
                Ground = ground, PackageFolder = packageFolder, CacheLease = lease,
                Ring = ringRect, Core = coreRect, PlinthTop = (float)cache.HeightMin - DioramaBase.BaseDepth, States = new SurfaceStates(ringRect),
            };
            surface.Snow = resort.States;   // task 4.07 PR A3: SurfaceAt stands on the snow shell
            resort.States.Earth = surface.HeightAt;   // task 4.08 PR C-a: the smoothing's twin reads the earth
            if (forest?.Edge != null)
            {
                // Sampled a few centimetres inside the cut, where the terrain has data on every side.
                float Edge(float x, float z) => surface.HeightAt(Mathf.Clamp(x, ringRect.xMin + 0.05f, ringRect.xMax - 0.05f),
                                                                 Mathf.Clamp(z, ringRect.yMin + 0.05f, ringRect.yMax - 0.05f));
                resort.EdgeMaterial = DioramaBase.Create(root.transform, ringRect, Edge, (float)cache.HeightMin - DioramaBase.BaseDepth, forest.Edge).Walls;
            }
            load?.End(LoadStage.Terrain);
            // The natural snowpack (task 12b) from the heights and cover already decoded, on a worker thread.
            var states = resort.States;
            double convergence = manifest.Crs.GridConvergenceDegrees;
            var snowpack = Task.Run(async () => BuildSnowpack(order, await Task.WhenAll(decoded).ConfigureAwait(false),
                                                                await Task.WhenAll(covers).ConfigureAwait(false), cache, frame, ringRect,
                                                                states.Snow.Width, states.Snow.Height, convergence, coreRect), ct);
            resort.CoverReady = PaintCoverAsync(resort, order, covers, cliffTasks, forests, forest, clock, ct, snowpack, load);
            return resort;
        }

        /// <summary>Paints each tile's ground cover, nearest first, a few tiles per frame.</summary>
        static async Task PaintCoverAsync(OpenedResort resort, List<CacheTile> order, List<Task<SplatTexels>> covers, List<Task<CliffShells.Prepared>> cliffTasks,
                                          List<Task<ForestInstance[]>> forests, ForestAssets forest,
                                          Stopwatch clock, CancellationToken ct, Task<(float[] Depths, ContourLabel[][] Labels, float[] Elevation, float[] Canopy, MountainPlanner.Domain.Weather.WeatherTerrain Weather, MountainPlanner.Domain.Water.WaterBodyTable Water, int[] Mm, byte[] CanopyBytes)> snowpack, LoadProgress load)
        {
            load?.Begin(LoadStage.GroundCover, order.Count);
            for (int n = 0; n < order.Count; n++)
            {
                var splat = await covers[n];
                ct.ThrowIfCancellationRequested();
                if (resort.Root == null) return; // closed meanwhile
                var terrain = resort.Tiles[(order[n].Column, order[n].Row)];
                terrain.terrainData.terrainLayers = resort.Ground.Layers;
                TerrainTiles.ApplySplat(terrain.terrainData, splat);
                TerrainTiles.BindSplat(terrain);
                load?.Advance(LoadStage.GroundCover, n + 1);
                if ((n + 1) % TilesPerFrame == 0) await Task.Yield();
            }
            load?.End(LoadStage.GroundCover);
            resort.CoverSeconds = clock.Elapsed.TotalSeconds;
            UnityEngine.Debug.Log($"[ResortOpener] ground cover painted at {resort.CoverSeconds:F2} s");

            // The snowpack replaces the opening 12 in; SurfaceStates.Sync uploads it once.
            load?.Begin(LoadStage.Snowpack);
            var (depths, labels, snowElevation, snowCanopy, weatherTerrain, water, snowMm, canopyBytes) = await snowpack;
            if (resort.Root == null) return;
            resort.States.Snow.CopyFrom(depths);
            resort.ContourLabels = labels;
            resort.SnowElevation = snowElevation;
            resort.SnowCanopy = snowCanopy;
            resort.SnowMm = snowMm;
            resort.SnowCanopyBytes = canopyBytes;
            int snowWidth = resort.States.Snow.Width, snowDepth = resort.States.Snow.Height;
            resort.SnowTerrainReady = PublishSnowTerrain(resort, Task.Run(() => BuildSnowTerrain(snowMm, canopyBytes, snowWidth, snowDepth, weatherTerrain,
                                                                                                MountainPlanner.Simulation.Pacing.Default), ct));
            resort.WeatherTerrain = weatherTerrain;
            resort.WaterBodies = water;
            (resort.WeatherBaseFeet, resort.WeatherSummitFeet) = CoreReferenceFeet(snowElevation, resort.States.Snow.Width, resort.Ring, resort.Core);
            resort.SnowpackSeconds = clock.Elapsed.TotalSeconds;
            load?.End(LoadStage.Snowpack);
            UnityEngine.Debug.Log($"[ResortOpener] snowpack in the snow-depth field at {resort.SnowpackSeconds:F2} s");

            // Cliff shells: the rock volume the heightmap can't hold.
            if (cliffTasks == null) load?.Skip(LoadStage.Cliffs);
            else
            {
                resort.CliffMaterial = forest.Cliff;
                load?.Begin(LoadStage.Cliffs, order.Sum(t => (long)t.CliffTriangles));
                long triangles = 0;
                for (int n = 0; n < order.Count; n++)
                {
                    var shell = await cliffTasks[n];
                    if (resort.Root == null) return;
                    if (shell == null) continue;
                    var tile = order[n];
                    var (ox, oz) = resort.Frame.ToLocal(new AlbersPoint(tile.West, tile.North - resort.Cache.TileMetres));
                    resort.Cliffs[(tile.Column, tile.Row)] =
                        CliffShells.Place(resort.Root.transform, $"Cliffs t{tile.Column}_{tile.Row}", new Vector3((float)ox, 0, (float)oz), shell, forest.Cliff);
                    triangles += shell.Indices.Length / 3;
                    load?.Advance(LoadStage.Cliffs, triangles);
                    if (n % TilesPerFrame == 0) await Task.Yield();
                }
                resort.CliffTriangles = triangles;
                load?.End(LoadStage.Cliffs);
                UnityEngine.Debug.Log($"[ResortOpener] cliff shells ({triangles:N0} triangles) at {clock.Elapsed.TotalSeconds:F2} s");
            }
            if (forests == null)
            {
                load?.Skip(LoadStage.Forest);
                return;
            }

            // Then the forest: every tile's trees go into one GPU buffer (ForestRenderer). The tiles are awaited one by one,
            // nearest first, so the count of trees rises as they come in.
            load?.Begin(LoadStage.Forest, order.Sum(t => (long)t.TreeCount));
            var all = new ForestInstance[forests.Count][];
            var ranges = new Dictionary<(int, int), (int Start, int Count)>();
            long trees = 0;
            for (int n = 0; n < forests.Count; n++)
            {
                all[n] = await forests[n];
                ranges[(order[n].Column, order[n].Row)] = ((int)trees, all[n].Length);
                trees += all[n].Length;
                load?.Advance(LoadStage.Forest, trees);
            }
            ct.ThrowIfCancellationRequested();
            if (resort.Root == null) return;
            var instances = await Task.Run(() => all.SelectMany(a => a).ToArray(), ct);
            var renderer = new ForestRenderer(forest.Trees, instances, forest.Cull, forest.Shader, forest.ImpostorShader);
            renderer.BuildCrownMap(resort.Core, resort.Ring);   // the forest floor under the crowns (P2-09)
            var view = resort.Root.AddComponent<ForestView>();
            view.Renderer = renderer;
            resort.TreesPlanted = instances.Length;
            resort.TreeInstances = instances;
            resort.TreeRanges = ranges;
            resort.Forest = renderer;
            resort.ForestSeconds = clock.Elapsed.TotalSeconds;
            load?.End(LoadStage.Forest);
            UnityEngine.Debug.Log($"[ResortOpener] {instances.Length:N0} trees planted at {resort.ForestSeconds:F2} s ({renderer.DrawCount} indirect draws)");
        }

        /// <summary>WX-35's reference points from the 8 m elevations, over the cells whose centres are in the core.</summary>
        static (int, int) CoreReferenceFeet(float[] elevation, int width, Rect ring, Rect core)
        {
            if (elevation == null || width <= 0) return (0, 0);
            const float cell = SurfaceStates.CellMetres;
            int depth = elevation.Length / width;
            var inside = new List<float>();
            for (int j = 0; j < depth; j++)
            {
                float z = ring.yMin + (j + 0.5f) * cell;
                if (z < core.yMin || z > core.yMax) continue;
                for (int i = 0; i < width; i++)
                {
                    float x = ring.xMin + (i + 0.5f) * cell;
                    if (x >= core.xMin && x <= core.xMax) inside.Add(elevation[j * width + i]);
                }
            }
            return MountainPlanner.Acquisition.Weather.WeatherFetch.ReferenceFeet(inside.ToArray());
        }

        /// <summary>The snow's inputs onto the resort on the main thread (the edit pipeline patches them there).</summary>
        static async Task PublishSnowTerrain(OpenedResort resort, Task<SnowTerrain> build)
        {
            SnowTerrain t;
            try { t = await build; }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                UnityEngine.Debug.LogException(e);   // the area plays the static snowpack
                return;
            }
            if (resort.Root == null) return;
            resort.SnowTerrain = t;
        }

        /// <summary>
        /// SN-01 v2's inputs (task 4.07 PR A2) from the cells' mean heights and canopy as downloaded, against the weather's terrain
        /// built from the same heights: the shapes and bins at once, the skyline in bands of lattice rows on every core (each row
        /// is its own, so any split gives the same bytes). <paramref name="pacing"/> is the world's (the app plays the default).
        /// </summary>
        internal static SnowTerrain BuildSnowTerrain(int[] mm, byte[] canopy, int width, int depth, MountainPlanner.Domain.Weather.WeatherTerrain weather,
                                                     MountainPlanner.Simulation.Pacing pacing)
        {
            var clock = Stopwatch.StartNew();
            var t = SnowTerrain.Build(width, depth, mm, canopy, weather, (int[])pacing.WindExposure.Clone(), horizon: false);
            double shapes = clock.Elapsed.TotalMilliseconds;
            int bands = Math.Max(1, Math.Min(16, Environment.ProcessorCount)), rows = t.LatticeDepth;
            Parallel.For(0, bands, b => t.BuildHorizonRows(mm, rows * b / bands, rows * (b + 1) / bands));
            t.Rehash();
            UnityEngine.Debug.Log($"[ResortOpener] snow's static inputs: {width}×{depth} cells, shapes {shapes:F0} ms, skyline {clock.Elapsed.TotalMilliseconds - shapes:F0} ms " +
                                  $"on {bands} threads, hash {t.Hash:X16}");
            return t;
        }

        /// <summary>
        /// The natural snowpack over the snow-depth field's cells (8 m over the ring): each cell's elevation and canopy
        /// share (the forest-floor weight of the bare ground cover) from the tile under its centre, then
        /// <see cref="Snowpack.Compute"/>. Cells no tile covers have no data and get the valley depth. The same
        /// elevations place the contour labels for both unit systems (task 12b.2). SN-01 v2 (task 4.07 PR A2): the same tiles
        /// also give each cell the mean of its posts and canopy texels (<see cref="SurfaceSampler"/>), which the weather's and the
        /// snow's inputs read; the static snowpack and the labels keep the nearest post.
        /// </summary>
        static (float[] Depths, ContourLabel[][] Labels, float[] Elevation, float[] Canopy, MountainPlanner.Domain.Weather.WeatherTerrain Weather, MountainPlanner.Domain.Water.WaterBodyTable Water, int[] Mm, byte[] CanopyBytes) BuildSnowpack(List<CacheTile> order, float[][,] heights, SplatTexels[] covers, CacheManifest cache, LocalFrame frame,
                                     Rect ring, int width, int depth, double convergence, Rect core)
        {
            const float cell = SurfaceStates.CellMetres;
            var elevation = new float[width * depth];
            var canopy = new float[width * depth];
            // Task 4.09: each cell's water share, the integer mean of the splat's water texels whose centres fall in the cell
            // (a cell on a tile edge sums both tiles' texels), for the water-body map.
            var waterSum = new int[width * depth];
            var waterCount = new int[width * depth];
            for (int k = 0; k < elevation.Length; k++) elevation[k] = float.NaN;
            float tileMetres = (float)cache.TileMetres;
            var sampler = new SurfaceSampler(width, depth);
            var present = new HashSet<(int, int)>();
            foreach (var t in order) present.Add((t.Column, t.Row));
            for (int n = 0; n < order.Count; n++)
            {
                var tile = order[n];
                var (ox, oz) = frame.ToLocal(new AlbersPoint(tile.West, tile.North - cache.TileMetres));
                float[,] h = heights[n];
                int res = h.GetLength(0);
                var cover = covers[n];
                {
                    // SN-01 v2: the mean of every post and texel in a cell (a row number grows south, so the north tile is row − 1).
                    var (westMm, southMm, tileMm) = SnowTileMm(ox, oz, ring, cache.TileMetres);
                    bool lastEast = !present.Contains((tile.Column + 1, tile.Row)), lastNorth = !present.Contains((tile.Column, tile.Row - 1));
                    sampler.AddPosts(new Presentation.Edits.SnowSamples.Posts(h, cache.HeightMin, cache.HeightRange), westMm, southMm, tileMm, lastEast, lastNorth, 0, 0, width, depth);
                    sampler.AddCanopy(new Presentation.Edits.SnowSamples.Canopy(cover.Textures[0], cover.Resolution, 4, 1), westMm, southMm, tileMm, lastEast, lastNorth, 0, 0, width, depth);
                }
                int i0 = Mathf.Max(0, Mathf.CeilToInt(((float)ox - ring.xMin) / cell - 0.5f)), i1 = Mathf.Min(width, Mathf.CeilToInt(((float)ox + tileMetres - ring.xMin) / cell - 0.5f));
                int j0 = Mathf.Max(0, Mathf.CeilToInt(((float)oz - ring.yMin) / cell - 0.5f)), j1 = Mathf.Min(depth, Mathf.CeilToInt(((float)oz + tileMetres - ring.yMin) / cell - 0.5f));
                for (int j = j0; j < j1; j++)
                    for (int i = i0; i < i1; i++)
                    {
                        // Fractions across the tile: east, and north (Unity's rows and the splat's run south to north).
                        float u = (ring.xMin + (i + 0.5f) * cell - (float)ox) / tileMetres, v = (ring.yMin + (j + 0.5f) * cell - (float)oz) / tileMetres;
                        int col = Mathf.Clamp(Mathf.RoundToInt(u * (res - 1)), 0, res - 1), row = Mathf.Clamp(Mathf.RoundToInt(v * (res - 1)), 0, res - 1);
                        elevation[j * width + i] = (float)(cache.HeightMin + h[row, col] * cache.HeightRange);
                        int c = cover.Resolution;
                        int ci = Mathf.Clamp(Mathf.RoundToInt(u * (c - 1)), 0, c - 1), cj = Mathf.Clamp(Mathf.RoundToInt(v * (c - 1)), 0, c - 1);
                        canopy[j * width + i] = cover.Textures[0][(cj * c + ci) * 4 + 1] / 255f;
                    }
                // The water texels: texel t of a tile sits at t / (c - 1) across it (the mapping above), so each lands in one cell.
                {
                    int c = cover.Resolution;
                    byte[] water = cover.Textures[1];
                    for (int tj = 0; tj < c; tj++)
                    {
                        float z = (float)oz + tj * tileMetres / (c - 1);
                        int j = Mathf.FloorToInt((z - ring.yMin) / cell);
                        if (j < 0 || j >= depth) continue;
                        for (int ti = 0; ti < c; ti++)
                        {
                            float x = (float)ox + ti * tileMetres / (c - 1);
                            int i = Mathf.FloorToInt((x - ring.xMin) / cell);
                            if (i < 0 || i >= width) continue;
                            waterSum[j * width + i] += water[(tj * c + ti) * 4 + 1];
                            waterCount[j * width + i]++;
                        }
                    }
                }
            }
            var result = new float[width * depth];
            Snowpack.Compute(width, depth, cell, elevation, canopy, convergence, result);
            // A one-line summary for the log: the range, the mean and the share too thin to cover the ground.
            double sum = 0, max = 0;
            int thin = 0;
            foreach (float d in result)
            {
                sum += d;
                if (d > max) max = d;
                if (d < SurfaceStates.FullCoverMetres) thin++;
            }
            UnityEngine.Debug.Log($"[ResortOpener] snowpack: mean {sum / result.Length:F2} m, deepest {max:F2} m, {100.0 * thin / result.Length:F1}% thinner than {SurfaceStates.FullCoverMetres * 100:F0} cm");
            var labels = new ContourLabel[2][];
            foreach (var units in new[] { UnitSystem.Imperial, UnitSystem.Metric })
                labels[(int)units] = ContourLabels.Place(width, depth, cell, ring.xMin, ring.yMin, elevation, units);
            UnityEngine.Debug.Log($"[ResortOpener] contour labels: {labels[0].Length:N0} (200 ft), {labels[1].Length:N0} (50 m)");
            var mm = new int[width * depth];
            var canopyBytes = new byte[width * depth];
            sampler.Heights(mm);
            sampler.Canopy(canopyBytes);
            var meanFeet = new int[mm.Length];
            for (int k = 0; k < mm.Length; k++) meanFeet[k] = mm[k] == SurfaceSampler.NoData ? int.MinValue : (int)System.Math.Round(mm[k] / 304.8);
            var weather = BuildWeatherTerrain(meanFeet, width, depth, ring, core, convergence, MountainPlanner.Simulation.Pacing.Default);
            return (result, labels, elevation, canopy, weather, BuildWaterBodies(elevation, waterSum, waterCount, width, depth, ring, MountainPlanner.Simulation.Pacing.Default),
                    mm, canopyBytes);
        }

        /// <summary>A tile's south-west corner from the ring's (mm) and its side, as the snow's sampler takes them; the edit
        /// pipeline works them out the same way.</summary>
        public static (long West, long South, long Side) SnowTileMm(double ox, double oz, Rect ring, double tileMetres) =>
            Presentation.Edits.SnowSamples.TileMm(ox, oz, ring.xMin, ring.yMin, tileMetres);

        /// <summary>
        /// LK-01 v2's water-body map (task 4.09) from the cells' water shares and the downloaded heights (whole ft), on the same
        /// grid and origin as the weather's static inputs. <paramref name="pacing"/> is the world's (the app plays the default).
        /// </summary>
        internal static MountainPlanner.Domain.Water.WaterBodyTable BuildWaterBodies(float[] elevation, int[] waterSum, int[] waterCount, int width, int depth, Rect ring,
                                                                                     MountainPlanner.Simulation.Pacing pacing)
        {
            var clock = Stopwatch.StartNew();
            var feet = new int[elevation.Length];
            var share = new byte[elevation.Length];
            for (int k = 0; k < feet.Length; k++)
            {
                feet[k] = float.IsNaN(elevation[k]) ? int.MinValue : (int)System.Math.Round(elevation[k] / 0.3048);
                share[k] = waterCount[k] == 0 ? (byte)0 : (byte)((waterSum[k] + waterCount[k] / 2) / waterCount[k]);
            }
            int originX = (int)System.Math.Round(ring.xMin * 1000.0), originY = (int)System.Math.Round(ring.yMin * 1000.0);
            var table = MountainPlanner.Domain.Water.WaterBodyTable.Build(width, depth, share, feet, originX, originY, MountainPlanner.Simulation.SimWater.Tuning(pacing));
            int lakes = table.Count - 1, clipped = 0;
            for (int b = 1; b < table.Count; b++) if (table[b].Clipped) clipped++;
            UnityEngine.Debug.Log($"[ResortOpener] water bodies: {lakes} lakes ({clipped} cut by the ring), streams {table[0].Cells:N0} cells, hash {table.Hash:X16}, in {clock.Elapsed.TotalMilliseconds:F0} ms");
            return table;
        }

        /// <summary>
        /// WX-35's static inputs (task 4.05 PR B2) from the 8 m elevations as downloaded (this runs before any terrain edit can
        /// touch them), in whole feet. The design's frame and the ring's local frame share the site's centre as origin.
        /// <paramref name="convergence"/> is the grid's (degrees, grid north clockwise to true north): the weather's winds are
        /// true. <paramref name="pacing"/> is the world's (the app plays one).
        /// </summary>
        internal static MountainPlanner.Domain.Weather.WeatherTerrain BuildWeatherTerrain(float[] elevation, int width, int depth, Rect ring, Rect core,
                                                                                          double convergence, MountainPlanner.Simulation.Pacing pacing)
        {
            var feet = new int[elevation.Length];
            for (int k = 0; k < feet.Length; k++) feet[k] = float.IsNaN(elevation[k]) ? int.MinValue : (int)System.Math.Round(elevation[k] / 0.3048);
            return BuildWeatherTerrain(feet, width, depth, ring, core, convergence, pacing);
        }

        /// <summary>As above from whole feet (<see cref="int.MinValue"/> where none): SN-01 v2's cell means (task 4.07 PR A2).</summary>
        internal static MountainPlanner.Domain.Weather.WeatherTerrain BuildWeatherTerrain(int[] feet, int width, int depth, Rect ring, Rect core,
                                                                                          double convergence, MountainPlanner.Simulation.Pacing pacing)
        {
            var clock = Stopwatch.StartNew();
            const float cell = SurfaceStates.CellMetres;
            int Col(float x) => Mathf.Clamp(Mathf.CeilToInt((x - ring.xMin) / cell - 0.5f), 0, width);
            int Row(float z) => Mathf.Clamp(Mathf.CeilToInt((z - ring.yMin) / cell - 0.5f), 0, depth);
            int originX = (int)System.Math.Round(ring.xMin * 1000.0), originY = (int)System.Math.Round(ring.yMin * 1000.0);
            int ri = Mathf.Clamp(Mathf.FloorToInt(-ring.xMin / cell), 0, width - 1), rj = Mathf.Clamp(Mathf.FloorToInt(-ring.yMin / cell), 0, depth - 1);
            var terrain = MountainPlanner.Domain.Weather.WeatherTerrain.Build(width, depth, feet, originX, originY,
                (Col(core.xMin), Row(core.yMin), Col(core.xMax), Row(core.yMax)), rj * width + ri,
                MountainPlanner.Simulation.SimWeather.TerrainTuning(pacing), (int)System.Math.Round(convergence * 10));
            UnityEngine.Debug.Log($"[ResortOpener] weather's static inputs: {width}×{depth} cells, hvf_ref {terrain.HvfRefFeet} ft, convergence {convergence:F1}°, " +
                                  $"hash {terrain.Hash:X16}, in {clock.Elapsed.TotalMilliseconds:F0} ms");
            return terrain;
        }

        static double Distance(CacheTile t, CacheManifest cache, LocalFrame frame)
        {
            var (x, z) = frame.ToLocal(new AlbersPoint(t.West + cache.TileMetres / 2, t.North - cache.TileMetres / 2));
            return x * x + z * z;
        }
    }
}
