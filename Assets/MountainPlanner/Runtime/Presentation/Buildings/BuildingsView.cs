using System;
using System.Collections.Generic;
using MountainPlanner.World;
using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Buildings
{
    /// <summary>
    /// Task 4.32 (BP-01, BP-05): the design's buildings as their own models, by prefab id, so 4.50's meshes swap in. It
    /// covers placed buildings, the snowmaking network's pump houses and its boosters. Each stands at its graded pad's level
    /// (BF6: the model's origin over the pad, the patrol hut's floor 2 ft up), or on the ground at its centre until the pad
    /// lands or where none is laid (a slab house). The levels follow at a bounded rate, never per frame. The roofs take the site's snow load, and the lamps and windows glow as 4.50's dev placement
    /// does.
    /// </summary>
    public sealed class BuildingsView : IDisposable
    {
        public struct Placement
        {
            /// <summary>Its design id (a building's, a pump house's or a booster's).</summary>
            public ulong Key;
            public string Model;
            /// <summary>Its footprint centre, local metres (x east, z north).</summary>
            public Vector2 Xz;
            /// <summary>Its long axis's bearing, degrees clockwise from north (the model's u along +z at 0).</summary>
            public float BearingDeg;
            /// <summary>Its origin over the ground, metres, where no pad is laid (the patrol hut's floor, BF6).</summary>
            public float FloorOverGround;
        }

        const float RegroundSeconds = 0.5f;
        static readonly int SnowLoadId = Shader.PropertyToID("_SnowLoad");
        static readonly int LampGlowId = Shader.PropertyToID("_LampGlow"), WindowGlowId = Shader.PropertyToID("_WindowGlow");

        sealed class Shown
        {
            public Placement At;
            public GameObject Go;
        }

        readonly Transform _root;
        readonly LiftModelSet _models;
        readonly ITerrainSurface _surface;
        readonly Func<ulong, double?> _padLevel;
        readonly Dictionary<ulong, Shown> _shown = new Dictionary<ulong, Shown>();
        readonly List<Material> _materials = new List<Material>();
        readonly Dictionary<Material, Material> _copies = new Dictionary<Material, Material>();
        readonly HashSet<ulong> _keep = new HashSet<ulong>();
        readonly List<ulong> _drop = new List<ulong>();
        float _load = -1, _reground;

        /// <param name="padLevel">A piece's model level from its graded pad (world metres), or null where none is laid yet.</param>
        public BuildingsView(Transform parent, LiftModelSet models, ITerrainSurface surface, Func<ulong, double?> padLevel = null)
        {
            _padLevel = padLevel;
            _root = new GameObject("Buildings").transform;
            _root.SetParent(parent, false);
            _models = models;
            _surface = surface;
        }

        public int Count => _shown.Count;

        /// <summary>Shows exactly <paramref name="placements"/>: new ones made, moved ones moved, the rest taken away.</summary>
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
        }

        /// <summary>Once a frame: the snow load on the roofs, and the floors back on the ground every half second.</summary>
        public void Tick(float snowLoad, float deltaSeconds)
        {
            if (snowLoad != _load)
            {
                _load = snowLoad;
                foreach (var m in _materials) m.SetFloat(SnowLoadId, snowLoad);
            }
            _reground -= deltaSeconds;
            if (_reground > 0) return;
            _reground = RegroundSeconds;
            foreach (var s in _shown.Values) Stand(s);
        }

        Shown Make(Placement p)
        {
            var prefab = _models != null ? _models.Find(p.Model) : null;
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, _root);
            go.name = p.Model + " " + p.Key.ToString("x");
            Dress(go, _materials, _copies);
            if (_load >= 0) foreach (var m in _materials) m.SetFloat(SnowLoadId, _load);
            var lights = go.GetComponent<World.Buildings.BuildingLights>();
            if (lights != null) go.AddComponent<BuildingGlowState>().Init(lights, true);
            var s = new Shown { At = p, Go = go };
            Stand(s);
            return s;
        }

        void Stand(Shown s)
        {
            float h;
            if (_padLevel?.Invoke(s.At.Key) is double pad) h = (float)pad;
            else
            {
                h = _surface != null ? _surface.HeightAt(s.At.Xz.x, s.At.Xz.y) : 0;
                h = float.IsNaN(h) ? 0 : h + s.At.FloorOverGround;
            }
            var t = s.Go.transform;
            var pos = new Vector3(s.At.Xz.x, h, s.At.Xz.y);
            var rot = Quaternion.Euler(0, s.At.BearingDeg, 0);
            if (t.localPosition != pos || t.localRotation != rot) t.SetLocalPositionAndRotation(pos, rot);
        }

        /// <summary>
        /// A building's own material copies (shared by every building of a material), so the snow load never touches the
        /// imported materials; the lamps and windows set to glow (4.50 slice 3).
        /// </summary>
        public static void Dress(GameObject go, List<Material> materials, Dictionary<Material, Material> copies)
        {
            foreach (var rend in go.GetComponentsInChildren<Renderer>(true))
            {
                var shared = rend.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null) continue;
                    if (!copies.TryGetValue(shared[i], out var copy))
                    {
                        copy = new Material(shared[i]);
                        if (copy.HasProperty(LampGlowId)) copy.SetFloat(LampGlowId, Lifts.LiftMaterials.LampGlow);
                        if (copy.HasProperty(WindowGlowId)) copy.SetFloat(WindowGlowId, Lifts.LiftMaterials.WindowGlow);
                        copies.Add(shared[i], copy);
                        materials.Add(copy);
                    }
                    shared[i] = copy;
                }
                rend.sharedMaterials = shared;
            }
        }

        public void Dispose()
        {
            foreach (var s in _shown.Values) if (s.Go != null) Object.Destroy(s.Go);
            _shown.Clear();
            foreach (var m in _materials) if (m != null) Object.Destroy(m);
            _materials.Clear();
            _copies.Clear();
            if (_root != null) Object.Destroy(_root.gameObject);
        }
    }
}
