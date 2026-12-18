using System;
using System.Linq;
using MountainPlanner.Presentation.Lifts;
using MountainPlanner.World.Lifts;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace MountainPlanner.Tests
{
    // Task 4.33 Gate 4 (GO-13 v2): the groomers as machines on the mountain (GroomersView): one machine a groomer, a W
    // with its winch, in red; standing on the snow and tilted to the slope under its tracks; posed for its job, with its
    // lamps on whenever it isn't parked; the winch's boom swung up a steep pitch; and no garbage from a frame of it.
    public sealed class GroomersViewTests
    {
        const string SetPath = "Assets/MountainPlanner/Art/Lifts/LiftModels.asset";
        const string Materials = "Assets/MountainPlanner/Art/Lifts/Materials/";
        static readonly Vector3 Eye = new Vector3(0, 20, -30);

        GameObject _root;
        LiftMaterials _materials;
        GroomersView _view;
        float _slopeX, _slopeZ;   // the test snow: a plane rising by these per metre east and north

        [SetUp]
        public void Build()
        {
            var set = AssetDatabase.LoadAssetAtPath<LiftModelSet>(SetPath);
            Assert.That(set != null && set.Find(Snowcat.Body) != null, "Run Mountain Planner ▸ Import Lifts (demo.bat 22).");
            _root = new GameObject("Groomers test");
            _materials = new LiftMaterials(AssetDatabase.LoadAssetAtPath<Material>(Materials + "LiftStructure.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(Materials + "LiftGlass.mat"), AssetDatabase.LoadAssetAtPath<Material>(Materials + "LiftChair.mat"));
            _slopeX = _slopeZ = 0;
            _view = new GroomersView(_root.transform, set, _materials, (x, z) => 100f + x * _slopeX + z * _slopeZ);
            Assert.That(_view.Ready);
        }

        [TearDown]
        public void Release()
        {
            _view?.Dispose();
            _materials?.Dispose();
            if (_root != null) Object.DestroyImmediate(_root);
        }

        Snowcat Stand(int i, bool winch, Vector2 at, float yaw, Snowcat.Work work, float seconds = 0f)
        {
            Assert.That(_view.Ensure(i, winch));
            _view.Motion(i).Place(at, yaw);
            _view.Place(i, work, seconds, 0.016f, Eye);
            return _view.Machine(i);
        }

        [Test]
        public void EachGroomerIsItsOwnMachineAndAWHasItsWinch()
        {
            var plain = Stand(0, false, new Vector2(0, 0), 0, Snowcat.Work.Parked);
            var winch = Stand(1, true, new Vector2(10, 0), 0, Snowcat.Work.Parked);
            Assert.That(plain, Is.Not.Null);
            Assert.That(winch, Is.Not.Null);
            Assert.That(plain, Is.Not.SameAs(winch));
            Assert.That(plain.HasWinch, Is.False);
            Assert.That(winch.HasWinch, Is.True);
            Assert.That(_view.Count, Is.EqualTo(2));
            var red = plain.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).First(m => m.name.StartsWith("LiftStructure"));
            Assert.That((Color32)red.GetColor("_LiveryColor"), Is.EqualTo((Color32)Snowcat.Red));

            Assert.That(_view.Ensure(0, false));
            Assert.That(_view.Machine(0), Is.SameAs(plain), "made once: asked again, the same machine");
            Assert.That(_view.Ensure(0, true));
            Assert.That(_view.Machine(0).HasWinch, Is.True, "a groomer swapped for a W gets a new machine");

            _view.Trim(1);
            Assert.That(_view.Machine(1), Is.Null, "the fleet shrank");
            Assert.That(_view.Count, Is.EqualTo(1));
            Assert.That(_view.Motion(1).Placed, Is.False);
        }

        [Test]
        public void ItStandsOnTheSnowTiltedToTheSlope()
        {
            _slopeZ = 0.30f;   // rising 30 % to the north
            var cat = Stand(0, false, new Vector2(5, 8), 0, Snowcat.Work.Parked);   // facing north: nose up
            var t = cat.transform;
            Assert.That(t.gameObject.activeSelf);
            Assert.That(t.localPosition.x, Is.EqualTo(5).Within(1e-4f));
            Assert.That(t.localPosition.z, Is.EqualTo(8).Within(1e-4f));
            Assert.That(t.localPosition.y, Is.EqualTo(100f + 8 * 0.30f).Within(1e-3f), "on the snow at its middle");
            var normal = new Vector3(0, 1, -0.30f).normalized;
            Assert.That(Vector3.Angle(t.up, normal), Is.LessThan(0.05f), "its tracks lie on the slope");
            Assert.That(t.forward.y, Is.EqualTo(Mathf.Sin(Mathf.Atan(0.30f))).Within(1e-3f), "nose up the hill");
            Assert.That(t.forward.x, Is.EqualTo(0).Within(1e-4f));

            cat = Stand(0, false, new Vector2(5, 8), 90, Snowcat.Work.Parked);   // facing east: across the hill, leaning
            Assert.That(Vector3.Angle(cat.transform.up, normal), Is.LessThan(0.05f));
            Assert.That(cat.transform.forward.y, Is.EqualTo(0).Within(1e-3f));
            Assert.That(Vector3.Dot(cat.transform.forward, Vector3.right), Is.GreaterThan(0.99f));
        }

        [Test]
        public void ItIsPosedForItsJobAndLitWheneverItIsOut()
        {
            var cat = Stand(0, false, Vector2.zero, 0, Snowcat.Work.Parked);
            Assert.That(cat.LampsOn, Is.False, "parked: dark");
            Assert.That(cat.Angle(Snowcat.Part.TillerLift), Is.EqualTo(0).Within(1e-3f), "parked: tiller on the snow");
            Assert.That(cat.Angle(Snowcat.Part.WingLeft), Is.EqualTo(Snowcat.WingSet).Within(1e-3f), "the blade is a shallow curve from the start");
            Assert.That(cat.Angle(Snowcat.Part.WingRight), Is.EqualTo(Snowcat.WingSet).Within(1e-3f));

            _view.Place(0, Snowcat.Work.Travel, 0.25f, 0.25f, Eye);
            Assert.That(cat.LampsOn, Is.True);
            float lift = cat.Angle(Snowcat.Part.TillerLift);
            Assert.That(lift, Is.GreaterThan(1f).And.LessThan(Snowcat.WorkPose(Snowcat.Work.Travel, Snowcat.Part.TillerLift)), "the tiller rises over a second or so, not at once");
            for (int i = 0; i < 40; i++) _view.Place(0, Snowcat.Work.Travel, 0.25f, 0.25f, Eye);
            Assert.That(cat.Angle(Snowcat.Part.TillerLift), Is.EqualTo(36f).Within(1e-3f));
            Assert.That(cat.Angle(Snowcat.Part.BladeLift), Is.EqualTo(24f).Within(1e-3f));
            Assert.That(cat.Angle(Snowcat.Part.WingLeft), Is.EqualTo(cat.Range(Snowcat.Part.WingLeft).y).Within(1e-3f), "wings folded to their stop");
            Assert.That(cat.Angle(Snowcat.Part.FinisherRight), Is.EqualTo(cat.Range(Snowcat.Part.FinisherRight).y).Within(1e-3f));

            for (int i = 0; i < 40; i++) _view.Place(0, Snowcat.Work.Till, 0.25f, 0.25f, Eye);
            Assert.That(cat.Angle(Snowcat.Part.TillerLift), Is.EqualTo(0).Within(1e-3f), "tilling: tiller down");
            Assert.That(cat.Angle(Snowcat.Part.BladeLift), Is.EqualTo(5f).Within(1e-3f), "blade floating");
            Assert.That(cat.Angle(Snowcat.Part.WingLeft), Is.EqualTo(Snowcat.WingSet).Within(1e-3f), "and curved again, wings a little forward");
            Assert.That(cat.LampsOn, Is.True);

            for (int i = 0; i < 40; i++) _view.Place(0, Snowcat.Work.Push, 0.25f, 0.25f, Eye);
            Assert.That(cat.Angle(Snowcat.Part.BladeLift), Is.EqualTo(0).Within(1e-3f), "pushing: blade down");
            Assert.That(cat.Angle(Snowcat.Part.BladeAngle), Is.EqualTo(14f).Within(1e-3f), "and angled");
            Assert.That(cat.Angle(Snowcat.Part.TillerLift), Is.EqualTo(36f).Within(1e-3f));

            _view.Place(0, Snowcat.Work.Parked, 0.25f, 0.25f, Eye);
            Assert.That(cat.LampsOn, Is.False);

            // far from the eye its parts are simply put in their pose
            var far = Stand(1, false, new Vector2(900, 0), 0, Snowcat.Work.Parked);
            _view.Place(1, Snowcat.Work.Travel, 0.016f, 0.016f, Eye);
            Assert.That(far.Angle(Snowcat.Part.TillerLift), Is.EqualTo(36f).Within(1e-3f));
        }

        [Test]
        public void ItsTracksRollByWhatItDrove()
        {
            var cat = Stand(0, false, Vector2.zero, 0, Snowcat.Work.Travel);
            var m = _view.Motion(0);
            m.Begin(1, 60f); m.Add(new Vector2(0, 0)); m.Add(new Vector2(0, 40)); m.End();
            float left = cat.LeftBars, right = cat.RightBars;
            m.Step(0.02f, GroomerMotion.PaceMetresPerSecond);
            _view.Place(0, Snowcat.Work.Travel, 0.02f, 0.02f, Eye);
            float bars = GroomerMotion.PaceMetresPerSecond * 0.02f / cat.Pitch;
            Assert.That(cat.LeftBars - left, Is.EqualTo(bars).Within(1e-3f));
            Assert.That(cat.RightBars - right, Is.EqualTo(bars).Within(1e-3f));
            Assert.That(cat.transform.localPosition.z, Is.EqualTo(GroomerMotion.PaceMetresPerSecond * 0.02f).Within(1e-4f));
        }

        [Test]
        public void AWinchMachineSwingsItsBoomUpASteepPitch()
        {
            _slopeX = 0.85f;   // rising steeply to the east
            var cat = Stand(0, true, Vector2.zero, 180, Snowcat.Work.Travel);   // facing south: uphill is on its left
            for (int i = 0; i < 80; i++) _view.Place(0, Snowcat.Work.Travel, 0.25f, 0.25f, Eye);
            Assert.That(cat.Angle(Snowcat.Part.WinchTurn), Is.EqualTo(0).Within(1e-3f), "driving: the boom stays home");

            for (int i = 0; i < 80; i++) _view.Place(0, Snowcat.Work.Till, 0.25f, 0.25f, Eye);
            var turret = cat.WinchRig.Pivot("winch_turret");
            var rope = cat.WinchRig.Socket("rope");
            var out3 = rope.position - turret.position;
            var level = new Vector2(out3.x, out3.z).normalized;
            Assert.That(Vector2.Dot(level, Vector2.right), Is.GreaterThan(0.995f), "working: the boom points up the hill");
            Assert.That(cat.BoomDegrees, Is.GreaterThanOrEqualTo(cat.BoomClear - 1e-3f), "lifted clear of the roof");

            _slopeX = 0.30f;   // a gentle pitch: home again
            _view.Motion(0).Place(Vector2.zero, 180);
            for (int i = 0; i < 80; i++) _view.Place(0, Snowcat.Work.Till, 0.25f, 0.25f, Eye);
            Assert.That(cat.Angle(Snowcat.Part.WinchTurn), Is.EqualTo(0).Within(1e-3f));
        }

        [Test]
        public void AFrameOfItMakesNoGarbage()
        {
            var cat = Stand(0, true, Vector2.zero, 0, Snowcat.Work.Travel);
            Assert.That(cat, Is.Not.Null);
            var m = _view.Motion(0);
            m.Begin(1, 60f);
            for (int i = 0; i < 30; i++) m.Add(new Vector2(Mathf.Sin(i * 0.3f) * 5f, i * 4f));
            m.End();
            _slopeZ = 0.2f;
            for (int i = 0; i < 4; i++) { m.Step(0.02f, GroomerMotion.PaceMetresPerSecond); _view.Place(0, Snowcat.Work.Till, 0.02f, 0.02f, Eye); }
            var work = Snowcat.Work.Travel;
            Assert.That(() =>
            {
                for (int i = 0; i < 60; i++)
                {
                    work = i < 30 ? Snowcat.Work.Travel : Snowcat.Work.Till;
                    m.Step(0.02f, GroomerMotion.PaceMetresPerSecond);
                    _view.Place(0, work, 0.02f, 0.02f, Eye);
                }
            }, Is.Not.AllocatingGCMemory());
        }
    }
}
