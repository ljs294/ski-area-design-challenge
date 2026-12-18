using System.Collections.Generic;
using MountainPlanner.Domain.Measure;

namespace MountainPlanner.Domain.Design
{
    /// <summary>CF-06: a plan is drawn orange and changes no ground; Break ground builds it.</summary>
    public enum WorkStage : byte { Plan = 1, Built = 2 }

    /// <summary>TR-06. Values are saved: never renumber.</summary>
    public enum TrailGrading : byte { Graded = 1, Natural = 2 }

    /// <summary>TR-06: a Zone is a freeride or backcountry area. Phase 3 builds runs only.</summary>
    public enum TrailKind : byte { Run = 1, Glade = 2, Zone = 3 }

    /// <summary>TR-06. Phase 3 clears fully.</summary>
    public enum TrailClearing : byte { Clear = 1, Thin = 2, None = 3 }

    /// <summary>
    /// SN-20 v4 (task 4.07 B1 part 2c, shape 16): the player's switch for a trail. Auto opens a Covered trail and keeps a
    /// Marginal one open; Open opens anything that isn't Bare; Closed closes it; Bare closes a trail whatever its switch.
    /// Values are saved: never renumber.
    /// </summary>
    public enum TrailSwitch : byte { Auto = 0, Open = 1, Closed = 2 }

    /// <summary>
    /// SN-37 (task 4.29, shape 18): a trail's mowing. Off leaves the grass to grow; Every autumn has a contractor mow it
    /// once a year from mid-September, so it needs less snow to open (SN-36). Values are saved: never renumber.
    /// </summary>
    public enum TrailMowing : byte { Off = 0, EveryAutumn = 1 }

    /// <summary>A trail's three settings (TR-06), held whole so freer forms come later without a format change.</summary>
    public readonly struct TrailSettings : System.IEquatable<TrailSettings>
    {
        public readonly TrailGrading Grading;
        public readonly TrailKind Kind;
        public readonly TrailClearing Clearing;

        public TrailSettings(TrailGrading grading, TrailKind kind = TrailKind.Run, TrailClearing clearing = TrailClearing.Clear)
        {
            Grading = grading;
            Kind = kind;
            Clearing = clearing;
        }

        public static TrailSettings GradedRun => new TrailSettings(TrailGrading.Graded);
        public static TrailSettings NaturalRun => new TrailSettings(TrailGrading.Natural);

        /// <summary>What Phase 3 can build (TR-06's last column): both gradings, runs only, clear only.</summary>
        public bool AvailableNow => Kind == TrailKind.Run && Clearing == TrailClearing.Clear
            && (Grading == TrailGrading.Graded || Grading == TrailGrading.Natural);

        internal bool Defined => (Grading == TrailGrading.Graded || Grading == TrailGrading.Natural)
            && Kind >= TrailKind.Run && Kind <= TrailKind.Zone && Clearing >= TrailClearing.Clear && Clearing <= TrailClearing.None;

        public bool Equals(TrailSettings o) => Grading == o.Grading && Kind == o.Kind && Clearing == o.Clearing;
        public override bool Equals(object obj) => obj is TrailSettings o && Equals(o);
        public override int GetHashCode() => ((int)Grading << 16) | ((int)Kind << 8) | (int)Clearing;
    }

    /// <summary>
    /// A painted trail (TR-02, TR-03, TR-06), authored data only (SH-05, NW-06): its clearing's shape (sections finding 7,
    /// Shape 8: strokes live only while painting), the head and tail as points (owner ruling P3-03 Q3: what they attach to is derived), the name and the settings. The
    /// centreline, rating, grading and volumes are derived by task 08. Immutable.
    /// </summary>
    public sealed class Trail
    {
        public TrailId Id { get; }
        public string Name { get; }
        public WorkStage Stage { get; }
        public TrailSettings Settings { get; }
        /// <summary>The clearing (never null; empty only while a plan is being drawn).</summary>
        public TrailShape Shape { get; }
        /// <summary>The top end (TR-03); null until step 2 sets it.</summary>
        public PointMm? Head { get; }
        /// <summary>The bottom end; null until step 2 sets it.</summary>
        public PointMm? Tail { get; }
        /// <summary>
        /// TD-07 (owner, 2026-11-08): the rating the player posts for the run's own trail, the sign guests read; null until
        /// posted. A trail must be posted before it is built (CF-06), and only the player posts it (an older save's built
        /// trails are posted once, as v0.3 showed them). A shaped trail posts its own (<see cref="TrailLine.Posted"/>).
        /// </summary>
        public SlopeBands.Band? Posted { get; }
        /// <summary>SN-20 v4 (shape 16): the run's own trail's Open / Closed / Auto switch; a shaped trail has its own
        /// (<see cref="TrailLine.Switch"/>). Not a setting (<see cref="TrailSettings"/>): it never regrades or redraws.</summary>
        public TrailSwitch Switch { get; }
        /// <summary>SN-22 v4 (task 4.25, shape 17): the run's own trail's grooming setting and priority; a shaped trail has
        /// its own (<see cref="TrailLine.Grooming"/>). Not a setting either: it never regrades or redraws.</summary>
        public TrailGrooming Grooming { get; }
        /// <summary>SN-37 (task 4.29, shape 18): the run's own trail's mowing; a shaped trail has its own
        /// (<see cref="TrailLine.Mowing"/>). Not a setting either: it never regrades or redraws.</summary>
        public TrailMowing Mowing { get; }
        /// <summary>SM-02 v4 (task 4.16, shape 20): the run's own trail's snowmaking schedule; a shaped trail has its own
        /// (<see cref="TrailLine.Snowmaking"/>). Not a setting either: it never regrades or redraws.</summary>
        public TrailSnowmaking Snowmaking { get; }

        public Trail(TrailId id, string name, WorkStage stage, TrailSettings settings, TrailShape shape, PointMm? head, PointMm? tail,
                     SlopeBands.Band? posted = null, TrailSwitch @switch = TrailSwitch.Auto, TrailGrooming grooming = default,
                     TrailMowing mowing = TrailMowing.Off, TrailSnowmaking? snowmaking = null)
        {
            Id = id;
            Name = name;
            Stage = stage;
            Settings = settings;
            Shape = shape ?? TrailShape.Empty;
            Head = head;
            Tail = tail;
            Posted = posted;
            Switch = @switch;
            Grooming = grooming;
            Mowing = mowing;
            Snowmaking = snowmaking ?? TrailSnowmaking.Default;
        }

        public bool HasEnds => Head.HasValue && Tail.HasValue;

        public Trail WithName(string name) => new Trail(Id, name, Stage, Settings, Shape, Head, Tail, Posted, Switch, Grooming, Mowing, Snowmaking);
        public Trail WithStage(WorkStage stage) => new Trail(Id, Name, stage, Settings, Shape, Head, Tail, Posted, Switch, Grooming, Mowing, Snowmaking);
        public Trail WithSettings(TrailSettings settings) => new Trail(Id, Name, Stage, settings, Shape, Head, Tail, Posted, Switch, Grooming, Mowing, Snowmaking);
        public Trail WithShape(TrailShape shape) => new Trail(Id, Name, Stage, Settings, shape, Head, Tail, Posted, Switch, Grooming, Mowing, Snowmaking);
        public Trail WithEnds(PointMm? head, PointMm? tail) => new Trail(Id, Name, Stage, Settings, Shape, head, tail, Posted, Switch, Grooming, Mowing, Snowmaking);
        public Trail WithPosted(SlopeBands.Band? posted) => new Trail(Id, Name, Stage, Settings, Shape, Head, Tail, posted, Switch, Grooming, Mowing, Snowmaking);
        public Trail WithSwitch(TrailSwitch sw) => new Trail(Id, Name, Stage, Settings, Shape, Head, Tail, Posted, sw, Grooming, Mowing, Snowmaking);
        public Trail WithGrooming(TrailGrooming g) => new Trail(Id, Name, Stage, Settings, Shape, Head, Tail, Posted, Switch, g, Mowing, Snowmaking);
        public Trail WithMowing(TrailMowing m) => new Trail(Id, Name, Stage, Settings, Shape, Head, Tail, Posted, Switch, Grooming, m, Snowmaking);
        public Trail WithSnowmaking(TrailSnowmaking s) => new Trail(Id, Name, Stage, Settings, Shape, Head, Tail, Posted, Switch, Grooming, Mowing, s);

        /// <summary>
        /// Bug Bash 2 BB109: whether <paramref name="o"/> is this trail but for its upkeep, the grooming and snowmaking
        /// settings (its shape the very same object): nothing drawn, built or skied differs between the two.
        /// </summary>
        public bool SameButUpkeep(Trail o) =>
            o != null && (ReferenceEquals(this, o)
                || Id.Equals(o.Id) && Name == o.Name && Stage == o.Stage && Settings.Equals(o.Settings) && ReferenceEquals(Shape, o.Shape)
                && System.Nullable.Equals(Head, o.Head) && System.Nullable.Equals(Tail, o.Tail) && Posted == o.Posted && Switch == o.Switch && Mowing == o.Mowing);
    }
}
