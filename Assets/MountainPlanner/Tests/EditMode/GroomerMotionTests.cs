using MountainPlanner.Presentation.Lifts;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace MountainPlanner.Tests
{
    // Task 4.33 Gate 4 (GO-13 v2): how a groomer's machine drives its rail (GroomerMotion): at its own pace, turning on the
    // spot before it moves, each track running what the ground under it covered, put in place when its rail is far away,
    // turned to the rail's last heading at the end, and with no garbage.
    public sealed class GroomerMotionTests
    {
        const float Pace = GroomerMotion.PaceMetresPerSecond, Dt = 1f / 60f;

        static GroomerMotion At(float x, float z, float yaw)
        {
            var m = new GroomerMotion();
            m.Place(new Vector2(x, z), yaw);
            return m;
        }

        static void Rail(GroomerMotion m, long key, float finalYaw, params Vector2[] points)
        {
            m.Begin(key, 60f);
            foreach (var p in points) m.Add(p);
            m.End(finalYaw);
        }

        [Test]
        public void ItDrivesAStraightRailAtItsPace()
        {
            var m = At(0, 0, 0);
            Rail(m, 1, float.NaN, new Vector2(0, 0), new Vector2(0, 50));
            for (int i = 0; i < 60; i++)
            {
                var was = m.At;
                m.Step(Dt, Pace);
                Assert.That((m.At - was).magnitude, Is.LessThanOrEqualTo(Pace * Dt + 1e-4f), "never faster than its pace");
            }
            Assert.That(m.At.x, Is.EqualTo(0).Within(1e-3f));
            Assert.That(m.At.y, Is.EqualTo(Pace).Within(0.01f), "a second's drive");
            Assert.That(m.Left, Is.EqualTo(Pace * Dt).Within(1e-4f));
            Assert.That(m.Right, Is.EqualTo(m.Left).Within(1e-5f), "both tracks alike on a straight");
            Assert.That(m.Moving, Is.True);
            Assert.That(m.Done, Is.False);
            for (int i = 0; i < 600; i++) m.Step(Dt, Pace);
            Assert.That(m.At.y, Is.EqualTo(50).Within(1e-3f), "it stops at the rail's end");
            Assert.That(m.Done, Is.True);
            Assert.That(m.Moving, Is.False);
        }

        [Test]
        public void ItTurnsOnTheSpotBeforeItMoves()
        {
            var m = At(0, 0, 0);
            Rail(m, 1, float.NaN, new Vector2(0, 0), new Vector2(40, 0));   // due east: a quarter turn to the right first
            m.Step(0.5f, Pace);
            Assert.That(m.At, Is.EqualTo(Vector2.zero), "still turning");
            Assert.That(m.Yaw, Is.EqualTo(GroomerMotion.TurnDegreesPerSecond * 0.5f).Within(1e-3f));
            float arc = GroomerMotion.TurnDegreesPerSecond * 0.5f * Mathf.Deg2Rad * m.HalfGauge;
            Assert.That(m.Left, Is.EqualTo(arc).Within(1e-4f), "a turn to the right runs the left track on");
            Assert.That(m.Right, Is.EqualTo(-arc).Within(1e-4f), "and the right track back");
            for (int i = 0; i < 240; i++) m.Step(Dt, Pace);
            Assert.That(m.Yaw, Is.EqualTo(90).Within(0.01f));
            Assert.That(m.At.x, Is.GreaterThan(10f));
            Assert.That(m.At.y, Is.EqualTo(0).Within(0.6f), "it sets off only once it nearly faces its way");
        }

        [Test]
        public void TheTracksRunWhatTheGroundCovered()
        {
            var m = At(0, 0, 0);
            Rail(m, 1, float.NaN, new Vector2(0, 0), new Vector2(0, 30), new Vector2(5.5f, 30), new Vector2(5.5f, 0));   // a pass, across, and back
            float ran = 0, turned = 0;
            for (int i = 0; i < 3000 && !m.Done; i++)
            {
                m.Step(Dt, Pace);
                ran += (m.Left + m.Right) * 0.5f;
                turned += (m.Left - m.Right) / (2f * m.HalfGauge) * Mathf.Rad2Deg;
            }
            Assert.That(m.Done, Is.True);
            Assert.That((m.At - new Vector2(5.5f, 0)).magnitude, Is.LessThan(0.01f));
            Assert.That(ran, Is.EqualTo(65.5f).Within(0.05f), "the tracks' mean is the way driven");
            Assert.That(turned, Is.EqualTo(180f).Within(0.1f), "their difference is the turn: half a turn to come back");
            Assert.That(m.Yaw, Is.EqualTo(180f).Within(0.05f));
        }

        [Test]
        public void AFarRailPutsItThereAndANearOneIsDrivenTo()
        {
            var m = At(0, 0, 45);
            int jumps = m.Jumps;
            Rail(m, 1, float.NaN, new Vector2(500, 0), new Vector2(500, 40));
            Assert.That(m.At, Is.EqualTo(new Vector2(500, 0)), "farther than its reach: put there");
            Assert.That(m.Yaw, Is.EqualTo(0).Within(1e-3f), "facing down the rail");
            Assert.That(m.Jumps, Is.EqualTo(jumps + 1));

            Rail(m, 2, float.NaN, new Vector2(505.5f, 0), new Vector2(505.5f, 40));   // the next pass, 5.5 m to the side
            Assert.That(m.At, Is.EqualTo(new Vector2(500, 0)), "within its reach: it drives there");
            Assert.That(m.Jumps, Is.EqualTo(jumps + 1));
            for (int i = 0; i < 1200 && !m.Done; i++) m.Step(Dt, Pace);
            Assert.That((m.At - new Vector2(505.5f, 40)).magnitude, Is.LessThan(0.01f));

            var fresh = new GroomerMotion();
            Rail(fresh, 3, 270f, new Vector2(7, 9));
            Assert.That(fresh.Placed, Is.True, "a machine that stood nowhere is put on its first rail");
            Assert.That(fresh.At, Is.EqualTo(new Vector2(7, 9)));
            Assert.That(fresh.Yaw, Is.EqualTo(270).Within(1e-3f));
            Assert.That(fresh.Done, Is.True);
        }

        [Test]
        public void ItTurnsToTheRailsLastHeadingAtTheEnd()
        {
            var m = At(0, 0, 0);
            Rail(m, 1, 180f, new Vector2(0, 12));   // its depot place, 12 m on, to face back the way it came
            Assert.That(m.Done, Is.False);
            for (int i = 0; i < 1200 && !m.Done; i++) m.Step(Dt, Pace);
            Assert.That(m.Done, Is.True);
            Assert.That(m.At.y, Is.EqualTo(12).Within(1e-3f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(m.Yaw, 180f)), Is.LessThan(0.02f));
            m.Step(Dt, Pace);
            Assert.That(m.Moving, Is.False, "then it stands still");
            Assert.That(m.Left, Is.EqualTo(0));
        }

        [Test]
        public void APausedClockMovesNothing()
        {
            var m = At(0, 0, 0);
            Rail(m, 1, float.NaN, new Vector2(0, 0), new Vector2(30, 30));
            m.Step(0f, Pace);
            Assert.That(m.At, Is.EqualTo(Vector2.zero));
            Assert.That(m.Yaw, Is.EqualTo(0));
            Assert.That(m.Moving, Is.False);
        }

        [Test]
        public void SteppingAndLayingAKeptRailMakeNoGarbage()
        {
            var m = At(0, 0, 0);
            var points = new Vector2[40];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector2(Mathf.Sin(i * 0.2f) * 6f, i * 4f);
            m.Begin(1, 60f);
            for (int i = 0; i < points.Length; i++) m.Add(points[i]);
            m.End();
            m.Step(Dt, Pace);
            Assert.That(() =>
            {
                m.Begin(2, 60f);
                for (int i = 0; i < points.Length; i++) m.Add(points[i]);
                m.End(90f);
                for (int i = 0; i < 200; i++) m.Step(Dt, Pace);
            }, Is.Not.AllocatingGCMemory());
        }
    }
}
