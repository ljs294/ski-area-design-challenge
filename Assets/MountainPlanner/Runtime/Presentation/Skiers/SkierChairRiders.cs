using System;
using MountainPlanner.Presentation.Guests;
using MountainPlanner.Presentation.Lifts;
using MountainPlanner.Simulation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace MountainPlanner.Presentation.Skiers
{
    /// <summary>
    /// Task 4.22: seated figures on the chairs. Rides are compressed (the 4.02 time model: a guest is off at the top long
    /// before the chair it boarded gets there), so a seated figure does not follow its guest: when a guest starts a ride,
    /// a figure takes the next free seat on the chair that was leaving the bottom at that moment, and stays on that chair
    /// until it reaches the top. Task 4.24 PR B (RD-2): a guest who rides down (a gondola's riders, or a downloading chair's)
    /// takes a seat the same way on the carrier leaving the top, and keeps it to the bottom; otherwise the carriers come down
    /// empty. The seated figure wears its own keyed outfit,
    /// not its guest's, so the guest (already skiing again) and its figure on the chair are not twins. The guest's own
    /// dot, card and Follow are untouched. Main thread, no allocation per frame.
    /// </summary>
    public sealed class SkierChairRiders : IDisposable
    {
        sealed class Lift
        {
            public LiftView View;
            public double Seconds;           // presentation visual rope seconds (capped at MaxVisualChairSpeed)
            public double SimSeconds;        // exact simulation rope seconds (same clock as SkierRender.EntryTick)
            public double PrevSimSeconds = -1.0;
            public bool VisualCapped;
            public int AboardCount;
            public bool NeedsPrepopulate;
            public bool On;
            public int Seats;
            public double[] Board = Array.Empty<double>();   // visual rope seconds the seat's rider left its station; NaN = empty
            public uint[] Key = Array.Empty<uint>();
            public bool[] Down = Array.Empty<bool>();        // RD-2: the seat's rider is on the way down
        }

        Lift[] _lifts = Array.Empty<Lift>();
        readonly uint[] _seen;
        readonly bool[] _seenDown;
        readonly int _cap;
        NativeArray<float4> _seated;
        NativeArray<uint> _seatedKey;

        /// <summary>This frame's seated figures: the seat (xyz) and the chair's heading (w, radians, 0 = +z).</summary>
        public NativeArray<float4> Seated => _seated;
        /// <summary>Per seated figure: its outfit, with the top bit set for a snowboarder.</summary>
        public NativeArray<uint> SeatedKey => _seatedKey;
        public int Count { get; private set; }

        public SkierChairRiders(int cap)
        {
            _cap = Math.Max(1, cap);
            _seen = new uint[_cap];
            _seenDown = new bool[_cap];
            _seated = new NativeArray<float4>(_cap, Allocator.Persistent);
            _seatedKey = new NativeArray<uint>(_cap, Allocator.Persistent);
        }

        /// <summary>Convenience overload when visual and simulation rope clocks are identical.</summary>
        public void SetLift(int index, LiftView view, double ropeSeconds, bool on) =>
            SetLift(index, view, ropeSeconds, ropeSeconds, false, 0, on);

        /// <summary>
        /// Design lift <paramref name="index"/> (the guests' <c>SkierRender.Index</c>) is drawn by <paramref name="view"/>
        /// with its chairs at <paramref name="visualRopeSeconds"/> while the simulation rope is at
        /// <paramref name="simRopeSeconds"/>; <paramref name="on"/> when its riders are seated figures
        /// (a lift whose chairs have seats, shown). A different view (the lift rebuilt) empties its seats.
        /// </summary>
        public void SetLift(int index, LiftView view, double visualRopeSeconds, double simRopeSeconds,
                            bool visualCapped, int aboardCount, bool on)
        {
            if (index < 0) return;
            if (index >= _lifts.Length)
            {
                int n = Math.Max(index + 1, _lifts.Length * 2);
                var grown = new Lift[n];
                Array.Copy(_lifts, grown, _lifts.Length);
                for (int i = _lifts.Length; i < n; i++) grown[i] = new Lift();
                _lifts = grown;
            }
            var l = _lifts[index];
            on &= view != null && view.SeatLocal.Length > 0 && view.CarrierCount > 0 && view.RideTime > 0;
            if (!ReferenceEquals(l.View, view) || (on && l.Board.Length != view.CarrierCount * view.SeatLocal.Length))
            {
                l.View = view;
                l.Seats = view != null ? view.SeatLocal.Length : 0;
                int seats = view != null ? view.CarrierCount * l.Seats : 0;
                l.Board = new double[seats];
                l.Key = new uint[seats];
                l.Down = new bool[seats];
                for (int i = 0; i < seats; i++) l.Board[i] = double.NaN;
                l.PrevSimSeconds = simRopeSeconds;
                l.NeedsPrepopulate = false;
            }
            else if (on && l.PrevSimSeconds >= 0.0 && simRopeSeconds - l.PrevSimSeconds > view.RideTime * 0.5 && aboardCount > 0)
            {
                l.NeedsPrepopulate = true;
            }
            l.Seconds = visualRopeSeconds;
            l.SimSeconds = simRopeSeconds;
            l.PrevSimSeconds = simRopeSeconds;
            l.VisualCapped = visualCapped;
            l.AboardCount = aboardCount;
            l.On = on;
        }

        /// <summary>Seats the guests who started a ride since last frame and lists every rider still going up.</summary>
        public void Update(NativeArray<SkierRender> records, int count, int outfits)
        {
            for (int i = 0; i < _lifts.Length; i++)
                if (_lifts[i].On && _lifts[i].NeedsPrepopulate)
                {
                    PrepopulateAfterSkip(_lifts[i], outfits);
                    _lifts[i].NeedsPrepopulate = false;
                }

            count = Math.Min(count, records.Length);
            for (int i = 0; i < count; i++)
            {
                var r = records[i];
                if (r.Slot >= _seen.Length) continue;
                bool down = r.State == (byte)GuestState.RidingDown;
                if (r.State != (byte)GuestState.Riding && !down) { _seen[r.Slot] = 0; continue; }
                // An up ride straight into a down ride (a quick turn at the top) is a new ride, so the direction counts too.
                if (_seen[r.Slot] == r.Serial && _seenDown[r.Slot] == down) continue;
                _seen[r.Slot] = r.Serial;
                _seenDown[r.Slot] = down;
                if (r.Index >= _lifts.Length || !_lifts[r.Index].On) continue;
                Seat(_lifts[r.Index], r, outfits, down);
            }

            Count = 0;
            foreach (var l in _lifts)
            {
                if (!l.On) continue;
                var v = l.View;
                float loop = v.Carriers.LoopTime;
                for (int k = 0; k < v.CarrierCount && Count < _cap; k++)
                {
                    int first = k * l.Seats;
                    bool any = false, anyDown = false;
                    for (int s = 0; s < l.Seats; s++)
                    {
                        double b = l.Board[first + s];
                        if (double.IsNaN(b)) continue;
                        float keep = (l.Down[first + s] ? v.DownRideTime : v.RideTime) + v.CarrierInterval;
                        if (l.Seconds - b > keep || l.Seconds < b - 10.0) l.Board[first + s] = double.NaN;   // off at the end (or the clock went back)
                        else if (l.Down[first + s]) anyDown = true;
                        else any = true;
                    }
                    if ((!any && !anyDown) || k == v.RiddenCarrier) continue;
                    // Only on a loaded rope: up from the bottom's loading point to the top, or (RD-2) down from the top's.
                    float since = ((v.CarrierTime(k, l.Seconds) - v.BoardTime) % loop + loop) % loop;
                    float sinceDown = ((v.CarrierTime(k, l.Seconds) - v.DownBoardTime) % loop + loop) % loop;
                    bool showUp = any && since <= v.RideTime, showDown = anyDown && v.DownRideTime > 0 && sinceDown <= v.DownRideTime;
                    if (!showUp && !showDown) continue;
                    if (!v.CarrierPose(k, l.Seconds, out _, out var hang)) continue;
                    Vector3 fwd = hang.GetColumn(2);
                    float yaw = Mathf.Atan2(fwd.x, fwd.z);
                    for (int s = 0; s < l.Seats && Count < _cap; s++)
                    {
                        if (double.IsNaN(l.Board[first + s])) continue;
                        if (l.Down[first + s] ? !showDown : !showUp) continue;
                        var p = hang.MultiplyPoint3x4(v.SeatLocal[s]);
                        bool turned = s < v.SeatTurned.Length && v.SeatTurned[s];   // a cabin's far bench (task 4.24)
                        _seated[Count] = new float4(p.x, p.y, p.z, turned ? yaw + Mathf.PI : yaw);
                        _seatedKey[Count] = l.Key[first + s];
                        Count++;
                    }
                }
            }
        }

        /// <summary>
        /// One-shot pre-population after a skip or Max-speed burst: distributes up to <see cref="Lift.AboardCount"/>
        /// keyed decorative riders onto empty uphill seats so lifts look alive on the very first frame after skipping.
        /// </summary>
        void PrepopulateAfterSkip(Lift l, int outfits)
        {
            var v = l.View;
            if (v == null || l.Seats <= 0 || l.AboardCount <= 0) return;
            float loop = v.Carriers.LoopTime;
            int placed = 0;
            for (int k = 0; k < v.CarrierCount && placed < l.AboardCount; k++)
            {
                if (k == v.RiddenCarrier) continue;
                float since = ((v.CarrierTime(k, l.Seconds) - v.BoardTime) % loop + loop) % loop;
                if (since > v.RideTime) continue;
                int first = k * l.Seats;
                double board = l.Seconds - since;
                for (int s = 0; s < l.Seats && placed < l.AboardCount; s++)
                {
                    double existing = l.Board[first + s];
                    if (!double.IsNaN(existing) && l.Seconds - existing <= v.RideTime + v.CarrierInterval) continue;
                    uint seed = unchecked((uint)(k * 31 + s * 7 + (int)l.SimSeconds) ^ 0x9E3779B9u);
                    uint outfit = outfits > 0 ? ((seed ^ 0x5bd1e995u) * 0x85EBCA6Bu >> 7) % (uint)outfits : 0;
                    l.Board[first + s] = board;
                    l.Key[first + s] = outfit | (SkierPlaceJob.IsBoarder(seed) ? 0x8000_0000u : 0);
                    l.Down[first + s] = false;
                    placed++;
                }
            }
        }

        void Seat(Lift l, in SkierRender r, int outfits, bool down)
        {
            var v = l.View;
            float loop = v.Carriers.LoopTime;
            float rideTime = down ? v.DownRideTime : v.RideTime, boardTime = down ? v.DownBoardTime : v.BoardTime;
            if (rideTime <= 0) return;
            double board;
            if (l.VisualCapped)
            {
                // Above MaxVisualChairSpeed (32x/64x/Max): seat directly onto the visual chair leaving the station now
                // so uphill chairs stay realistically filled without comparing diverging clocks.
                board = l.Seconds;
            }
            else
            {
                // Below/at visual cap: compute boarding age strictly on SimSeconds (matching r.EntryTick),
                // then anchor onto the visual chair that left that long ago.
                uint simNowMs = unchecked((uint)(long)Math.Round(l.SimSeconds * 1000.0));
                double ageSec = unchecked((int)(simNowMs - r.EntryTick)) / 1000.0;
                if (ageSec > rideTime) { _late++; return; }   // seen late: that chair is already at the end
                board = l.Seconds - ageSec;
            }
            // The carrier at the loading point then: interval × k + board ≡ BoardTime (mod loop), or DownBoardTime at the top.
            double x = ((boardTime - board) % loop + loop) % loop;
            int k = (int)Math.Round(x / v.CarrierInterval) % v.CarrierCount;
            uint outfit = outfits > 0 ? ((r.Serial ^ 0x5bd1e995u) * 0x85EBCA6Bu >> 7) % (uint)outfits : 0;
            uint key = outfit | (SkierPlaceJob.IsBoarder(r.Serial) ? 0x8000_0000u : 0);
            int first = k * l.Seats;
            for (int s = 0; s < l.Seats; s++)
            {
                double b = l.Board[first + s];
                if (!double.IsNaN(b) && l.Seconds - b <= (l.Down[first + s] ? v.DownRideTime : v.RideTime) + v.CarrierInterval) continue;
                l.Board[first + s] = board;
                l.Key[first + s] = key;
                l.Down[first + s] = down;
                if (down) _boardedDown++;
                _boarded++;
                return;
            }
            _full++;
        }

        int _boarded, _boardedDown, _late, _full;

        /// <summary>For a review capture: the seated rider nearest <paramref name="near"/> this frame, if any.</summary>
        public bool NearestSeat(Vector3 near, out Vector3 at)
        {
            at = default;
            float best = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                var q = new Vector3(_seated[i].x, _seated[i].y, _seated[i].z);
                float d = (q - near).sqrMagnitude;
                if (d < best) { best = d; at = q; }
            }
            return Count > 0;
        }

        /// <summary>For a review log: each lift's seats and ride, and how many riders were seated, seen late or found the chair full.</summary>
        public string Describe()
        {
            var b = new System.Text.StringBuilder();
            b.Append($"{_boarded} seated ({_boardedDown} riding down), {_late} seen late, {_full} found the chair full; ");
            for (int i = 0; i < _lifts.Length; i++)
            {
                var l = _lifts[i];
                if (l.View == null) continue;
                b.Append($"[{i} on {l.On}, {l.View.SeatLocal.Length} seats x {l.View.CarrierCount}, board {l.View.BoardTime:F0} s, ride {l.View.RideTime:F0}, down {l.View.DownBoardTime:F0}+{l.View.DownRideTime:F0} of {l.View.Carriers?.LoopTime ?? 0:F0} s] ");
            }
            return b.ToString();
        }

        public void Dispose()
        {
            if (_seated.IsCreated) _seated.Dispose();
            if (_seatedKey.IsCreated) _seatedKey.Dispose();
        }
    }
}
