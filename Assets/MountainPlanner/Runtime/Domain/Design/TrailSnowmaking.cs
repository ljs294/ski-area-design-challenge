using System;

namespace MountainPlanner.Domain.Design
{
    /// <summary>
    /// SM-02 v4 (task 4.16, shape 20): a trail's snowmaking schedule, held whole on a run's own trail and on a shaped trail
    /// (the shaped trail's wins over its runs'). <see cref="Make"/> lets the trail's Auto guns run when it is cold enough;
    /// <see cref="Priority"/> (1 high, 5 low) orders SG-07's drop-out; the guns stop once <see cref="TargetIn"/> inches lie
    /// over the target share of the trail. Not a setting (<see cref="TrailSettings"/>): it never regrades or redraws.
    /// </summary>
    public readonly struct TrailSnowmaking : IEquatable<TrailSnowmaking>
    {
        /// <summary>The target depths the player picks from, in inches; <see cref="NoTarget"/> last (SM-02 v6).</summary>
        public static readonly byte[] Targets = { 12, 18, 24, 36, 48, NoTarget };
        /// <summary>SM-02 v6 (owner 2026-12-06): no target depth. The trail's guns make snow whenever they can and never
        /// stop for depth.</summary>
        public const byte NoTarget = 0;
        public const byte DefaultPriority = 3;
        public const byte DefaultTargetIn = 24;

        public readonly bool Make;
        public readonly byte Priority;
        public readonly byte TargetIn;

        public TrailSnowmaking(bool make, byte priority, byte targetIn) { Make = make; Priority = priority; TargetIn = targetIn; }

        /// <summary>A new trail makes snow (owner 2026-12-04: a trail without guns does nothing), at priority 3, to 24 in.</summary>
        public static TrailSnowmaking Default => new TrailSnowmaking(true, DefaultPriority, DefaultTargetIn);

        public bool IsDefault => Equals(Default);
        public TrailSnowmaking WithMake(bool make) => new TrailSnowmaking(make, Priority, TargetIn);
        public TrailSnowmaking WithPriority(byte priority) => new TrailSnowmaking(Make, priority, TargetIn);
        public TrailSnowmaking WithTarget(byte targetIn) => new TrailSnowmaking(Make, Priority, targetIn);

        public bool Equals(TrailSnowmaking o) => Make == o.Make && Priority == o.Priority && TargetIn == o.TargetIn;
        public override bool Equals(object obj) => obj is TrailSnowmaking o && Equals(o);
        public override int GetHashCode() => (Make ? 1 : 0) * 65536 + Priority * 256 + TargetIn;
        public bool HasTarget => TargetIn != NoTarget;
        public override string ToString() => $"{(Make ? "make snow" : "no snowmaking")}, priority {Priority}, {(HasTarget ? $"target {TargetIn} in" : "no target")}";

        public static bool ValidPriority(byte p) => p >= 1 && p <= 5;
        public static bool ValidTarget(byte inches) => Array.IndexOf(Targets, inches) >= 0;
        public bool Valid => ValidPriority(Priority) && ValidTarget(TargetIn);
    }
}
