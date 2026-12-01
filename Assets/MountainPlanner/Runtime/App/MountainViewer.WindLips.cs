using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Persistence;
using MountainPlanner.Presentation;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.08 PR C-c: the wind lips and cornices. Once a resort's snowpack (its canopy) and weather are in, a worker finds the
    /// lee crests over the core and <see cref="LipReachMetres"/> round it (as the cliff shells reach) from the package's own
    /// heights, and builds the cornice meshes; then the lip map goes up, the cornices go under the resort, and the terrain
    /// edits cut both where built work stands.
    /// <para>Developer switches: <c>-windlips off</c> draws the snow without them (the review's A/B); <c>-lipsdebug</c> shows
    /// the lip map in false colour and logs the crests found.</para>
    /// </summary>
    public sealed partial class MountainViewer
    {
        /// <summary>How far past the core the crests are found (m).</summary>
        const float LipReachMetres = 1000;

        public Shader CorniceShader;

        Task<(LeeCrests Crests, List<Cornices.Chunk> Chunks, double Seconds)> _lipsTask;
        WindLips _lips;
        Func<LeeCrests.Point, string> _lipsExplain;   // the worker's terrain, for the review log's score parts
        List<GameObject> _cornices;
        Material _corniceMaterial;
        object _lipsFor;
        object _lipsAttachedTo;

        /// <summary>The lips are up (or won't be): the review's pictures wait for this.</summary>
        bool WindLipsSettled => _lips != null || (_lipsTask != null && _lipsTask.IsCompleted && _lipsTask.Result.Crests == null);

        void ReadWindLipArguments(string[] args)
        {
            int lips = Array.IndexOf(args, "-windlips");
            if (lips >= 0 && lips + 1 < args.Length && args[lips + 1] == "off") WindLips.SetOn(false);
            if (Array.IndexOf(args, "-lipsdebug") >= 0) WindLips.Debug = true;
        }

        void UpdateWindLips()
        {
            if (_resort == null) return;
            if (!ReferenceEquals(_lipsFor, _resort))
            {
                DropWindLips();
                _lipsFor = _resort;
            }
            if (_lips != null)
            {
                var pipeline = _edits?.Pipeline;
                if (pipeline != null && !ReferenceEquals(_lipsAttachedTo, pipeline)) { pipeline.AttachLips(_lips); _lipsAttachedTo = pipeline; }
                return;
            }
            if (_lipsTask == null)
            {
                if (_resort.SnowCanopy == null || _resort.Manifest == null) return;
                StartWindLips();
                return;
            }
            if (!_lipsTask.IsCompleted) return;
            if (_lipsTask.IsFaulted)
            {
                Debug.LogWarning($"[WindLips] the crests didn't build, so the snow has no lips: {_lipsTask.Exception?.GetBaseException().Message}");
                _lipsTask = Task.FromResult<(LeeCrests, List<Cornices.Chunk>, double)>((null, null, 0));
                return;
            }
            var (crests, chunks, seconds) = _lipsTask.Result;
            if (crests == null) return;
            _lips = new WindLips(crests);
            if (CorniceShader != null && chunks.Count > 0)
            {
                _corniceMaterial = new Material(CorniceShader) { name = "Cornices" };
                var cliff = _resort.CliffMaterial;
                if (cliff != null && cliff.HasProperty("_Albedo")) _corniceMaterial.SetTexture("_Albedo", cliff.GetTexture("_Albedo"));
                if (cliff != null && cliff.HasProperty("_SnowTile")) _corniceMaterial.SetFloat("_SnowTile", cliff.GetFloat("_SnowTile"));
                var root = new GameObject("Cornices");
                root.transform.SetParent(_resort.Root.transform, false);
                _cornices = Cornices.Create(root.transform, chunks, _corniceMaterial);
            }
            var (metres, share) = crests.Lines();
            int vertices = 0;
            foreach (var c in chunks) vertices += c.Vertices.Length;
            Debug.Log($"[WindLips] {metres / 1000:F1} km of lee crest, {share:P0} of it corniced ({chunks.Count} meshes, {vertices:N0} vertices), " +
                      $"lip map {_lips.ScoredTexels:N0} texels, found in {seconds:F2} s");
            if (WindLips.Debug) LogBestCrests(crests);
        }

        /// <summary>The review pictures, when they start: the snow on the best crests and down their lee (8 m cells).</summary>
        void LogCrestDepths()
        {
            if (_lips == null || _resort?.States?.Snow == null) return;
            var snow = _resort.States.Snow;
            Rect ring = _resort.Ring;
            float At(double x, double z)
            {
                int i = (int)Math.Floor((x - ring.xMin) / snow.CellMetres), j = (int)Math.Floor((z - ring.yMin) / snow.CellMetres);
                return i < 0 || j < 0 || i >= snow.Width || j >= snow.Height ? -1 : snow[i, j];
            }
            int shown = 0;
            double sum0 = 0, sum16 = 0;
            int n = 0;
            foreach (var p in _lipsTask.Result.Crests.Points)
            {
                if (p.Cornice <= 0) continue;
                float d0 = At(p.X, p.Z), d8 = At(p.X + p.OutX * 8, p.Z + p.OutZ * 8), d16 = At(p.X + p.OutX * 16, p.Z + p.OutZ * 16), db = At(p.X - p.OutX * 16, p.Z - p.OutZ * 16);
                sum0 += d0; sum16 += d16; n++;
                if (shown++ % 40 == 0) Debug.Log($"[WindLips] depth at ({p.X:F0}, {p.Z:F0}): 16 m back {db:F2}, crest {d0:F2}, 8 m lee {d8:F2}, 16 m lee {d16:F2} m");
            }
            if (n > 0) Debug.Log($"[WindLips] corniced crests: mean depth {sum0 / n:F2} m on the crest, {sum16 / n:F2} m 16 m down the lee ({n} points)");
            // Where each landmark starts (its top), and the crest nearest it: so the review's cameras can be aimed there.
            foreach (var landmark in _landmarks)
            {
                if (landmark.Line == null || landmark.Line.positionCount == 0) continue;
                Vector3 top = landmark.Line.GetPosition(0);
                if (!landmark.Line.useWorldSpace) top = landmark.Line.transform.TransformPoint(top);
                double best = double.MaxValue;
                LeeCrests.Point near = default;
                foreach (var p in _lipsTask.Result.Crests.Points)
                {
                    double d2 = (p.X - top.x) * (p.X - top.x) + (p.Z - top.z) * (p.Z - top.z);
                    if (d2 < best) { best = d2; near = p; }
                }
                double facing = (Math.Atan2(near.OutX, near.OutZ) * 180 / Math.PI + 360) % 360;
                Debug.Log($"[WindLips] landmark top at ({top.x:F0}, {top.z:F0}, {top.y:F0} m); nearest crest {Math.Sqrt(best):F0} m away at ({near.X:F0}, {near.Z:F0}), facing {facing:F0}°, score {near.Score:F2}, wall {near.Wall:F2}, cornice {near.Cornice:F2}");
                if (_lipsExplain != null) Debug.Log($"[WindLips] landmark crest: {_lipsExplain(near)}");
            }
        }

        /// <summary>-lipsdebug: the best crests, at least 150 m apart (where to point the review's cameras).</summary>
        static void LogBestCrests(LeeCrests crests)
        {
            var order = new List<int>();
            for (int k = 0; k < crests.Points.Count; k++) if (crests.Points[k].Cornice > 0) order.Add(k);
            order.Sort((a, b) => crests.Points[b].Score.CompareTo(crests.Points[a].Score) != 0 ? crests.Points[b].Score.CompareTo(crests.Points[a].Score) : a.CompareTo(b));
            var picked = new List<LeeCrests.Point>();
            foreach (int k in order)
            {
                var p = crests.Points[k];
                bool near = false;
                foreach (var q in picked) if ((p.X - q.X) * (p.X - q.X) + (p.Z - q.Z) * (p.Z - q.Z) < 150 * 150) { near = true; break; }
                if (near) continue;
                picked.Add(p);
                double facing = Math.Atan2(p.OutX, p.OutZ) * 180 / Math.PI;
                Debug.Log($"[WindLips] crest {picked.Count}: ({p.X:F0}, {p.Z:F0}) at {p.Height:F0} m, facing {(facing + 360) % 360:F0}°, score {p.Score:F2}, cornice {p.Cornice:F2}");
                if (picked.Count == 10) break;
            }
        }

        void StartWindLips()
        {
            var resort = _resort;
            var manifest = resort.Manifest;
            string folder = resort.PackageFolder;
            var frame = resort.Frame;
            Rect ring = resort.Ring, core = resort.Core;
            float[] canopy = resort.SnowCanopy;
            int cw = resort.States.Snow.Width, cd = resort.States.Snow.Height;
            // The winds the area's own weather blows (or the typical mountain's moved to it), as the simulation plays them.
            var rows = (_simWeather ?? TypicalWeather.For(manifest, folder, 0, 0))?.Rows;
            double convergence = manifest.Crs.GridConvergenceDegrees;
            _lipsTask = Task.Run(() =>
            {
                var clock = Stopwatch.StartNew();
                float[] coreHeights = ResortPackage.ReadLayer(folder, manifest, "heights-core", out var coreHeader);
                float[] ringHeights = ResortPackage.ReadLayer(folder, manifest, "heights-ring", out var ringHeader);
                var field = new TerrainCache.HeightField(coreHeights, coreHeader, ringHeights, ringHeader);
                double Height(double x, double z)
                {
                    x = Math.Max(ring.xMin, Math.Min(ring.xMax, x));
                    z = Math.Max(ring.yMin, Math.Min(ring.yMax, z));
                    var a = frame.ToAlbers(x, z);
                    return field.At(a.X, a.Y);
                }
                double Canopy(double x, double z)
                {
                    int i = (int)Math.Floor((x - ring.xMin) / SurfaceStates.CellMetres), j = (int)Math.Floor((z - ring.yMin) / SurfaceStates.CellMetres);
                    if (i < 0 || j < 0 || i >= cw || j >= cd) return 0;
                    return canopy[j * cw + i];
                }
                // No weather rows at all: the west-southwest the forest's wind takes.
                var rose = rows != null ? WindLips.RoseOf(rows, convergence) : new LeeCrests.Rose(new double[] { 0, 0, 0, 0, 0, 1, 1, 0 });
                float west = Mathf.Max(ring.xMin, core.xMin - LipReachMetres), south = Mathf.Max(ring.yMin, core.yMin - LipReachMetres);
                float east = Mathf.Min(ring.xMax, core.xMax + LipReachMetres), north = Mathf.Min(ring.yMax, core.yMax + LipReachMetres);
                var crests = LeeCrests.Find(Height, Canopy, rose, west, south, east - west, north - south);
                _lipsExplain = pt => LeeCrests.Explain(Height, Canopy, rose, pt);
                var chunks = Cornices.Prepare(crests, Height, core);
                return (crests, chunks, clock.Elapsed.TotalSeconds);
            });
        }

        void DropWindLips()
        {
            _lips?.Dispose();
            _lips = null;
            if (_cornices != null)
                foreach (var go in _cornices)
                    if (go != null)
                    {
                        var mf = go.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                    }
            _cornices = null;
            if (_corniceMaterial != null) Destroy(_corniceMaterial);
            _corniceMaterial = null;
            _lipsTask = null;
            _lipsAttachedTo = null;
            WindLips.Clear();
        }
    }
}
