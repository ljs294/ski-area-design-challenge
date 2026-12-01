using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Snow;
using UnityEngine;
using UnityEngine.Rendering;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 PR C-c: the cornice meshes (Cornice.shader). One curl profile (<see cref="Profile"/>) is swept along every
    /// crest line with a cornice share (the site's best, <see cref="LeeCrests.CorniceRankStart"/>); each vertex keeps its crest point on the natural
    /// ground, the outward direction, its place on the profile, the earth box's fill there (SnowEdge.hlsl's smoothing, which
    /// the shell's top takes), its distance along the line and a taper toward the line's ends. The shader sizes everything
    /// from the snow, so the meshes are built once at open, in <see cref="ChunkMetres"/> squares for culling.
    /// </summary>
    public static class Cornices
    {
        public const float ChunkMetres = 512;
        /// <summary>The cornice tapers to nothing over this many metres from a line's end.</summary>
        public const float TaperMetres = 10;
        /// <summary>How far above and below its crest points a cornice can draw (m): the snow, the lip and the curl.</summary>
        public const float BoundsPad = 16;
        /// <summary>Passes of [1 2 1] smoothing the outward way along each line (about this many × 2 m either side).</summary>
        public const int OutwardPasses = 6;

        /// <summary>
        /// The curl's cross-section, from its root on the shell behind the break, over its top, round the nose and back
        /// underneath into the wall below: (out, × the reach; up, × the thickness, from the shell's top at the break).
        /// </summary>
        public static readonly Vector2[] Profile =
        {
            new Vector2(-1.00f, -0.08f), new Vector2(-0.60f, 0.10f), new Vector2(-0.20f, 0.20f), new Vector2(0.20f, 0.22f),
            new Vector2(0.55f, 0.15f), new Vector2(0.82f, 0.00f), new Vector2(0.97f, -0.22f), new Vector2(1.00f, -0.42f),
            new Vector2(0.90f, -0.62f), new Vector2(0.65f, -0.80f), new Vector2(0.35f, -0.92f), new Vector2(0.00f, -1.05f),
            new Vector2(-0.25f, -1.50f),
        };

        /// <summary>The profile's outward normals (the tangent turned a quarter clockwise; the profile runs clockwise).</summary>
        public static Vector2[] ProfileNormals()
        {
            var n = new Vector2[Profile.Length];
            for (int k = 0; k < Profile.Length; k++)
            {
                Vector2 t = Profile[Math.Min(Profile.Length - 1, k + 1)] - Profile[Math.Max(0, k - 1)];
                n[k] = new Vector2(-t.y, t.x).normalized;
            }
            return n;
        }

        public sealed class Chunk
        {
            public Vector3[] Vertices, Normals;
            public Vector2[] Profile, ProfileNormal;
            public Vector3[] Crest;
            public int[] Indices;
            public Bounds Bounds;
        }

        /// <summary>
        /// Worker thread. <paramref name="height"/>: the natural ground (world x, z); <paramref name="core"/>: where the heights are
        /// 1 m apart (2 m past it), as the shell's heightmap is, for the earth box's reads.
        /// </summary>
        public static List<Chunk> Prepare(LeeCrests crests, Func<double, double, double> height, Rect core)
        {
            var pts = crests.Points;
            int n = pts.Count;
            var on = new bool[n];
            for (int k = 0; k < n; k++) on[k] = pts[k].Cornice > 0;
            var neighbours = new List<(int To, float Metres)>[n];
            var segments = new List<(int A, int B)>();
            foreach (var (a, b) in crests.Segments)
            {
                if (!on[a] || !on[b]) continue;
                float l = (float)Math.Sqrt((pts[a].X - pts[b].X) * (pts[a].X - pts[b].X) + (pts[a].Z - pts[b].Z) * (pts[a].Z - pts[b].Z));
                (neighbours[a] ??= new List<(int, float)>(2)).Add((b, l));
                (neighbours[b] ??= new List<(int, float)>(2)).Add((a, l));
                segments.Add((a, b));
            }
            // The outward way, smoothed along each line (the break's own wanders cell to cell, and the curl would cross itself).
            var ox = new double[n];
            var oz = new double[n];
            for (int k = 0; k < n; k++) { ox[k] = pts[k].OutX; oz[k] = pts[k].OutZ; }
            for (int pass = 0; pass < OutwardPasses; pass++)
            {
                var nx = new double[n];
                var nz = new double[n];
                for (int k = 0; k < n; k++)
                {
                    if (!on[k]) continue;
                    double sx = 2 * ox[k], sz = 2 * oz[k];
                    if (neighbours[k] != null) foreach (var (m, _) in neighbours[k]) { sx += ox[m]; sz += oz[m]; }
                    double l = Math.Sqrt(sx * sx + sz * sz);
                    nx[k] = l > 1e-9 ? sx / l : ox[k];
                    nz[k] = l > 1e-9 ? sz / l : oz[k];
                }
                ox = nx;
                oz = nz;
            }
            // Distance to the nearest end of its line (a point with one neighbour), over the line (a Dijkstra from every end).
            var toEnd = new float[n];
            for (int k = 0; k < n; k++) toEnd[k] = float.MaxValue;
            var queue = new SortedSet<(float D, int K)>();
            for (int k = 0; k < n; k++)
                if (neighbours[k] != null && neighbours[k].Count == 1) { toEnd[k] = 0; queue.Add((0, k)); }
            while (queue.Count > 0)
            {
                var (d, k) = queue.Min;
                queue.Remove(queue.Min);
                if (d > toEnd[k]) continue;
                foreach (var (m, l) in neighbours[k])
                    if (d + l < toEnd[m])
                    {
                        if (toEnd[m] != float.MaxValue) queue.Remove((toEnd[m], m));
                        toEnd[m] = d + l;
                        queue.Add((toEnd[m], m));
                    }
            }

            var normals = ProfileNormals();
            int rings = Profile.Length;
            var chunks = new Dictionary<(int, int), (List<int> Points, List<(int, int)> Segments)>();
            (int, int) ChunkOf(int k) => ((int)Math.Floor(pts[k].X / ChunkMetres), (int)Math.Floor(pts[k].Z / ChunkMetres));
            foreach (var (a, b) in segments)
            {
                var key = ChunkOf(a);
                if (!chunks.TryGetValue(key, out var c)) chunks[key] = c = (new List<int>(), new List<(int, int)>());
                c.Segments.Add((a, b));
            }
            var result = new List<Chunk>();
            var keys = new List<(int, int)>(chunks.Keys);
            keys.Sort();
            foreach (var key in keys)
            {
                var (_, segs) = chunks[key];
                var local = new Dictionary<int, int>();
                var order = new List<int>();
                foreach (var (a, b) in segs)
                {
                    if (!local.ContainsKey(a)) { local[a] = order.Count; order.Add(a); }
                    if (!local.ContainsKey(b)) { local[b] = order.Count; order.Add(b); }
                }
                int nv = order.Count * rings;
                var ch = new Chunk
                {
                    Vertices = new Vector3[nv], Normals = new Vector3[nv], Profile = new Vector2[nv], ProfileNormal = new Vector2[nv], Crest = new Vector3[nv],
                };
                float lo = float.MaxValue, hi = float.MinValue;
                var min = new Vector3(float.MaxValue, 0, float.MaxValue);
                var max = new Vector3(float.MinValue, 0, float.MinValue);
                for (int q = 0; q < order.Count; q++)
                {
                    var p = pts[order[q]];
                    float fill = (float)EarthFill(height, p.X, p.Z, p.Height, core.Contains(new Vector2((float)p.X, (float)p.Z)) ? 1 : 2);
                    float along = toEnd[order[q]] == float.MaxValue ? (float)(p.X + p.Z) : toEnd[order[q]];
                    float taper = toEnd[order[q]] == float.MaxValue ? 1 : Mathf.SmoothStep(0, 1, Mathf.Clamp01(toEnd[order[q]] / TaperMetres));
                    var anchor = new Vector3((float)p.X, (float)p.Height, (float)p.Z);
                    var outward = new Vector3((float)ox[order[q]], 0, (float)oz[order[q]]);
                    for (int r = 0; r < rings; r++)
                    {
                        int v = q * rings + r;
                        ch.Vertices[v] = anchor;
                        ch.Normals[v] = outward;
                        ch.Profile[v] = Profile[r];
                        ch.ProfileNormal[v] = normals[r];
                        ch.Crest[v] = new Vector3(fill, along, taper);
                    }
                    lo = Mathf.Min(lo, anchor.y); hi = Mathf.Max(hi, anchor.y);
                    min = Vector3.Min(min, anchor); max = Vector3.Max(max, anchor);
                }
                var idx = new List<int>(segs.Count * (rings - 1) * 6);
                foreach (var (a, b) in segs)
                {
                    int va = local[a] * rings, vb = local[b] * rings;
                    for (int r = 0; r + 1 < rings; r++)
                    {
                        idx.Add(va + r); idx.Add(vb + r); idx.Add(vb + r + 1);
                        idx.Add(va + r); idx.Add(vb + r + 1); idx.Add(va + r + 1);
                    }
                }
                ch.Indices = idx.ToArray();
                min.y = lo; max.y = hi;
                var bounds = new Bounds();
                bounds.SetMinMax(min, max);
                bounds.Expand(2 * BoundsPad);
                ch.Bounds = bounds;
                result.Add(ch);
            }
            return result;
        }

        /// <summary>
        /// The twin of SnowEdge.hlsl's EarthBox at a point: the mean of its 16 reads (± 0.5 and ± 2.5 heightmap samples of
        /// <paramref name="spacing"/> metres along each axis) less the point's height, before the clamp and the depth's weight.
        /// </summary>
        public static double EarthFill(Func<double, double, double> height, double x, double z, double h, double spacing)
        {
            double[] o = { -2.5 * spacing, -0.5 * spacing, 0.5 * spacing, 2.5 * spacing };
            double sum = 0;
            for (int j = 0; j < 4; j++)
                for (int k = 0; k < 4; k++) sum += height(x + o[k], z + o[j]);
            return sum / 16 - h;
        }

        /// <summary>Main thread: the chunks as meshes under <paramref name="parent"/>, drawn with <paramref name="material"/>.</summary>
        public static List<GameObject> Create(Transform parent, List<Chunk> chunks, Material material)
        {
            var made = new List<GameObject>(chunks.Count);
            for (int c = 0; c < chunks.Count; c++)
            {
                var ch = chunks[c];
                var mesh = new Mesh { name = $"Cornices {c}", indexFormat = ch.Vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(ch.Vertices);
                mesh.SetNormals(ch.Normals);
                mesh.SetUVs(0, ch.Profile);
                mesh.SetUVs(1, ch.ProfileNormal);
                mesh.SetUVs(2, ch.Crest);
                mesh.SetIndices(ch.Indices, MeshTopology.Triangles, 0, false);
                mesh.bounds = ch.Bounds;
                var go = new GameObject(mesh.name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
                made.Add(go);
            }
            return made;
        }
    }
}
