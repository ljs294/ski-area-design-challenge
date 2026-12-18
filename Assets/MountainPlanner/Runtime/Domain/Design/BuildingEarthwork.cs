using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Edits;

namespace MountainPlanner.Domain.Design
{
    /// <summary>One building's pad on the ground (task 4.32, BP-05): what it stands on and what grading it took.</summary>
    public sealed class BuildingPad
    {
        public BuildingKind Kind { get; internal set; }
        public PointMm Centre { get; internal set; }
        public int BearingCentideg { get; internal set; }
        /// <summary>The pad's level, metres: the mean ground over the pad (BP-05), so cut and fill balance, plus the player's
        /// Page Up / Page Down offset (BF2).</summary>
        public double LevelMetres { get; internal set; }
        /// <summary>Where the model's origin stands, metres: the pad's level plus the kind's <see cref="BuildingSpec.FloorOverPadMm"/>
        /// (BF6: the patrol hut's floor is 2 ft over its pad).</summary>
        public double ModelMetres { get; internal set; }
        /// <summary>The grade itself (<see cref="TerminalPad"/>'s level pad, 5 ft margin, 1:1 faces within 50 ft).</summary>
        public TerminalPad.Result Grade { get; internal set; }
        public double CutCubicMetres => Grade?.CutCubicMetres ?? 0;
        public double FillCubicMetres => Grade?.FillCubicMetres ?? 0;
        /// <summary>The largest step left where a face reached 50 ft without meeting the ground: too steep a site (BP-06).</summary>
        public double ClippedStepMetres => Grade?.ClippedStepMetres ?? 0;
    }

    /// <summary>
    /// Task 4.32's building pads in the earthwork fold (BP-05; fixes must be general): every placed building, every pump
    /// house on a flattened pad and every booster stands on <see cref="TerminalPad"/>'s level pad, the whole model's plan
    /// (<see cref="BuildingSpec"/>'s pad: aprons, yards and decks too, BF1) plus 5 ft flattened to the mean ground under it
    /// and the player's offset (BF2), with 1:1 faces out to the ground. Pads are laid last (phase 4), after every trail,
    /// lift, stroke, pond and dam, in creation order, so a building owns its footprint.
    /// </summary>
    public sealed class BuildingEarthwork : IEarthworkContributor
    {
        /// <summary>After water (<see cref="PondEarthwork.WaterPhase"/>).</summary>
        public const int BuildingPhase = 4;

        public void Collect(DesignDocument doc, EarthworkSite site, List<IEarthworkItem> into)
        {
            if (doc.Buildings.Count > 0)
            {
                var order = EarthworkGeometry.OrdinalsOf("building", doc, (seed, o) => BuildingId.Make(seed, o).Value);
                foreach (var b in doc.Buildings)
                    into.Add(new Item(b.Id.Value, b.Kind, b.Centre, b.BearingCentideg, b.LevelOffsetMm, order.TryGetValue(b.Id.Value, out long o) ? o : long.MaxValue, site));
            }
            // Snow pieces sort after placed buildings, by ID (their ordinals come from several tags).
            foreach (var p in SnowPads(doc))
                into.Add(new Item(p.Key, p.Kind, p.Centre, p.Bearing, p.Offset, long.MaxValue - 1, site));
        }

        /// <summary>One pad's place, as the fold lays it.</summary>
        public readonly struct PadPlace : IEquatable<PadPlace>
        {
            public readonly ulong Key;
            public readonly BuildingKind Kind;
            public readonly PointMm Centre;
            public readonly int Bearing, Offset;
            public PadPlace(ulong key, BuildingKind kind, PointMm centre, int bearing, int offset)
            {
                Key = key; Kind = kind; Centre = centre; Bearing = bearing; Offset = offset;
            }
            public bool Equals(PadPlace o) => o.Key == Key && o.Kind == Kind && o.Centre.Equals(Centre) && o.Bearing == Bearing && o.Offset == Offset;
            public override bool Equals(object obj) => obj is PadPlace o && Equals(o);
            public override int GetHashCode() => Key.GetHashCode();
        }

        /// <summary>The snowmaking pieces that stand on pads: pump houses on Flatten, then boosters, in network order.</summary>
        static IEnumerable<PadPlace> SnowPads(DesignDocument doc)
        {
            var snow = doc.Snow;
            foreach (var h in snow.Houses)
                if (h.Foundation == HouseFoundation.Flatten)
                    yield return new PadPlace(h.Id.Value, BuildingKind.PumpHouse, h.Centre, h.BearingCentideg, h.LevelOffsetMm);
            foreach (var n in snow.Nodes)
                if (n.Kind == SnowNodeKind.Pump)
                    yield return new PadPlace(n.Id.Value, BuildingKind.Booster, n.At, BoosterBearing(snow, n), 0);
        }

        /// <summary>Every pad <paramref name="doc"/> lays, placed buildings first.</summary>
        public static List<PadPlace> Pads(DesignDocument doc)
        {
            var list = new List<PadPlace>();
            if (doc == null) return list;
            foreach (var b in doc.Buildings) list.Add(new PadPlace(b.Id.Value, b.Kind, b.Centre, b.BearingCentideg, b.LevelOffsetMm));
            list.AddRange(SnowPads(doc));
            return list;
        }

        /// <summary>
        /// Task 4.32 BF7 (fixes must be general): whether two designs lay different pads, so a command that brings no ground
        /// of its own (a pump house, an inline pump, a pipe edit that turns a booster, a removal) still gets its pads graded
        /// in the same undo step. Cheap: places only, no grading.
        /// </summary>
        public static bool PadsDiffer(DesignDocument a, DesignDocument b)
        {
            if (ReferenceEquals(a, b)) return false;
            // BB104: the pads come from the buildings, the pump houses and the pumps on their pipes; with those lists the
            // very same (a gun or a hydrant's gun changed), so are the pads.
            if (ReferenceEquals(a.Buildings, b.Buildings) && ReferenceEquals(a.Snow.Houses, b.Snow.Houses)
                && ReferenceEquals(a.Snow.Nodes, b.Snow.Nodes) && ReferenceEquals(a.Snow.Pipes, b.Snow.Pipes)) return false;
            var x = Pads(a);
            var y = Pads(b);
            if (x.Count != y.Count) return true;
            for (int i = 0; i < x.Count; i++) if (!x[i].Equals(y[i])) return true;
            return false;
        }

        /// <summary>
        /// A booster's long axis (BP-04): along the pipe it stands on, the way its pump pushes, so the main enters the inlet
        /// gable and leaves the discharge one. A pump between two pipe ends takes the first pipe that ends at it.
        /// </summary>
        public static int BoosterBearing(SnowNetwork snow, SnowNode node)
        {
            var pipe = node.Host.IsNone ? null : snow.FindPipe(node.Host);
            if (pipe == null)
                foreach (var p in snow.Pipes)
                    if (p.From == node.Id || p.To == node.Id) { pipe = p; break; }
            if (pipe == null || pipe.Route.Count < 2) return 0;
            // The route's segment nearest the node.
            int best = 1;
            double bestD = double.MaxValue;
            for (int i = 1; i < pipe.Route.Count; i++)
            {
                double d = SegmentDistanceSquared(node.At, pipe.Route[i - 1], pipe.Route[i]);
                if (d < bestD) { bestD = d; best = i; }
            }
            var a = pipe.Route[best - 1];
            var b = pipe.Route[best];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            if (!node.Forward) { dx = -dx; dy = -dy; }
            if (dx == 0 && dy == 0) return 0;
            double deg = Math.Atan2(dx, dy) * 180 / Math.PI;   // clockwise from grid north
            return BuildingFootprint.Wrap((int)Math.Round(deg * 100));
        }

        static double SegmentDistanceSquared(PointMm p, PointMm a, PointMm b)
        {
            double vx = b.X - a.X, vy = b.Y - a.Y, wx = p.X - a.X, wy = p.Y - a.Y;
            double len = vx * vx + vy * vy;
            double t = len <= 0 ? 0 : Math.Max(0, Math.Min(1, (wx * vx + wy * vy) / len));
            double ex = wx - t * vx, ey = wy - t * vy;
            return ex * ex + ey * ey;
        }

        /// <summary>Every lattice point a pad may read or write: the footprint's circle grown by the margin and faces.</summary>
        public static PointRect ReadsOf(PointMm centre, int lengthMm, int widthMm, EarthworkSite site)
        {
            site.PointOf(centre, out double x, out double y);
            double reach = Reach(lengthMm, widthMm);
            var lat = site.Lattice;
            return new PointRect((int)Math.Floor(x - reach - lat.West), (int)Math.Floor(lat.North - y - reach),
                                 (int)Math.Ceiling(x + reach - lat.West), (int)Math.Ceiling(lat.North - y + reach));
        }

        static double Reach(int lengthMm, int widthMm)
        {
            double a = lengthMm / 2000.0 + TerminalPad.MarginMetres, w = widthMm / 2000.0 + TerminalPad.MarginMetres;
            return Math.Sqrt(a * a + w * w) + TerminalPad.FaceReachMetres + 3;
        }

        /// <summary>The lattice points a <paramref name="kind"/>'s pad at a centre and bearing may read or write.</summary>
        public static PointRect ReadsOf(BuildingKind kind, PointMm centre, int bearingCentideg, EarthworkSite site)
        {
            var spec = BuildingCatalog.Of(kind);
            return ReadsOf(BuildingFootprint.PadCentre(centre, bearingCentideg, spec), spec.PadLengthMm, spec.PadWidthMm, site);
        }

        /// <summary>
        /// BP-05: grades a pad for a <paramref name="kind"/> at <paramref name="centre"/> on <paramref name="bearingCentideg"/>
        /// over <paramref name="ground"/> (the fold's ground, or the committed ground for a tool's ghost): the whole model's
        /// pad (BF1), level at the ground's mean under it plus <paramref name="levelOffsetMm"/> (BF2).
        /// </summary>
        public static BuildingPad Analyse(BuildingKind kind, PointMm centre, int bearingCentideg, EditedHeights ground, EarthworkSite site,
                                          int levelOffsetMm = 0)
        {
            if (ground == null) throw new ArgumentNullException(nameof(ground));
            var spec = BuildingCatalog.Of(kind);
            site.PointOf(BuildingFootprint.PadCentre(centre, bearingCentideg, spec), out double x, out double y);
            BuildingFootprint.Axis(bearingCentideg, out double ux, out double uy);
            double length = spec.PadLengthMm / 1000.0, width = spec.PadWidthMm / 1000.0;
            double level = MeanGround(ground, x, y, ux, uy, length, width) + BuildingLevel.Clamp(levelOffsetMm) / 1000.0;
            level = Math.Round(level * 1000, MidpointRounding.AwayFromZero) / 1000;   // whole millimetres
            var grade = TerminalPad.Grade(ground, x, y, ux, uy, length / 2, length / 2, width / 2, level);
            return new BuildingPad
            {
                Kind = kind, Centre = centre, BearingCentideg = bearingCentideg, LevelMetres = level,
                ModelMetres = level + spec.FloorOverPadMm / 1000.0, Grade = grade,
            };
        }

        /// <summary>The ground's mean over the footprint, sampled every metre or so along and across (whole points, so the
        /// same ground always gives the same level).</summary>
        static double MeanGround(EditedHeights ground, double x, double y, double ux, double uy, double length, double width)
        {
            int na = Math.Max(2, (int)Math.Ceiling(length)), nw = Math.Max(2, (int)Math.Ceiling(width));
            double sum = 0;
            int n = 0;
            for (int i = 0; i <= na; i++)
                for (int j = 0; j <= nw; j++)
                {
                    double along = -length / 2 + length * i / na, across = -width / 2 + width * j / nw;
                    double px = x + ux * along + uy * across, py = y + uy * along - ux * across;
                    sum += ground.At(px, py);
                    n++;
                }
            return sum / n;
        }

        sealed class Item : IEarthworkItem
        {
            readonly BuildingKind _kind;
            readonly PointMm _centre;
            readonly int _bearing, _offset;
            readonly EarthworkSite _site;

            public Item(ulong key, BuildingKind kind, PointMm centre, int bearing, int offset, long order, EarthworkSite site)
            {
                Key = key;
                _kind = kind;
                _centre = centre;
                _bearing = bearing;
                _offset = offset;
                _site = site;
                Order = order;
                Reads = ReadsOf(kind, centre, bearing, site);
                Tiles = new List<EditTileKey>(Reads.TileKeys());
            }

            public ulong Key { get; }
            public int Phase => BuildingPhase;
            public long Order { get; }
            public PointRect Reads { get; }
            public IReadOnlyCollection<EditTileKey> Tiles { get; }

            public bool SameAs(IEarthworkItem other) =>
                other is Item o && o.Key == Key && o._kind == _kind && o._centre.Equals(_centre) && o._bearing == _bearing
                && o._offset == _offset && PondEarthwork.SameSite(_site, o._site);

            public EarthworkWrites Build(EditedHeights ground, EarthworkContext context, out object detail)
            {
                var pad = Analyse(_kind, _centre, _bearing, ground, _site, _offset);
                detail = pad;
                var writes = new EarthworkWrites();
                var after = pad.Grade.Edits;
                foreach (var key in TerrainEdits.Changed(ground.Edits, after))
                {
                    var was = ground.Edits.Get(key);
                    var now = after.Get(key);
                    for (int j = 0; j < EditTileKey.Side; j++)
                        for (int i = 0; i < EditTileKey.Side; i++)
                        {
                            int c = key.FirstColumn + i, r = key.FirstRow + j;
                            if (!Reads.Contains(c, r)) continue;
                            int d = now.DeltaMm(i, j);
                            if (d != was.DeltaMm(i, j)) writes.Write(c, r, d);
                            if (now.IsCleared(i, j) && !was.IsCleared(i, j)) writes.Clear(c, r);
                        }
                }
                return writes;
            }
        }
    }
}
