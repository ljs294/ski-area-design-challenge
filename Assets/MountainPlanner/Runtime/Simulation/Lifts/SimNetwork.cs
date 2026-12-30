using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Simulation
{
    /// <summary>What an edge of the network is (saved in the sidecar's keys; never renumbered).</summary>
    public enum SimEdgeKind : byte { None = 0, TrailSegment = 1, Path = 2 }

    /// <summary>
    /// SI-21: what the submitter works out about one trail-segment edge, off the worker, from the design it belongs to.
    /// The worker reads these and never computes geometry. Bands are 0 green to 3 double black;
    /// <see cref="NoPosting"/> means the player hasn't put a sign on the trail (only possible in a save made before
    /// posting was required, R1).
    /// </summary>
    public readonly struct TrailEdgeFacts
    {
        /// <summary>A posted band of this value means "no sign": guests then read the true rating (GU-17, 4.21's R1).</summary>
        public const byte NoPosting = 255;

        /// <summary>GU-17, TD-02 v2: the trail's own rating, the band of its steepest sustained pitch.</summary>
        public readonly byte TrueBand;
        /// <summary>GU-17: the sign the player posted, or <see cref="NoPosting"/>.</summary>
        public readonly byte PostedBand;
        /// <summary>GU-07: the trail's mean width, centimetres.</summary>
        public readonly int WidthCm;
        /// <summary>GU-07: this segment's area, square metres (its crowd capacity comes from this).</summary>
        public readonly int AreaM2;
        /// <summary>GU-10: how long a reference skier of the trail's band takes over this segment, real ms at 1×.</summary>
        public readonly int BaseMs;
        /// <summary>
        /// GU-10 v3 (Guests Engine v0.1): the same piece for a beginner, an intermediate and an advanced skier, who hold
        /// back where it is steeper than they like (an expert takes <see cref="BaseMs"/>). 0: the same as BaseMs.
        /// </summary>
        public readonly int BeginnerMs, IntermediateMs, AdvancedMs;
        /// <summary>
        /// SN-20 v4 (task 4.07 B1 part 2c): the player's switch on the trail this piece belongs to, a
        /// <see cref="Domain.Design.TrailSwitch"/> (0 Auto, 1 Open, 2 Closed); a shaped trail's wins over its runs'.
        /// </summary>
        public readonly byte Switch;
        /// <summary>
        /// GU-07 v3 (Pacing v24): vertical drop of this trail segment, centimetres (0 = derive fallback from length &amp; grade).
        /// </summary>
        public readonly int DropCm;

        public TrailEdgeFacts(byte trueBand, byte postedBand, int widthCm, int areaM2, int baseMs)
            : this(trueBand, postedBand, widthCm, areaM2, baseMs, 0, 0, 0) { }

        public TrailEdgeFacts(byte trueBand, byte postedBand, int widthCm, int areaM2, int baseMs, int beginnerMs, int intermediateMs, int advancedMs,
                              byte @switch = 0, int dropCm = 0)
        {
            TrueBand = trueBand; PostedBand = postedBand; WidthCm = widthCm; AreaM2 = areaM2; BaseMs = baseMs;
            BeginnerMs = beginnerMs; IntermediateMs = intermediateMs; AdvancedMs = advancedMs;
            Switch = @switch;
            DropCm = dropCm;
        }

        /// <summary>The same facts with another switch (SN-20 v4).</summary>
        public TrailEdgeFacts WithSwitch(byte sw) =>
            new TrailEdgeFacts(TrueBand, PostedBand, WidthCm, AreaM2, BaseMs, BeginnerMs, IntermediateMs, AdvancedMs, sw, DropCm);

        /// <summary>
        /// GU-10 v3, for scripted designs with no ground (the golden script, the tests): a trail of one steady pitch,
        /// <see cref="SteadyPitchShare"/> of its band's design grade, where <paramref name="baseMs"/> is the expert's
        /// time; the others' times follow from <see cref="SkiTimeTable.StationFactor"/> on that pitch.
        /// </summary>
        public static TrailEdgeFacts SteadyPitch(byte trueBand, byte postedBand, int widthCm, int areaM2, int baseMs)
        {
            double grade = SkiTimeTable.BandDesignGrade(trueBand) * SteadyPitchShare;
            double expert = SkiTimeTable.StationFactor(trueBand, SkiTimeTable.Reference, grade);
            int Ms(byte skier) => (int)Math.Max(1, Math.Round(baseMs * expert / SkiTimeTable.StationFactor(trueBand, skier, grade)));
            return new TrailEdgeFacts(trueBand, postedBand, widthCm, areaM2, baseMs, Ms(0), Ms(1), Ms(2));
        }

        /// <summary>A steady pitch's grade against its band's design grade (a touch steeper than the band assumes).</summary>
        public const double SteadyPitchShare = 1.2;

        /// <summary>GU-10 v3: the time for a skier of this band (0 beginner to 3 expert).</summary>
        public int MsFor(int skierBand)
        {
            int ms = skierBand == 0 ? BeginnerMs : skierBand == 1 ? IntermediateMs : skierBand == 2 ? AdvancedMs : BaseMs;
            return ms > 0 ? ms : BaseMs;
        }
    }

    /// <summary>
    /// SI-21: the submitter's answers about the design's trails, asked once per edge while the network is built, on the
    /// background task that builds it. Implemented in the app over the Domain's ratings and footprints.
    /// </summary>
    public interface INetworkFacts
    {
        /// <summary>
        /// The facts for the piece of <paramref name="trailId"/> from <paramref name="startMm"/> to
        /// <paramref name="endMm"/> along its centreline, or false when the trail isn't rated yet (the edge then takes
        /// safe defaults and guests treat it as a blue of ordinary width).
        /// </summary>
        bool TrailSegment(ulong trailId, int startMm, int endMm, out TrailEdgeFacts facts);
    }

    /// <summary>
    /// BB126 (grooming per trail): which of the player's trails a piece of a painted run belongs to. The facts object
    /// may also answer this; without it every run is its own trail, exactly as before.
    /// </summary>
    public interface ITrailUnits
    {
        /// <summary>
        /// The trail (<see cref="Domain.Design.ResolvedTrail.UnitId"/>) holding the piece of <paramref name="runId"/> from
        /// <paramref name="startMm"/> to <paramref name="endMm"/>, and where that piece starts along the trail from the
        /// trail's head, mm. False: the run is its own trail there.
        /// </summary>
        bool UnitOf(ulong runId, int startMm, int endMm, out ulong unitId, out int unitStartMm);
    }

    /// <summary>
    /// LO-10 and GU-07's input (SI-21): the built network as plain arrays, made by the submitter off the worker from the
    /// app's <see cref="NetworkGraph"/>. Ski edges only (trail segments and paths, never a lift), in the graph's order;
    /// each lift's top and bottom as node indices (−1 for a plan). Immutable. The worker searches it with the trails'
    /// readiness bits (4.07 writes them; every built trail is ready until then), so it never builds geometry.
    ///
    /// Beside the graph it carries, per edge, what guests need to choose (GU-07, GU-10): the kind, the trail's true and
    /// posted bands, the length, the mean width, the area and a reference ski time; and per node and per edge a stable
    /// **key**, so skiers can be put back on the right edge when a design change renumbers everything (SI-13).
    /// </summary>
    public sealed class SimNetwork
    {
        public readonly int NodeCount;
        /// <summary>Per ski edge: from and to node, and the trail it runs along as an index into <see cref="TrailIds"/>
        /// (−1 for a path, which is always open).</summary>
        public readonly int[] EdgeFrom, EdgeTo, EdgeTrail;
        /// <summary>Each node's first outgoing edge and how many (edges are grouped by their from node).</summary>
        public readonly int[] FirstEdge, EdgeCount;
        /// <summary>The built trails, in ID order. BB126: the player's trails (a whole painted run keeps the run's id; a
        /// shaped or split trail has its own, <see cref="Domain.Design.ResolvedTrail.UnitId"/>).</summary>
        public readonly ulong[] TrailIds;
        /// <summary>BB126: the painted runs under the trails, in ID order, and each edge's run as an index into them (−1 for
        /// a path). <see cref="EdgeStartMm"/> and <see cref="EdgeKeys"/> are the run's; the screen draws by these.</summary>
        public ulong[] RunIds { get; private set; }
        public int[] EdgeRun { get; private set; }
        /// <summary>BB126: where the edge lies along its trail (<see cref="EdgeTrail"/>), mm from the trail's head; the same
        /// as <see cref="EdgeStartMm"/> where the run is its own trail.</summary>
        public int[] EdgeTrailStartMm { get; private set; } = Array.Empty<int>();
        /// <summary>BB126: per trail, the run that makes up most of it (the trail's own id for a whole run): what an older
        /// saved night knew the trail by, and whose kind and grading the trail takes.</summary>
        public ulong[] TrailMainRun { get; private set; }
        /// <summary>BB126: per trail, the run it starts on (its own id for a whole run): a trail that keeps its head through
        /// an edit keeps its state, whatever the edit did to its id.</summary>
        public ulong[] TrailHeadRun { get; private set; }
        /// <summary>BB126: <see cref="ShapeHash"/> and how the edges are shared among the trails. The same as ShapeHash
        /// where every run is its own trail. The snow layout is made for this.</summary>
        public ulong TrailHash { get; private set; }

        /// <summary>SI-13: each node's stable id, so a skier is put back where it was after a design change.</summary>
        public readonly ulong[] NodeIds;
        /// <summary>SI-13: each edge's stable key, from its trail and the piece of it the edge covers.</summary>
        public readonly ulong[] EdgeKeys;
        /// <summary>A hash over <see cref="NodeIds"/> and <see cref="EdgeKeys"/>: equal means no remap is needed (SI-13).</summary>
        public readonly ulong ShapeHash;

        /// <summary>GU-07: what each edge is.</summary>
        public readonly byte[] EdgeKindOf;
        /// <summary>GU-17: each edge's trail's true and posted band (<see cref="TrailEdgeFacts.NoPosting"/> for no sign).</summary>
        public readonly byte[] EdgeTrueBand, EdgePostedBand;
        /// <summary>The edge's length along the ground, millimetres.</summary>
        public readonly int[] EdgeLengthMm;
        /// <summary>GU-07: the trail's mean width in centimetres, and this edge's area in square metres (0 for a path).</summary>
        public readonly int[] EdgeWidthCm, EdgeAreaM2;
        /// <summary>GU-07 v3: this edge's vertical drop in centimetres (0 for a path; deterministic fallback if facts omit it).</summary>
        public int[] EdgeDropCm { get; private set; } = Array.Empty<int>();
        /// <summary>GU-10: a reference skier's time over the edge, real ms at 1× (a walker's, for a path).</summary>
        public readonly int[] EdgeBaseMs;
        /// <summary>
        /// GU-10 v3 (Guests Engine v0.1): per edge and skier band (index edge × <see cref="Pacing.Bands"/> + band), that
        /// skier's time over the edge, real ms at 1×. The expert's is <see cref="EdgeBaseMs"/>; a path is the same for all.
        /// </summary>
        public int[] EdgeBandMs { get; private set; }
        /// <summary>
        /// GU-16 (4.13): where a trail segment lies along its trail, millimetres from the trail's head (0 and the length for
        /// a path), so the screen maps an edge to its piece of centreline without re-deriving this list's order.
        /// </summary>
        public int[] EdgeStartMm { get; private set; } = Array.Empty<int>();
        public int[] EdgeEndMm { get; private set; } = Array.Empty<int>();
        /// <summary>
        /// SN-20 v4 (task 4.07 B1 part 2c): each edge's switch, 0 Auto, 1 Open, 2 Closed (0 for a path, which is always
        /// open). Per edge, not per trail, because a shaped trail can take only part of a run.
        /// </summary>
        public byte[] EdgeSwitch { get; private set; } = Array.Empty<byte>();

        /// <summary>The reverse of the edge list, grouped by to-node: how the routing search runs backwards (GU-07).</summary>
        public readonly int[] IntoFirst, IntoCount, IntoEdge;

        SimNetwork(int nodes, int[] from, int[] to, int[] trail, ulong[] trails, ulong[] nodeIds,
                   ulong[] keys, byte[] kinds, byte[] trueBand, byte[] postedBand, int[] lengthMm, int[] widthCm, int[] areaM2, int[] baseMs)
        {
            NodeCount = nodes;
            EdgeFrom = from; EdgeTo = to; EdgeTrail = trail; TrailIds = trails;
            NodeIds = nodeIds;
            EdgeKeys = keys; EdgeKindOf = kinds; EdgeTrueBand = trueBand; EdgePostedBand = postedBand;
            EdgeLengthMm = lengthMm; EdgeWidthCm = widthCm; EdgeAreaM2 = areaM2; EdgeBaseMs = baseMs;
            EdgeBandMs = FillBands(new int[baseMs.Length * Pacing.Bands], baseMs);
            FirstEdge = new int[nodes];
            EdgeCount = new int[nodes];
            for (int n = 0; n < nodes; n++) FirstEdge[n] = -1;
            for (int e = 0; e < from.Length; e++)
            {
                if (e > 0 && from[e] < from[e - 1]) throw new ArgumentException("Edges must be grouped by their from node.");
                if (FirstEdge[from[e]] < 0) FirstEdge[from[e]] = e;
                EdgeCount[from[e]]++;
            }
            // The reverse index, by counting sort on the to node (GU-07's search runs from the bases backwards).
            IntoFirst = new int[nodes];
            IntoCount = new int[nodes];
            IntoEdge = new int[from.Length];
            for (int e = 0; e < to.Length; e++) IntoCount[to[e]]++;
            int at = 0;
            for (int n = 0; n < nodes; n++) { IntoFirst[n] = at; at += IntoCount[n]; }
            var fill = new int[nodes];
            for (int e = 0; e < to.Length; e++) IntoEdge[IntoFirst[to[e]] + fill[to[e]]++] = e;

            ulong h = 14695981039346656037UL;
            for (int n = 0; n < nodes; n++) h = Mix(h, nodeIds[n]);
            for (int e = 0; e < keys.Length; e++) { h = Mix(h, keys[e]); h = Mix(h, (ulong)(uint)to[e]); }
            ShapeHash = h;
            TrailHash = h;
            RunIds = trails; EdgeRun = trail; EdgeTrailStartMm = EdgeStartMm; TrailMainRun = trails; TrailHeadRun = trails;
        }

        /// <summary>
        /// The same network with other switches (SN-20 v4; tests): every other array is shared, and the shape hash is the
        /// same, so skiers stay where they are.
        /// </summary>
        internal SimNetwork WithEdgeSwitches(byte[] switches)
        {
            if (switches == null || switches.Length != EdgeFrom.Length) throw new ArgumentException("One switch per edge.", nameof(switches));
            var copy = (SimNetwork)MemberwiseClone();
            copy.EdgeSwitch = switches;
            return copy;
        }

        /// <summary>GU-10 v3: an edge with no per-band time (a path, or no facts) takes its one time for every band.</summary>
        static int[] FillBands(int[] bandMs, int[] baseMs)
        {
            for (int e = 0; e < baseMs.Length; e++)
                for (int b = 0; b < Pacing.Bands; b++)
                    if (bandMs[e * Pacing.Bands + b] < 1) bandMs[e * Pacing.Bands + b] = baseMs[e];
            return bandMs;
        }

        static ulong Mix(ulong h, ulong v)
        {
            for (int i = 0; i < 8; i++) { h ^= (byte)(v >> (8 * i)); h *= 1099511628211UL; }
            return h;
        }

        /// <summary>GU-07: this edge's comfortable crowd, skiers (GU-03's density over its area); at least one.</summary>
        public int CapacityOf(int edge, int skiersPerAcre)
        {
            long acresTimes1000 = EdgeAreaM2[edge] * 1000L / 4047;
            int c = (int)(acresTimes1000 * skiersPerAcre / 1000);
            return c < 1 ? 1 : c;
        }

        /// <summary>
        /// A network from raw arrays (tests): edges in any order (sorted here by from node, stably), trails in ID order.
        /// Edges take default facts — a blue trail 100 ft wide, timed from its length — unless
        /// <paramref name="facts"/> gives them, one per edge in the order passed in.
        /// </summary>
        public static SimNetwork Of(int nodes, IReadOnlyList<(int from, int to, int trail)> edges, ulong[] trailIds,
                                    IReadOnlyList<TrailEdgeFacts> facts = null, IReadOnlyList<int> lengthsMm = null)
        {
            var list = new List<(int from, int to, int trail, int k)>(edges.Count);
            for (int i = 0; i < edges.Count; i++)
            {
                var e = edges[i];
                if (e.from < 0 || e.from >= nodes || e.to < 0 || e.to >= nodes) throw new ArgumentException("An edge's node is out of range.");
                if (e.trail < -1 || e.trail >= trailIds.Length) throw new ArgumentException("An edge's trail is out of range.");
                list.Add((e.from, e.to, e.trail, i));
            }
            list.Sort((a, b) => a.from != b.from ? a.from.CompareTo(b.from) : a.k.CompareTo(b.k));
            for (int i = 1; i < trailIds.Length; i++)
                if (trailIds[i - 1] >= trailIds[i]) throw new ArgumentException("Trails must be in ID order, each once.");
            int n = list.Count;
            var from = new int[n]; var to = new int[n]; var trail = new int[n];
            var keys = new ulong[n]; var kinds = new byte[n]; var trueBand = new byte[n]; var posted = new byte[n];
            var lengthMm = new int[n]; var widthCm = new int[n]; var areaM2 = new int[n]; var baseMs = new int[n];
            var dropCm = new int[n];
            var bandMs = new int[n * Pacing.Bands];
            var switches = new byte[n];
            for (int i = 0; i < n; i++)
            {
                var e = list[i];
                from[i] = e.from; to[i] = e.to; trail[i] = e.trail;
                keys[i] = Key(e.trail < 0 ? 0 : trailIds[e.trail], e.k, e.trail < 0 ? (uint)e.to : 0);
                bool path = e.trail < 0;
                kinds[i] = (byte)(path ? SimEdgeKind.Path : SimEdgeKind.TrailSegment);
                int len = lengthsMm != null && e.k < lengthsMm.Count ? lengthsMm[e.k] : 500_000;   // 500 m
                lengthMm[i] = len;
                if (!path && facts != null && e.k < facts.Count)
                {
                    var f = facts[e.k];
                    trueBand[i] = f.TrueBand; posted[i] = f.PostedBand; switches[i] = f.Switch;
                    widthCm[i] = f.WidthCm; areaM2[i] = f.AreaM2; baseMs[i] = f.BaseMs;
                    dropCm[i] = f.DropCm > 0 ? f.DropCm : FallbackDropCm(len, f.TrueBand);
                    for (int b = 0; b < Pacing.Bands; b++) bandMs[i * Pacing.Bands + b] = f.MsFor(b);
                }
                else
                {
                    trueBand[i] = path ? (byte)0 : (byte)1;
                    posted[i] = trueBand[i];
                    widthCm[i] = path ? 0 : 3048;                        // 100 ft
                    areaM2[i] = path ? 0 : (int)(len / 1000L * 30);
                    baseMs[i] = DefaultMs(len, path);
                    dropCm[i] = path ? 0 : FallbackDropCm(len, trueBand[i]);
                }
                if (baseMs[i] < 1) baseMs[i] = 1;
                if (!path && areaM2[i] < 1) areaM2[i] = 1;
            }
            var nodeIds = new ulong[nodes];
            for (int k = 0; k < nodes; k++) nodeIds[k] = (ulong)(k + 1);
            return new SimNetwork(nodes, from, to, trail, trailIds, nodeIds, keys, kinds, trueBand, posted, lengthMm, widthCm, areaM2, baseMs)
                { EdgeBandMs = FillBands(bandMs, baseMs), EdgeSwitch = switches, EdgeDropCm = dropCm };
        }

        /// <summary>GU-07 v3: deterministic integer vertical drop fallback (cm) from length and typical band grade.</summary>
        static readonly int[] FallbackGradePercent = { 12, 22, 34, 48 };
        static int FallbackDropCm(int lengthMm, byte trueBand)
        {
            int b = trueBand < FallbackGradePercent.Length ? trueBand : 1;
            return (int)Math.Max(100L, Math.Min(int.MaxValue, (long)lengthMm * FallbackGradePercent[b] / 1000L));
        }

        /// <summary>A blue skier at 20 mph, or a walker at 3 mph, over <paramref name="lengthMm"/>: real ms at 1×.</summary>
        static int DefaultMs(int lengthMm, bool path)
        {
            long tenthsMph = path ? 30 : 200;
            // mm ÷ (tenths of a mph × 0.44704 m/s ÷ 10) → ms: mm × 10 000 ÷ (tenths × 4 470).
            long ms = lengthMm * 10_000L / (tenthsMph * 4_470);
            return (int)Math.Max(1, Math.Min(int.MaxValue, ms));
        }

        /// <summary>SI-13: an edge's stable key, from its trail and the piece of the trail it covers.</summary>
        internal static ulong Key(ulong trailId, long startMm, uint extra) =>
            DesignKey.Hash(trailId == 0 ? 0x9E3779B97F4A7C15UL : trailId, 0x45444745UL /* "EDGE" */, unchecked((ulong)startMm), extra);

        /// <summary>
        /// From the app's built graph: the ski edges, their facts from <paramref name="facts"/> (SI-21), and through
        /// <paramref name="liftTop"/>/<paramref name="liftBottom"/> each lift's station nodes (−1 where the lift isn't in
        /// the graph), for the lifts in <paramref name="liftIds"/>' order.
        /// </summary>
        public static SimNetwork From(NetworkGraph graph, IReadOnlyList<ulong> liftIds, out int[] liftTop, out int[] liftBottom,
                                      INetworkFacts facts = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            var index = new Dictionary<ulong, int>(graph.Nodes.Count);
            for (int i = 0; i < graph.Nodes.Count; i++) index[graph.Nodes[i].Id] = i;
            var runs = new SortedSet<ulong>();
            foreach (var e in graph.Edges) if (e.Kind == EdgeKind.TrailSegment) runs.Add(e.Owner);
            var runIds = new ulong[runs.Count];
            runs.CopyTo(runIds);
            // BB126: the player's trail on each edge. Without units every run is its own trail.
            var units = facts as ITrailUnits;
            var unitOf = new Dictionary<NetworkEdge, (ulong id, int startMm)>();
            var trails = new SortedSet<ulong>();
            bool shaped = false;
            foreach (var e in graph.Edges)
            {
                if (e.Kind != EdgeKind.TrailSegment) continue;
                ulong id = e.Owner; int at = e.StartMm;
                if (units != null && units.UnitOf(e.Owner, e.StartMm, e.EndMm, out ulong u, out int uStart) && u != 0) { id = u; at = uStart; }
                if (id != e.Owner || at != e.StartMm) shaped = true;
                unitOf[e] = (id, at);
                trails.Add(id);
            }
            var trailIds = new ulong[trails.Count];
            trails.CopyTo(trailIds);
            // Keep each kept edge's source edge beside it, so its facts and key can never drift out of order.
            var kept = new List<(int from, int to, int trail, NetworkEdge e, int k)>();
            int ordinal = 0;
            foreach (var e in graph.Edges)
            {
                ordinal++;
                if (e.Kind == EdgeKind.Lift) continue;
                if (!index.TryGetValue(e.From, out int a) || !index.TryGetValue(e.To, out int b)) continue;
                int t = e.Kind == EdgeKind.TrailSegment ? Array.BinarySearch(trailIds, unitOf[e].id) : -1;
                kept.Add((a, b, t, e, ordinal));
            }
            kept.Sort((x, y) => x.from != y.from ? x.from.CompareTo(y.from) : x.k.CompareTo(y.k));
            int n = kept.Count;
            var from = new int[n]; var to = new int[n]; var trail = new int[n];
            var keys = new ulong[n]; var kinds = new byte[n]; var trueBand = new byte[n]; var posted = new byte[n];
            var lengthMm = new int[n]; var widthCm = new int[n]; var areaM2 = new int[n]; var baseMs = new int[n];
            var dropCm = new int[n];
            var bandMs = new int[n * Pacing.Bands];
            var startMm = new int[n]; var endMm = new int[n];
            var switches = new byte[n];
            var edgeRun = new int[n]; var trailStart = new int[n];
            for (int i = 0; i < n; i++)
            {
                var k = kept[i];
                edgeRun[i] = k.trail < 0 ? -1 : Array.BinarySearch(runIds, k.e.Owner);
                trailStart[i] = k.trail < 0 ? 0 : unitOf[k.e].startMm;
                from[i] = k.from; to[i] = k.to; trail[i] = k.trail;
                bool path = k.trail < 0;
                kinds[i] = (byte)(path ? SimEdgeKind.Path : SimEdgeKind.TrailSegment);
                if (path)
                {
                    keys[i] = Key(0, (long)graph.Nodes[k.from].Id, (uint)graph.Nodes[k.to].Id);
                    lengthMm[i] = Distance(graph.Nodes[k.from].At, graph.Nodes[k.to].At);
                    widthCm[i] = 0; areaM2[i] = 0;
                    baseMs[i] = DefaultMs(lengthMm[i], true);
                    startMm[i] = 0; endMm[i] = lengthMm[i];
                }
                else
                {
                    keys[i] = Key(k.e.Owner, k.e.StartMm, (uint)(k.e.EndMm - k.e.StartMm));
                    lengthMm[i] = Math.Max(1, k.e.EndMm - k.e.StartMm);
                    startMm[i] = k.e.StartMm; endMm[i] = k.e.EndMm;
                    if (facts != null && facts.TrailSegment(k.e.Owner, k.e.StartMm, k.e.EndMm, out var f))
                    {
                        trueBand[i] = f.TrueBand; posted[i] = f.PostedBand; switches[i] = f.Switch;
                        widthCm[i] = f.WidthCm; areaM2[i] = f.AreaM2; baseMs[i] = f.BaseMs;
                        dropCm[i] = f.DropCm > 0 ? f.DropCm : FallbackDropCm(lengthMm[i], f.TrueBand);
                        for (int b = 0; b < Pacing.Bands; b++) bandMs[i * Pacing.Bands + b] = f.MsFor(b);
                    }
                    else
                    {
                        trueBand[i] = 1; posted[i] = 1;
                        widthCm[i] = 3048;
                        areaM2[i] = (int)(lengthMm[i] / 1000L * 30);
                        baseMs[i] = DefaultMs(lengthMm[i], false);
                        dropCm[i] = FallbackDropCm(lengthMm[i], 1);
                    }
                    if (areaM2[i] < 1) areaM2[i] = 1;
                }
                if (baseMs[i] < 1) baseMs[i] = 1;
            }
            var nodeIds = new ulong[graph.Nodes.Count];
            for (int i = 0; i < nodeIds.Length; i++) nodeIds[i] = graph.Nodes[i].Id;
            liftTop = new int[liftIds.Count];
            liftBottom = new int[liftIds.Count];
            for (int i = 0; i < liftIds.Count; i++)
            {
                var id = new LiftId(liftIds[i]);
                liftTop[i] = index.TryGetValue(graph.StationOf(id, top: true), out int t) ? t : -1;
                liftBottom[i] = index.TryGetValue(graph.StationOf(id, top: false), out int b) ? b : -1;
            }
            var net = new SimNetwork(graph.Nodes.Count, from, to, trail, trailIds, nodeIds, keys, kinds, trueBand, posted,
                                  lengthMm, widthCm, areaM2, baseMs) { EdgeStartMm = startMm, EdgeEndMm = endMm, EdgeBandMs = FillBands(bandMs, baseMs), EdgeSwitch = switches, EdgeDropCm = dropCm };
            net.RunIds = runIds; net.EdgeRun = edgeRun;
            net.EdgeTrailStartMm = shaped ? trailStart : startMm;
            net.TrailMainRun = trailIds; net.TrailHeadRun = trailIds;
            if (shaped)
            {
                var head = new ulong[trailIds.Length];
                var headAt = new int[trailIds.Length];
                for (int t = 0; t < head.Length; t++) headAt[t] = int.MaxValue;
                for (int i = 0; i < n; i++)
                    if (trail[i] >= 0 && trailStart[i] < headAt[trail[i]]) { headAt[trail[i]] = trailStart[i]; head[trail[i]] = runIds[edgeRun[i]]; }
                net.TrailHeadRun = head;
                // The run with the most length on each trail (ties: the lower id, so it never depends on order).
                var main = new ulong[trailIds.Length];
                var best = new long[trailIds.Length];
                var sum = new Dictionary<(int t, int r), long>();
                for (int i = 0; i < n; i++)
                {
                    if (trail[i] < 0) continue;
                    sum.TryGetValue((trail[i], edgeRun[i]), out long l);
                    sum[(trail[i], edgeRun[i])] = l + lengthMm[i];
                }
                for (int t = 0; t < main.Length; t++) best[t] = -1;
                for (int r = 0; r < runIds.Length; r++)
                    for (int t = 0; t < main.Length; t++)
                        if (sum.TryGetValue((t, r), out long l) && l > best[t]) { best[t] = l; main[t] = runIds[r]; }
                net.TrailMainRun = main;
                ulong h = net.ShapeHash;
                for (int i = 0; i < n; i++)
                {
                    h = Mix(h, trail[i] < 0 ? 0UL : trailIds[trail[i]]);
                    h = Mix(h, (ulong)(uint)trailStart[i]);
                }
                net.TrailHash = h == 0 ? 1 : h;
            }
            return net;
        }

        static int Distance(PointMm a, PointMm b)
        {
            double d = Math.Sqrt(a.DistanceSquared(b));
            return (int)Math.Max(1, Math.Min(int.MaxValue, Math.Round(d)));
        }
    }
}
