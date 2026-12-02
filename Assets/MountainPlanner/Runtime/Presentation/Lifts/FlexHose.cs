using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>
    /// Task 4.33 Gate 3: a mount's free hose that bends to follow the gun (the platform tower's water hose, from its clip on
    /// the mast to the barrel hose's end on the head's lip). The build bakes the hose's taut shape at every pose of a grid
    /// by swivel and tilt (paths <c>hose_y&lt;swivel&gt;_t&lt;tilt&gt;</c>, a step of dims <c>hoseGridSwivel</c> and
    /// <c>hoseGridTilt</c> degrees over the stop and the tilt range) and the shape its meshes were built on
    /// (<c>hose_park</c>), all with the same points. <see cref="Pose"/> blends the four nearest shapes point by point,
    /// moves both ends onto the clip and the <c>hose_end</c> socket (the correction spread along the hose by its length),
    /// and lays every vertex of the hose's meshes at its place along the new centreline and round it, in frames carried
    /// along from the clip, which leaves straight up at every pose, so the twist never jumps. Each placed hose draws its
    /// own copies of the meshes (the model imports readable for it). <see cref="Pose"/> allocates nothing.
    /// </summary>
    public sealed class FlexHose
    {
        /// <summary>The mount's flexing part's pivot: its meshes sit under it.</summary>
        public const string PivotName = "hose";

        readonly Transform _pivot, _end;
        readonly Matrix4x4 _rootToPivot;
        readonly float _s0, _ds, _t0, _dt;
        readonly int _ns, _nt, _n;
        readonly Vector3[] _shapes;          // [(i * _nt + j) * _n + k], in the pivot's frame
        readonly Vector3[] _c;               // the centreline now, pivot frame
        readonly Quaternion[] _r;            // its frames at the points now
        readonly float[] _cum;
        readonly Bound[] _meshes;

        sealed class Bound
        {
            public Mesh Mesh;
            public int[] Seg;
            public float[] U;
            public Vector3[] Offset, Normal, V, N;
            public Vector4[] Tangent, T;
            public Matrix4x4 FromPivot;   // the pivot's frame to the mesh's own (its object's transform under the pivot)
        }

        /// <summary>The swivel and tilt the hose was last posed at, degrees.</summary>
        public float Swivel { get; private set; }
        public float Tilt { get; private set; }
        /// <summary>How far the blend's far end was moved onto the <c>hose_end</c> socket at the last pose, m (tests: the
        /// table and the posed gun agree).</summary>
        public float EndCorrection { get; private set; }
        /// <summary>The centreline's points (<see cref="Point"/>).</summary>
        public int PointCount => _n;
        /// <summary>The meshes the hose re-shapes (its levels of detail).</summary>
        public int MeshCount => _meshes.Length;

        FlexHose(Transform root, Transform pivot, Transform end, Vector3[] park, int ns, int nt, float s0, float ds,
                 float t0, float dt, Vector3[][] grid)
        {
            _pivot = pivot;
            _end = end;
            _rootToPivot = pivot.worldToLocalMatrix * root.localToWorldMatrix;
            _s0 = s0; _ds = ds; _t0 = t0; _dt = dt; _ns = ns; _nt = nt; _n = park.Length;
            _shapes = new Vector3[ns * nt * _n];
            for (int g = 0; g < grid.Length; g++)
                for (int k = 0; k < _n; k++) _shapes[g * _n + k] = _rootToPivot.MultiplyPoint3x4(grid[g][k]);
            _c = new Vector3[_n];
            _r = new Quaternion[_n];
            _cum = new float[_n];
            for (int k = 0; k < _n; k++) _c[k] = _rootToPivot.MultiplyPoint3x4(park[k]);
            Frames();
            var filters = pivot.GetComponentsInChildren<MeshFilter>(true);
            _meshes = new Bound[filters.Length];
            for (int m = 0; m < filters.Length; m++) _meshes[m] = Bind(filters[m]);
        }

        /// <summary>The mount's free hose, or null when it has none (no <c>hose</c> pivot, table or <c>hose_end</c> socket) or
        /// its meshes can't be read (an import before Gate 3).</summary>
        public static FlexHose Build(LiftRig rig)
        {
            var pivot = rig != null ? rig.Pivot(PivotName) : null;
            var end = rig != null ? rig.Socket("hose_end") : null;
            var park = rig != null ? rig.Path("hose_park") : null;
            if (pivot == null || end == null || park == null || park.Length < 2) return null;
            float ds = rig.Dim("hoseGridSwivel", 0f), dt = rig.Dim("hoseGridTilt", 0f);
            float s0 = rig.Dim("yawMin", 0f), s1 = rig.Dim("yawMax", 0f), t0 = rig.Dim("tiltMin", 0f), t1 = rig.Dim("tiltMax", 0f);
            if (ds <= 0f || dt <= 0f) return null;
            int ns = Mathf.RoundToInt((s1 - s0) / ds) + 1, nt = Mathf.RoundToInt((t1 - t0) / dt) + 1;
            if (ns < 2 || nt < 2) return null;
            var grid = new Vector3[ns * nt][];
            for (int i = 0; i < ns; i++)
                for (int j = 0; j < nt; j++)
                {
                    var shape = rig.Path(ShapeName(i, j));
                    if (shape == null || shape.Length != park.Length) return null;
                    grid[i * nt + j] = shape;
                }
            foreach (var f in pivot.GetComponentsInChildren<MeshFilter>(true))
                if (f.sharedMesh == null || !f.sharedMesh.isReadable) return null;
            return new FlexHose(rig.transform, pivot, end, park, ns, nt, s0, ds, t0, dt, grid);
        }

        /// <summary>The baked shape's path name at the grid's swivel step <paramref name="i"/> (from <c>yawMin</c>) and tilt
        /// step <paramref name="j"/> (from <c>tiltMin</c>): by index, as the stop runs both sides of 0.</summary>
        public static string ShapeName(int i, int j) => $"hose_s{i:00}_t{j:00}";

        /// <summary>The centreline's point <paramref name="k"/> now, world (0 at the clip).</summary>
        public Vector3 Point(int k) => _pivot.TransformPoint(_c[k]);

        // the frames along the centreline now: tangents from the neighbours, carried point to point from the clip's
        void Frames()
        {
            for (int k = 0; k < _n; k++)
            {
                var t = (_c[Mathf.Min(k + 1, _n - 1)] - _c[Mathf.Max(k - 1, 0)]).normalized;
                _r[k] = k == 0
                    ? Quaternion.LookRotation(t, Mathf.Abs(t.z) < 0.9f ? Vector3.forward : Vector3.right)
                    : Quaternion.FromToRotation(_r[k - 1] * Vector3.forward, t) * _r[k - 1];
            }
        }

        // a mesh's vertices placed along the park centreline: each one's nearest segment, its place along it and its
        // offset round it in that place's frame
        Bound Bind(MeshFilter filter)
        {
            var mesh = Object.Instantiate(filter.sharedMesh);
            mesh.name = filter.sharedMesh.name;
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;
            var toPivot = _pivot.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            var v = mesh.vertices;
            var nrm = mesh.normals;
            var tan = mesh.tangents;
            for (int i = 0; i < v.Length; i++) v[i] = toPivot.MultiplyPoint3x4(v[i]);
            for (int i = 0; i < nrm.Length; i++) nrm[i] = toPivot.MultiplyVector(nrm[i]).normalized;
            for (int i = 0; i < tan.Length; i++)
            {
                var t = toPivot.MultiplyVector(new Vector3(tan[i].x, tan[i].y, tan[i].z)).normalized;
                tan[i] = new Vector4(t.x, t.y, t.z, tan[i].w);
            }
            var b = new Bound
            {
                Mesh = mesh, Seg = new int[v.Length], U = new float[v.Length], Offset = new Vector3[v.Length],
                Normal = new Vector3[nrm.Length], Tangent = new Vector4[tan.Length], V = new Vector3[v.Length],
                N = new Vector3[nrm.Length], T = new Vector4[tan.Length], FromPivot = toPivot.inverse,
            };
            for (int i = 0; i < v.Length; i++)
            {
                float best = float.PositiveInfinity;
                int seg = 0;
                float at = 0f;
                for (int k = 0; k < _n - 1; k++)
                {
                    var d = _c[k + 1] - _c[k];
                    float u = Mathf.Clamp01(Vector3.Dot(v[i] - _c[k], d) / Mathf.Max(d.sqrMagnitude, 1e-12f));
                    float e = (v[i] - (_c[k] + d * u)).sqrMagnitude;
                    if (e < best) { best = e; seg = k; at = u; }
                }
                var inv = Quaternion.Inverse(Quaternion.Slerp(_r[seg], _r[seg + 1], at));
                b.Seg[i] = seg;
                b.U[i] = at;
                b.Offset[i] = inv * (v[i] - Vector3.LerpUnclamped(_c[seg], _c[seg + 1], at));
                if (i < nrm.Length) b.Normal[i] = inv * nrm[i];
                if (i < tan.Length)
                {
                    var t = inv * new Vector3(tan[i].x, tan[i].y, tan[i].z);
                    b.Tangent[i] = new Vector4(t.x, t.y, t.z, tan[i].w);
                }
            }
            return b;
        }

        static void Cell(float v, float v0, float dv, int n, out int i, out float u)
        {
            float x = Mathf.Clamp((v - v0) / dv, 0f, n - 1f);
            i = Mathf.Min((int)x, n - 2);
            u = x - i;
        }

        /// <summary>Re-shapes the hose for the gun at <paramref name="swivel"/> and <paramref name="tilt"/> degrees (the
        /// table's, as the mount's dims count them), its far end on the <c>hose_end</c> socket where the gun is now: pose
        /// the swivel and the tilt first. No allocation.</summary>
        public void Pose(float swivel, float tilt)
        {
            Swivel = swivel;
            Tilt = tilt;
            Cell(swivel, _s0, _ds, _ns, out int i, out float u);
            Cell(tilt, _t0, _dt, _nt, out int j, out float w);
            int a = (i * _nt + j) * _n, b = ((i + 1) * _nt + j) * _n, c = (i * _nt + j + 1) * _n, d = ((i + 1) * _nt + j + 1) * _n;
            float wa = (1 - u) * (1 - w), wb = u * (1 - w), wc = (1 - u) * w, wd = u * w;
            for (int k = 0; k < _n; k++)
            {
                _c[k] = _shapes[a + k] * wa + _shapes[b + k] * wb + _shapes[c + k] * wc + _shapes[d + k] * wd;
                _cum[k] = k == 0 ? 0f : _cum[k - 1] + (_c[k] - _c[k - 1]).magnitude;
            }
            var head = _shapes[0] - _c[0];   // the clip: every shape starts there
            var tail = _pivot.InverseTransformPoint(_end.position) - _c[_n - 1];
            EndCorrection = _pivot.TransformVector(tail).magnitude;
            float length = Mathf.Max(_cum[_n - 1], 1e-6f);
            for (int k = 0; k < _n; k++)
            {
                float s = _cum[k] / length;
                _c[k] += head * (1f - s) + tail * s;
            }
            Frames();
            foreach (var m in _meshes)
            {
                for (int v = 0; v < m.V.Length; v++)
                {
                    int k = m.Seg[v];
                    float at = m.U[v];
                    var r = Quaternion.Slerp(_r[k], _r[k + 1], at);
                    m.V[v] = m.FromPivot.MultiplyPoint3x4(Vector3.LerpUnclamped(_c[k], _c[k + 1], at) + r * m.Offset[v]);
                    if (v < m.N.Length) m.N[v] = m.FromPivot.MultiplyVector(r * m.Normal[v]).normalized;
                    if (v < m.T.Length)
                    {
                        var t = m.FromPivot.MultiplyVector(r * new Vector3(m.Tangent[v].x, m.Tangent[v].y, m.Tangent[v].z)).normalized;
                        m.T[v] = new Vector4(t.x, t.y, t.z, m.Tangent[v].w);
                    }
                }
                m.Mesh.SetVertices(m.V);
                if (m.N.Length == m.V.Length) m.Mesh.SetNormals(m.N);
                if (m.T.Length == m.V.Length) m.Mesh.SetTangents(m.T);
                m.Mesh.RecalculateBounds();
            }
        }

        /// <summary>Frees the hose's own mesh copies (the gun's <c>OnDestroy</c>).</summary>
        public void Release()
        {
            foreach (var m in _meshes)
                if (m.Mesh != null)
                {
                    if (Application.isPlaying) Object.Destroy(m.Mesh);
                    else Object.DestroyImmediate(m.Mesh);
                }
        }
    }
}
