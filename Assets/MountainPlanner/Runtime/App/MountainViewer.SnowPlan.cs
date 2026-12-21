using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Simulation;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.16 commit 3 (SM-02 v4): the design's snowmaking schedules go to the worker
    /// (<see cref="SimCommandKind.SetTrailSnowmaking"/>): each built run's as the player sees it on that run (its shaped
    /// trail's, else the run's own; asked at the run's middle, as the mowing is). Sent after every new world and whenever
    /// the document or its sections change what it says, so the worker always has the design's.
    /// </summary>
    public sealed partial class MountainViewer
    {
        DesignDocument _snowPlanDoc;
        TrailSections _snowPlanSections;
        SimSnowPlan _snowPlanSent;

        /// <summary>A new world: nothing sent to it yet.</summary>
        void ResetSnowPlan()
        {
            _snowPlanDoc = null;
            _snowPlanSections = null;
            _snowPlanSent = null;
        }

        /// <summary>Per frame: the design's schedules, when they changed (the same diff as <see cref="SendMowing"/>).</summary>
        void SendSnowPlan()
        {
            var doc = _simSent.Document;
            if (_sim == null || doc == null || DesignInputsAhead) return;
            if (_snowPlanSent != null && ReferenceEquals(doc, _snowPlanDoc) && ReferenceEquals(_sections, _snowPlanSections)) return;
            var p = SnowPlanFor(doc, _sections, _netGeometry);
            if (_snowPlanSent != null && p.SameAs(_snowPlanSent)) { _snowPlanDoc = doc; _snowPlanSections = _sections; return; }
            if (!_sim.Send(SimCommandKind.SetTrailSnowmaking, 0, p)) return;   // the queue was full: next frame
            _snowPlanDoc = doc;
            _snowPlanSections = _sections;
            _snowPlanSent = p;
        }

        /// <summary>The worker's schedules for <paramref name="doc"/>: each built run's, that of the shaped trail on its middle, else its own.</summary>
        internal static SimSnowPlan SnowPlanFor(DesignDocument doc, TrailSections sections, ITrailGeometry geometry)
        {
            var runs = new List<KeyValuePair<ulong, TrailSnowmaking>>();
            var seen = new HashSet<ulong>();
            if (sections != null)
            {
                // BB126: each built trail's own schedule, by the id the simulation knows the trail by.
                foreach (var t in TrailUnits.Built(sections))
                    if (seen.Add(t.UnitId)) runs.Add(new KeyValuePair<ulong, TrailSnowmaking>(t.UnitId, TrailUnits.SnowmakingOf(doc, t)));
            }
            else
                foreach (var t in doc.Trails)
                    if (t.Stage == WorkStage.Built) runs.Add(new KeyValuePair<ulong, TrailSnowmaking>(t.Id.Value, t.Snowmaking));
            return SimSnowPlan.From(runs);
        }

        /// <summary>The trail card's row: a built player's trail's schedule (a shaped trail's own, else its run's), or null.</summary>
        TrailSnowmaking? TrailSnowmakingNow(ulong id)
        {
            var doc = Design?.Document;
            if (doc == null) return null;
            var t = TrailRowOf(id);
            if (t != null)
            {
                if (!t.Built || t.Segments.Count == 0) return null;
                if (t.Line != null && doc.FindLine(t.Line.Id) is TrailLine line) return line.Snowmaking;
                return doc.FindTrail(t.Segments[0].Piece)?.Snowmaking;
            }
            var run = doc.FindTrail(new TrailId(id));
            return run != null && run.Stage == WorkStage.Built ? run.Snowmaking : (TrailSnowmaking?)null;
        }

        /// <summary>The trail card's choice: one undoable <see cref="SetTrailSnowmaking"/>; null or why not.</summary>
        string ChooseTrailSnowmaking(ulong id, bool? make, byte? priority, byte? targetIn)
        {
            var history = Design;
            if (history == null) return "There's no resort open.";
            var trail = TrailRowOf(id);
            // SM-02 v5: a Make snow change resets the trail's guns in the same undo step.
            var guns = make.HasValue ? GunsOnTrail(id) : null;
            DesignCommand cmd = trail != null ? SetTrailSnowmaking.For(history.Revision, trail, make, priority, targetIn, guns)
                : history.Document.FindTrail(new TrailId(id)) != null ? new SetTrailSnowmaking(history.Revision, new[] { new TrailId(id) }, null, make, priority, targetIn, guns)
                : null;
            if (cmd == null) return "That trail isn't on the map any more.";
            return SubmitGrooming(cmd);
        }

        /// <summary>SM-02 v5: the guns on a trail (a player's trail row or a run), from the worker's gun → trail map.</summary>
        List<SnowId> GunsOnTrail(ulong id)
        {
            var list = new List<SnowId>();
            var map = _simNow?.GunTrails;
            var net = Design?.Document?.Snow;
            if (map == null || net == null) return list;
            // BB126: the worker's map names the trail under each gun by the id it knows the trail by.
            var runs = new HashSet<ulong>();
            var t = TrailRowOf(id);
            if (t != null && t.UnitId != 0) runs.Add(t.UnitId);
            else if (t != null) foreach (var s in t.Segments) runs.Add(s.Piece.Value);
            else runs.Add(id);
            foreach (var g in net.Guns)
            {
                ulong run = map.TrailOf(g.Id.Value);
                if (run != 0 && runs.Contains(run)) list.Add(g.Id);
            }
            return list;
        }

        /// <summary>
        /// The trail card's warning under Make snow (SM-02 v5): how many guns a change would reset, and how many of them were set
        /// by hand (not what the trail's switch gives: Auto when on, Off when off); null with no guns on it.
        /// </summary>
        string TrailGunResetLine(ulong id)
        {
            var s = TrailSnowmakingNow(id);
            var net = Design?.Document?.Snow;
            if (s == null || net == null) return null;
            var guns = GunsOnTrail(id);
            if (guns.Count == 0) return null;
            var want = s.Value.Make ? GunOverride.Auto : GunOverride.Off;
            int hand = 0;
            foreach (var g in guns) if (net.FindGun(g)?.Override != want) hand++;
            string all = guns.Count == 1 ? "its gun" : $"all {guns.Count} guns";
            return $"Changing Make snow resets {all}" + (hand > 0 ? $" · {hand} {(hand == 1 ? "was" : "were")} set by hand" : "");
        }

        /// <summary>A built run's Make snow as the player sees it (its shaped trail's, else its own), or null.</summary>
        bool? TrailMakeOfRun(ulong runId)
        {
            var doc = Design?.Document;
            var unit = doc != null ? SimTrail(runId) : null;   // BB126: the worker's id for a trail
            if (unit != null) return TrailUnits.SnowmakingOf(doc, unit).Make;
            var run = doc?.FindTrail(new TrailId(runId));
            return run != null && run.Stage == WorkStage.Built ? SnowmakingOn(doc, _sections, _netGeometry, run).Make : (bool?)null;
        }

        /// <summary>
        /// SM-02 v5: the name of the built trail with Make snow off under a new gun's landing patch (its peak, along the aim), or
        /// null. The worker's own map (stencil overlap) decides once it's placed; this only picks the new gun's first setting.
        /// </summary>
        string OffTrailUnderGun(PointMm at, int aimCentideg, GunModel model)
        {
            var doc = Design?.Document;
            if (doc == null || !(_edits?.Earthwork?.Site is EarthworkSite site)) return null;
            double reach = GunStencil.PeakShare * GunCatalog.Spec(model).ThrowFt * 304.8, a = aimCentideg / 100.0 * Math.PI / 180;
            var peak = new PointMm((int)Math.Round(at.X + Math.Sin(a) * reach), (int)Math.Round(at.Y + Math.Cos(a) * reach));
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            int built = 0;
            string found = null;
            foreach (var t in doc.Trails)
            {
                if (t.Stage != WorkStage.Built || t.Shape == null) continue;
                // BB106 (first gun placed pauses the game): the first click built every built trail's footprint (about
                // 260 ms on a resort of 41 trails). Only a trail whose box holds the patch's peak (a cell of margin) can.
                t.Shape.Bounds(out int x0, out int y0, out int x1, out int y1);
                if (peak.X < x0 - 1000 || peak.X > x1 + 1000 || peak.Y < y0 - 1000 || peak.Y > y1 + 1000) continue;
                // The one cell under the peak, not the trail's whole footprint (7 to 40 ms each on a large trail).
                built++;
                if (!TrailFootprint.Covers(t.Shape, site.Lattice, site.OriginX, site.OriginY, peak)) continue;
                found = SnowmakingOn(doc, _sections, _netGeometry, t).Make ? null : SnowTrailName(t.Id.Value) ?? t.Name;
                break;
            }
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            OffTrailBuilt += built;
            if (ms >= 5) UnityEngine.Debug.Log($"[BB106] the off-trail check under a new gun took {ms:F1} ms ({built} trails under it)");
            return found;
        }

        /// <summary>BB106: trails whose box held a new gun's patch this session (each a one-cell test).</summary>
        internal int OffTrailBuilt { get; private set; }

        /// <summary>
        /// The trail card's live line from the last face hour: its guns (summed over the trail's runs), how many of its Auto
        /// guns run, and the share of its snow at the target (the runs' mean); null with no guns on it.
        /// </summary>
        string TrailSnowmakingLiveLine(ulong id)
        {
            var live = _simNow?.TrailSnowmaking;
            if (live == null) return null;
            var t = TrailRowOf(id);
            int guns = 0, running = 0, shareSum = 0, measured = 0, target = 0;
            void Take(ulong run)
            {
                int i = live.IndexOf(run);
                if (i < 0) return;
                guns += live.Guns[i]; running += live.AutoRunning[i]; target = live.TargetIn[i];
                if (live.Measured[i]) { shareSum += live.AtTargetPermille[i]; measured++; }
            }
            if (t != null && t.UnitId != 0) Take(t.UnitId);   // BB126: the worker's rows are the player's trails
            else if (t != null) { var seen = new HashSet<ulong>(); foreach (var s in t.Segments) if (seen.Add(s.Piece.Value)) Take(s.Piece.Value); }
            else Take(id);
            if (guns == 0) return null;
            string head = guns == 1 ? "1 gun" : $"{guns} guns";
            if (measured == 0) return $"{head} · none on Auto";
            int pct = (shareSum / measured + 5) / 10;
            if (target == TrailSnowmaking.NoTarget) return $"{head} · {running} running · no target: they keep making snow";   // SM-02 v6
            return $"{head} · {running} running · {pct} % at {target} in, target {(Pacing.Default.TargetSharePermille + 5) / 10} %";
        }

        /// <summary>The name the player sees for a built run's trail (its shaped trail's, else its own), or null.</summary>
        string SnowTrailName(ulong runId)
        {
            var unit = SimTrail(runId);   // BB126: the worker's id for a trail
            if (unit != null && !string.IsNullOrEmpty(unit.Name)) return unit.Name;
            var id = new TrailId(runId);
            var resolved = _sections?.TrailOf(id);
            if (resolved != null && !string.IsNullOrEmpty(resolved.Name)) return resolved.Name;
            return Design?.Document?.FindTrail(id)?.Name;
        }

        static TrailSnowmaking SnowmakingOn(DesignDocument doc, TrailSections sections, ITrailGeometry geometry, Trail run)
        {
            if (sections != null)
            {
                int mid = geometry != null ? Math.Max(0, geometry.CentrelineLengthMm(run) / 2) : 0;
                var seg = sections.SegmentAt(run.Id, mid);
                var resolved = seg != null ? sections.TrailOf(seg) : sections.TrailOf(run.Id);
                if (resolved?.Line != null && doc.FindLine(resolved.Line.Id) is TrailLine line) return line.Snowmaking;
            }
            return run.Snowmaking;
        }
    }
}
