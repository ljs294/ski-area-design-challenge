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
    // Task 4.33: the CSE Super Lynx joined from its two imported assets (FanGun): one LODGroup switching at the fan gun's
    // budgeted distances and within its budget at every level, the head tilting nozzle up within the carriage's range, the
    // tilt spring staying on the head's lug, the propeller the only part that spins, and no garbage from Tilt or Spin.
    // Gate 3 (the tower): every test on both mounts, each with the head it carries; the tower's swivel inside its stop and
    // its free hose following the gun from the clip to the barrel's own hose at every pose.
    [TestFixture(FanGun.Carriage)]
    [TestFixture(FanGun.Tower)]
    public sealed class FanGunTests
    {
        const string SetPath = "Assets/MountainPlanner/Art/Lifts/LiftModels.asset";
        readonly string Mount, HeadId;

        public FanGunTests(string mount)
        {
            Mount = mount;
            HeadId = FanGun.HeadFor(mount);
        }

        GameObject _go;
        FanGun _gun;

        static GameObject Prefab(string id)
        {
            var set = AssetDatabase.LoadAssetAtPath<LiftModelSet>(SetPath);
            return set != null ? set.Find(id) : null;
        }

        [SetUp]
        public void Build()
        {
            var mount = Prefab(Mount);
            var head = Prefab(HeadId);
            Assert.That(mount, Is.Not.Null, "Run Mountain Planner ▸ Import Lifts (demo.bat 22).");
            Assert.That(head, Is.Not.Null);
            _go = Object.Instantiate(mount);
            _go.transform.SetPositionAndRotation(new Vector3(3f, 2f, -5f), Quaternion.Euler(0f, 70f, 0f));   // placed and turned
            _gun = FanGun.Assemble(_go, head);
            Assert.That(_gun, Is.Not.Null);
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

        [Test]
        public void TheWholeGunSwitchesDetailTogetherWithinItsBudget()
        {
            var budget = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath),
                "tools/assets/lifts/budgets.json")))["fangun"]["lods"];
            var head = _gun.Head.transform;
            Assert.That(head.GetComponent<LODGroup>(), Is.Null, "the head joins the carriage's group");
            var group = _go.GetComponent<LODGroup>();
            var lods = group.GetLODs();
            Assert.That(lods.Length, Is.EqualTo(budget.Count));
            float tanHalf = Mathf.Tan(30f * Mathf.Deg2Rad);
            for (int i = 0; i < lods.Length; i++)
            {
                var rs = lods[i].renderers.Where(r => r != null).ToArray();
                Assert.That(rs.Any(r => r.transform.IsChildOf(head)), $"LOD{i} draws the head");
                Assert.That(rs.Any(r => !r.transform.IsChildOf(head)), $"LOD{i} draws the mount");
                Assert.That(rs.Sum(Triangles), Is.LessThanOrEqualTo((int)budget[i]["maxTris"]), $"LOD{i} of the whole gun");
                float until = (float)budget[i]["untilM"];
                float metres = group.size / (2f * tanHalf * lods[i].screenRelativeTransitionHeight);
                Assert.That(metres, Is.EqualTo(until).Within(until * 0.01f), $"LOD{i} switches at {metres:F0} m");
            }
        }

        [Test]
        public void TheHeadTiltsNozzleUpWithinTheCarriagesRange()
        {
            Assert.That(_gun.MinTilt, Is.EqualTo(0f));
            Assert.That(_gun.MaxTilt, Is.EqualTo(30f));
            Assert.That(_gun.TiltDegrees, Is.EqualTo(15f), "it rests at 15 degrees");
            var pivot = _gun.Mount.Socket(FanGun.HeadSocket).position;
            Assert.That((_gun.Head.transform.position - pivot).magnitude, Is.LessThan(0.001f), "the head's pivot on the socket");
            float reach = _gun.Head.Socket("nozzle").localPosition.z;
            float previous = float.NegativeInfinity;
            foreach (float t in new[] { 0f, 10f, 20f, 30f })
            {
                _gun.Tilt(t);
                var n = _gun.Nozzle.position - pivot;
                Assert.That(n.y, Is.EqualTo(reach * Mathf.Sin(t * Mathf.Deg2Rad)).Within(0.002f), $"the nozzle's rise at {t} degrees");
                Assert.That(Vector3.Dot(n, _go.transform.forward), Is.GreaterThan(0f), "it still fires forward");
                Assert.That(n.y, Is.GreaterThan(previous));
                previous = n.y;
            }
            _gun.Tilt(-10f);
            Assert.That(_gun.TiltDegrees, Is.EqualTo(0f), "held at the bottom of the range");
            _gun.Tilt(45f);
            Assert.That(_gun.TiltDegrees, Is.EqualTo(30f), "held at the top of the range");
        }

        [Test]
        public void TheTiltSpringStaysOnTheHeadsLug()
        {
            _gun.Tilt(_gun.RestTilt);
            Assert.That((_gun.LugPosition - _gun.Mount.Socket("tilt_top").position).magnitude, Is.LessThan(0.001f), "built on the lug at rest");
            var spring = _gun.Mount.Pivot(FanGun.SpringPivot);
            var near = _go.GetComponent<LODGroup>().GetLODs()[0].renderers.First(r => r != null && r.transform.IsChildOf(spring));
            var lug0 = Vector3.zero;
            foreach (float t in new[] { 0f, 7.5f, 15f, 22.5f, 30f })
            {
                _gun.Tilt(t);
                if (t == 0f) lug0 = _gun.LugPosition;
                Assert.That((_gun.SpringEnd - _gun.LugPosition).magnitude, Is.LessThan(0.005f), $"the spring's end at {t} degrees");
                // the drawn spring itself reaches the lug: its farthest point along it, from its base
                var from = spring.parent.position;
                var along = _gun.LugPosition - from;
                var mesh = near.GetComponent<MeshFilter>().sharedMesh;
                float reach = mesh.vertices.Max(v => Vector3.Dot(near.transform.TransformPoint(v) - from, along.normalized));
                Assert.That(reach, Is.EqualTo(along.magnitude).Within(0.005f), $"the drawn spring reaches the lug at {t} degrees");
            }
            Assert.That((_gun.LugPosition - lug0).magnitude, Is.GreaterThan(0.05f), "the lug moves with the tilt");
        }

        [Test]
        public void OnlyThePropellerSpins()
        {
            var parts = _go.GetComponentsInChildren<Transform>(true);
            var before = parts.ToDictionary(t => t, t => t.localRotation);
            int prop = System.Array.FindIndex(_gun.Head.Pivots, p => p.name.EndsWith("_pivot_prop", System.StringComparison.Ordinal));
            var propeller = _gun.Head.Pivots[prop];
            _gun.Spin(0.05f, 4f);   // 72 degrees
            float turned = Quaternion.Angle(before[propeller], propeller.localRotation);
            Assert.That(turned, Is.EqualTo(72f).Within(0.1f));
            var axis = _gun.Head.PivotAxes[prop];
            Assert.That((propeller.localRotation * axis - before[propeller] * axis).magnitude, Is.LessThan(1e-4f), "about its own axis");
            foreach (var t in parts)
                if (t != propeller) Assert.That(Quaternion.Angle(before[t], t.localRotation), Is.LessThan(0.01f), t.name);
        }

        [Test]
        public void TiltAndSpinMakeNoGarbage()
        {
            _gun.Tilt(20f);
            _gun.Spin(0.016f, 4f);
            _gun.Aim(40f, 12f);
            Assert.That(() => { _gun.Tilt(21f); _gun.Spin(0.016f, 4f); _gun.Tilt(19f); _gun.Swivel(41f); _gun.Aim(77.5f, 22.5f); },
                Is.Not.AllocatingGCMemory());
        }

        void TowerOnly()
        {
            if (Mount != FanGun.Tower) Assert.Ignore("The carriage has no swivel and no free hose.");
        }

        // the nozzle's heading from the mount's forward, degrees clockwise seen from above (toward its right)
        float Heading()
        {
            var n = _go.transform.InverseTransformDirection(_gun.Nozzle.position - _gun.Head.transform.position);
            return Mathf.Atan2(n.x, n.z) * Mathf.Rad2Deg;
        }

        [Test]
        public void TheTowerSwivelsInsideItsStop()
        {
            TowerOnly();
            Assert.That(_gun.HasSwivel, Is.True);
            // Rev I (owner): parked in the middle of the stop, so it turns both ways; the stop is the build's (dims)
            float min = _gun.MinSwivel, max = _gun.MaxSwivel;
            Assert.That(min, Is.LessThan(0f), "it turns one way from 0");
            Assert.That(max, Is.GreaterThan(0f), "and the other");
            Assert.That(max - min, Is.EqualTo(150f).Within(0.01f), "through 150 degrees");
            Assert.That(_gun.ParkSwivel, Is.EqualTo((min + max) / 2f).Within(0.01f), "parked in the middle");
            Assert.That(_gun.SwivelDegrees, Is.EqualTo(_gun.ParkSwivel), "parked");
            foreach (float f in new[] { 0f, 0.25f, 0.5f, 0.6f, 1f })
            {
                float s = Mathf.Lerp(min, max, f);
                _gun.Aim(s, 0f);
                var pivot = _gun.Mount.Socket(FanGun.HeadSocket).position;
                Assert.That((_gun.Head.transform.position - pivot).magnitude, Is.LessThan(0.001f), $"the head on its socket at {s}");
                var flat = _go.transform.InverseTransformPoint(pivot);
                Assert.That(new Vector2(flat.x, flat.z).magnitude, Is.LessThan(0.001f), $"the pivot on the mast's axis at {s}");
                Assert.That(Mathf.DeltaAngle(Heading(), s), Is.EqualTo(0f).Within(0.5f), $"the barrel turned {s} degrees");
            }
            _gun.Swivel(-90f);
            var rear = _go.transform.InverseTransformDirection(_gun.Head.transform.position - _gun.Nozzle.position);
            Assert.That(rear.x, Is.GreaterThan(0.3f), "at -90 the head's rear has gone round to the gun's right (a positive turn takes it left, as the build counts it)");
            _gun.Swivel(min - 20f);
            Assert.That(_gun.SwivelDegrees, Is.EqualTo(min), "held at the stop's start");
            _gun.Swivel(max + 50f);
            Assert.That(_gun.SwivelDegrees, Is.EqualTo(max), "held at the stop's end");
        }

        static float ToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var d = b - a;
            float u = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-12f));
            return (p - (a + d * u)).magnitude;
        }

        [Test]
        public void TheHoseFollowsTheGun()
        {
            TowerOnly();
            var hose = _gun.Hose;
            Assert.That(hose, Is.Not.Null, "the tower's free hose bends (its model imports readable)");
            Assert.That(hose.MeshCount, Is.EqualTo(2), "LOD0 and LOD1 draw it");
            var clip = _gun.Mount.Socket("hose_clip");
            var barrelHose = _gun.Head.Socket("hose");
            var outward = new Vector3(_gun.Head.Dim("hoseEndDirV", float.NaN), _gun.Head.Dim("hoseEndDirW", float.NaN), _gun.Head.Dim("hoseEndDirU", float.NaN));
            Assert.That(outward.magnitude, Is.EqualTo(1f).Within(0.01f), "the barrel hose's way out (head dims)");
            var meshes = _gun.Mount.Pivot(FlexHose.PivotName).GetComponentsInChildren<MeshFilter>(true);
            float mastTop = _go.transform.InverseTransformPoint(_gun.Mount.Socket(FanGun.HeadSocket).position).y - 1.2f;   // below the flange and the swivel
            float clearance = (_gun.Mount.Dim("mastD", float.NaN) + _gun.Mount.Dim("hoseD", float.NaN)) / 2000f + 0.04f;
            var poses = new System.Collections.Generic.List<Vector2>();
            float s0 = _gun.MinSwivel, s1 = _gun.MaxSwivel;
            for (float s = s0; s <= s1 + 0.01f; s += 5f)
                for (int t = 0; t <= 30; t += 5) poses.Add(new Vector2(s, t));
            int grid = poses.Count;
            Assert.That(grid, Is.EqualTo(217), "every baked pose");
            for (int k = 1; k <= 40; k++)   // in between: a fixed, even spread (golden-ratio steps)
                poses.Add(new Vector2(Mathf.Lerp(s0, s1, Mathf.Repeat(k * 0.618034f, 1f)), 30f * Mathf.Repeat(k * 0.754878f, 1f)));
            for (int p = 0; p < poses.Count; p++)
            {
                float s = poses[p].x, t = poses[p].y;
                _gun.Aim(s, t);
                string at = $"swivel {s:F1}, tilt {t:F1}";
                int n = hose.PointCount;
                Assert.That((hose.Point(0) - clip.position).magnitude, Is.LessThan(0.001f), "starts on its clip at " + at);
                Assert.That((hose.Point(n - 1) - barrelHose.position).magnitude, Is.LessThan(0.001f), "ends on the barrel's own hose at " + at);
                Assert.That(hose.EndCorrection, Is.LessThan(p < grid ? 0.001f : 0.005f), "the table meets the posed gun at " + at);
                var last = (hose.Point(n - 1) - hose.Point(n - 2)).normalized;
                var into = -_gun.Head.transform.TransformDirection(outward);
                // 13 points spread evenly (the shape approved at Gate 2): the last chord cuts the hose's final bend by up to
                // 19 degrees, inside the lip's 78 mm clamp (the solver's own end link is in line)
                Assert.That(Vector3.Angle(last, into), Is.LessThan(20f), "carries on along the barrel hose at " + at);
                for (int k = 0; k < n - 1; k++)
                    for (int q = 0; q <= 4; q++)
                    {
                        var x = _go.transform.InverseTransformPoint(Vector3.Lerp(hose.Point(k), hose.Point(k + 1), q / 4f));
                        if (x.y > mastTop) continue;
                        Assert.That(new Vector2(x.x, x.z).magnitude, Is.GreaterThanOrEqualTo(clearance), "clear of the mast at " + at);
                    }
                if (p % 37 != 0) continue;   // the drawn mesh: a few poses
                foreach (var f in meshes)
                {
                    float worst = 0f;
                    foreach (var v in f.sharedMesh.vertices)
                    {
                        var w = f.transform.TransformPoint(v);
                        float d = float.PositiveInfinity;
                        for (int k = 0; k < n - 1; k++) d = Mathf.Min(d, ToSegment(w, hose.Point(k), hose.Point(k + 1)));
                        worst = Mathf.Max(worst, d);
                    }
                    Assert.That(worst, Is.LessThan(0.06f), $"{f.name} round its centreline at {at}");
                }
            }
        }
    }
}
