using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// Bug Bash 2, BB126 (owner 2026-12-16: "grooming should be per trail, not per original painted run"): the player's
    /// trails as the simulation's trails. Each built <see cref="ResolvedTrail"/> is one unit, known by its
    /// <see cref="ResolvedTrail.UnitId"/>; its settings are its own (a shaped trail's, else those of the run it starts
    /// on, which is where the cards write them).
    /// </summary>
    public static class TrailUnits
    {
        /// <summary>The built trails, each once, in the sections' order.</summary>
        public static IEnumerable<ResolvedTrail> Built(TrailSections sections)
        {
            if (sections == null) yield break;
            foreach (var t in sections.Trails)
                if (t.Segments.Count > 0 && t.Built) yield return t;
        }

        /// <summary>The run a trail's own settings live on when it isn't a shaped trail: the one it starts on.</summary>
        public static Trail OwnRun(DesignDocument doc, ResolvedTrail t) =>
            t == null || t.Segments.Count == 0 ? null : doc.FindTrail(t.Segments[0].Piece);

        static TrailLine LineOf(DesignDocument doc, ResolvedTrail t) =>
            t?.Line != null ? doc.FindLine(t.Line.Id) : null;

        public static TrailGrooming GroomingOf(DesignDocument doc, ResolvedTrail t) =>
            LineOf(doc, t) is TrailLine line ? line.Grooming : OwnRun(doc, t)?.Grooming ?? default;

        public static TrailMowing MowingOf(DesignDocument doc, ResolvedTrail t) =>
            LineOf(doc, t) is TrailLine line ? line.Mowing : OwnRun(doc, t)?.Mowing ?? TrailMowing.Off;

        public static TrailSnowmaking SnowmakingOf(DesignDocument doc, ResolvedTrail t) =>
            LineOf(doc, t) is TrailLine line ? line.Snowmaking : OwnRun(doc, t)?.Snowmaking ?? default;

        public static TrailKind KindOf(DesignDocument doc, ResolvedTrail t) => OwnRun(doc, t)?.Settings.Kind ?? TrailKind.Run;

        /// <summary>The built trail with this unit id, or null.</summary>
        public static ResolvedTrail Find(TrailSections sections, ulong unitId)
        {
            if (sections == null) return null;
            foreach (var t in sections.Trails) if (t.UnitId == unitId && t.Segments.Count > 0 && t.Built) return t;
            return null;
        }

        /// <summary>
        /// The trail holding the piece of built run <paramref name="run"/> from <paramref name="startMm"/> to
        /// <paramref name="endMm"/> (asked at its middle), and where that piece starts along the trail from the trail's
        /// head, mm. False where no built trail holds it.
        /// </summary>
        public static bool UnitOf(TrailSections sections, TrailId run, int startMm, int endMm, out ulong unitId, out int unitStartMm)
        {
            unitId = 0; unitStartMm = 0;
            var seg = sections?.SegmentAt(run, startMm + (endMm - startMm) / 2);
            var trail = seg != null ? sections.TrailOf(seg) : null;
            if (trail == null || !seg.Built) return false;
            long at = 0;
            foreach (var s in trail.Segments)
            {
                if (ReferenceEquals(s, seg)) break;
                at += Math.Max(0, s.EndMm - s.StartMm);
            }
            unitId = trail.UnitId;
            unitStartMm = (int)Math.Min(int.MaxValue, at + Math.Max(0, startMm - seg.StartMm));
            return unitId != 0;
        }

        /// <summary>
        /// Where <paramref name="alongMm"/> from a trail's head lies on the painted runs: the run and the distance along
        /// that run (the last piece's end past the trail's end). Default for a trail with no pieces.
        /// </summary>
        public static (TrailId run, int alongMm) RunAt(ResolvedTrail trail, int alongMm)
        {
            if (trail == null || trail.Segments.Count == 0) return default;
            long at = 0;
            Segment last = null;
            foreach (var s in trail.Segments)
            {
                int len = Math.Max(0, s.EndMm - s.StartMm);
                if (alongMm < at + len) return (s.Piece, s.StartMm + (int)Math.Max(0, alongMm - at));
                at += len; last = s;
            }
            return (last.Piece, last.EndMm);
        }

        /// <summary>A trail's length along its pieces, mm.</summary>
        public static int LengthMm(ResolvedTrail trail)
        {
            long n = 0;
            if (trail != null) foreach (var s in trail.Segments) n += Math.Max(0, s.EndMm - s.StartMm);
            return (int)Math.Min(int.MaxValue, n);
        }
    }
}
