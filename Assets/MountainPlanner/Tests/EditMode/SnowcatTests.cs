using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.Presentation.Lifts;
using MountainPlanner.World.Lifts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace MountainPlanner.Tests
{
    // Task 4.33 build 4: the Skogkatt 800 W joined from its two imported assets (Snowcat): one LODGroup within the
    // groomer's budget at every level, every part held inside its measured stops, the blade kept upright by the linkage
    // table, each ram's barrel and rod in one line between their pins, the tracks rolling one apart from the other with
    // the wheels and sprockets turning to match, the lamps switched by material, and no garbage from posing or driving.
    public sealed class SnowcatTests
    {
        const string SetPath = "Assets/MountainPlanner/Art/Lifts/LiftModels.asset";
        const string Materials = "Assets/MountainPlanner/Art/Lifts/Materials/";
        const float Mm = 0.001f;

        GameObject _go;
        Snowcat _cat;

        static GameObject Prefab(string id)
        {
            var set = AssetDatabase.LoadAssetAtPath<LiftModelSet>(SetPath);
            return set != null ? set.Find(id) : null;
        }

        [SetUp]
        public void Build()
        {
            var body = Prefab(Snowcat.Body);
            var winch = Prefab(Snowcat.Winch);
            Assert.That(body, Is.Not.Null, "Run Mountain Planner ▸ Import Lifts (demo.bat 22).");
            Assert.That(winch, Is.Not.Null);
            _go = Object.Instantiate(body);
            _go.transform.SetPositionAndRotation(new Vector3(3f, 2f, -5f), Quaternion.Euler(4f, 70f, -3f));   // placed, turned, on a slope
            _cat = Snowcat.Assemble(_go, winch);
            Assert.That(_cat, Is.Not.Null);
        }

        [TearDown]
        public void Release()
        {
            if (_go != null) Object.DestroyImmediate(_go);
        }

        static int Triangles(Renderer r)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            int tris = 0;
            for (int s = 0; s < mesh.subMeshCount; s++) tris += (int)mesh.GetIndexCount(s) / 3;
            return tris;
        }

        static IEnumerable<Snowcat.Part> Parts() => Enumerable.Range(0, Snowcat.PartCount).Select(i => (Snowcat.Part)i);

        [Test]
        public void TheWholeMachineSwitchesDetailTogetherWithinItsBudget()
        {
            var budget = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath),
                "tools/assets/lifts/budgets.json")))["groomer"]["lods"];
            var winch = _cat.WinchRig.transform;
            Assert.That(winch.GetComponent<LODGroup>(), Is.Null, "the winch joins the body's group");
            Assert.That((winch.position - _cat.Rig.Socket(Snowcat.WinchSocket).position).magnitude, Is.LessThan(Mm), "the winch on its socket");
            var group = _go.GetComponent<LODGroup>();
            var lods = group.GetLODs();
            Assert.That(lods.Length, Is.EqualTo(budget.Count));
            float tanHalf = Mathf.Tan(30f * Mathf.Deg2Rad);
            int previous = int.MaxValue;
            for (int i = 0; i < lods.Length; i++)
            {
                var rs = lods[i].renderers.Where(r => r != null).ToArray();
                Assert.That(rs.Any(r => r.transform.IsChildOf(winch)), $"LOD{i} draws the winch");
                Assert.That(rs.Any(r => !r.transform.IsChildOf(winch)), $"LOD{i} draws the machine");
                int tris = rs.Sum(Triangles);
                Assert.That(tris, Is.LessThanOrEqualTo((int)budget[i]["maxTris"]), $"LOD{i} of the whole machine");
                Assert.That(tris, Is.LessThan(previous), $"LOD{i} is lighter than the level before");
                previous = tris;
                float until = (float)budget[i]["untilM"];
                float metres = group.size / (2f * tanHalf * lods[i].screenRelativeTransitionHeight);
                Assert.That(metres, Is.EqualTo(until).Within(until * 0.01f), $"LOD{i} switches at {metres:F0} m");
            }
        }

        [Test]
        public void ThePlainMachineHasNoWinch()
        {
            var plain = Object.Instantiate(Prefab(Snowcat.Body));
            try
            {
                var cat = Snowcat.Assemble(plain, null);
                Assert.That(cat, Is.Not.Null);
                Assert.That(cat.HasWinch, Is.False);
                Assert.That(cat.Has(Snowcat.Part.WinchTurn), Is.False);
                Assert.That(cat.Has(Snowcat.Part.BoomPitch), Is.False);
                Assert.That(cat.Has(Snowcat.Part.BladeLift) && cat.Has(Snowcat.Part.TillerLift));
                cat.Pose(Snowcat.Part.WinchTurn, 40f);   // nothing to turn, nothing thrown
                Assert.That(cat.Angle(Snowcat.Part.WinchTurn), Is.EqualTo(0f));
                Assert.That(plain.GetComponentsInChildren<LiftRig>(true).Length, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(plain); }
        }

        [Test]
        public void EveryPartIsHeldInsideItsStops()
        {
            foreach (var part in Parts())
            {
                Assert.That(_cat.Has(part), Snowcat.Name(part));
                var range = _cat.Range(part);
                Assert.That(range.x, Is.LessThanOrEqualTo(0f).And.LessThan(range.y), $"{Snowcat.Name(part)}: its stops hold the rest pose");
                if (part == Snowcat.Part.WinchTurn) continue;   // the turret goes round and round
                _cat.Pose(part, range.y + 50f);
                Assert.That(_cat.Angle(part), Is.EqualTo(range.y), $"{Snowcat.Name(part)} held at its upper stop");
                _cat.Pose(part, range.x - 50f);
                Assert.That(_cat.Angle(part), Is.EqualTo(range.x), $"{Snowcat.Name(part)} held at its lower stop");
                _cat.Pose(part, 0f);
            }
            _cat.Pose(Snowcat.Part.WinchTurn, 400f);
            Assert.That(Mathf.DeltaAngle(_cat.Angle(Snowcat.Part.WinchTurn), 40f), Is.EqualTo(0f).Within(1e-3f), "the turret wraps round");
            // the boom is lifted to swing clear as the turret leaves its rest, and comes back down to where it is held
            _cat.Pose(Snowcat.Part.WinchTurn, 0f);
            Assert.That(_cat.BoomDegrees, Is.EqualTo(0f));
            _cat.Pose(Snowcat.Part.WinchTurn, 90f);
            Assert.That(_cat.Angle(Snowcat.Part.BoomPitch), Is.EqualTo(0f), "held where it was");
            Assert.That(_cat.BoomDegrees, Is.EqualTo(_cat.BoomClear).And.InRange(8f, 20f), "lifted to swing");
            _cat.Pose(Snowcat.Part.WinchTurn, 0f);
            Assert.That(_cat.BoomDegrees, Is.EqualTo(0f));
            var boom = _cat.WinchRig.Socket("rope");
            var before = boom.position;
            _cat.Pose(Snowcat.Part.BoomPitch, 20f);
            Assert.That(Vector3.Dot(boom.position - before, _go.transform.up), Is.GreaterThan(0.3f), "the boom pitches its tip up");
        }

        [Test]
        public void TheBladeStaysUprightAsItLiftsAndTheTillerRises()
        {
            var level = _cat.Rig.Pivot("blade_level");
            var blade = _cat.Rig.Pivot("blade_tilt");
            float y0 = _go.transform.InverseTransformPoint(blade.position).y;
            var range = _cat.Range(Snowcat.Part.BladeLift);
            for (float lift = range.x; lift <= range.y; lift += 2.5f)
            {
                _cat.Pose(Snowcat.Part.BladeLift, lift);
                Assert.That(Quaternion.Angle(_go.transform.rotation, level.rotation), Is.LessThan(3.5f), $"the blade's lean at lift {lift}");
            }
            Assert.That(_go.transform.InverseTransformPoint(blade.position).y, Is.GreaterThan(y0 + 0.3f), "the lift raises the blade");

            var drum = _cat.Rig.Pivot("tiller_drum");
            float t0 = _go.transform.InverseTransformPoint(drum.position).y;
            _cat.Pose(Snowcat.Part.TillerLift, _cat.Range(Snowcat.Part.TillerLift).y);
            Assert.That(_go.transform.InverseTransformPoint(drum.position).y, Is.GreaterThan(t0 + 0.5f), "the lift raises the tiller");
        }

        // a ram is a barrel on one pin and a rod on the other, each aimed at the other's pin: (barrel, rod, their sockets)
        static readonly (string, string, string, string)[] Rams =
        {
            ("blade_ram", "blade_rod", "blade_ram_to", "blade_rod_to"), ("wing_ram_r", "wing_rod_r", "wing_ram_to_r", "wing_rod_to_r"),
            ("wing_ram_l", "wing_rod_l", "wing_ram_to_l", "wing_rod_to_l"), ("tiller_ram", "tiller_rod", "tiller_ram_to", "tiller_rod_to"),
        };

        /// <summary>How far a part's near-level mesh reaches from its pin along a direction, m.</summary>
        static float Reach(Transform pivot, Vector3 along)
        {
            var filter = pivot.GetComponentsInChildren<MeshFilter>(true).First(f => f.name.EndsWith("_LOD0"));
            return filter.sharedMesh.vertices.Max(v => Vector3.Dot(filter.transform.TransformPoint(v) - pivot.position, along));
        }

        void Mixed(float k)
        {
            foreach (var part in Parts())
            {
                var r = _cat.Range(part);
                _cat.Set(part, Mathf.Lerp(r.x, r.y, Mathf.Repeat(k + 0.37f * (int)part, 1f)));
            }
            _cat.Apply();
        }

        [Test]
        public void EveryRamStaysInOneLineBetweenItsPins()
        {
            var rig = _cat.Rig;
            Assert.That(_cat.AimedCount, Is.EqualTo(9), "seven ram halves... and the blade's upper link: nine aimed parts");
            float ram0 = 0f;
            foreach (float k in new[] { 0f, 0.13f, 0.31f, 0.5f, 0.77f, 0.999f })
            {
                Mixed(k);
                for (int i = 0; i < _cat.AimedCount; i++) Assert.That(_cat.AimError(i), Is.LessThan(Mm), $"aimed part {i} at pose {k}");
                foreach (var (barrel, rod, barrelTo, rodTo) in Rams)
                {
                    var a = rig.Pivot(barrel);
                    var b = rig.Pivot(rod);
                    Assert.That((rig.Socket(barrelTo).position - b.position).magnitude, Is.LessThan(Mm), $"{barrel} aims at {rod}'s pin");
                    Assert.That((rig.Socket(rodTo).position - a.position).magnitude, Is.LessThan(Mm), $"{rod} aims at {barrel}'s pin");
                    // the rod never pulls out of its barrel: their drawn lengths along the line between the pins overlap
                    // (a part may be a pair of rams side by side, so only the reach along the line counts)
                    var gap = b.position - a.position;
                    float reach = Reach(a, gap.normalized) + Reach(b, -gap.normalized);
                    Assert.That(reach, Is.GreaterThan(gap.magnitude + 0.02f), $"{rod} stays in {barrel} at pose {k}");
                }
                if (k == 0f) ram0 = (rig.Pivot("blade_ram").position - rig.Pivot("blade_rod").position).magnitude;
            }
            // the lift ram's length follows the build's table (mm)
            var lifts = rig.Table("bladeLift");
            var lengths = rig.Table("bladeRam");
            Assert.That(lifts, Is.Not.Null.And.Length.GreaterThan(3));
            Mixed(0f);
            for (int i = 0; i < lifts.Length; i++)
            {
                foreach (var part in Parts()) _cat.Set(part, 0f);
                _cat.Pose(Snowcat.Part.BladeLift, lifts[i]);
                float length = (rig.Pivot("blade_ram").position - rig.Pivot("blade_rod").position).magnitude;
                Assert.That(length, Is.EqualTo(lengths[i] * Mm).Within(0.004f), $"the lift ram at {lifts[i]} degrees");
            }
            Assert.That(ram0, Is.GreaterThan(0.3f));
        }

        [Test]
        public void OnlyTheWheelsTheShaftAndTheSheaveSpin()
        {
            var body = _cat.Rig;
            var spinners = Enumerable.Range(0, body.Pivots.Length).Where(body.Spins).Select(i => body.Pivots[i].name).ToArray();
            Assert.That(spinners.Count(n => n.Contains("_pivot_wheel")), Is.EqualTo(10), "five road wheels a side");
            Assert.That(spinners.Count(n => n.Contains("_pivot_idler")), Is.EqualTo(2));
            Assert.That(spinners.Count(n => n.Contains("_pivot_sprocket")), Is.EqualTo(2));
            Assert.That(spinners.Count(n => n.EndsWith("_pivot_tiller_drum")), Is.EqualTo(1));
            Assert.That(spinners.Length, Is.EqualTo(15));
            var winch = _cat.WinchRig;
            Assert.That(Enumerable.Range(0, winch.Pivots.Length).Count(winch.Spins), Is.EqualTo(1), "the boom's sheave");
        }

        [Test]
        public void DrivingRollsEachTrackAndTurnsItsWheels()
        {
            var rig = _cat.Rig;
            float pitch = rig.Dim("grouserPitch", 0f) * Mm, radius = rig.Dim("wheelRadius", 0f) * Mm;
            int teeth = Mathf.RoundToInt(rig.Dim("sprocketTeeth", 0f));
            Assert.That(pitch, Is.EqualTo(0.18f).Within(0.01f));
            Assert.That(_cat.Pitch, Is.EqualTo(pitch).Within(1e-6f));
            Assert.That(teeth, Is.EqualTo(14));
            var wheel = rig.Pivot("wheel_a3_r") ?? rig.Pivots.First(p => p.name.Contains("_pivot_wheel") && p.name.EndsWith("_r"));
            var wheelLeft = rig.Pivots.First(p => p.name.Contains("_pivot_wheel") && p.name.EndsWith("_l"));
            var sprocket = rig.Pivots.First(p => p.name.Contains("_pivot_sprocket") && p.name.EndsWith("_r"));
            var rest = wheel.localRotation;
            var restLeft = wheelLeft.localRotation;
            var restSprocket = sprocket.localRotation;
            // a point on top of the wheel goes forward as the machine drives forward
            var top = wheel.InverseTransformPoint(wheel.position + _go.transform.up * radius);
            var before = wheel.TransformPoint(top);
            _cat.Drive(-0.05f, 0.05f);
            Assert.That(Vector3.Dot(wheel.TransformPoint(top) - before, _go.transform.forward), Is.GreaterThan(0.04f), "the right wheel's top goes forward");
            _cat.Drive(0.05f, -0.05f);

            float left = 0.25f, right = 0.4f;
            _cat.Drive(left, right);
            Assert.That(_cat.RightBars, Is.EqualTo(right / pitch).Within(1e-3f));
            Assert.That(_cat.LeftBars, Is.EqualTo(left / pitch).Within(1e-3f));
            Assert.That(Quaternion.Angle(rest, wheel.localRotation), Is.EqualTo(Mathf.Abs(Mathf.DeltaAngle(0f, right / radius * Mathf.Rad2Deg))).Within(0.05f), "distance over radius");
            Assert.That(Quaternion.Angle(restLeft, wheelLeft.localRotation), Is.EqualTo(Mathf.Abs(Mathf.DeltaAngle(0f, left / radius * Mathf.Rad2Deg))).Within(0.05f));
            Assert.That(Quaternion.Angle(restSprocket, sprocket.localRotation), Is.EqualTo(Mathf.Abs(Mathf.DeltaAngle(0f, right / pitch * 360f / teeth))).Within(0.05f), "one tooth a bar");

            var block = new MaterialPropertyBlock();
            int id = Shader.PropertyToID("_TrackRoll");
            foreach (var (pivot, bars) in new[] { ("track_r", _cat.RightBars), ("track_l", _cat.LeftBars) })
            {
                var renderers = rig.Pivot(pivot).GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length, Is.EqualTo(2), $"{pivot}: the two near levels");
                foreach (var r in renderers)
                {
                    r.GetPropertyBlock(block);
                    Assert.That(block.GetFloat(id), Is.EqualTo(Mathf.Repeat(bars, 1f)).Within(1e-4f), r.name);
                    Assert.That(r.sharedMaterials.All(m => m.name == "LiftTrack" && m.IsKeywordEnabled("_TRACK_ROLL")), r.name);
                }
            }
            // a whole turn of the sprocket later the track stands as it did
            _cat.Drive(-left, -right);
            _cat.Drive(teeth * pitch, teeth * pitch);
            Assert.That(Quaternion.Angle(restSprocket, sprocket.localRotation), Is.LessThan(0.05f));
            rig.Pivot("track_r").GetComponentInChildren<Renderer>(true).GetPropertyBlock(block);
            Assert.That(Mathf.Repeat(block.GetFloat(id) + 0.5f, 1f), Is.EqualTo(0.5f).Within(1e-3f));
        }

        [Test]
        public void EveryBarRollsOntoItsNeighbour()
        {
            // UV3 is a bar vertex's slide to its place one bar on (along the machine, up), UV4.x its turn: only the track
            // parts carry them, and every vertex lands on the track's own surface, on another bar.
            foreach (var filter in _go.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                var slide = new List<Vector2>();
                var turn = new List<Vector2>();
                mesh.GetUVs(3, slide);
                mesh.GetUVs(4, turn);
                bool track = filter.transform.parent != null && filter.transform.parent.name.Contains("_pivot_track_");
                if (!track)
                {
                    Assert.That(slide.Count + turn.Count, Is.EqualTo(0), $"{filter.name} carries no roll");
                    Assert.That(filter.GetComponent<Renderer>().sharedMaterials.Any(m => m.name == "LiftTrack"), Is.False, filter.name);
                    continue;
                }
                Assert.That(slide.Count, Is.EqualTo(mesh.vertexCount), $"{filter.name} UV3 (slide)");
                Assert.That(turn.Count, Is.EqualTo(mesh.vertexCount), $"{filter.name} UV4 (turn)");
                var at = mesh.vertices;
                var cells = new HashSet<(int, int, int)>();
                const float Cell = 0.004f;
                foreach (var p in at) cells.Add((Mathf.RoundToInt(p.x / Cell), Mathf.RoundToInt(p.y / Cell), Mathf.RoundToInt(p.z / Cell)));
                int landed = 0;
                float longest = 0f;
                for (int i = 0; i < at.Length; i++)
                {
                    var to = at[i] + new Vector3(0f, slide[i].y, slide[i].x);
                    longest = Mathf.Max(longest, slide[i].magnitude);
                    var c = (Mathf.RoundToInt(to.x / Cell), Mathf.RoundToInt(to.y / Cell), Mathf.RoundToInt(to.z / Cell));
                    bool hit = false;
                    for (int dx = -1; dx <= 1 && !hit; dx++)
                        for (int dy = -1; dy <= 1 && !hit; dy++)
                            for (int dz = -1; dz <= 1 && !hit; dz++)
                                hit = cells.Contains((c.Item1 + dx, c.Item2 + dy, c.Item3 + dz));
                    if (hit) landed++;
                    Assert.That(slide[i].magnitude, Is.InRange(0.05f, 0.32f), $"{filter.name}: a bar's step is about one pitch (more at a spike's tip round the ends)");
                    Assert.That(Mathf.Abs(turn[i].x), Is.LessThan(1.0f), $"{filter.name}: a bar turns less than a radian a step");
                }
                // the bars were traced one by one, so their sections differ by a millimetre or two: nearly every vertex
                // has a neighbour's vertex within a few millimetres of where it lands
                Assert.That(landed, Is.GreaterThan(at.Length * 0.9f), $"{filter.name}: {landed} of {at.Length} vertices land on the next bar");
                Assert.That(longest, Is.GreaterThan(0.15f));
            }
        }

        [Test]
        public void TheLensesCarryTheirMarksAndTheLampsSwitchByMaterial()
        {
            var marks = new HashSet<int>();
            foreach (var filter in _go.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.EndsWith("_LOD0")))
            {
                var data = new List<Vector2>();
                filter.sharedMesh.GetUVs(1, data);
                foreach (var d in data) marks.Add(Mathf.RoundToInt(d.y));
            }
            Assert.That(marks, Is.EquivalentTo(new[] { 0, 1, 5, 6 }), "no livery but the red; lamps and tail lamps (5), beacons (6)");

            var structure = AssetDatabase.LoadAssetAtPath<Material>(Materials + "LiftStructure.mat");
            var materials = new LiftMaterials(structure, AssetDatabase.LoadAssetAtPath<Material>(Materials + "LiftGlass.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(Materials + "LiftChair.mat"));
            try
            {
                materials.Apply(_go, Snowcat.Red);
                int glow = Shader.PropertyToID("_LampGlow");
                Material[] Painted() => _go.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials)
                    .Where(m => m.name.StartsWith("LiftStructure")).Distinct().ToArray();   // not the glass, not the tracks
                Assert.That(Painted().Length, Is.EqualTo(1), "one red copy for the whole machine");
                Assert.That(Painted()[0].GetFloat(glow), Is.EqualTo(0f));
                Assert.That((Color32)Painted()[0].GetColor("_LiveryColor"), Is.EqualTo((Color32)Snowcat.Red));
                _cat.Lights(materials, true);
                Assert.That(_cat.LampsOn);
                Assert.That(Painted().Length, Is.EqualTo(1));
                Assert.That(Painted()[0].GetFloat(glow), Is.EqualTo(LiftMaterials.LampGlow), "the lit twin");
                var lit = Painted()[0];
                _cat.Lights(materials, false);
                Assert.That(Painted()[0].GetFloat(glow), Is.EqualTo(0f));
                _cat.Lights(materials, true);
                Assert.That(Painted()[0], Is.SameAs(lit), "one lit twin, made once");
            }
            finally { materials.Dispose(); }
        }

        [Test]
        public void TheHousingTurnsClearOfTheBody()
        {
            // The turret turns all the way round, so only the distance from its axis matters: in every 5 mm ring round
            // the axis, the housing's lowest point stays above the body's highest (the engine cover rising toward the cab).
            var socket = _cat.Rig.Socket(Snowcat.WinchSocket);
            Transform turret = _cat.WinchRig.Pivot("winch_turret"), boom = _cat.WinchRig.Pivot("winch_boom");
            const float Ring = 0.005f, Reach = 1.2f, Step = 0.004f;
            int count = Mathf.CeilToInt(Reach / Ring);
            var top = Enumerable.Repeat(float.NegativeInfinity, count).ToArray();
            var low = Enumerable.Repeat(float.PositiveInfinity, count).ToArray();
            foreach (var r in _go.GetComponent<LODGroup>().GetLODs()[0].renderers)
            {
                bool housing = r.transform.IsChildOf(turret) && !r.transform.IsChildOf(boom);
                if (r.transform.IsChildOf(_cat.WinchRig.transform) && !housing) continue;   // the boom, the sheave, the ring's foot
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var v = mesh.vertices;
                var tris = mesh.triangles;
                var toSocket = socket.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++) v[i] = toSocket.MultiplyPoint3x4(v[i]);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    Vector3 a = v[tris[t]], b = v[tris[t + 1]], c = v[tris[t + 2]];
                    float near = Mathf.Min(new Vector2(a.x, a.z).magnitude, new Vector2(b.x, b.z).magnitude, new Vector2(c.x, c.z).magnitude);
                    if (near > Reach + 3f || Mathf.Max(a.y, b.y, c.y) < -0.3f) continue;
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max((b - a).magnitude, (c - a).magnitude, (c - b).magnitude) / Step));
                    for (int i = 0; i <= steps; i++)
                        for (int j = 0; j <= steps - i; j++)
                        {
                            var p = a + (b - a) * ((float)i / steps) + (c - a) * ((float)j / steps);
                            int k = (int)(new Vector2(p.x, p.z).magnitude / Ring);
                            if (k >= count) continue;
                            if (housing) low[k] = Mathf.Min(low[k], p.y);
                            else top[k] = Mathf.Max(top[k], p.y);
                        }
                }
            }
            int rings = 0;
            for (int k = 0; k < count; k++)
            {
                if (float.IsInfinity(low[k]) || float.IsInfinity(top[k])) continue;
                rings++;
                Assert.That(low[k] - top[k], Is.GreaterThan(0.004f), $"the housing over the body {k * Ring * 1000f:0} mm from the turret's axis");
            }
            Assert.That(rings, Is.GreaterThan(120), "the housing reaches out over the body");
        }

        [Test]
        public void PosingAndDrivingMakeNoGarbage()
        {
            Mixed(0.3f);
            _cat.Drive(0.1f, 0.2f);
            _cat.SpinTiller(0.016f, 6f);
            Assert.That(() =>
            {
                _cat.Set(Snowcat.Part.BladeLift, 12f);
                _cat.Set(Snowcat.Part.WingLeft, 30f);
                _cat.Set(Snowcat.Part.TillerLift, 20f);
                _cat.Set(Snowcat.Part.WinchTurn, 123f);
                _cat.Apply();
                _cat.Pose(Snowcat.Part.BoomPitch, 9f);
                _cat.Drive(0.03f, -0.02f);
                _cat.SpinTiller(0.016f, 6f);
            }, Is.Not.AllocatingGCMemory());
        }
    }
}
