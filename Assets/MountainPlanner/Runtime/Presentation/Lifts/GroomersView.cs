using System;
using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>
    /// Task 4.33 Gate 4 (GO-13 v2): the groomers on the mountain as their machines (<see cref="Snowcat"/>, in the red they
    /// wear until a groomer's colour can be chosen), one a groomer and made when the fleet changes. Each stands where its
    /// <see cref="GroomerMotion"/> has driven it:
    ///
    /// - on the snow the caller's height function gives, tilted to the slope under its tracks (four samples, eased so a
    ///   mogul field doesn't shake it);
    /// - its tracks rolling by what the motion ran, its blade, tiller and finishers eased to the job's pose
    ///   (<see cref="Snowcat.WorkPose"/>), the tiller's shaft turning while it tills;
    /// - a winch machine working a pitch steeper than <see cref="WinchGrade"/> swings its boom up the hill;
    /// - its lamps on whenever it is not parked (the lenses glow only at night).
    ///
    /// A machine far from the eye (<see cref="NearMetres"/>) is only placed: its parts jump to their pose and its tracks
    /// stand still. Nothing is allocated per frame.
    /// </summary>
    public sealed class GroomersView : IDisposable
    {
        public const int Cap = 32;
        /// <summary>The machine's length with blade and tiller, m (for its size on screen).</summary>
        public const float LengthMetres = 9.4f;
        /// <summary>Past this from the eye only its place is kept up (the model's third level shows no moving part).</summary>
        public const float NearMetres = 250f;
        /// <summary>A winch machine's boom swings up the hill on a pitch steeper than this (rise over run), and back under <see cref="WinchGradeOff"/>.</summary>
        public const float WinchGrade = 0.70f, WinchGradeOff = 0.60f;
        const float PartDegreesPerSecond = 28f, WinchDegreesPerSecond = 50f, BoomWorkDegrees = 12f;
        const float FootAlong = 2.2f;           // the tracks' contact, half its length
        const float GroundEaseSeconds = 0.12f, RegroundSeconds = 0.5f;
        const float TillerTurnsPerSecond = 2.5f;
        const int MovedParts = 9;               // the blade's and tiller's; the winch's two are held by the slope

        sealed class Shown
        {
            public GameObject Go;
            public Snowcat Cat;
            public bool Winch, Lit, Grounded, Winching;
            public Snowcat.Work Work;
            public int Jumps;
            public float Height, Reground;
            public Vector3 Up = Vector3.up;
        }

        readonly Transform _root;
        readonly LiftModelSet _models;
        readonly LiftMaterials _materials;
        readonly Func<float, float, float> _heightAt;
        readonly Shown[] _shown = new Shown[Cap];
        readonly GroomerMotion[] _motion = new GroomerMotion[Cap];

        /// <param name="heightAt">The snow's top at a local point (x, z), metres.</param>
        public GroomersView(Transform parent, LiftModelSet models, LiftMaterials materials, Func<float, float, float> heightAt)
        {
            _root = new GameObject("Groomers").transform;
            _root.SetParent(parent, false);
            _models = models;
            _materials = materials;
            _heightAt = heightAt;
            for (int i = 0; i < Cap; i++) _motion[i] = new GroomerMotion();
        }

        /// <summary>True when the machine's model is there to show.</summary>
        public bool Ready => _models != null && _models.Find(Snowcat.Body) != null;
        public int Count { get; private set; }

        /// <summary>Groomer <paramref name="i"/>'s motion: the caller lays its rails and steps it, then calls <see cref="Place"/>.</summary>
        public GroomerMotion Motion(int i) => _motion[i];
        /// <summary>The machine shown for groomer <paramref name="i"/>, or null.</summary>
        public Snowcat Machine(int i) => i >= 0 && i < Cap ? _shown[i]?.Cat : null;
        /// <summary>What groomer <paramref name="i"/>'s machine is posed for.</summary>
        public Snowcat.Work WorkOf(int i) => _shown[i] != null ? _shown[i].Work : Snowcat.Work.Parked;
        public bool Lit(int i) => _shown[i] != null && _shown[i].Lit;

        /// <summary>Where groomer <paramref name="i"/>'s machine stands (the root's metres), or its motion's place on a flat zero.</summary>
        public Vector3 At(int i)
        {
            var s = _shown[i];
            return s != null && s.Grounded ? s.Go.transform.localPosition : new Vector3(_motion[i].At.x, 0, _motion[i].At.y);
        }

        /// <summary>Makes groomer <paramref name="i"/>'s machine, with its winch or without (again only when that changes).</summary>
        public bool Ensure(int i, bool winch)
        {
            var s = _shown[i];
            if (s != null && s.Winch == winch) return true;
            var body = _models != null ? _models.Find(Snowcat.Body) : null;
            var winchPrefab = winch && _models != null ? _models.Find(Snowcat.Winch) : null;
            if (body == null) return false;
            if (s != null) Kill(s.Go);
            var go = Object.Instantiate(body, _root);
            go.name = "Groomer " + (i + 1);
            var cat = Snowcat.Assemble(go, winchPrefab);
            if (cat == null) { Kill(go); _shown[i] = null; return false; }
            _materials?.Apply(go, Snowcat.Red);   // after the winch is on, so it takes the red too
            cat.SetBeat(GroomerLights.Beat(i));
            go.SetActive(false);
            _motion[i].HalfGauge = cat.HalfGauge;
            _shown[i] = new Shown { Go = go, Cat = cat, Winch = winch, Jumps = -1 };
            if (i >= Count) Count = i + 1;
            return true;
        }

        /// <summary>Takes away every machine from <paramref name="count"/> on (the fleet shrank), and forgets where they stood.</summary>
        public void Trim(int count)
        {
            for (int i = Math.Max(0, count); i < Cap; i++)
            {
                if (_shown[i] != null) { Kill(_shown[i].Go); _shown[i] = null; }
                _motion[i].Placed = false;
            }
            Count = Math.Min(Count, Math.Max(0, count));
        }

        /// <summary>
        /// Once a frame after groomer <paramref name="i"/>'s motion stepped: stands the machine there and, near
        /// <paramref name="eye"/>, rolls its tracks and moves its parts on by <paramref name="seconds"/> (the motion
        /// clock's: 0 while paused). <paramref name="realSeconds"/> eases the tilt. No allocation.
        /// </summary>
        public void Place(int i, Snowcat.Work work, float seconds, float realSeconds, Vector3 eye)
        {
            var s = _shown[i];
            var m = _motion[i];
            if (s == null) return;
            if (!m.Placed) { if (s.Go.activeSelf) s.Go.SetActive(false); return; }
            if (!s.Go.activeSelf) s.Go.SetActive(true);
            bool jumped = s.Jumps != m.Jumps;
            s.Jumps = m.Jumps;
            s.Reground -= realSeconds;
            var t = s.Go.transform;
            if (jumped || m.Moving || !s.Grounded || s.Reground <= 0)
            {
                s.Reground = RegroundSeconds;
                float yaw = m.Yaw * Mathf.Deg2Rad, fx = Mathf.Sin(yaw), fz = Mathf.Cos(yaw), g = m.HalfGauge;
                float front = Height(m.At.x + fx * FootAlong, m.At.y + fz * FootAlong), back = Height(m.At.x - fx * FootAlong, m.At.y - fz * FootAlong);
                float right = Height(m.At.x + fz * g, m.At.y - fx * g), left = Height(m.At.x - fz * g, m.At.y + fx * g);
                float height = (front + back + left + right) * 0.25f;
                var up = Vector3.Cross(new Vector3(fx * 2 * FootAlong, front - back, fz * 2 * FootAlong), new Vector3(fz * 2 * g, right - left, -fx * 2 * g)).normalized;
                if (jumped || !s.Grounded) { s.Height = height; s.Up = up; }
                else
                {
                    float ease = 1f - Mathf.Exp(-Mathf.Min(0.25f, realSeconds) / GroundEaseSeconds);
                    s.Height = Mathf.Lerp(s.Height, height, ease);
                    s.Up = Vector3.Slerp(s.Up, up, ease);
                }
                s.Grounded = true;
                var forward = Vector3.ProjectOnPlane(new Vector3(fx, 0, fz), s.Up);
                t.SetLocalPositionAndRotation(new Vector3(m.At.x, s.Height, m.At.y), Quaternion.LookRotation(forward, s.Up));
            }
            s.Work = work;
            bool lit = work != Snowcat.Work.Parked;
            if (lit != s.Lit) { s.Lit = lit; s.Cat.Lights(_materials, lit); }

            bool near = (t.position - eye).sqrMagnitude < NearMetres * NearMetres;
            float partStep = near ? PartDegreesPerSecond * seconds : 1e6f, winchStep = near ? WinchDegreesPerSecond * seconds : 1e6f;
            bool posed = false;
            var cat = s.Cat;
            for (int p = 0; p < MovedParts; p++)
            {
                var part = (Snowcat.Part)p;
                if (!cat.Has(part)) continue;
                var range = cat.Range(part);
                float want = Mathf.Clamp(Snowcat.WorkPose(work, part), range.x, range.y), now = cat.Angle(part);
                if (Mathf.Abs(want - now) < 0.01f || partStep <= 0) continue;
                cat.Set(part, Mathf.MoveTowards(now, want, partStep));
                posed = true;
            }
            if (cat.HasWinch) posed |= Winch(s, m, work, winchStep);
            if (posed) cat.Apply();
            if (!near || seconds <= 0) return;
            if (m.Moving) cat.Drive(m.Left, m.Right);
            if (work == Snowcat.Work.Till) cat.SpinTiller(seconds, TillerTurnsPerSecond);
        }

        /// <summary>The winch's boom: up the hill while the machine works a steep pitch, home over the cab otherwise.</summary>
        bool Winch(Shown s, GroomerMotion m, Snowcat.Work work, float step)
        {
            var cat = s.Cat;
            float grade = s.Up.y > 0.05f ? Mathf.Sqrt(Mathf.Max(0, 1 - s.Up.y * s.Up.y)) / s.Up.y : 0;
            bool working = work == Snowcat.Work.Till || work == Snowcat.Work.Push;
            s.Winching = working && grade > (s.Winching ? WinchGradeOff : WinchGrade);
            float turn = 0, boom = 0;
            if (s.Winching)
            {
                // the slope's normal leans downhill, so uphill is against its level part
                turn = Mathf.Repeat(GroomerMotion.Heading(new Vector2(-s.Up.x, -s.Up.z)) - m.Yaw, 360f);
                boom = BoomWorkDegrees;
            }
            bool posed = false;
            float nowTurn = cat.Angle(Snowcat.Part.WinchTurn), offTurn = Mathf.DeltaAngle(nowTurn, turn);
            if (Mathf.Abs(offTurn) > 0.01f && step > 0)
            {
                cat.Set(Snowcat.Part.WinchTurn, Mathf.Repeat(nowTurn + Mathf.Clamp(offTurn, -step, step), 360f));
                posed = true;
            }
            var range = cat.Range(Snowcat.Part.BoomPitch);
            float wantBoom = Mathf.Clamp(boom, range.x, range.y), nowBoom = cat.Angle(Snowcat.Part.BoomPitch);
            if (Mathf.Abs(wantBoom - nowBoom) > 0.01f && step > 0)
            {
                cat.Set(Snowcat.Part.BoomPitch, Mathf.MoveTowards(nowBoom, wantBoom, step));
                posed = true;
            }
            return posed;
        }

        static void Kill(GameObject go)
        {
            if (go == null) return;
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);   // edit-mode tests
        }

        float Height(float x, float z)
        {
            float h = _heightAt != null ? _heightAt(x, z) : 0;
            return float.IsNaN(h) ? 0 : h;
        }

        public void Dispose()
        {
            if (_root != null) Kill(_root.gameObject);
            for (int i = 0; i < Cap; i++) _shown[i] = null;
            Count = 0;
        }
    }
}
