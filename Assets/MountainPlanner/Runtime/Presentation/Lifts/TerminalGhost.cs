using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>How the terminal being placed reads (LT22): it can stand, its pad will be levelled a lot (LF-12 v4), or it can't.</summary>
    public enum GhostTint : byte { Ok, Raised, Bad }

    /// <summary>
    /// The terminal being placed (task 09, LT19, LT22): its own model following the pointer like a plopped building,
    /// see-through and tinted green, amber or red, turned and set at a level by the tool. The model is made once per
    /// terminal type (a type or end change swaps it); moving, turning and re-tinting each frame allocate nothing. Task 4.32
    /// BF5: its extras (the hut, a fixed grip top's ramp, gate and pedestal) ride with it, laid out exactly as the built lift
    /// lays them (<see cref="TerminalExtrasLayout"/>).
    /// </summary>
    public sealed class TerminalGhost : IDisposable
    {
        public const string ShaderResource = "MountainPlannerLifts/LiftGhost";

        // One tinted copy: its renderers and their material arrays per tint, built once so a re-tint only assigns.
        sealed class Copy
        {
            public GameObject Prefab, Go;
            public readonly List<Renderer> Renderers = new List<Renderer>(), Legs = new List<Renderer>();
            public Material[][] ByTint = Array.Empty<Material[]>();
            public GhostTint Tint = (GhostTint)255;
            public bool LegsHidden;
        }

        readonly Transform _parent;
        readonly LiftModelSet _models;
        readonly Material[] _tints;
        readonly Copy _main = new Copy();
        readonly Copy[] _extras = new Copy[TerminalExtrasLayout.MaxPieces];
        readonly ExtraPose[] _poses = new ExtraPose[TerminalExtrasLayout.MaxPieces];
        readonly Func<string, GameObject> _building;
        string _model;
        Vector3 _centre;   // the bullwheel's centre in the model's frame (its rope_*_bw sockets), level
        GhostTint _tint = (GhostTint)255;

        GameObject Instance => _main.Go;

        /// <summary>The model shown now (an asset id), or null.</summary>
        public string Model => Instance != null && Instance.activeSelf ? _model : null;
        public GhostTint Tint => _tint;
        /// <summary>Where it stands now (its origin, at its level) and which way it faces (+Z toward the other terminal).</summary>
        public Vector3 Origin => Instance != null ? Instance.transform.position : Vector3.zero;
        public Quaternion Rotation => Instance != null ? Instance.transform.rotation : Quaternion.identity;
        /// <summary>The bullwheel point it was last shown at (local metres; NW-14's catchment ring centres on it).</summary>
        public Vector3 Bullwheel { get; private set; }
        public bool Shown => Instance != null && Instance.activeSelf;

        public TerminalGhost(Transform parent, LiftModelSet models)
        {
            _parent = parent;
            _models = models;
            _tints = MakeTints("Terminal ghost");
            // An extra is a building, or (the T-bar's hut) a lift model.
            _building = id => (LiftView.Buildings != null ? LiftView.Buildings.Find(id) : null) ?? (_models != null ? _models.Find(id) : null);
            for (int i = 0; i < _extras.Length; i++) _extras[i] = new Copy();
        }

        /// <summary>The see-through green, amber and red (LT22), in <see cref="GhostTint"/> order; the caller destroys them.</summary>
        internal static Material[] MakeTints(string name)
        {
            var shader = Resources.Load<Shader>(ShaderResource);
            var colours = new[] { new Color(0.2f, 0.78f, 0.32f, 0.62f), new Color(1f, 0.58f, 0.05f, 0.62f), new Color(0.92f, 0.16f, 0.1f, 0.62f) };
            var tints = new Material[3];
            for (int i = 0; i < 3; i++)
            {
                tints[i] = shader != null ? new Material(shader) : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                tints[i].name = name + " " + (GhostTint)i;
                tints[i].color = colours[i];
            }
            return tints;
        }

        /// <summary>
        /// Shows <paramref name="assetId"/>'s model with its bullwheel's centre over (<paramref name="bullwheel"/>.x, .z), its
        /// origin at <paramref name="level"/> (metres) and its line side facing <paramref name="facing"/> (a horizontal
        /// direction toward the other terminal). Its extras show only through <see cref="ShowExtras"/>.
        /// </summary>
        public void Show(string assetId, Vector3 bullwheel, float level, Vector3 facing, GhostTint tint, string head = null)
        {
            if (assetId != _model || Instance == null) Make(assetId);
            if (Instance == null) return;
            // LD9: the head for this end (drive at either end); a model with one head keeps it.
            if (head != null && Instance.GetComponent<LiftRig>() is LiftRig rig && (rig.ShownHead < 0 || rig.Heads[rig.ShownHead].Key != head))
                rig.ShowHead(head);
            if (!Instance.activeSelf) Instance.SetActive(true);
            Bullwheel = bullwheel;
            facing.y = 0;
            var rotation = facing.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(facing.normalized) : Quaternion.identity;
            var origin = bullwheel - rotation * _centre;
            origin.y = level;
            Instance.transform.SetPositionAndRotation(origin, rotation);
            if (tint != _tint) { _tint = tint; Retint(_main, tint); }
        }

        /// <summary>
        /// Task 4.32 BF5: after <see cref="Show"/>, lays <paramref name="type"/>'s <paramref name="top"/> or bottom extras round
        /// the ghost as the built lift will, in its tint. <paramref name="raise"/>: how far a fixed grip's top stands over its
        /// ground (its ramp shows from 5 ft); <paramref name="height"/>: the ground under a local point, metres.
        /// </summary>
        public void ShowExtras(LiftType type, bool top, float raise, Func<Vector3, double> height)
        {
            int n = Shown && type != null
                ? TerminalExtrasLayout.Lay(type, top, Instance.transform, Instance.GetComponent<LiftRig>(), height, raise, _building, _poses)
                : 0;
            // One copy per role, so a ramp coming and going (5 ft) never remakes the hut.
            int used = 0;
            for (int i = 0; i < n; i++) used |= 1 << (int)_poses[i].Role;
            for (int r = 0; r < _extras.Length; r++)
                if ((used & (1 << r)) == 0 && _extras[r].Go != null && _extras[r].Go.activeSelf) _extras[r].Go.SetActive(false);
            for (int i = 0; i < n; i++)
            {
                var p = _poses[i];
                var x = _extras[(int)p.Role];
                if (x.Prefab != p.Prefab || x.Go == null) MakeCopy(x, p.Prefab, "Terminal ghost extra ");
                if (x.Go == null) continue;
                if (!x.Go.activeSelf) x.Go.SetActive(true);
                x.Go.transform.SetPositionAndRotation(p.Position, p.Rotation);
                var scale = p.Mirrored ? new Vector3(1, 1, -1) : Vector3.one;
                if (x.Go.transform.localScale != scale) x.Go.transform.localScale = scale;
                if (x.LegsHidden != p.HideLegs)
                {
                    x.LegsHidden = p.HideLegs;
                    foreach (var r in x.Legs) r.enabled = !p.HideLegs;
                }
                if (x.Tint != _tint) Retint(x, _tint);
            }
        }

        /// <summary>How many extras show now (tests).</summary>
        public int ExtrasShown
        {
            get { int n = 0; foreach (var x in _extras) if (x.Go != null && x.Go.activeSelf) n++; return n; }
        }

        /// <summary>The see-through copy shown in <paramref name="role"/> now and its prefab, or nulls (tests).</summary>
        public (GameObject copy, GameObject prefab) Extra(ExtraRole role)
        {
            var x = _extras[(int)role];
            return x.Go != null && x.Go.activeSelf ? (x.Go, x.Prefab) : (null, null);
        }

        public void Hide()
        {
            if (Instance != null && Instance.activeSelf) Instance.SetActive(false);
            HideExtras();
        }

        void HideExtras()
        {
            foreach (var x in _extras) if (x.Go != null && x.Go.activeSelf) x.Go.SetActive(false);
        }

        void Make(string assetId)
        {
            HideExtras();
            _model = assetId;
            MakeCopy(_main, _models != null ? _models.Find(assetId) : null, "Terminal ghost ");
            _tint = (GhostTint)255;
            if (Instance == null) return;
            var rig = Instance.GetComponent<LiftRig>();
            var l = rig != null ? rig.Socket("rope_left_bw") : null;
            var r = rig != null ? rig.Socket("rope_right_bw") : null;
            _centre = l != null && r != null ? (l.localPosition + r.localPosition) / 2 : Vector3.zero;
            _centre.y = 0;
            Instance.SetActive(false);
        }

        // A see-through copy of prefab: its nearest detail only (a LODGroup would swap in models the ghost material never
        // reached), no shadows, a material array per renderer per tint.
        void MakeCopy(Copy x, GameObject prefab, string name)
        {
            if (x.Go != null) Object.Destroy(x.Go);
            x.Go = null;
            x.Prefab = prefab;
            x.Renderers.Clear();
            x.Legs.Clear();
            x.ByTint = Array.Empty<Material[]>();
            x.Tint = (GhostTint)255;
            x.LegsHidden = false;
            if (prefab == null) return;
            x.Go = Object.Instantiate(prefab, _parent);
            x.Go.name = name + prefab.name;
            // Task 4.16: a fan gun's mount carries its head (the snow gun tool's ghost); its renderers join the mount's LODs.
            string fanHead = FanGun.HeadFor(prefab.name);
            if (fanHead != null && _models != null) FanGun.Assemble(x.Go, _models.Find(fanHead));
            var group = x.Go.GetComponent<LODGroup>();
            var keep = new HashSet<Renderer>();
            if (group != null)
            {
                var lods = group.GetLODs();
                if (lods.Length > 0) foreach (var rr in lods[0].renderers) if (rr != null) keep.Add(rr);
                group.enabled = false;
            }
            foreach (var rr in x.Go.GetComponentsInChildren<Renderer>(true))
            {
                if (group != null && !keep.Contains(rr)) { rr.enabled = false; continue; }
                rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rr.receiveShadows = false;
                x.Renderers.Add(rr);
                if (rr.name.Contains("_legs_")) x.Legs.Add(rr);
            }
            int n = x.Renderers.Count;
            x.ByTint = new Material[3 * n][];
            for (int t = 0; t < 3; t++)
                for (int i = 0; i < n; i++)
                {
                    var mats = new Material[x.Renderers[i].sharedMaterials.Length];
                    for (int k = 0; k < mats.Length; k++) mats[k] = _tints[t];
                    x.ByTint[t * n + i] = mats;
                }
            x.Go.SetActive(false);
        }

        static void Retint(Copy x, GhostTint tint)
        {
            if ((int)tint > 2) return;
            x.Tint = tint;
            int t = (int)tint, n = x.Renderers.Count;
            for (int i = 0; i < n; i++) x.Renderers[i].sharedMaterials = x.ByTint[t * n + i];
        }

        public void Dispose()
        {
            MakeCopy(_main, null, null);
            _model = null;
            foreach (var x in _extras) MakeCopy(x, null, null);
            foreach (var m in _tints) if (m != null) Object.Destroy(m);
        }
    }
}
