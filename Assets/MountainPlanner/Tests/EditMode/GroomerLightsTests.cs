using MountainPlanner.Presentation.Buildings;
using MountainPlanner.Presentation.Lifts;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace MountainPlanner.Tests
{
    // Task 4.33 Gate 4 (GO-13 v2): the groomers' lamps as light on the mountain (GroomerLights). A lit machine goes
    // into the shaders' list with its floods above it, aimed ahead and behind and a little down; a parked one does not;
    // its lamps come up over a moment and dip when it is put on a far run; the pools show only at night while the
    // beacon lenses flash by day too; two quick flashes a second, each machine on its own beat; no garbage.
    public sealed class GroomerLightsTests
    {
        static readonly int ParamsId = Shader.PropertyToID("_CatLampParams"), BeaconGlowId = Shader.PropertyToID("_BeaconGlow");
        GameObject _go;

        [SetUp] public void Make() => _go = new GameObject("machine");

        [TearDown]
        public void Clean()
        {
            Object.DestroyImmediate(_go);
            GroomerLights.Hide();
        }

        [Test]
        public void ALitMachineIsInTheListWithItsFloodsAboveItAimedAheadAndDown()
        {
            _go.transform.SetPositionAndRotation(new Vector3(100, 50, 200), Quaternion.Euler(0, 90, 0));   // heading east
            var lights = new GroomerLights();
            lights.Begin();
            lights.Add(0, _go.transform, true, 0, 10f);
            Assert.AreEqual(1, lights.Count);
            var lens = lights.FrontLensAt(0);
            Assert.Greater(lens.y, 52.5f, "the lens is up on the cab");
            Assert.Greater(lens.x, 100.5f, "and ahead of the machine's middle");
            Assert.AreEqual(200f, lens.z, 0.01f);
            var aim = lights.FrontAimAt(0);
            Assert.Greater(aim.x, 0.95f, "aimed ahead");
            Assert.Less(aim.y, -0.05f, "and a little down");
            Assert.AreEqual(1f, lights.LevelAt(0), 1e-4f);
        }

        [Test]
        public void APixelFindsOnlyTheMachinesWhoseLightCanReachIt()
        {
            var lights = new GroomerLights();
            var other = new GameObject("other");
            try
            {
                _go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);   // heading north (+z)
                other.transform.SetPositionAndRotation(new Vector3(900, 0, 0), Quaternion.Euler(0, 90, 0));   // heading east
                lights.Begin();
                lights.Add(0, _go.transform, true, 0, 1f);
                lights.Add(5, other.transform, true, 0, 1f);
                lights.Push(1f, 1f);
                Assert.AreEqual(1u, lights.MaskAt(0, 40), "40 m ahead: the first machine's pool");
                Assert.AreEqual(1u, lights.MaskAt(0, -15), "15 m behind: its rear pool");
                Assert.AreEqual(0u, lights.MaskAt(0, -120), "far behind: nobody's");
                Assert.AreEqual(2u, lights.MaskAt(940, 0), "ahead of the second: its bit (its place in the list)");
                Assert.AreEqual(0u, lights.MaskAt(450, 0), "between them: none");
                Assert.AreEqual(0u, lights.MaskAt(5000, 5000), "off the grid: none");
            }
            finally { Object.DestroyImmediate(other); lights.Dispose(); }
        }

        [Test]
        public void AParkedMachineIsNotInTheList()
        {
            var lights = new GroomerLights();
            lights.Begin();
            lights.Add(0, _go.transform, false, 0, 1f);
            Assert.AreEqual(0, lights.Count);
        }

        [Test]
        public void ItsLampsComeUpOverAMomentAndDipWhenItJumps()
        {
            var lights = new GroomerLights();
            float half = GroomerLights.RiseSeconds * 0.5f;
            lights.Begin();
            lights.Add(3, _go.transform, true, 0, half);
            Assert.AreEqual(0.5f, lights.LevelAt(0), 0.01f);
            lights.Begin();
            lights.Add(3, _go.transform, true, 0, half);
            Assert.AreEqual(1f, lights.LevelAt(0), 0.01f);
            lights.Begin();
            lights.Add(3, _go.transform, true, 1, half * 0.5f);   // put on a far run
            Assert.AreEqual(0.25f, lights.LevelAt(0), 0.01f);
        }

        [Test]
        public void ThePoolsShowOnlyAtNightAndTheBeaconsByDayToo()
        {
            var lights = new GroomerLights();
            lights.Begin();
            lights.Add(0, _go.transform, true, 0, 1f);
            lights.Push(0f, 1f);
            Assert.AreEqual(0f, Shader.GetGlobalVector(ParamsId).x, "no pools by day");
            Assert.AreEqual(GroomerLights.BeaconDay, Shader.GetGlobalFloat(BeaconGlowId), 1e-4f, "the beacon lenses flash by day");
            lights.Push(1f, 0.5f);
            var p = Shader.GetGlobalVector(ParamsId);
            Assert.AreEqual(1f, p.x);
            Assert.AreEqual(GroomerLights.FrontCandela * LampLightMap.Gain, p.y, p.y * 1e-4f);
            Assert.AreEqual(0.5f, Shader.GetGlobalFloat(BeaconGlowId), 1e-4f, "exposure taken out of the glow");
            lights.Push(1f, 0.5f, false);
            Assert.AreEqual(0f, Shader.GetGlobalVector(ParamsId).x, "switched off for a picture");
            lights.Clear();
            Assert.AreEqual(0f, Shader.GetGlobalVector(ParamsId).x);
            Assert.AreEqual(0f, Shader.GetGlobalFloat(BeaconGlowId), "no machine out: no beacon");
        }

        [Test]
        public void TheShadersCompileTheLampsInOnlyWhileAMachineIsLit()
        {
            const string keyword = GroomerLights.Keyword;
            var lights = new GroomerLights();
            lights.Begin();
            lights.Add(0, _go.transform, true, 0, 1f);
            lights.Push(0f, 1f);
            Assert.IsFalse(Shader.IsKeywordEnabled(keyword), "by day: the shaders as they were");
            lights.Push(1f, 1f);
            Assert.AreEqual(SystemInfo.supportsComputeShaders, Shader.IsKeywordEnabled(keyword), "at night with a lit machine (needs the cells' buffer)");
            lights.Push(1f, 1f, false);
            Assert.IsFalse(Shader.IsKeywordEnabled(keyword), "lamps off");
            lights.Push(1f, 1f);
            lights.Clear();
            Assert.IsFalse(Shader.IsKeywordEnabled(keyword), "no machine out");
            lights.Push(1f, 1f);
            GroomerLights.Hide();
            Assert.IsFalse(Shader.IsKeywordEnabled(keyword), "hidden");
        }

        [Test]
        public void ABeaconFlashesTwiceASecondOnItsMachinesOwnBeat()
        {
            int flashes = 0, lit = 0;
            bool was = false;
            for (int ms = 0; ms < 1000; ms++)
            {
                bool on = GroomerLights.Flashing(ms * 0.001f, 0f);
                if (on) lit++;
                if (on && !was) flashes++;
                was = on;
            }
            Assert.AreEqual(2, flashes);
            Assert.That(lit, Is.InRange(120, 160), "two short flashes, dark the rest of the second");
            for (int i = 0; i < GroomerLights.Cap; i++)
                for (int j = i + 1; j < GroomerLights.Cap; j++)
                    Assert.Greater(Mathf.Abs(GroomerLights.Beat(i) - GroomerLights.Beat(j)), 0.005f, $"groomers {i} and {j} share a beat");
        }

        [Test]
        public void AFramesListMakesNoGarbage()
        {
            var lights = new GroomerLights();
            var machines = new Transform[GroomerLights.Cap];
            for (int i = 0; i < machines.Length; i++)
            {
                machines[i] = new GameObject("m" + i).transform;
                machines[i].SetParent(_go.transform, false);
                machines[i].localPosition = new Vector3(i * 20f, 0, 0);
            }
            lights.Begin();
            for (int i = 0; i < machines.Length; i++) lights.Add(i, machines[i], true, 0, 0.016f);
            lights.Push(1f, 1f);
            Assert.That(() =>
            {
                lights.Begin();
                for (int i = 0; i < machines.Length; i++) lights.Add(i, machines[i], i % 5 != 0, i / 7, 0.016f);
                lights.Push(1f, 1f);
            }, Is.Not.AllocatingGCMemory());
            Assert.AreEqual(GroomerLights.Cap - 7, lights.Count);
        }
    }
}
