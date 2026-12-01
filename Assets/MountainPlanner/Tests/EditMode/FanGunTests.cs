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
    public sealed class FanGunTests
    {
        const string SetPath = "Assets/MountainPlanner/Art/Lifts/LiftModels.asset";
        const string Mount = "cse_super_lynx_carriage", HeadId = "cse_super_lynx_head";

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
                Assert.That(rs.Any(r => !r.transform.IsChildOf(head)), $"LOD{i} draws the carriage");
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
            Assert.That(() => { _gun.Tilt(21f); _gun.Spin(0.016f, 4f); _gun.Tilt(19f); }, Is.Not.AllocatingGCMemory());
        }
    }
}
