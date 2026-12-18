using System;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation.Guests;
using MountainPlanner.Presentation.Lifts;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.33 Gate 4 (GO-13 v2): the groomers as their machines (<see cref="GroomersView"/>). The sim's night runs
    /// hundreds of times faster than a machine can be watched driving, so each machine drives at its own pace
    /// (<see cref="GroomerMotion"/>) on a rail laid here from what the sim has its groomer doing:
    ///
    /// - **Working**, it joins its trail where the sim has it and drives the passes from there, down one and up the next,
    ///   turning on the spot at each end. Its trail and its first pass are the sim's; how far along it is, is for show.
    /// - **Between pieces** it drives the last <see cref="GroomerApproach"/> metres of the sim's route (all of a route
    ///   shorter than <see cref="GroomerReach"/>), blade and tiller raised, then waits.
    /// - **Parked**, it stands in its own place in the depot's rows (as many across as the run is wide there), facing
    ///   down the run, lamps off.
    ///
    /// A rail that starts farther than <see cref="GroomerReach"/> from the machine puts it there. Rails are laid when the
    /// groomer's piece or pass changes, never per frame; while the clock skips, machines are only put in place.
    /// </summary>
    public sealed partial class MountainViewer
    {
        /// <summary>A machine drives to a rail that starts this near, metres; a far drive is joined this far before its end.</summary>
        const float GroomerReach = 60f, GroomerApproach = 30f;
        /// <summary>The depot's rows: machines this far apart, this many across, the rows this far apart up the run.</summary>
        const float DepotGap = 8f, DepotRowGap = 12f;
        const int DepotPerRow = 6;
        /// <summary>The dot gives way to the machine as the machine grows between these lengths on screen, pixels.</summary>
        const float DotUntilPixels = 20f, DotGonePixels = 32f;
        const long ParkRail = 1L << 60, WorkRail = 2L << 60, DriveRail = 3L << 60, RailBits = (1L << 60) - 1;

        GroomersView _groomerView;
        GroomerLights _groomerLights;
        /// <summary>The machines' light on the snow off (a review picture's lights-off half); the lenses still glow.</summary>
        public bool GroomerLightsOff;
        /// <summary>The cost check's worst case (-groomlightcost): the list is filled up to this many lit machines with
        /// stand-ins, lamps with no machine under them, in rows on the snow ahead of the first lit one.</summary>
        public int GroomerLightStandIns;
        /// <summary>The cost check's worst case: the stand-ins in rows on the snow ahead of the first lit machine (a
        /// 150 m cluster, all lighting one run) instead of spread along the runs.</summary>
        public bool GroomerStandInsClustered;
        /// <summary>The cost check's pinned layouts: only stand-ins are lit, at places fixed by the resort (the working
        /// machines' lamps left out, as where they stand when the clock stops changes from run to run); the cluster is
        /// round the first stand-in place.</summary>
        public bool GroomerStandInsOnly;
        (Vector3 at, Quaternion turn)[] _groomerStandIns;

        // The stand-ins' places: spread along the built runs, two thirds of the way down each and on round, each facing
        // down its run, as a fleet of 32 would be on a big night (made once).
        (Vector3 at, Quaternion turn)[] StandInPlaces()
        {
            if (_groomerStandIns != null) return _groomerStandIns;
            var runs = Design.Document.Trails.Where(t => t.Stage == WorkStage.Built && t.Settings.Kind == TrailKind.Run).ToArray();
            var list = new List<(Vector3 at, Quaternion turn)>();
            for (int k = 0; runs.Length > 0 && k < GroomerLights.Cap; k++)
            {
                var run = runs[k % runs.Length];
                int length = Math.Max(1, _netGeometry.CentrelineLengthMm(run));
                float share = 0.2f + 0.6f * ((k / runs.Length * 0.618034f) % 1f);
                int mm = (int)(length * share);
                var a = _netGeometry.PointAlong(run, mm);
                var b = _netGeometry.PointAlong(run, Math.Min(length, mm + 10_000));
                var dir = new Vector3((float)(b.XMetres - a.XMetres), 0, (float)(b.YMetres - a.YMetres));
                var at = Stand(new Vector2((float)a.XMetres, (float)a.YMetres));
                list.Add((at, Quaternion.LookRotation(dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward, Vector3.up)));
            }
            return _groomerStandIns = list.ToArray();
        }
        /// <summary>Machines whose lamps light the mountain this frame (tests, the log).</summary>
        public int GroomerLightsLit => _groomerLights?.Count ?? 0;

        // The first time a machine lights up the shaders switch to their lamp variants (GroomerLights.Keyword; warmed at
        // load, GroomerLights.Warm): once a session, the frame times of the 30 frames before and 60 after go to the log.
        readonly float[] _firstLightTrace = new float[90];
        int _firstLightAt;   // frames gathered; the trace is done at 90 (or for good, once logged)
        bool _firstLightOn;

        void TraceFirstLight()
        {
            if (_firstLightAt < 0) return;
            float ms = Time.unscaledDeltaTime * 1000f;
            if (!_firstLightOn)
            {
                // a ring of the last 30 frames until the lamps first come on
                _firstLightTrace[_firstLightAt % 30] = ms;
                _firstLightAt++;
                if (!GroomerLights.LampsLit) return;
                _firstLightOn = true;
                int had = Mathf.Min(_firstLightAt, 30);
                var before = new float[30];
                for (int k = 0; k < had; k++) before[k] = _firstLightTrace[(_firstLightAt - had + k) % 30];
                System.Array.Copy(before, _firstLightTrace, 30);
                _firstLightAt = 30;
                return;
            }
            _firstLightTrace[_firstLightAt++] = ms;
            if (_firstLightAt < 90) return;
            float maxBefore = 0f, maxAfter = 0f, sumBefore = 0f, sumAfter = 0f;
            int worst = 0;
            for (int k = 0; k < 30; k++) { maxBefore = Mathf.Max(maxBefore, _firstLightTrace[k]); sumBefore += _firstLightTrace[k]; }
            for (int k = 30; k < 90; k++)
            {
                sumAfter += _firstLightTrace[k];
                if (_firstLightTrace[k] > maxAfter) { maxAfter = _firstLightTrace[k]; worst = k - 30; }
            }
            Debug.Log($"[GroomerLights] first light: 30 frames before mean {sumBefore / 30f:0.00} ms, max {maxBefore:0.00}; 60 after mean {sumAfter / 60f:0.00} ms, max {maxAfter:0.00} (frame {worst} after); frames: {string.Join(" ", System.Array.ConvertAll(_firstLightTrace, t => t.ToString("0.0")))}");
            _firstLightAt = -1;
        }

        // Task 4.33 Gate 4: every lit machine's lamps into the shaders' list (GroomerLights), each frame after the
        // machines are placed; the far glare is added to the buildings' halos in TickBuildingLights.
        void PushGroomerLights(GroomersView view, int n, float night, float real)
        {
            var lights = _groomerLights ??= new GroomerLights();
            lights.Begin();
            bool only = GroomerLightStandIns > 0 && GroomerStandInsOnly;
            if (view != null && !only)
                for (int i = 0; i < n; i++)
                {
                    var cat = view.Machine(i);
                    if (cat != null && cat.gameObject.activeSelf) lights.Add(i, cat.transform, view.Lit(i), view.Motion(i).Jumps, real);
                }
            int from = only ? 0 : n;
            if (GroomerLightStandIns > 0 && GroomerStandInsClustered && (view != null || only))
            {
                // round one machine: the first lit one, or (pinned) a lamp set at the first stand-in place
                bool have = false;
                Vector3 pos = default;
                Quaternion turn = Quaternion.identity;
                if (only)
                {
                    var places = StandInPlaces();
                    have = places.Length > 0;
                    if (have)
                    {
                        (pos, turn) = places[0];
                        lights.Add(from++, pos, turn, true, 0, real);
                    }
                }
                else
                    for (int i = 0; i < n && !have; i++)
                        if (view.Machine(i) != null && view.Machine(i).gameObject.activeSelf && view.Lit(i))
                        {
                            have = true;
                            pos = view.Machine(i).transform.position;
                            turn = view.Machine(i).transform.rotation;
                        }
                Vector3 right = turn * Vector3.right, forward = turn * Vector3.forward;
                for (int i = from, k = 0; have && i < GroomerLights.Cap && lights.Count < GroomerLightStandIns; i++, k++)
                {
                    var at = pos + right * ((k % 5 - 2) * 28f) + forward * ((k / 5 + 1) * 32f);
                    lights.Add(i, Stand(new Vector2(at.x, at.z)), turn, true, 0, real);
                }
            }
            else if (GroomerLightStandIns > 0)
            {
                var places = StandInPlaces();
                for (int i = from, k = 0; i < GroomerLights.Cap && lights.Count < GroomerLightStandIns && k < places.Length; i++, k++)
                    lights.Add(i, places[k].at, places[k].turn, true, 0, real);
            }
            lights.Push(night, Mathf.Pow(2f, -(Lighting != null ? Lighting.Applied.Exposure : 0f)), !GroomerLightsOff);
            TraceFirstLight();
        }
        object _groomerViewFor;
        Func<float, float, float> _groomerHeight;
        readonly long[] _groomerTrailKey = new long[GroomerLayer.Cap];
        readonly int[] _groomerPass = new int[GroomerLayer.Cap];
        Vector2 _depotDown = Vector2.up;
        float _depotYaw, _depotHalf;
        int _depotSerial, _depotCols = 1;

        /// <summary>The machines' view for this resort, or null while the models aren't there (the dots alone then).</summary>
        GroomersView EnsureGroomerView()
        {
            if (_groomerView != null && ReferenceEquals(_groomerViewFor, _resort)) return _groomerView;
            DisposeGroomerMachines();
            if (Lifts == null || _liftMaterials == null || _resort?.Root == null || Lifts.Find(Snowcat.Body) == null) return null;
            _groomerHeight ??= GroomerHeight;
            _groomerView = new GroomersView(_resort.Root.transform, Lifts, _liftMaterials, _groomerHeight);
            _groomerViewFor = _resort;
            Array.Clear(_groomerTrailKey, 0, _groomerTrailKey.Length);
            return _groomerView;
        }

        float GroomerHeight(float x, float z) => Stand(new Vector2(x, z)).y;

        void DisposeGroomerMachines()
        {
            _groomerLights?.Dispose();
            _groomerLights = null;
            _groomerStandIns = null;
            _groomerView?.Dispose();
            _groomerView = null;
            _groomerViewFor = null;
        }

        /// <summary>Lays groomer <paramref name="i"/>'s rail for what the sim has it doing now, and says what it is posed for.</summary>
        Snowcat.Work GroomerLeg(SimSnapshot s, GroomView g, int i, double now, GroomerMotion m, float reach)
        {
            int ta = g.AtTrailA[i], tb = g.AtTrailB[i];
            if (g.AtJob[i] != GroomJob.None && ta >= 0 && ta == tb && ta < s.TrailCount)
            {
                var path = PathOf(s.TrailIds[ta]);
                if (path != null && path.At.Length >= 2)
                {
                    bool tail = (g.AtTail[i] & 1) != 0;
                    long trailKey = WorkRail | ((long)ta << 1) | (tail ? 1L : 0L);
                    if (_groomerTrailKey[i] != trailKey)
                    {
                        // onto this trail: where the sim has it now
                        double span = Math.Max(1e-3, g.AtMinB[i] - g.AtMinA[i]);
                        double u = Math.Max(0, Math.Min(1, (now - g.AtMinA[i]) / span));
                        double share = (g.AtPpmA[i] + (g.AtPpmB[i] - g.AtPpmA[i]) * u) / 1_000_000.0;
                        double f = Math.Max(0, Math.Min(0.999999, share)) * path.Passes;
                        _groomerTrailKey[i] = trailKey;
                        _groomerPass[i] = (int)f;
                        LayPass(m, path, _groomerPass[i], (float)(f - (int)f), tail, WorkRail | ((long)ta << 8) | ((long)_groomerPass[i] << 1) | (tail ? 1L : 0L), reach);
                    }
                    else if (m.Done && _groomerPass[i] + 1 < path.Passes)
                    {
                        _groomerPass[i]++;
                        LayPass(m, path, _groomerPass[i], 0, tail, WorkRail | ((long)ta << 8) | ((long)_groomerPass[i] << 1) | (tail ? 1L : 0L), reach);
                    }
                    return g.AtJob[i] == GroomJob.Push ? Snowcat.Work.Push : Snowcat.Work.Till;
                }
            }
            _groomerTrailKey[i] = 0;
            double drive = Math.Max(1, Math.Min(g.AtDrive[i] > 0 ? g.AtDrive[i] : DriveMinutes, g.AtMinB[i] - g.AtMinA[i]));
            double t = Math.Max(0, Math.Min(1, (now - g.AtMinA[i]) / drive));
            // parked: no piece, still at the depot before its shift, or back at it after
            bool home = ta < 0 && tb < 0 || ta < 0 && t <= 0 || tb < 0 && t >= 1;
            if (!home && ta == tb) return Snowcat.Work.Travel;   // between two pieces of one trail: it carries on down its pass
            if (home)
            {
                long park = ParkRail | ((long)_depotSerial << 16) | ((long)_depotCols << 8) | (uint)i;
                if (m.RailKey != park)
                {
                    m.Begin(park, reach);
                    m.Add(DepotPoint(i));
                    m.End(_depotYaw);
                }
                return Snowcat.Work.Parked;
            }
            Vector2 a = ta >= 0 && OnPasses(s, ta, g.AtPpmA[i] / 1_000_000.0, (g.AtTail[i] & 1) != 0, out var pa) ? pa : DepotPoint(i);
            Vector2 b = tb >= 0 && OnPasses(s, tb, g.AtPpmB[i] / 1_000_000.0, (g.AtTail[i] & 2) != 0, out var pb) ? pb : DepotPoint(i);
            long key = unchecked(((long)g.AtMinA[i] * 1_000_003L + g.AtMinB[i]) * 31L + ta * 7919L + tb * 104729L + g.AtPpmA[i] * 13L + g.AtPpmB[i] * 17L + g.AtTail[i]);
            long rail = DriveRail | (key & RailBits);
            if (m.RailKey != rail)
            {
                DriveAlong(i, key, a, b, 1f);   // makes the drive's route (once a drive)
                var route = _groomerRouteKey[i] == (key | (1L << 62)) ? _groomerRoute[i] : null;
                LayRoute(m, route, a, b, rail, reach);
            }
            return Snowcat.Work.Travel;
        }

        /// <summary>A pass of <paramref name="path"/> as a rail, from <paramref name="from"/> of the way along it to its
        /// end, the way the sim sweeps it (<see cref="OnPasses"/>).</summary>
        static void LayPass(GroomerMotion m, GroomPath path, int pass, float from, bool tail, long key, float reach)
        {
            int n = path.At.Length, passes = path.Passes;
            bool back = ((pass & 1) == 1) != tail;   // down the line's samples, or back up them
            float side = passes <= 1 ? 0 : 1f - (2f * pass + 1f) / passes;
            float x = Mathf.Clamp01(back ? 1 - from : from) * (n - 1);
            int j = Mathf.Min(n - 2, (int)x);
            float w = x - j;
            m.Begin(key, reach);
            m.Add(Vector2.Lerp(path.At[j], path.At[j + 1], w) + Vector2.Lerp(path.Across[j], path.Across[j + 1], w) * (side * Mathf.Lerp(path.Half[j], path.Half[j + 1], w)));
            if (back) for (int k = j; k >= 0; k--) m.Add(path.At[k] + path.Across[k] * (side * path.Half[k]));
            else for (int k = j + 1; k < n; k++) m.Add(path.At[k] + path.Across[k] * (side * path.Half[k]));
            m.End();
        }

        /// <summary>A drive's rail: all of a short route, else its last <see cref="GroomerApproach"/> metres.</summary>
        static void LayRoute(GroomerMotion m, GroomRoute route, Vector2 a, Vector2 b, long key, float reach)
        {
            m.Begin(key, reach);
            if (route == null || route.Length <= 0 || route.At.Length < 2)
            {
                float length = (b - a).magnitude;
                m.Add(length <= GroomerReach ? a : Vector2.Lerp(a, b, 1 - GroomerApproach / length));
                m.Add(b);
            }
            else
            {
                float from = route.Length <= GroomerReach ? 0 : route.Length - GroomerApproach;
                int k = 0;
                while (k < route.At.Length - 2 && route.Cum[k + 1] <= from) k++;
                float seg = route.Cum[k + 1] - route.Cum[k];
                m.Add(seg <= 1e-4f ? route.At[k] : Vector2.Lerp(route.At[k], route.At[k + 1], (from - route.Cum[k]) / seg));
                for (int j = k + 1; j < route.At.Length; j++) m.Add(route.At[j]);
            }
            m.End();
        }

        /// <summary>The way down the run at the depot, by the snow's height either way along the run's line.</summary>
        void FaceDepotDownhill()
        {
            var along = new Vector2(_depotRow.y, -_depotRow.x);
            float ahead = Stand(_depotAt + along * 12f).y, behind = Stand(_depotAt - along * 12f).y;
            _depotDown = ahead <= behind ? along : -along;
            _depotYaw = GroomerMotion.Heading(_depotDown);
            _depotSerial++;
        }

        /// <summary>How much of the dot shows over a machine <paramref name="pixels"/> long on screen (1: all of it).</summary>
        static float DotShare(float pixels) => 1f - Mathf.Clamp01((pixels - DotUntilPixels) / (DotGonePixels - DotUntilPixels));
    }
}
