using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.World.Lifts;
using UnityEngine;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>Which of an end's extras a pose is.</summary>
    public enum ExtraRole : byte { Hut, Ramp, Gate, Pedestal }

    /// <summary>One extra's place: its prefab, its world pose, drawn mirrored along u, its legs hidden (a hut in a ramp's
    /// bay), and whether it takes the buildings' plain materials (every one but the T-bar's hut, a lift model).</summary>
    public struct ExtraPose
    {
        public ExtraRole Role;
        public GameObject Prefab;
        public Vector3 Position;
        public Quaternion Rotation;
        public bool Mirrored, HideLegs, Building;
    }

    /// <summary>
    /// Task 4.50 slice 2's terminal extras laid out for one end (owner 2026-11-25): the operator hut, and a fixed grip's
    /// top's ramp, stop gate and pedestal. Shared by the built lift (<see cref="LiftView"/>) and the terminal being placed
    /// (task 4.32 BF5, <see cref="TerminalGhost"/>), so the preview shows exactly what gets built. It allocates nothing
    /// once each prefab's box and sockets are cached.
    /// </summary>
    public static class TerminalExtrasLayout
    {
        /// <summary>Owner 2026-11-23: a hut's front stands about 4 ft clear of the passing chairs (or the terminal).</summary>
        public const float HutClearMetres = 1.219f;
        /// <summary>At most this many pieces an end.</summary>
        public const int MaxPieces = 4;

        /// <summary>
        /// Lays <paramref name="type"/>'s <paramref name="top"/> or bottom extras round the terminal standing at
        /// <paramref name="tr"/> (its rig <paramref name="rig"/>, may be null) into <paramref name="into"/> (at least
        /// <see cref="MaxPieces"/> long), in spawn order; returns how many. <paramref name="raise"/> is how far a fixed grip's
        /// top stands over its ground (its ramp shows from 5 ft); <paramref name="building"/> finds a prefab by id.
        /// </summary>
        public static int Lay(LiftType type, bool top, Transform tr, LiftRig rig, Func<Vector3, double> height, float raise,
                              Func<string, GameObject> building, ExtraPose[] into)
        {
            var e = TerminalExtras.For(type, top);
            if (tr == null || e.Hut == HutKind.None) return 0;
            float g = (float)type.GaugeMetres;

            if (e.Hut == HutKind.Tow)
            {
                // The Lift Lab's reviewed place (LiftLab Mode.Tbar): beside the drive, its door away from the line.
                var tow = Find(building, e.HutModel);
                if (tow == null) return 0;
                into[0] = new ExtraPose
                {
                    Role = ExtraRole.Hut, Prefab = tow, Position = tr.TransformPoint(new Vector3(4.6f, 0, 2f)),
                    Rotation = tr.rotation * Quaternion.Euler(0, -90f, 0), Building = false,
                };
                return 1;
            }

            if (e.UnloadEnd) return Unload(e, tr, rig, height, raise, building, into);

            // A hut beside the load (bottom) or unload (top) point, on the loaded chairs' side: the bottom's right (+X), the
            // top's left (-X), its glazed front toward them.
            var prefab = Find(building, e.HutModel);
            if (prefab == null) return 0;
            float s = top ? -1 : 1;
            var point = rig != null ? rig.HeadSocket(top ? "chair_unload" : "chair_load") : null;
            float pz = point != null ? tr.InverseTransformPoint(point.position).z : 0;
            var end = top ? type.Top : type.Bottom;
            float clear = Mathf.Max(g / 2 + (float)type.ChairHalfWidthMetres, end != null ? (float)end.HalfWidth : 0) + HutClearMetres;
            into[0] = Hut(prefab, tr, s, clear, pz, height);
            return 1;
        }

        /// <summary>
        /// A hut beside the line in the terminal's frame <paramref name="tr"/>: on side <paramref name="s"/> (+1: +X), its
        /// front <paramref name="clear"/> from the line, centred along it at <paramref name="z"/>, turned to face the line
        /// and mirrored where its door would face the other terminal (owner 2026-11-23: the door, landing and stair on the
        /// end away from the line); its floor at the terminal's level or the highest ground under it, never buried.
        /// </summary>
        static ExtraPose Hut(GameObject prefab, Transform tr, float s, float clear, float z, Func<Vector3, double> height)
        {
            var box = LocalBox(prefab);
            var door = SocketLocal(prefab, "door");
            // Turned so its +X (the front) points at the line: identity on the -X side, half a turn on the +X side.
            var turn = s > 0 ? Quaternion.Euler(0, 180f, 0) : Quaternion.identity;
            // Along the line its u (+Z) runs -s*m: the door's end must face away from the other terminal (-Z).
            float m = door.HasValue && s * door.Value.z < 0 ? -1 : 1;
            float x = s * (clear + box.max.x);
            float cz = -s * m * box.center.z;
            var rotation = tr.rotation * turn;
            var position = tr.TransformPoint(new Vector3(x, 0, z - cz));
            position.y = Mathf.Max(tr.position.y, HighestUnder(box, position, rotation, m, height));
            return new ExtraPose { Role = ExtraRole.Hut, Prefab = prefab, Position = position, Rotation = rotation, Mirrored = m < 0, Building = true };
        }

        /// <summary>A fixed grip's top, drive or return: the ramp (raised 5 ft or more; the Monta drive's wide one), the mini
        /// hut in its hut bay, the pedestal on its deck and the stop gate past the wheel, all in the ramp's frame (the
        /// terminal's turned half round at the unload point).</summary>
        static int Unload(EndExtras e, Transform tr, LiftRig rig, Func<Vector3, double> height, float raise, Func<string, GameObject> building, ExtraPose[] into)
        {
            int n = 0;
            var rampPrefab = Find(building, e.RampModel);
            var spec = TerminalExtras.Spec(e);
            var point = rig != null ? rig.HeadSocket("chair_unload") : null;
            float pz = point != null ? tr.InverseTransformPoint(point.position).z : 0;
            // The ramp's origin: the unload point under the arriving (loaded) rope, on the unload level; its +u past the wheel.
            var origin = tr.TransformPoint(new Vector3(-(float)spec.Gauge / 2, 0, pz));
            var rampTurn = tr.rotation * Quaternion.Euler(0, 180f, 0);
            bool shown = TerminalExtras.RampShown(e, raise) && rampPrefab != null;
            if (shown) into[n++] = new ExtraPose { Role = ExtraRole.Ramp, Prefab = rampPrefab, Position = origin, Rotation = rampTurn, Building = true };

            // The hut in the ramp's hut bay (ramp socket "hut"), facing the chairs (-v), as the ramp was built round it.
            var hutPrefab = Find(building, e.HutModel);
            var hutAt = rampPrefab != null ? SocketLocal(rampPrefab, "hut") : null;
            if (hutPrefab != null && hutAt.HasValue)
            {
                var hutRotation = rampTurn * Quaternion.Euler(0, 180f, 0);
                var p = origin + rampTurn * hutAt.Value;
                var door = SocketLocal(hutPrefab, "door");
                // The door's end away from the line: the hut's u runs with the terminal's +Z here, so its door wants -u.
                bool mirrored = door.HasValue && door.Value.z > 0;
                if (!shown)
                {
                    // On the pad, no bay: on its own legs at the level, or over higher ground.
                    p.y = Mathf.Max(tr.position.y, HighestUnder(LocalBox(hutPrefab), p, hutRotation, mirrored ? -1 : 1, height));
                }
                // In the bay it stands on the ramp's own posts: its skids and step (the legs part) are hidden.
                into[n++] = new ExtraPose { Role = ExtraRole.Hut, Prefab = hutPrefab, Position = p, Rotation = hutRotation, Mirrored = mirrored, HideLegs = shown, Building = true };
            }

            var pedestal = Find(building, e.PedestalModel);
            var pedAt = rampPrefab != null ? SocketLocal(rampPrefab, "pedestal") : null;
            if (pedestal != null && pedAt.HasValue)
                into[n++] = new ExtraPose { Role = ExtraRole.Pedestal, Prefab = pedestal, Position = origin + rampTurn * pedAt.Value, Rotation = rampTurn, Building = true };

            // The stop gate (unloadramp.json gate): its post on the line's centreline, postClear inside the chair's inner end
            // where it crosses the line round the far side of the wheel; the bar along +u.
            var gate = Find(building, e.GateModel);
            if (gate != null)
            {
                float u = (float)(TerminalExtras.WheelU(e.Style) + spec.Gauge / 2 - spec.ChairWidth / 2 - TerminalExtras.GatePostClear);
                into[n++] = new ExtraPose
                {
                    Role = ExtraRole.Gate, Prefab = gate, Position = origin + rampTurn * new Vector3(-(float)spec.Gauge / 2, 0, u), Rotation = rampTurn, Building = true,
                };
            }
            return n;
        }

        static GameObject Find(Func<string, GameObject> building, string id) => id == null ? null : building(id);

        /// <summary>The highest ground under a hut's footprint (its box in its own frame, mirrored by <paramref name="m"/>
        /// along u), on a 4 × 4 grid.</summary>
        static float HighestUnder(Bounds box, Vector3 at, Quaternion rotation, float m, Func<Vector3, double> height)
        {
            float high = float.NegativeInfinity;
            if (height == null) return high;
            for (int i = 0; i <= 3; i++)
                for (int j = 0; j <= 3; j++)
                {
                    var p = new Vector3(Mathf.Lerp(box.min.x, box.max.x, i / 3f), 0, m * Mathf.Lerp(box.min.z, box.max.z, j / 3f));
                    double h = height(at + rotation * p);
                    if (!double.IsNaN(h)) high = Mathf.Max(high, (float)h);
                }
            return high;
        }

        static readonly Dictionary<(GameObject, string), Vector3?> _sockets = new Dictionary<(GameObject, string), Vector3?>();

        /// <summary>A building's socket in its own frame ("&lt;id&gt;_socket_&lt;name&gt;"), or null; cached.</summary>
        public static Vector3? SocketLocal(GameObject prefab, string name)
        {
            if (prefab == null) return null;
            if (_sockets.TryGetValue((prefab, name), out var cached)) return cached;
            Vector3? found = null;
            string suffix = "_socket_" + name;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(suffix, StringComparison.Ordinal)) { found = prefab.transform.InverseTransformPoint(t.position); break; }
            _sockets[(prefab, name)] = found;
            return found;
        }

        static readonly Dictionary<GameObject, Bounds> _boxes = new Dictionary<GameObject, Bounds>();

        /// <summary>A prefab's meshes' box in its own frame (its first level of detail and its legs), cached.</summary>
        public static Bounds LocalBox(GameObject prefab)
        {
            if (_boxes.TryGetValue(prefab, out var cached)) return cached;
            var root = prefab.transform.worldToLocalMatrix;
            bool any = false;
            var box = new Bounds();
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.name.EndsWith("_LOD0", StringComparison.Ordinal)) continue;
                var b = mf.sharedMesh.bounds;
                var m = root * mf.transform.localToWorldMatrix;
                for (int k = 0; k < 8; k++)
                {
                    var c = m.MultiplyPoint3x4(new Vector3((k & 1) != 0 ? b.max.x : b.min.x, (k & 2) != 0 ? b.max.y : b.min.y, (k & 4) != 0 ? b.max.z : b.min.z));
                    if (!any) { box = new Bounds(c, Vector3.zero); any = true; }
                    else box.Encapsulate(c);
                }
            }
            _boxes[prefab] = box;
            return box;
        }
    }
}
