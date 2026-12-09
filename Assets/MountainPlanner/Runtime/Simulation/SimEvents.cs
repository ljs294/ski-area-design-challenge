using System;
using System.Runtime.InteropServices;

namespace MountainPlanner.Simulation
{
    /// <summary>
    /// SI-18: the event types. The numbers are stable forever (replays, saves and later consumers key on them): a type is
    /// never renumbered or reused, and a retired one stays here.
    /// </summary>
    public enum SimEventType : ushort
    {
        None = 0,
        /// <summary>A command was turned away. Value: the command kind; Detail: the <see cref="SimRefusal"/>.</summary>
        CommandRejected = 1,
        /// <summary>TM-11 v2: Day 1, the first open morning a lift serves a run. Value: the season number.</summary>
        SeasonOpened = 2,
        /// <summary>TM-11 v2: Closed (or October 1) ended the season. Value: the season number.</summary>
        SeasonEnded = 3,
        MountainOpened = 4,
        MountainClosed = 5,
        /// <summary>TM-15: the day report at closing. Value: the face day.</summary>
        DayReport = 6,
        /// <summary>A face day began at midnight. Value: the face day.</summary>
        FaceDayBegan = 7,
        /// <summary>A skip started. Value: the target face millisecond; Detail: the <see cref="SkipKind"/>.</summary>
        SkipStarted = 8,
        SkipFinished = 9,
        SkipCancelled = 10,
        /// <summary>SI-18: an alert asks the host to pause; the simulation never pauses itself.</summary>
        PauseRequested = 11,
        /// <summary>A lift's rope started. Entity: the lift's index in the snapshot.</summary>
        LiftStarted = 12,
        LiftStopped = 13,
        /// <summary>Q10 (owner, 2026-11-08): the resort's hours were cut to the day's daylight. Value: open × 100000 + stop seconds.</summary>
        HoursTrimmed = 14,
        /// <summary>SI-15: the season's seed was pinned. Value: the seed.</summary>
        SeasonSeedPinned = 15,
        /// <summary>SI-20: a new design revision arrived. Value: the revision.</summary>
        DesignApplied = 16,
        /// <summary>A label year began on October 1. Value: the new season number.</summary>
        SeasonNumberRolled = 17,
        /// <summary>SI-17: a snowpack (the ground's natural snow) reached the field. Value: the cells it set.</summary>
        SnowpackApplied = 18,
        /// <summary>SI-12 v2: the host wrote the state for a save. Value: the sidecar's bytes.</summary>
        StateSaved = 19,
        /// <summary>LO-11: a lift stopped for wind. Entity: the lift's index; value: the gust it read, mph.</summary>
        LiftHeld = 20,
        /// <summary>LO-11: a held lift runs again. Entity: the lift's index; value: the gust it read, mph.</summary>
        LiftResumed = 21,
        /// <summary>LO-10: a lift lost its way down mid-day and downloads. Entity: the lift's index; value: its ID.</summary>
        LiftDownloading = 22,
        /// <summary>GU-06: a party reached the mountain (the entity is its lead, the value its size, the detail its archetype).</summary>
        SkierArrived = 23,
        /// <summary>GU-06: a skier gave up on a line and went home (the value is its serial).</summary>
        SkierWentHome = 24,
        /// <summary>GU-11: a trail closed under a skier and it finished on the natural ground.</summary>
        SkierStranded = 25,
        /// <summary>GU-08: a party turned away from a long line to another lift (the value is the wait in seconds).</summary>
        SkierBalked = 26,
        /// <summary>
        /// GU-13 v2: the selected skier's satisfaction moved (the detail is the reason, the value thousandths). Only the
        /// selected skier's deltas go in the ring; the day's sums per archetype and reason are the ledger, so a crowded
        /// mountain never floods it.
        /// </summary>
        SatisfactionDelta = 27,
        /// <summary>GU-12: the hill was cleared at the stop (the value is how many were still out).</summary>
        SkiersLeftAtStop = 28,
        /// <summary>GU-03: the day's demand was worked out at the landing (the value is the whole of it).</summary>
        DayDemand = 29,
        /// <summary>GU-06: a skier finished its stay and went home happy or otherwise (the value is its serial).</summary>
        SkierLeft = 30,
        /// <summary>WX-41 (4.05 PR C): a named weather event began (the detail is its <see cref="WeatherEventKind"/>; the value its face day, or its size: a storm's total, the night's snow).</summary>
        WeatherEventBegan = 31,
        /// <summary>WX-41: a lasting weather event ended (the detail is its kind, the value the face day).</summary>
        WeatherEventEnded = 32,
        /// <summary>WX-42: the forecast first shows an event within the alert lead (the detail is its kind, the value the target face day).</summary>
        WeatherAlert = 33,
        /// <summary>WX-05 v3: the forecast was issued (the value is the issue's face day; the detail 1 for the evening sheet, 0 the landing's refresh).</summary>
        ForecastIssued = 34,
        /// <summary>LK-08 v2 (task 4.09): a water body froze over (the entity is its index in the body table, the value the face day).</summary>
        LakeFroze = 35,
        /// <summary>LK-08 v2: a frozen water body thawed out to open water (the entity its index, the value the face day).</summary>
        LakeOpened = 36,
        /// <summary>SN-20 v3 (task 4.07 B1 part 2b): the late season started (the value is the label year's face day).</summary>
        LateSeasonStarted = 37,
        /// <summary>SN-20 v3: a trail's label changed (the entity its index in the design's network, the value the label |
        /// open &lt;&lt; 8).</summary>
        TrailReadinessChanged = 38,
        /// <summary>SN-23 v4: a trail was groomed (the entity its network index, the value the face hour).</summary>
        TrailGroomed = 39,
        /// <summary>SN-21 v2, WX-52: a trail's main surface changed (the entity its network index, the value the SnowType |
        /// cause &lt;&lt; 8: 0 nature, 1 grooming, 2 rain).</summary>
        TrailSurfaceChanged = 40,
        /// <summary>WS-05 (task 4.14 PR B): a pond or reservoir stopped giving water at MinPool (the entity is its index among the sources, the value the face day).</summary>
        SourceAtMinPool = 41,
        /// <summary>WS-06: a source is full and spilling (the entity its index among the sources, the value the face day).</summary>
        SourceSpilling = 42,
        /// <summary>WS-05: a lake reached its drawdown limit (the entity its index among the sources, the value the face day).</summary>
        SourceAtDrawdownLimit = 43,
        /// <summary>GO-09 (task 4.25): the night ended short (the entity the trails not reached, the value the groomer-minutes short).</summary>
        GroomShortfall = 44,
        /// <summary>GO-10: one of Autopilot's warnings (the entity the trail's network index, the value the <see cref="GroomWarningKind"/>).</summary>
        GroomWarning = 45,
        /// <summary>GO-01: a groomer joined the fleet (the entity its number, the value its model).</summary>
        GroomerBought = 46,
        /// <summary>GO-01: a groomer left the fleet (the entity its number, the value its model).</summary>
        GroomerSold = 47,
        /// <summary>Task 4.37 (SN-22 v5, GO-09 v3): a trail's push is done and it is in Groom again. Entity: the network
        /// trail. Value: bit 0, 1 when snow was moved (0: there was none to push); the rest, the minutes the push was told
        /// at, shifted left by one. Detail: 0.</summary>
        PushFinished = 48,
    }

    /// <summary>Why a command was turned away (an event's Detail). Stable numbers.</summary>
    public enum SimRefusal : ushort
    {
        None = 0,
        /// <summary>SI-03 v2: issued against a snapshot more than <see cref="Pacing.StaleCommandTicks"/> old.</summary>
        Stale = 1,
        /// <summary>TM-06 v2, TM-14: no skip of that kind here (the lifts are running, it's already morning, not before the season…).</summary>
        SkipNotAllowed = 2,
        /// <summary>The mountain can't open in summer.</summary>
        NotInSummer = 3,
        /// <summary>The command queue was full.</summary>
        QueueFull = 4,
        /// <summary>Already in that state.</summary>
        NoChange = 5,
        /// <summary>A command the worker doesn't know.</summary>
        Unknown = 6,
        /// <summary>SN-23 v9 (task 4.37, owner 2026-12-07: "Don't allow pushing if it's too thin. Alert the user it needs more
        /// snow."): that push would not leave a groomable line down the run.</summary>
        PushNeedsSnow = 7,
        /// <summary>SN-23 v9: no pile on that trail for a push to move.</summary>
        PushNothingToMove = 8,
    }

    /// <summary>SI-18: one event, 24 bytes: the tick, a value, the entity and the type.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SimEvent
    {
        public long Tick;
        public long Value;
        /// <summary>The entity's index (a lift's in the snapshot), or −1.</summary>
        public int Entity;
        public SimEventType Type;
        public ushort Detail;
    }

    /// <summary>
    /// SI-18: a fixed ring of events, numbered from 0 for the whole run. A snapshot carries the newest
    /// <see cref="Pacing.SnapshotEvents"/> of them with the first one's number, so a reader that skips snapshots still reads
    /// every event in order from the number it last saw; one that falls further behind learns how many it missed
    /// (<see cref="EventReader"/>). Allocated once.
    /// </summary>
    public sealed class EventRing
    {
        readonly SimEvent[] _ring;
        readonly int _mask;

        public EventRing(int size)
        {
            if (size < 1 || (size & (size - 1)) != 0) throw new ArgumentException("The event ring's size must be a power of two.", nameof(size));
            _ring = new SimEvent[size];
            _mask = size - 1;
        }

        /// <summary>Every event ever appended: the next one's number.</summary>
        public long Count { get; private set; }
        public int Capacity => _ring.Length;

        public void Add(long tick, SimEventType type, int entity, long value, ushort detail = 0)
        {
            ref var e = ref _ring[Count & _mask];
            e.Tick = tick;
            e.Type = type;
            e.Entity = entity;
            e.Value = value;
            e.Detail = detail;
            Count++;
        }

        /// <summary>The event numbered <paramref name="seq"/>, if it's still in the ring.</summary>
        public bool TryGet(long seq, out SimEvent e)
        {
            if (seq < 0 || seq >= Count || seq < Count - _ring.Length) { e = default; return false; }
            e = _ring[seq & _mask];
            return true;
        }

        /// <summary>Copies the newest events, at most <c>dest.Length</c>, into <paramref name="dest"/>; returns the first one's number.</summary>
        public long CopyNewest(SimEvent[] dest, out int count)
        {
            long first = Math.Max(0, Math.Max(Count - dest.Length, Count - _ring.Length));
            count = (int)(Count - first);
            for (int i = 0; i < count; i++) dest[i] = _ring[(first + i) & _mask];
            return first;
        }

        internal void Clear() => Count = 0;
    }

    /// <summary>
    /// SI-18's reader side: remembers the last event number seen and reads the newer ones out of each snapshot it's given,
    /// in order. When a snapshot no longer holds the next one, <see cref="Missed"/> counts how many went by unread.
    /// </summary>
    public sealed class EventReader
    {
        long _next;

        /// <summary>Events that went by unread because the reader fell too far behind (an overflow).</summary>
        public long Missed { get; private set; }

        /// <summary>Calls <paramref name="each"/> for every event in <paramref name="s"/> the reader hasn't seen, oldest first.</summary>
        public int Read(SimSnapshot s, Action<SimEvent> each)
        {
            if (s == null) return 0;
            long first = s.FirstEventSeq, end = first + s.EventCount;
            if (_next < first) { Missed += first - _next; _next = first; }
            int n = 0;
            for (long q = _next; q < end; q++, n++) each?.Invoke(s.Events[(int)(q - first)]);
            if (end > _next) _next = end;
            return n;
        }

        /// <summary>The next event number this reader expects.</summary>
        public long Next => _next;
    }
}
