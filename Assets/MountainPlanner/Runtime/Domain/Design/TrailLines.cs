using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// The saved trails' own housekeeping (owner NT24–NT46), with no geometry: <see cref="Normalise"/> runs after every
    /// command that touches the runs, the trails or the cut points (<see cref="DesignCommand.Apply"/>) and on load. Which
    /// segments a trail holds, and its gaps, are worked out from the nodes by <see cref="TrailSections"/>.
    /// </summary>
    public static class TrailLines
    {
        static readonly string[] Positions = { "Upper ", "Lower ", "Middle " };

        /// <summary>
        /// Drops spans of runs that are gone, trails left with no spans, and cut points on runs that are gone (or twice).
        /// The same document when nothing needs doing.
        /// </summary>
        public static DesignDocument Normalise(DesignDocument doc)
        {
            bool changed = false;
            var lines = new List<TrailLine>(doc.Lines.Count);
            foreach (var line in doc.Lines)
            {
                var spans = new List<Span>(line.Spans.Count);
                foreach (var sp in line.Spans) if (doc.FindTrail(sp.Piece) != null) spans.Add(sp);
                if (spans.Count == line.Spans.Count) { lines.Add(line); continue; }
                changed = true;
                if (spans.Count > 0) lines.Add(line.WithSpans(spans));
            }
            var cuts = new List<TrailCut>(doc.Cuts.Count);
            for (int i = 0; i < doc.Cuts.Count; i++)
            {
                var c = doc.Cuts[i];
                if (doc.FindTrail(c.Piece) == null || (i > 0 && c.Equals(doc.Cuts[i - 1]))) { changed = true; continue; }
                cuts.Add(c);
            }
            if (!changed) return doc;
            return doc.WithLines(lines).WithCuts(cuts);
        }

        /// <summary>
        /// Bug Bash 2, BB126 (links refreshed by every edit, not only Edit sections): every saved trail's spans read again
        /// against <paramref name="sections"/> (worked out for <paramref name="doc"/>): each names the nodes it holds from
        /// and to as they are now (<see cref="TrailSections.Relinked"/>), a span that holds nothing goes, and a trail left
        /// with none goes (its settings are handed down by <see cref="HandDown"/>). What the player sees doesn't change.
        /// The same document when nothing needs doing.
        /// </summary>
        public static DesignDocument Relink(DesignDocument doc, TrailSections sections)
        {
            if (doc == null || sections == null || doc.Lines.Count == 0) return doc;
            List<TrailLine> lines = null;
            for (int li = 0; li < doc.Lines.Count; li++)
            {
                var line = doc.Lines[li];
                List<Span> spans = null;
                for (int i = 0; i < line.Spans.Count; i++)
                {
                    var sp = line.Spans[i];
                    bool holds = sections.Relinked(sp, out var now);
                    if (holds && now.Equals(sp) && spans == null) continue;
                    if (spans == null) { spans = new List<Span>(line.Spans.Count); for (int k = 0; k < i; k++) spans.Add(line.Spans[k]); }
                    if (holds) spans.Add(now);
                }
                if (spans == null && lines == null) continue;
                if (lines == null) { lines = new List<TrailLine>(doc.Lines.Count); for (int k = 0; k < li; k++) lines.Add(doc.Lines[k]); }
                if (spans == null) lines.Add(line);
                else if (spans.Count > 0) lines.Add(line.WithSpans(spans));
            }
            return lines == null ? doc : doc.WithLines(lines);
        }

        /// <summary>
        /// Bug Bash 2, BB126 (owner 2026-12-16): a shaped trail's settings are the player's; its runs' own copies went stale
        /// under it and came back when the trail went away (two runs of one trail with different grooming). When a command
        /// takes a shaped trail out of the design, each run it held that no shaped trail holds any more takes the trail's
        /// switch, grooming, mowing, snowmaking and sign. The same document when nothing needs doing.
        /// </summary>
        public static DesignDocument HandDown(DesignDocument before, DesignDocument after)
        {
            if (before == null || after == null || ReferenceEquals(before.Lines, after.Lines) || before.Lines.Count == 0) return after;
            HashSet<ulong> held = null;
            var next = after;
            foreach (var line in before.Lines)   // id order
            {
                if (after.FindLine(line.Id) != null) continue;
                if (held == null)
                {
                    held = new HashSet<ulong>();
                    foreach (var l in after.Lines) foreach (var sp in l.Spans) held.Add(sp.Piece.Value);
                }
                foreach (var sp in line.Spans)
                {
                    if (held.Contains(sp.Piece.Value)) continue;
                    var run = next.FindTrail(sp.Piece);
                    if (run == null) continue;
                    var handed = run.WithSwitch(line.Switch).WithGrooming(line.Grooming).WithMowing(line.Mowing).WithSnowmaking(line.Snowmaking);
                    if (line.Posted.HasValue) handed = handed.WithPosted(line.Posted);
                    if (run.Switch == handed.Switch && run.Grooming.Equals(handed.Grooming) && run.Mowing == handed.Mowing
                        && run.Snowmaking.Equals(handed.Snowmaking) && run.Posted == handed.Posted) continue;
                    next = next.PutTrail(handed);
                }
            }
            return next;
        }

        /// <summary>A run and every run of the shaped trails it's in (NT32: built together).</summary>
        public static List<TrailId> PiecesWith(DesignDocument doc, TrailId piece)
        {
            var list = new List<TrailId> { piece };
            foreach (var line in doc.Lines)
            {
                bool holds = false;
                foreach (var sp in line.Spans) if (sp.Piece == piece) { holds = true; break; }
                if (!holds) continue;
                foreach (var sp in line.Spans) if (!list.Contains(sp.Piece)) list.Add(sp.Piece);
            }
            return list;
        }

        /// <summary>
        /// NT28, NT40: the names of a trail left in <paramref name="pieces"/> pieces, top first: "Upper X" and "Lower X",
        /// with "Middle X" (or "Middle 1 X", "Middle 2 X") between. A position already in the name is replaced, never
        /// stacked, and the name is shortened to fit.
        /// </summary>
        public static string[] BreakNames(string name, int pieces)
        {
            string stem = Stem(name);
            var names = new string[pieces];
            for (int i = 0; i < pieces; i++)
            {
                string position = i == 0 ? "Upper " : i == pieces - 1 ? "Lower " : pieces == 3 ? "Middle " : $"Middle {i} ";
                names[i] = Fit(position, stem);
            }
            return names;
        }

        /// <summary>A name without its position: "Upper Run 4" and "Middle 2 Run 4" are both "Run 4".</summary>
        public static string Stem(string name)
        {
            foreach (string p in Positions)
            {
                if (!name.StartsWith(p, StringComparison.Ordinal)) continue;
                string rest = name.Substring(p.Length);
                if (p == "Middle ")
                {
                    int d = 0;
                    while (d < rest.Length && rest[d] >= '0' && rest[d] <= '9') d++;
                    if (d > 0 && d < rest.Length && rest[d] == ' ') rest = rest.Substring(d + 1);
                }
                return rest.Length > 0 ? rest : name;
            }
            return name;
        }

        static string Fit(string position, string stem)
        {
            int room = DesignRules.NameMaxLength - position.Length;
            if (stem.Length > room) stem = stem.Substring(0, room).TrimEnd();
            return position + stem;
        }

        /// <summary>NT27: the next free default name, "Run N" (N one past the trails there are), never one in use.</summary>
        public static string NextName(int trails, ICollection<string> taken)
        {
            int n = trails + 1;
            while (taken != null && taken.Contains("Run " + n)) n++;
            return "Run " + n;
        }

        /// <summary>A new saved trail's ID: keyed by its founding run, the next free one (no ordinal spent).</summary>
        public static TrailLineId FreshId(DesignDocument doc, TrailId founding, ICollection<ulong> alsoTaken = null)
        {
            for (ulong k = 0; ; k++)
            {
                var id = TrailLineId.Of(doc.Seed, founding, k);
                if (doc.IdInUse(id.Value) || (alsoTaken != null && alsoTaken.Contains(id.Value))) continue;
                return id;
            }
        }
    }
}
