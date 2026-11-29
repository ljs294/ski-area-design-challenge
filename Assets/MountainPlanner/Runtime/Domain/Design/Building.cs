using System;
using System.Collections.Generic;

namespace MountainPlanner.Domain.Design
{
    /// <summary>A placed building's ID (task 4.32, BP-01): <see cref="DesignKey"/> of the design seed and an ordinal.</summary>
    public readonly struct BuildingId : IEquatable<BuildingId>, IComparable<BuildingId>
    {
        public readonly ulong Value;
        public BuildingId(ulong value) { Value = value; }
        public static BuildingId Make(ulong seed, long ordinal) => new BuildingId(DesignKey.Hash(seed, DesignKey.BuildingTag, (ulong)ordinal));
        public bool IsNone => Value == 0;
        public bool Equals(BuildingId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is BuildingId o && Equals(o);
        public override int GetHashCode() => Value.GetHashCode();
        public int CompareTo(BuildingId other) => Value.CompareTo(other.Value);
        public static bool operator ==(BuildingId a, BuildingId b) => a.Value == b.Value;
        public static bool operator !=(BuildingId a, BuildingId b) => a.Value != b.Value;
        public override string ToString() => "building:" + Value.ToString("x16");
    }

    /// <summary>
    /// What a building is (task 4.32, BP-01). The saved word is <see cref="BuildingCatalog.Word"/>; a number here is never
    /// reused. The pump house and booster are snowmaking network pieces (HY-01): they are listed so their pads and models
    /// come from the same catalog, but the player places them through the snow tools, never as a <see cref="PlacedBuilding"/>.
    /// </summary>
    public enum BuildingKind : byte
    {
        Garage = 1,
        PatrolHut = 2,
        PumpHouse = 3,
        Booster = 4,
    }

    /// <summary>
    /// One kind's footprint, pad, model and price (BP-02). Millimetres; the footprint's long side runs along the bearing (u),
    /// v across it toward the yard. The pad (task 4.32 BF1, BF6) is the whole model's plan at the ground, aprons, yards,
    /// decks and fences included, in the model's own frame (its origin at the footprint's centre), so nothing it carries
    /// stands off the level ground; BuildingModelTests measures every prefab against it.
    /// </summary>
    public sealed class BuildingSpec
    {
        public BuildingKind Kind { get; }
        /// <summary>The card's name.</summary>
        public string Name { get; }
        /// <summary>The saved word.</summary>
        public string Word { get; }
        /// <summary>The prefab's id (Art/Buildings): the model swaps with no code change (task 4.50's T3 re-import).</summary>
        public string Model { get; }
        public int LengthMm { get; }
        public int WidthMm { get; }
        /// <summary>The building itself, before its pad's earthwork (BP-08).</summary>
        public long PriceUsd { get; }
        /// <summary>The pad's extent along u, behind (negative) and ahead of the centre.</summary>
        public int PadUMinMm { get; }
        public int PadUMaxMm { get; }
        /// <summary>The pad's extent across, v (the yard side positive).</summary>
        public int PadVMinMm { get; }
        public int PadVMaxMm { get; }
        /// <summary>How far the model's origin stands over its pad (BF6: the patrol hut's origin is its finished floor, 2 ft
        /// over the ground under its posts; the metal buildings' origins are at grade).</summary>
        public int FloorOverPadMm { get; }
        /// <summary>The pad's length along u and width across.</summary>
        public int PadLengthMm => PadUMaxMm - PadUMinMm;
        public int PadWidthMm => PadVMaxMm - PadVMinMm;
        /// <summary>Whether the player places it with the Buildings tab (a <see cref="PlacedBuilding"/>), not a snow tool.</summary>
        public bool Placeable { get; }

        internal BuildingSpec(BuildingKind kind, string name, string word, string model, int lengthMm, int widthMm, long priceUsd, bool placeable,
                              int padUMin, int padUMax, int padVMin, int padVMax, int floorOverPadMm = 0)
        {
            PadUMinMm = padUMin;
            PadUMaxMm = padUMax;
            PadVMinMm = padVMin;
            PadVMaxMm = padVMax;
            FloorOverPadMm = floorOverPadMm;
            Kind = kind;
            Name = name;
            Word = word;
            Model = model;
            LengthMm = lengthMm;
            WidthMm = widthMm;
            PriceUsd = priceUsd;
            Placeable = placeable;
        }
    }

    /// <summary>
    /// The buildings the game knows (task 4.32, BP-02): footprints from the building specs in tools/assets/buildings
    /// (garage.json, patrolhut.json, pumphouse.json, booster.json; the patrol hut's enclosed body, its deck and porch stand
    /// on posts over the pad's faces).
    /// </summary>
    public static class BuildingCatalog
    {
        static readonly BuildingSpec[] Specs =
        {
            // Pads (u min, u max, v min, v max): each model's LOD0 plan, measured from the imported prefab and rounded out
            // to 100 mm (BuildingModelTests.BP12 keeps them honest).
            new BuildingSpec(BuildingKind.Garage, "Groomer garage", "garage", "bldg_garage", 18_288, 12_192, 1_450_000, true,
                             -9_300, 19_800, -8_000, 9_100),
            new BuildingSpec(BuildingKind.PatrolHut, "Ski patrol hut", "patrol-hut", "bldg_patrol_hut", 7_315, 4_267, 240_000, true,
                             -8_600, 6_800, -3_600, 5_900, floorOverPadMm: 610),
            new BuildingSpec(BuildingKind.PumpHouse, "Pump house", "pump-house", "bldg_pumphouse", SnowRules.HouseLengthMm, SnowRules.HouseWidthMm, 0, false,
                             -9_300, 9_300, -8_100, 10_600),
            new BuildingSpec(BuildingKind.Booster, "Booster", "booster", "bldg_booster", 9_144, 6_096, 0, false,
                             -6_300, 6_300, -5_600, 5_500),
        };

        /// <summary>Every kind, in kind order.</summary>
        public static IReadOnlyList<BuildingSpec> All => Specs;

        public static BuildingSpec Of(BuildingKind kind)
        {
            foreach (var s in Specs) if (s.Kind == kind) return s;
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "not a building kind");
        }

        public static string Word(BuildingKind kind) => Of(kind).Word;

        public static BuildingKind FromWord(string word)
        {
            foreach (var s in Specs) if (s.Word == word) return s.Kind;
            throw new FormatException($"'{word}' isn't a building");
        }
    }

    /// <summary>
    /// A building's pad level against the ground's mean under it (task 4.32 BF2, owner 2026-11-29 "+/- 1' like lifts"):
    /// Page Up / Page Down a foot at a time, from 10 ft down to 30 ft up, as a lift terminal's level.
    /// </summary>
    public static class BuildingLevel
    {
        public const int FootMm = 305;
        public const int MinFeet = -10, MaxFeet = 30;
        public const int MinMm = -3_048, MaxMm = 9_144;
        /// <summary>A whole number of feet in millimetres (304.8 mm a foot, rounded to the millimetre).</summary>
        public static int FromFeet(int feet) => (int)Math.Round(Math.Max(MinFeet, Math.Min(MaxFeet, feet)) * 304.8, MidpointRounding.AwayFromZero);
        /// <summary>An offset clamped into the range (the Domain never holds one outside it).</summary>
        public static int Clamp(int mm) => Math.Max(MinMm, Math.Min(MaxMm, mm));
        /// <summary>The nearest whole feet of an offset.</summary>
        public static int Feet(int mm) => (int)Math.Round(mm / 304.8, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// A building the player placed from the Buildings tab (task 4.32, BP-01; shape 19): its kind, the footprint's centre,
    /// its long axis and its pad's level against the ground's mean (BF2). It stands on a level pad graded under it (BP-05,
    /// <see cref="BuildingEarthwork"/>). Immutable.
    /// </summary>
    public sealed class PlacedBuilding
    {
        public BuildingId Id { get; }
        public BuildingKind Kind { get; }
        public string Name { get; }
        public PointMm Centre { get; }
        /// <summary>The long axis, hundredths of a degree clockwise from grid north, [0, 36000).</summary>
        public int BearingCentideg { get; }
        /// <summary>The pad's level over (+) or under the ground's mean, millimetres, within <see cref="BuildingLevel"/>.</summary>
        public int LevelOffsetMm { get; }

        public PlacedBuilding(BuildingId id, BuildingKind kind, string name, PointMm centre, int bearingCentideg, int levelOffsetMm = 0)
        {
            Id = id;
            Kind = kind;
            Name = name ?? "";
            Centre = centre;
            BearingCentideg = bearingCentideg;
            LevelOffsetMm = BuildingLevel.Clamp(levelOffsetMm);
        }

        public BuildingSpec Spec => BuildingCatalog.Of(Kind);

        public PlacedBuilding MovedTo(PointMm centre, int bearingCentideg, int levelOffsetMm) => new PlacedBuilding(Id, Kind, Name, centre, bearingCentideg, levelOffsetMm);
        public PlacedBuilding WithName(string name) => new PlacedBuilding(Id, Kind, name, Centre, BearingCentideg, LevelOffsetMm);

        /// <summary>Whether two give the same earthwork (the fold's SameAs).</summary>
        public bool SameWork(PlacedBuilding other) =>
            other != null && other.Kind == Kind && other.Centre.Equals(Centre) && other.BearingCentideg == BearingCentideg && other.LevelOffsetMm == LevelOffsetMm;

        /// <summary>The body's footprint's four corners, clockwise from the front-left, in millimetres.</summary>
        public PointMm[] Corners() => BuildingFootprint.Corners(Centre, BearingCentideg, Spec.LengthMm, Spec.WidthMm);

        /// <summary>The whole model's pad's corners (BF1), grown by <paramref name="growMm"/> all round.</summary>
        public PointMm[] PadCorners(int growMm = 0) => BuildingFootprint.PadCorners(Centre, BearingCentideg, Spec, growMm);
    }

    /// <summary>A rectangle footprint on a bearing (task 4.32): its corners, and the unit axes the pad is graded along.</summary>
    public static class BuildingFootprint
    {
        /// <summary>Wraps a bearing into [0, 36000).</summary>
        public static int Wrap(int centideg) => ((centideg % 36000) + 36000) % 36000;

        /// <summary>The long axis's unit vector (x east, y north) for a bearing clockwise from grid north.</summary>
        public static void Axis(int bearingCentideg, out double ux, out double uy)
        {
            double a = bearingCentideg / 100.0 * Math.PI / 180.0;
            ux = Math.Sin(a);
            uy = Math.Cos(a);
        }

        /// <summary>The pad's centre for a building centred at <paramref name="centre"/> (the pad needn't be centred on the body).</summary>
        public static PointMm PadCentre(PointMm centre, int bearingCentideg, BuildingSpec spec)
        {
            Axis(bearingCentideg, out double fx, out double fy);
            double cu = (spec.PadUMinMm + spec.PadUMaxMm) / 2.0, cv = (spec.PadVMinMm + spec.PadVMaxMm) / 2.0;
            return new PointMm((int)Math.Round(centre.X + fx * cu + fy * cv), (int)Math.Round(centre.Y + fy * cu - fx * cv));
        }

        /// <summary>The whole model's pad's four corners (task 4.32 BF1), grown by <paramref name="growMm"/> all round.</summary>
        public static PointMm[] PadCorners(PointMm centre, int bearingCentideg, BuildingSpec spec, int growMm = 0) =>
            Corners(PadCentre(centre, bearingCentideg, spec), bearingCentideg, spec.PadLengthMm + 2 * growMm, spec.PadWidthMm + 2 * growMm);

        public static PointMm[] Corners(PointMm centre, int bearingCentideg, int lengthMm, int widthMm)
        {
            Axis(bearingCentideg, out double fx, out double fy);
            double rx = fy, ry = -fx;
            double hl = lengthMm / 2.0, hw = widthMm / 2.0;
            var c = new PointMm[4];
            c[0] = P(-hl, -hw); c[1] = P(hl, -hw); c[2] = P(hl, hw); c[3] = P(-hl, hw);
            return c;
            PointMm P(double l, double w) => new PointMm((int)Math.Round(centre.X + fx * l + rx * w), (int)Math.Round(centre.Y + fy * l + ry * w));
        }
    }
}
