using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation.Lifts;
using MountainPlanner.Presentation.Weather;
using MountainPlanner.Simulation;
using MountainPlanner.World;
using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Snowmaking
{
    /// <summary>
    /// Task 4.16 (owner 2026-12-01: "I place guns, but they don't actually show up in game"): every placed snow gun as its
    /// approved model (4.33's SLE prefabs, read only), standing on the ground at its spot and turned to its aim, and a plume
    /// from the nozzle of each gun the worker has running this hour (<see cref="SimGunFigures"/>), falling onto its fixed
    /// landing patch through 4.06's <see cref="WindRibbons"/>, the hour's wind only ruffling it. The models change only when the design
    /// does; the plumes only when the hour's figures do (once a face hour), so nothing is allocated per frame.
    /// </summary>
    public sealed class SnowGunsView : IDisposable
    {
        public struct Placement
        {
            public ulong Key;
            public GunModel Model;
            /// <summary>Where it stands, local metres (x east, z north).</summary>
            public Vector2 Xz;
            /// <summary>Its aim, degrees clockwise from grid north (the model throws along +z at 0).</summary>
            public float AimDeg;
            /// <summary>Set On by the player: only a forced gun shows the too-warm mist (owner 2026-12-06: no plume on a gun
            /// that isn't making snow, unless it's forced On and spraying water).</summary>
            public bool Forced;
        }

        const float RegroundSeconds = 0.5f;
        /// <summary>A gun at its first step still shows a plume; the top step is the full one.</summary>
        const float LeastStrength = 0.35f;
        /// <summary>A too-warm gun's mist, and how much of the wind a plume takes (owner 2026-12-01: the wind doesn't move the
        /// snow, so it only ruffles the plume).</summary>
        const float MistStrength = 0.2f, PlumeCarry = 0.2f;

        sealed class Shown
        {
            public Placement At;
            public GameObject Go;
            public LiftRig Rig;
            /// <summary>A fan gun's head on its mount (4.33's FanGun), or null for a stick or ground gun.</summary>
            public FanGun Fan;
            /// <summary>Where its plume starts: the stick's nozzle socket or the fan gun's nozzle ring.</summary>
            public Transform Nozzle;
        }

        /// <summary>A running fan gun's propeller, turns a second.</summary>
        const float FanTurnsPerSecond = 12f;
        readonly List<FanGun> _spinning = new List<FanGun>();

        readonly Transform _root;
        readonly LiftModelSet _models;
        readonly LiftMaterials _materials;
        readonly ITerrainSurface _surface;
        readonly LiftLivery _livery;
        readonly Dictionary<ulong, Shown> _shown = new Dictionary<ulong, Shown>();
        readonly HashSet<ulong> _keep = new HashSet<ulong>();
        readonly List<ulong> _drop = new List<ulong>();
        readonly WindRibbons _plumes = new WindRibbons();
        WindRibbons.Emitter[] _emitters = Array.Empty<WindRibbons.Emitter>();
        SimGunFigures _figures;
        bool _plumesDirty;
        float _reground;
        Vector2 _wind;

        public SnowGunsView(Transform parent, LiftModelSet models, LiftMaterials materials, ITerrainSurface surface)
        {
            _root = new GameObject("Snow guns").transform;
            _root.SetParent(parent, false);
            _models = models;
            _materials = materials;
            _surface = surface;
            _livery = new LiftLivery(LiftLivery.Red, LiftLivery.DarkAccent);   // Lift Lab's default, as the owner approved them
        }

        public int Count => _shown.Count;
        /// <summary>The plumes set now (guns running this hour, with a model).</summary>
        public int Plumes => _plumes.Count;

        /// <summary>Shows exactly <paramref name="placements"/>: new guns made, moved or re-aimed ones moved, the rest taken away.</summary>
        public void Show(IReadOnlyList<Placement> placements)
        {
            _keep.Clear();
            foreach (var p in placements)
            {
                _keep.Add(p.Key);
                if (_shown.TryGetValue(p.Key, out var s))
                {
                    if (s.At.Model == p.Model)
                    {
                        s.At = p;
                        Stand(s);
                        continue;
                    }
                    Object.Destroy(s.Go);
                    _shown.Remove(p.Key);
                }
                var made = Make(p);
                if (made != null) _shown.Add(p.Key, made);
            }
            _drop.Clear();
            foreach (var k in _shown.Keys) if (!_keep.Contains(k)) _drop.Add(k);
            foreach (var k in _drop)
            {
                Object.Destroy(_shown[k].Go);
                _shown.Remove(k);
            }
            _plumesDirty = true;
        }

        /// <summary>
        /// Task 4.16 round 2: the gun drawn under <paramref name="screen"/> (its key, 0 none), within <paramref name="px"/> of
        /// its mast between the foot and the nozzle; the nearest to the eye wins. Guns stay clickable with the lines hidden.
        /// </summary>
        public ulong GunAt(Camera cam, Vector2 screen, float px)
        {
            if (cam == null) return 0;
            ulong best = 0;
            float bestDepth = float.MaxValue, px2 = px * px;
            foreach (var kv in _shown)
            {
                var s = kv.Value;
                var foot = s.Go.transform.position;
                var nozzle = s.Nozzle;
                var top = nozzle != null ? nozzle.position : foot + Vector3.up * 3f;
                var a = cam.WorldToScreenPoint(foot);
                var b = cam.WorldToScreenPoint(top);
                if (a.z <= 0 && b.z <= 0) continue;
                var ab = new Vector2(b.x - a.x, b.y - a.y);
                float t = ab.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(screen - new Vector2(a.x, a.y), ab) / ab.sqrMagnitude) : 0;
                var q = new Vector2(a.x, a.y) + ab * t;
                // A little wider than the line: the mast is drawn a few pixels thick.
                if ((screen - q).sqrMagnitude > px2 * 4 || a.z >= bestDepth) continue;
                bestDepth = a.z;
                best = kv.Key;
            }
            return best;
        }

        /// <summary>The worker's hour: which guns run and how hard, and the wind they throw into (by reference; once an hour).</summary>
        public void SetFigures(SimGunFigures figures)
        {
            if (ReferenceEquals(figures, _figures)) return;
            _figures = figures;
            _plumesDirty = true;
        }

        /// <summary>
        /// Once a frame: the guns back on the ground every half second, the plumes set again when the hour or the guns
        /// changed, and drawn. <paramref name="frozen"/>: a skip is running (the puffs hang still).
        /// </summary>
        public void Tick(Camera camera, float realSeconds, bool frozen, bool plumesOn)
        {
            _reground -= realSeconds;
            if (_reground <= 0)
            {
                _reground = RegroundSeconds;
                foreach (var s in _shown.Values) if (Stand(s)) _plumesDirty = true;
            }
            if (_plumesDirty) SetPlumes();
            if (!frozen) for (int i = 0; i < _spinning.Count; i++) if (_spinning[i] != null) _spinning[i].Spin(realSeconds, FanTurnsPerSecond);
            if (_plumes.Count == 0 || camera == null) return;
            var sun = RenderSettings.sun != null ? RenderSettings.sun.color.linear * RenderSettings.sun.intensity : Color.white;
            var sky = ((RenderSettings.ambientSkyColor + RenderSettings.ambientEquatorColor) * 0.5f).linear;
            if (sky.maxColorComponent < 0.05f) sky = new Color(0.45f, 0.5f, 0.58f);
            float gust = _wind.magnitude > 8f ? 0.6f : 0.2f;
            _plumes.Draw(camera, _wind, gust, plumesOn ? 1 : 0, realSeconds, frozen, sun, sky);
        }

        Shown Make(Placement p)
        {
            var prefab = _models != null ? _models.Find(GunCatalog.Spec(p.Model).AssetId) : null;
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, _root);
            go.name = prefab.name + " " + p.Key.ToString("x");
            // Task 4.16: a fan gun is its mount with its head on (4.33's FanGun), at rest tilt, the tower's swivel straight
            // ahead (the gun is fixed: its snow lands down its aim, SG-03 v3).
            string headId = FanGun.HeadFor(prefab.name);
            var fan = headId != null && _models != null ? FanGun.Assemble(go, _models.Find(headId)) : null;
            if (fan != null) fan.Aim(Mathf.Clamp(0f, fan.MinSwivel, fan.MaxSwivel), fan.RestTilt);
            _materials?.Apply(go, _livery);   // after the head is on, so it takes the livery too
            var rig = go.GetComponent<LiftRig>();
            var s = new Shown { At = p, Go = go, Rig = rig, Fan = fan, Nozzle = fan != null ? fan.Nozzle : rig != null ? rig.Socket("nozzle") : null };
            Stand(s);
            return s;
        }

        /// <summary>Stands a gun on the ground at its spot, turned to its aim; true when it moved.</summary>
        bool Stand(Shown s)
        {
            float h = _surface != null ? _surface.HeightAt(s.At.Xz.x, s.At.Xz.y) : 0;
            if (float.IsNaN(h)) h = 0;
            var t = s.Go.transform;
            var pos = new Vector3(s.At.Xz.x, h, s.At.Xz.y);
            var rot = Quaternion.Euler(0, s.At.AimDeg, 0);
            if (t.localPosition == pos && t.localRotation == rot) return false;
            t.SetLocalPositionAndRotation(pos, rot);
            return true;
        }

        /// <summary>
        /// SG-03 v3 (task 4.16 round 2): a plume from every running gun's nozzle socket, thrown down the gun's aim, rising a
        /// little and falling onto the heaviest part of its landing patch (<see cref="GunStencil.PeakShare"/> of the throw):
        /// small dense puffs that read as a jet, stronger at a higher step. The wind only ruffles it (the snow lands where the
        /// patch says, in any wind). A gun running too warm (spraying water, making no snow) shows a short thin mist.
        /// </summary>
        void SetPlumes()
        {
            _plumesDirty = false;
            var f = _figures;
            int n = 0;
            _spinning.Clear();
            if (f != null)
            {
                if (_emitters.Length < _shown.Count) _emitters = new WindRibbons.Emitter[_shown.Count];
                foreach (var kv in _shown)
                {
                    int i = f.IndexOf(kv.Key);
                    if (i < 0 || f.GpmNow[i] <= 0) continue;
                    var s = kv.Value;
                    bool mist = f.SnowNowFt3[i] <= 0;   // drawing water but too warm to make snow
                    if (mist && !s.At.Forced) continue;   // owner 2026-12-06: no plume unless making snow (or forced On)
                    if (s.Fan != null) _spinning.Add(s.Fan);   // its fan turns whenever it draws water
                    var nozzle = s.Nozzle;
                    if (nozzle == null) continue;
                    var spec = GunCatalog.Spec(s.At.Model);
                    bool ground = s.At.Model == GunModel.Ground;
                    var fwd = s.Go.transform.forward;
                    fwd.y = 0;
                    fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
                    float reach = (float)(GunStencil.PeakShare * spec.ThrowFt * 0.3048) * (mist ? 0.35f : 1f);
                    // Where it lands: the ground (local to the guns' root) under the patch's peak.
                    var land = nozzle.position + fwd * reach;
                    var local = _root.InverseTransformPoint(land);
                    float h = _surface != null ? _surface.HeightAt(local.x, local.z) : float.NaN;
                    if (!float.IsNaN(h)) land = _root.TransformPoint(new Vector3(local.x, h, local.z));
                    else land.y = s.Go.transform.position.y;
                    float drop = Mathf.Max(0.5f, nozzle.position.y - land.y);
                    float lift = reach * (ground ? 0.08f : 0.12f);
                    float strength = mist ? MistStrength
                        : Mathf.Lerp(LeastStrength, 1f, spec.Top.WaterGpm > 0 ? (float)f.GpmNow[i] / spec.Top.WaterGpm : 1f);
                    // WindRibbons: at the end of its life a puff is Jet out and Sink down from the nozzle (plus the carry).
                    _emitters[n++] = new WindRibbons.Emitter
                    {
                        Position = nozzle.position, Jet = fwd * reach + Vector3.up * lift, Strength = strength,
                        Life = mist ? 2.5f : 4f, SizeFrom = mist ? 0.3f : 0.4f, SizeTo = mist ? 1.2f : 1.5f + reach * 0.04f,
                        Sink = lift + drop, Carry = PlumeCarry,
                    };
                }
                float ms = f.WindMph * 0.44704f, to = f.WindToCentideg / 100f * Mathf.Deg2Rad;
                _wind = new Vector2(Mathf.Sin(to), Mathf.Cos(to)) * ms;
            }
            bool was = _plumes.Count > 0;
            _plumes.SetEmitters(_emitters, n);
            if (!was && n > 0) _plumes.Snap(1);   // guns already running when the view opens show at once
        }

        /// <summary>Task 4.16 commit 3: the top of a shown gun (its nozzle, else 3 m over its foot), world space; false when not shown.</summary>
        public bool TopOf(ulong key, out Vector3 world)
        {
            world = default;
            if (!_shown.TryGetValue(key, out var s) || s.Go == null) return false;
            world = s.Nozzle != null ? s.Nozzle.position : s.Go.transform.position + Vector3.up * 3f;
            return true;
        }

        public void Dispose()
        {
            foreach (var s in _shown.Values) if (s.Go != null) Object.Destroy(s.Go);
            _shown.Clear();
            _plumes.Dispose();
            if (_root != null) Object.Destroy(_root.gameObject);
        }
    }
}
