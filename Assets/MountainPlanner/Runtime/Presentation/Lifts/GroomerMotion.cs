using System;
using UnityEngine;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>
    /// Task 4.33 Gate 4 (GO-13 v2): how one groomer's machine moves over the snow, as plain maths. The sim's night runs
    /// hundreds of times faster than a machine can be watched driving, so the machine drives at its own pace
    /// (<see cref="PaceMetresPerSecond"/>) along a rail the caller lays for it: a pass down its trail, the last stretch of
    /// a drive, or its place at the depot.
    ///
    /// - A rail is a line of points (local metres, x and z). The machine drives from where it stands to the rail's first
    ///   point and on along it; a rail that starts farther off than the caller's reach puts the machine there instead.
    /// - It drives as a tracked machine does: it turns on the spot to face its way (<see cref="TurnDegreesPerSecond"/>)
    ///   and moves only once it nearly faces it (<see cref="AlignDegrees"/>). <see cref="Left"/> and <see cref="Right"/>
    ///   are what each track ran in the step, so a turn on the spot runs them opposite ways.
    /// - At the rail's end it stops, and turns to the rail's last heading when it was given one.
    ///
    /// The rail's buffer grows to the longest rail it has held and is kept; <see cref="Step"/> allocates nothing.
    /// </summary>
    public sealed class GroomerMotion
    {
        /// <summary>The machine's pace on screen, m/s at 1× (24 km/h: twice a real groomer's, as the skiers are).</summary>
        public const float PaceMetresPerSecond = 6.7f;
        public const float TurnDegreesPerSecond = 75f;
        /// <summary>It moves once it faces its way this nearly, slower the further off.</summary>
        public const float AlignDegrees = 14f;
        /// <summary>Half the distance between the two tracks' middles, m (the build's overTracks less trackWidth).</summary>
        public float HalfGauge = 1.289f;

        /// <summary>Where it stands, local metres (x, z).</summary>
        public Vector2 At;
        /// <summary>Its heading, degrees clockwise from +z (a Unity yaw).</summary>
        public float Yaw;
        public bool Placed;
        /// <summary>What each track ran in the last <see cref="Step"/>, metres (forward positive).</summary>
        public float Left, Right;
        /// <summary>True when the last step moved or turned it.</summary>
        public bool Moving;
        /// <summary>Counts every time it was put somewhere rather than driven there.</summary>
        public int Jumps;
        /// <summary>The rail it is on (0: none).</summary>
        public long RailKey { get; private set; }
        /// <summary>True at the rail's end, facing the last heading (or with no rail).</summary>
        public bool Done { get; private set; } = true;
        public int RailCount => _count;

        Vector2[] _rail = new Vector2[64];
        int _count, _seg;
        float _reach, _final = float.NaN;
        bool _jumped;

        /// <summary>Puts the machine at a place and heading, with no rail.</summary>
        public void Place(Vector2 at, float yaw)
        {
            At = at; Yaw = Mathf.Repeat(yaw, 360f);
            Placed = true; Jumps++;
            RailKey = 0; _count = 0; _seg = 0; _final = float.NaN; Done = true;
        }

        /// <summary>Starts a new rail. A first point farther than <paramref name="reach"/> metres puts the machine there.</summary>
        public void Begin(long key, float reach)
        {
            RailKey = key; _count = 0; _seg = 0; _reach = reach; _jumped = false; _final = float.NaN; Done = false;
        }

        /// <summary>The rail's next point (points closer than 5 cm to the last are dropped).</summary>
        public void Add(Vector2 p)
        {
            if (_count == 0)
            {
                if (!Placed || (p - At).sqrMagnitude > _reach * _reach) { At = p; Placed = true; _jumped = true; Jumps++; }
                _rail[0] = At; _count = 1;
            }
            if ((p - _rail[_count - 1]).sqrMagnitude < 0.05f * 0.05f) return;
            if (_count == _rail.Length) Array.Resize(ref _rail, _rail.Length * 2);
            _rail[_count++] = p;
        }

        /// <summary>Ends the rail; <paramref name="finalYaw"/> is the heading it turns to at the end (NaN: as it arrives).</summary>
        public void End(float finalYaw = float.NaN)
        {
            _final = float.IsNaN(finalYaw) ? float.NaN : Mathf.Repeat(finalYaw, 360f);
            if (_jumped)
            {
                if (_count >= 2) Yaw = Heading(_rail[1] - _rail[0]);
                else if (!float.IsNaN(_final)) Yaw = _final;
            }
            Done = _count < 2 && (float.IsNaN(_final) || Mathf.Abs(Mathf.DeltaAngle(Yaw, _final)) < 0.01f);
        }

        /// <summary>A direction's heading, degrees clockwise from +z.</summary>
        public static float Heading(Vector2 d) => Mathf.Repeat(Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, 360f);

        /// <summary>Drives on for <paramref name="seconds"/> at <paramref name="pace"/> m/s. No allocation.</summary>
        public void Step(float seconds, float pace)
        {
            Left = Right = 0; Moving = false;
            if (!Placed || Done || seconds <= 0) return;
            float turnLeft = TurnDegreesPerSecond * seconds, moveLeft = Mathf.Max(0, pace) * seconds, ran = 0, turned = 0;
            for (int guard = 0; guard < 64; guard++)
            {
                if (_seg >= _count - 1)
                {
                    if (!float.IsNaN(_final))
                    {
                        float off = Mathf.DeltaAngle(Yaw, _final), by = Mathf.Clamp(off, -turnLeft, turnLeft);
                        Yaw += by; turned += by;
                        Done = Mathf.Abs(off - by) < 0.01f;
                    }
                    else Done = true;
                    break;
                }
                var to = _rail[_seg + 1] - At;
                float d = to.magnitude;
                if (d < 0.02f) { At = _rail[++_seg]; ran += d; continue; }   // the last centimetres: onto the point
                float err = Mathf.DeltaAngle(Yaw, Heading(to)), turn = Mathf.Clamp(err, -turnLeft, turnLeft);
                Yaw += turn; turned += turn; turnLeft -= Mathf.Abs(turn);
                err -= turn;
                if (Mathf.Abs(err) >= AlignDegrees) break;   // still turning to face its way
                float step = Mathf.Min(moveLeft * (1f - 0.5f * Mathf.Abs(err) / AlignDegrees), d);
                if (step <= 0) break;
                At += to * (step / d);
                ran += step; moveLeft -= step / Mathf.Max(0.5f, 1f - 0.5f * Mathf.Abs(err) / AlignDegrees);
                if (step < d - 1e-4f) break;
                _seg++;
                if (moveLeft <= 1e-5f && turnLeft <= 1e-4f) break;
            }
            Yaw = Mathf.Repeat(Yaw, 360f);
            float arc = turned * Mathf.Deg2Rad * HalfGauge;   // a turn to the right runs the left track on and the right one back
            Left = ran + arc; Right = ran - arc;
            Moving = ran > 1e-5f || Mathf.Abs(turned) > 1e-4f;
        }
    }
}
