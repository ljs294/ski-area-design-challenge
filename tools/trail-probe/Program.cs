using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using MountainPlanner.Domain.Geo;
using MountainPlanner.Persistence;
using MountainPlanner.Persistence.Saves;

namespace MountainPlanner.Tools.TrailProbe
{
    /// <summary>
    /// Bug Bash 2, BB126: what reading a save's trails again would change (<see cref="TrailLines.Relink"/>), with the
    /// game's own network code over the resort's natural ground. It changes nothing: it prints, by trail name, every saved
    /// stretch whose named ends are gone or whose saved place went stale, every saved trail that holds nothing, runs
    /// shorter than 100 ft, cut points that lie off their run, and names used twice; then checks that reading again leaves
    /// every trail holding the same stretches. The lattice is the game's, the paths' heights the package's; trails' graded
    /// footprints are worked out from the trails alone, as the network does. Never point it at the owner's live save.
    /// </summary>
    static class Program
    {
        const double FtPerMm = 1 / 304.8;

        static int Main(string[] a)
        {
            if (a.Length < 2)
            {
                Console.WriteLine("usage: trail-probe <save.json> <resort folder>");
                return 2;
            }
            var file = SaveJson.Read(File.ReadAllText(a[0]), out var edits, out var settledTiles);
            var doc = TrailLines.Normalise(file.Design);
            var manifest = ResortPackage.ReadManifest(a[1]);
            var centre = new AlbersPoint(manifest.Site.CentreX, manifest.Site.CentreY);
            var grid = TileGrid.For(SiteSquare.Create(centre, manifest.Site.SizeMetres / 1000.0));
            using var heights = new PackageHeights(a[1], manifest);
            var site = new EarthworkSite(new EditLattice(grid.West, grid.North), manifest.Site.CentreX, manifest.Site.CentreY);
            var geo = new TrailNetworkGeometry(site, heights);
            var ts = TrailSections.Build(doc, geo);
            Console.WriteLine($"{doc.Trails.Count} painted runs, {doc.Lines.Count} saved trails, {doc.Cuts.Count} cut points; {ts.Trails.Count} trails as the player sees them");

            int stale = 0, moved = 0, empty = 0, gone = 0;
            var drawn = new List<(TrailLine Line, Span Was, Span Now)>();
            foreach (var line in doc.Lines)
            {
                int held = 0;
                var notes = new List<string>();
                foreach (var sp in line.Spans)
                {
                    var run = doc.FindTrail(sp.Piece)?.Name ?? sp.Piece.ToString();
                    if (!ts.Relinked(sp, out var now)) { empty++; notes.Add($"    {run}: holds nothing now (saved {Ft(sp.FromMm)} to {Ft(sp.ToMm)})"); continue; }
                    held++;
                    if (now.Equals(sp)) continue;
                    bool names = !now.From.Equals(sp.From) || !now.To.Equals(sp.To);
                    if (names) stale++; else moved++;
                    drawn.Add((line, sp, now));
                    notes.Add($"    {run}: {Say(doc, sp.From)} to {Say(doc, sp.To)} (saved at {Ft(sp.FromMm)} to {Ft(sp.ToMm)})"
                              + $" -> {Say(doc, now.From)} to {Say(doc, now.To)} ({Ft(now.FromMm)} to {Ft(now.ToMm)})"
                              + (names ? "" : ": saved place only"));
                }
                if (held == 0) gone++;
                if (notes.Count == 0) continue;
                Console.WriteLine($"  {line.Name}{(held == 0 ? ": would go (holds nothing)" : "")}");
                foreach (var n in notes) Console.WriteLine(n);
            }
            Console.WriteLine($"saved stretches: {stale} named by an end that is gone or elsewhere, {moved} with a stale saved place only, {empty} holding nothing; {gone} saved trails would go");

            var shortRuns = doc.Trails.Where(t => t.HasEnds && geo.CentrelineLengthMm(t) < 100 * 304.8).ToList();
            Console.WriteLine($"runs under 100 ft: {shortRuns.Count}");
            foreach (var t in shortRuns) Console.WriteLine($"  {t.Name}: {Ft(geo.CentrelineLengthMm(t))}");

            int stray = 0;
            foreach (var c in doc.Cuts)
            {
                var run = doc.FindTrail(c.Piece);
                if (run == null || !run.HasEnds) continue;
                var on = geo.PointAlong(run, geo.AlongOf(run, c.At));
                double off = Math.Sqrt(on.DistanceSquared(c.At));
                if (off < 50 * 304.8) continue;
                stray++;
                Console.WriteLine($"  cut on {run.Name} lies {Ft((int)off)} off the run");
            }
            Console.WriteLine($"cut points off their run (over 50 ft): {stray}");

            var twins = doc.Trails.GroupBy(t => t.Name).Where(g => g.Count() > 1).Select(g => $"{g.Key} x{g.Count()}")
                .Concat(doc.Lines.GroupBy(l => l.Name).Where(g => g.Count() > 1).Select(g => $"{g.Key} x{g.Count()} (saved trails)")).ToList();
            Console.WriteLine($"names used twice: {twins.Count}{(twins.Count > 0 ? ": " + string.Join(", ", twins) : "")}");

            var after = TrailLines.Relink(doc, ts);
            var ts2 = TrailSections.Build(after, geo);
            bool same = Seen(ts) == Seen(ts2);
            bool settled = ReferenceEquals(TrailLines.Relink(after, ts2), after);
            Console.WriteLine($"read again: every trail holds the same stretches: {same}; a second reading changes nothing: {settled}");

            // Saved and opened again (in memory; nothing is written to disk): the design reads back as it was read.
            file.Design = after;
            var back = SaveJson.Read(SaveJson.Write(file, edits, settledTiles), out _).Design;
            var ts3 = TrailSections.Build(back, geo);
            bool roundTrip = Seen(ts3) == Seen(ts2) && back.Lines.Count == after.Lines.Count
                             && back.Lines.All(l => l.Spans.SequenceEqual(after.FindLine(l.Id).Spans));
            bool clean = ReferenceEquals(TrailLines.Relink(back, ts3), back);
            Console.WriteLine($"saved and opened again: the same trails and links: {roundTrip}; opening it again changes nothing: {clean}");
            same &= roundTrip && clean;
            if (!same) Console.WriteLine("--- before\n" + Seen(ts) + "\n--- after\n" + Seen(ts2));
            int svg = Array.IndexOf(a, "--svg");
            if (svg >= 0 && svg + 1 < a.Length) File.WriteAllText(a[svg + 1], Picture(doc, geo, ts, drawn));
            return same && settled ? 0 : 1;
        }

        // One panel per saved trail whose ends were renamed: every run nearby in grey, the trail's stretches in its colour,
        // a filled dot where each renamed end is now and a ring where the thing its old name pointed at is now.
        static string Picture(DesignDocument doc, TrailNetworkGeometry geo, TrailSections ts, List<(TrailLine Line, Span Was, Span Now)> drawn)
        {
            string[] ink = { "#2a6fdb", "#d4621f" };
            var lines = drawn.Select(d => d.Line).Distinct().ToList();
            const int W = 520, H = 520, Pad = 34;
            var sb = new System.Text.StringBuilder();
            int most = lines.Max(l => drawn.Count(x => x.Line == l)) * 2;
            sb.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{W * lines.Count + 20 * (lines.Count - 1)}' height='{H + 56 + 18 * most}' font-family='Segoe UI, sans-serif' font-size='13'>");
            sb.Append($"<rect width='100%' height='100%' fill='#fbfaf7'/>");
            for (int li = 0; li < lines.Count; li++)
            {
                var line = lines[li];
                var held = ts.Find(line.Id);
                var pts = held.Segments.SelectMany(g => Along(doc.FindTrail(g.Piece), geo, g.StartMm, g.EndMm)).ToList();
                var marks = new List<(PointMm At, bool Now, string Label)>();
                foreach (var d in drawn.Where(x => x.Line == line))
                {
                    var run = doc.FindTrail(d.Was.Piece);
                    if (!d.Now.To.Equals(d.Was.To))
                    {
                        marks.Add((geo.PointAlong(run, d.Now.ToMm), true, "ends now: " + Say(doc, d.Now.To)));
                        if (Where(doc, d.Was.To) is PointMm o) marks.Add((o, false, "old name: " + Say(doc, d.Was.To)));
                    }
                    if (!d.Now.From.Equals(d.Was.From))
                    {
                        marks.Add((geo.PointAlong(run, d.Now.FromMm), true, "starts now: " + Say(doc, d.Now.From)));
                        if (Where(doc, d.Was.From) is PointMm o) marks.Add((o, false, "old name: " + Say(doc, d.Was.From)));
                    }
                }
                var all = pts.Concat(marks.Select(m => m.At)).ToList();
                double x0 = all.Min(p => p.X), x1 = all.Max(p => p.X), y0 = all.Min(p => p.Y), y1 = all.Max(p => p.Y);
                double span = Math.Max(Math.Max(x1 - x0, y1 - y0), 200_000) * 1.15, cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
                double ox = li * (W + 20);
                string X(PointMm p) => (ox + Pad + (p.X - cx + span / 2) / span * (W - 2 * Pad)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                string Y(PointMm p) => (40 + Pad + (cy - p.Y + span / 2) / span * (H - 2 * Pad)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                bool Inside(PointMm p) => Math.Abs(p.X - cx) < span * 0.6 && Math.Abs(p.Y - cy) < span * 0.6;
                sb.Append($"<text x='{ox + 8}' y='26' font-size='15' font-weight='600' fill='#222'>{Esc(line.Name)}</text>");
                sb.Append($"<clipPath id='p{li}'><rect x='{ox}' y='40' width='{W}' height='{H}'/></clipPath>");
                sb.Append($"<rect x='{ox}' y='40' width='{W}' height='{H}' fill='#ffffff' stroke='#e2e0da'/><g clip-path='url(#p{li})'>");
                foreach (var t in doc.Trails.Where(t => t.HasEnds))
                {
                    var p = Along(t, geo, 0, geo.CentrelineLengthMm(t)).ToList();
                    if (!p.Any(Inside)) continue;
                    sb.Append($"<polyline fill='none' stroke='#c4c7cc' stroke-width='2' stroke-linecap='round' points='{string.Join(" ", p.Select(q => X(q) + "," + Y(q)))}'/>");
                    var mid = p[p.Count / 2];
                    if (Inside(mid)) sb.Append($"<text x='{X(mid)}' y='{Y(mid)}' dx='6' fill='#8a8f96' font-size='11'>{Esc(t.Name)}</text>");
                }
                foreach (var g in held.Segments)
                {
                    var p = Along(doc.FindTrail(g.Piece), geo, g.StartMm, g.EndMm).ToList();
                    sb.Append($"<polyline fill='none' stroke='{ink[li % ink.Length]}' stroke-width='5' stroke-linecap='round' stroke-linejoin='round' points='{string.Join(" ", p.Select(q => X(q) + "," + Y(q)))}'/>");
                }
                foreach (var m in marks)
                    sb.Append(m.Now
                        ? $"<circle cx='{X(m.At)}' cy='{Y(m.At)}' r='6' fill='#222' stroke='#fff' stroke-width='2'/>"
                        : $"<circle cx='{X(m.At)}' cy='{Y(m.At)}' r='9' fill='none' stroke='#222' stroke-width='2' stroke-dasharray='3 2'/>");
                sb.Append("</g>");
                int row = 0;
                foreach (var m in marks)
                    sb.Append($"<text x='{ox + 10}' y='{H + 64 + 18 * row++}' fill='#333'>{(m.Now ? "●" : "◌")} {Esc(m.Label)}</text>");
            }
            sb.Append("</svg>");
            return sb.ToString();
        }

        static IEnumerable<PointMm> Along(Trail t, TrailNetworkGeometry geo, int a, int b)
        {
            for (int m = a; m < b; m += 10_000) yield return geo.PointAlong(t, m);
            yield return geo.PointAlong(t, b);
        }

        // Where the thing an anchor names is now: the other run's end for a landing; nothing else is drawn.
        static PointMm? Where(DesignDocument doc, Anchor x)
        {
            if (x.Kind != AnchorKind.Lands) return null;
            var o = doc.FindTrail(new TrailId(x.Other));
            if (o == null || !o.HasEnds) return null;
            return x.End ? o.Head.Value : o.Tail.Value;
        }

        static string Esc(string s) => System.Security.SecurityElement.Escape(s);

        static string Ft(int mm) => $"{mm * FtPerMm:#,0} ft";

        static string Say(DesignDocument doc, Anchor x)
        {
            string Other() => x.Kind == AnchorKind.Station ? "a lift" : doc.FindTrail(new TrailId(x.Other))?.Name ?? "a run that is gone";
            switch (x.Kind)
            {
                case AnchorKind.Head: return "head";
                case AnchorKind.Tail: return "tail";
                case AnchorKind.Lands: return $"where {Other()}'s {(x.End ? "head" : "tail")} lands";
                case AnchorKind.Crosses: return $"crossing {x.K + 1} with {Other()}";
                case AnchorKind.Station: return $"{Other()}'s {(x.End ? "bottom" : "top")} station";
                case AnchorKind.Cut: return "a cut point";
                default: return x.ToString();
            }
        }

        static string Seen(TrailSections ts) =>
            string.Join("\n", ts.Trails.Select(t => t.Name + ": " + string.Join(" ", t.Segments.Select(s => s.ToString()))).OrderBy(x => x, StringComparer.Ordinal));
    }
}
